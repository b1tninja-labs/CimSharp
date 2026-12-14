using System.Reflection;
using System.Runtime.InteropServices;
using NativeCim.Interop;
using Xunit;

namespace NativeCim.Tests;

/// <summary>Lifetime and marshalling logic of a subscription, driven by a fake "native thread" (no MI handle involved).</summary>
public class MiSubscriptionCoreTests
{
    private static CimInstance Item(int n) => new("Evt", new Dictionary<string, object?> { ["N"] = n });

    private static SubscriptionCore Make(
        Action<CimInstance> handler,
        Action<Exception>? onError = null,
        int capacity = 16,
        Action? cancel = null,
        Action? release = null,
        TimeSpan? timeout = null)
    {
        // By default a cancel makes the fake native side send its final callback straight away.
        SubscriptionCore? made = null;
        made = new SubscriptionCore(handler, onError, capacity, timeout ?? TimeSpan.FromSeconds(10),
            cancel ?? (() => made!.Complete(MiResult.Ok, null)), release ?? (() => { }));
        return made;
    }

    [Fact]
    public void Deliver_RunsHandlerInOrderOnAnotherThread()
    {
        var seen = new List<int>();
        var threads = new HashSet<int>();
        var done = new ManualResetEventSlim();
        var core = Make(i =>
        {
            lock (seen)
            {
                seen.Add((int)i["N"]!);
                threads.Add(Environment.CurrentManagedThreadId);
                if (seen.Count == 50)
                {
                    done.Set();
                }
            }
        }, capacity: 100);

        for (var i = 0; i < 50; i++)
        {
            core.Deliver(Item(i));
        }

        Assert.True(done.Wait(5000));
        Assert.Equal(Enumerable.Range(0, 50), seen);
        Assert.DoesNotContain(Environment.CurrentManagedThreadId, threads);
        Assert.Single(threads);

        Bounded.Dispose(core);
    }

    [Fact]
    public void HandlerException_IsReportedAndSubscriptionContinues()
    {
        var errors = new List<Exception>();
        var good = new ManualResetEventSlim();
        var core = Make(i =>
        {
            if ((int)i["N"]! == 1)
            {
                throw new InvalidOperationException("boom");
            }

            good.Set();
        }, errors.Add);

        core.Deliver(Item(1));
        core.Deliver(Item(2));

        Assert.True(good.Wait(5000));
        Assert.Equal(1, core.HandlerFaultCount);
        Assert.IsType<InvalidOperationException>(Assert.Single(errors));

        Bounded.Dispose(core);
    }

    [Fact]
    public void ThrowingErrorCallback_DoesNotKillDispatcher()
    {
        var good = new ManualResetEventSlim();
        var core = Make(i =>
        {
            if ((int)i["N"]! == 1)
            {
                throw new InvalidOperationException("boom");
            }

            good.Set();
        }, _ => throw new InvalidOperationException("error callback also throws"));

        core.Deliver(Item(1));
        core.Deliver(Item(2));
        Assert.True(good.Wait(5000));

        Bounded.Dispose(core);
    }

    [Fact]
    public void SlowHandler_DropsNewestAndNeverBlocksTheNativeThread()
    {
        var gate = new ManualResetEventSlim();
        var started = new ManualResetEventSlim();
        var seen = new List<int>();
        var threads = new HashSet<(int Id, string? Name, bool Pool)>();
        var core = Make(i =>
        {
            lock (seen)
            {
                var current = Thread.CurrentThread;
                threads.Add((current.ManagedThreadId, current.Name, current.IsThreadPoolThread));
            }

            started.Set();
            gate.Wait();
            lock (seen)
            {
                seen.Add((int)i["N"]!);
            }
        }, capacity: 4);

        try
        {
            // Deliver runs on the MI thread, faked here, so that a Deliver that blocks cannot hang the test.
            Assert.True(Bounded.Returns(() => core.Deliver(Item(0)), TimeSpan.FromSeconds(5)), "Deliver must not wait for the handler");
            Assert.True(started.Wait(5000)); // item 0 is in the handler; the queue is now empty

            var delivered = Bounded.Returns(() =>
            {
                for (var i = 1; i <= 10; i++)
                {
                    core.Deliver(Item(i));
                }
            }, TimeSpan.FromSeconds(5));

            Assert.True(delivered, "Deliver must not wait for the handler");
            Assert.Equal(6, core.DroppedCount); // capacity 4: items 1-4 queued, 5-10 dropped
        }
        finally
        {
            gate.Set(); // also on failure, or disposing the core would wait for the blocked handler for ever
        }

        SpinWait.SpinUntil(() => core.DeliveredCount == 5, 5000);
        lock (seen)
        {
            Assert.Equal([0, 1, 2, 3, 4], seen);
            var thread = Assert.Single(threads); // one dedicated thread, not the pool
            Assert.Equal("NativeCim.MiSubscription", thread.Name);
            Assert.False(thread.Pool);
        }

        Bounded.Dispose(core);
    }

    [Fact]
    public void Dispose_CancelsThenWaitsForFinalCallbackThenReleases()
    {
        var log = new List<string>();
        void Log(string s) { lock (log) { log.Add(s); } }
        var cancelled = new ManualResetEventSlim();
        SubscriptionCore? core = null;
        core = Make(_ => { }, cancel: () => { Log("cancel"); cancelled.Set(); }, release: () => Log("release"));

        // The fake MI thread keeps delivering until it sees the cancel, then sends the final callback late.
        var native = new Thread(() =>
        {
            cancelled.Wait(5000); // bounded: a Dispose that never cancels must fail the test, not hang it
            Thread.Sleep(200);
            core.Deliver(Item(1));
            Log("final");
            core.Complete(MiResult.Failed, "cancelled");
        })
        { IsBackground = true };
        native.Start();

        Bounded.Dispose(core);
        Assert.True(native.Join(TimeSpan.FromSeconds(10)), "the fake native side did not finish");

        Assert.Equal(["cancel", "final", "release"], log);
        Assert.False(core.Leaked);

        // From inside a handler Dispose must not wait for its own thread.
        SubscriptionCore? inner = null;
        var returned = new ManualResetEventSlim();
        inner = Make(_ =>
        {
            inner!.Dispose();
            returned.Set();
        });
        inner.Deliver(Item(1));
        Assert.True(returned.Wait(5000), "Dispose called from the handler deadlocked");

        AssertDisposeReleasesTheNativeContext();
    }

    // The fake above shows the order; this shows that a real subscription's three native things are given back.
    private static unsafe void AssertDisposeReleasesTheNativeContext()
    {
        // No "using": a session with an unclosed operation never closes, and neither would the application.
        var app = MiApplication.Initialize();
        var session = app.NewLocalSession();
        var subscription = session.Subscribe("root/cimv2", "WQL",
            "SELECT * FROM __InstanceCreationEvent WITHIN 1 WHERE TargetInstance ISA 'Win32_Process'", _ => { });
        object Field(string name) =>
            typeof(MiSubscription).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(subscription)!;
        bool IsNull(string name) => Pointer.Unbox(Field(name)) == null;

        Assert.False(IsNull("_operation"));
        Assert.False(IsNull("_callbacks"));
        Assert.True(((GCHandle)Field("_context")).IsAllocated);

        Bounded.Dispose(subscription);

        Assert.False(subscription.Leaked);
        Assert.True(IsNull("_operation"), "the operation struct was not freed");
        Assert.True(IsNull("_callbacks"), "the callbacks struct was not freed");
        Assert.False(((GCHandle)Field("_context")).IsAllocated, "the GCHandle was not freed");
        Assert.True(Bounded.Returns(session.Dispose, TimeSpan.FromSeconds(15)), "the operation was not closed: MI_Session_Close never returned");
        Bounded.Dispose(app);
    }

    [Fact]
    public void Dispose_NeverReleasesWhileCallbacksStillArrive_Stress()
    {
        for (var round = 0; round < 200; round++)
        {
            var released = 0;
            var useAfterRelease = 0;
            var cancelledFlag = 0;
            var core = Make(_ => { }, capacity: 8, cancel: () => Volatile.Write(ref cancelledFlag, 1), release: () => Volatile.Write(ref released, 1));

            var native = new Thread(() =>
            {
                var i = 0;
                // Delivers continuously, as the MI thread does, until cancelled; then the final callback.
                while (Volatile.Read(ref cancelledFlag) == 0)
                {
                    core.Deliver(Item(i++));
                    if (Volatile.Read(ref released) != 0)
                    {
                        Interlocked.Increment(ref useAfterRelease);
                    }
                }

                for (var k = 0; k < 3; k++)
                {
                    core.Deliver(Item(i++));
                    if (Volatile.Read(ref released) != 0)
                    {
                        Interlocked.Increment(ref useAfterRelease);
                    }
                }

                core.Complete(MiResult.Ok, null);
            })
            { IsBackground = true };
            native.Start();
            Thread.Sleep(round % 3);
            Bounded.Dispose(core);
            var finished = native.Join(TimeSpan.FromSeconds(5));
            Volatile.Write(ref cancelledFlag, 1); // ends the fake native side even if Dispose never cancelled it
            Assert.True(finished, "Dispose did not cancel: the fake native side was still delivering");

            Assert.Equal(1, Volatile.Read(ref released));
            Assert.Equal(0, useAfterRelease);
        }
    }

    [Fact]
    public void Dispose_TimesOutWithoutFinalCallback_LeaksInsteadOfFreeing()
    {
        var released = false;
        var core = Make(_ => { }, cancel: () => { }, release: () => released = true, timeout: TimeSpan.FromMilliseconds(100));
        var returned = Bounded.Returns(core.Dispose, TimeSpan.FromSeconds(10));
        if (!returned)
        {
            core.Complete(MiResult.Ok, null); // unblock the waiting Dispose, then fail
        }

        Assert.True(returned, "Dispose must give up after CancelTimeout");
        Assert.True(core.Leaked);
        Assert.False(released);
    }

    [Fact]
    public void Dispose_IsIdempotent_AndReleasesOnce()
    {
        var releases = 0;
        var core = Make(_ => { }, release: () => releases++);
        core.Complete(MiResult.Ok, null);
        Bounded.Dispose(core);
        Bounded.Dispose(core);
        Assert.Equal(1, releases);
    }

    [Fact]
    public void Dispose_HandlerNotRunningOnceItReturns()
    {
        var inHandler = 0;
        var after = 0;
        var disposed = 0;
        var core = Make(_ =>
        {
            Interlocked.Increment(ref inHandler);
            Thread.Sleep(50);
            if (Volatile.Read(ref disposed) != 0)
            {
                Interlocked.Increment(ref after);
            }

            Interlocked.Decrement(ref inHandler);
        }, capacity: 100, release: () => { });
        for (var i = 0; i < 20; i++)
        {
            core.Deliver(Item(i));
        }

        SpinWait.SpinUntil(() => Volatile.Read(ref inHandler) == 1, 5000);
        core.Complete(MiResult.Ok, null);
        Bounded.Dispose(core);
        Volatile.Write(ref disposed, 1);

        Assert.Equal(0, Volatile.Read(ref inHandler)); // Dispose joined the dispatcher
        Thread.Sleep(150);
        Assert.Equal(0, after);
    }

    [Fact]
    public void Dispose_FromInsideHandler_DoesNotDeadlock()
    {
        SubscriptionCore? core = null;
        var finished = new ManualResetEventSlim();
        var releases = 0;
        core = Make(_ =>
        {
            core!.Complete(MiResult.Ok, null); // the fake native side finishes while we are in the handler
            core!.Dispose();
            finished.Set();
        }, release: () => releases++);
        core.Deliver(Item(1));
        Assert.True(finished.Wait(5000));
        Assert.Equal(1, releases);
    }

    [Fact]
    public async Task FinalError_IsReportedOnceAndCompletesTask()
    {
        var errors = new List<Exception>();
        var core = Make(_ => { }, errors.Add);
        core.Complete(MiResult.AccessDenied, "denied");

        Assert.Equal(MiResult.AccessDenied, await core.Completed.WaitAsync(TimeSpan.FromSeconds(5)));
        var ex = Assert.IsType<MiException>(Assert.Single(errors));
        Assert.Equal(MiResult.AccessDenied, ex.Result);
        Assert.Contains("denied", ex.Message);

        Bounded.Dispose(core);
    }

    [Fact]
    public async Task FinalError_HandsTheExtendedErrorToTheException()
    {
        var errors = new List<Exception>();
        var core = Make(_ => { }, errors.Add);
        core.Complete(MiResult.AccessDenied, "denied", Item(7));

        await core.Completed.WaitAsync(TimeSpan.FromSeconds(5));
        var ex = Assert.IsType<MiException>(Assert.Single(errors));
        Assert.Equal(7, ex.ExtendedError!["N"]);

        Bounded.Dispose(core);
    }

    [Fact]
    public async Task FinalErrorCausedByOurOwnCancel_IsNotReported()
    {
        var errors = new List<Exception>();
        SubscriptionCore? core = null;
        core = Make(_ => { }, errors.Add, cancel: () => core!.Complete(MiResult.Failed, "cancelled"));
        Bounded.Dispose(core);
        Assert.Empty(errors);

        // By contrast: a handler exception is reported and the subscription goes on, and a final error that
        // we did not cause is reported as MiException and completes Completed.
        var reported = new List<Exception>();
        var next = new ManualResetEventSlim();
        var other = Make(i =>
        {
            if ((int)i["N"]! == 1)
            {
                throw new InvalidOperationException("boom");
            }

            next.Set();
        }, reported.Add);
        other.Deliver(Item(1));
        other.Deliver(Item(2));
        Assert.True(next.Wait(5000), "the subscription did not continue after a handler exception");
        other.Complete(MiResult.AccessDenied, "denied");

        Assert.Equal(MiResult.AccessDenied, await other.Completed.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Collection(
            reported,
            e => Assert.IsType<InvalidOperationException>(e),
            e => Assert.Equal(MiResult.AccessDenied, Assert.IsType<MiException>(e).Result));

        Bounded.Dispose(other);
    }

    [Fact]
    public void QueuedIndicationsAreDeliveredBeforeFinalError()
    {
        var order = new List<string>();
        var done = new ManualResetEventSlim();
        var core = Make(i => { lock (order) { order.Add("item"); } }, _ => { lock (order) { order.Add("error"); } done.Set(); });
        core.Deliver(Item(1));
        core.Deliver(Item(2));
        core.Complete(MiResult.Failed, "x");
        Assert.True(done.Wait(5000));
        Assert.Equal(["item", "item", "error"], order);

        Bounded.Dispose(core);
    }

    [Fact]
    public void GetInstance_ReadsEmbeddedSnapshot()
    {
        var target = new CimInstance("Win32_Process", new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["Name"] = "x.exe" });
        var evt = new CimInstance("__InstanceCreationEvent", new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["TargetInstance"] = target, ["N"] = 1 });
        Assert.Same(target, evt.GetInstance("targetinstance"));
        Assert.Null(evt.GetInstance("N"));
        Assert.Null(evt.GetInstance("PreviousInstance"));
    }
}
