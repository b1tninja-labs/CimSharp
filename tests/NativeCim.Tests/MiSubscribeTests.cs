using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using NativeCim.Interop;
using Xunit;
using Xunit.Abstractions;

namespace NativeCim.Tests;

/// <summary>Subscribes through the real Mi.dll. Read-only: it only watches for a short-lived child process.</summary>
/// <remarks>
/// No "using" on an application, session or subscription: after a subscription that leaked, MI_Session_Close blocks
/// for ever, and unwinding into it would turn a failed assertion into a hang. Each is disposed by
/// <see cref="Bounded.Dispose"/>, and left open when a test fails first.
/// </remarks>
public class MiSubscribeTests(ITestOutputHelper output)
{
    private static readonly string[] Queries =
    [
        "SELECT * FROM __InstanceCreationEvent WITHIN 1 WHERE TargetInstance ISA 'Win32_Process'",
        "SELECT * FROM Win32_ProcessStartTrace",
    ];

    // __InstanceCreationEvent carries TargetInstance.ProcessId; Win32_ProcessStartTrace carries ProcessID.
    private static bool IsStartOf(CimInstance i, HashSet<uint> children) =>
        (i.GetInstance("TargetInstance")?["ProcessId"] ?? i["ProcessID"]) is uint pid && children.Contains(pid);

    // Only a denial is a limitation of this machine or user. Any other failure is the library's and must fail.
    private static MiSubscription SubscribeOrSkip(MiSession session, string query, Action<CimInstance> handler, Action<Exception> onError)
    {
        try
        {
            return session.Subscribe("root/cimv2", "WQL", query, handler, onError);
        }
        catch (MiException ex) when (ex.Result is MiResult.AccessDenied)
        {
            Skip.If(true, $"Subscribing is denied to this user: {ex.Message}");
            throw;
        }
    }

    // MI reports most failures through the error callback rather than from Subscribe itself.
    private static void SkipIfDenied(IEnumerable<Exception> errors)
    {
        var denied = errors.FirstOrDefault(e => e is MiException { Result: MiResult.AccessDenied });
        Skip.If(denied is not null, $"Subscribing is denied to this user: {denied?.Message}");
    }

    [SkippableFact]
    public void Subscribe_ProcessCreation_DeliversSnapshotAndDisposeIsClean()
    {
        var app = MiApplication.Initialize("nativecim/tests/0.0.1");
        var session = app.NewLocalSession();

        var denied = new List<string>();
        foreach (var query in Queries)
        {
            var got = new System.Collections.Concurrent.ConcurrentQueue<CimInstance>();
            var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
            var subscription = session.Subscribe("root/cimv2", "WQL", query, got.Enqueue, errors.Enqueue);
            // WITHIN 1 is polled, so the process must outlive a poll: cmd runs a ~3 second ping, then exits.
            var deadline = DateTime.UtcNow.AddSeconds(15);
            CimInstance? hit = null;
            var children = new HashSet<uint>(); // only a child started here counts, not any cmd.exe on the machine
            while (DateTime.UtcNow < deadline && hit is null && errors.IsEmpty)
            {
                using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul") { CreateNoWindow = true, UseShellExecute = false }))
                {
                    children.Add((uint)p!.Id);
                    p.WaitForExit();
                }

                Thread.Sleep(500);
                hit = got.FirstOrDefault(i => IsStartOf(i, children));
            }

            if (hit is null)
            {
                // Only a denial is a reason to try the next query or skip. Silence or any other error is a failure.
                var reason = errors.TryPeek(out var e) ? e.Message : "no error";
                Assert.True(e is MiException { Result: MiResult.AccessDenied }, $"{query}: no indication ({reason})");
                Bounded.Dispose(subscription);
                denied.Add($"{query}: {reason}");
                continue;
            }

            output.WriteLine($"Query: {query}");
            output.WriteLine($"Indication class: {hit.ClassName}; properties: {string.Join(", ", hit.Properties.Keys)}");
            var inner = hit.GetInstance("TargetInstance");
            if (inner is not null)
            {
                Assert.Equal("Win32_Process", inner.ClassName);
                Assert.Equal("cmd.exe", inner["Name"] as string, ignoreCase: true);
                output.WriteLine($"TargetInstance.Name = {inner["Name"]}");
            }
            else
            {
                Assert.Equal("cmd.exe", hit["ProcessName"] as string, ignoreCase: true);
            }

            Bounded.Dispose(subscription);
            Assert.True(subscription.Completed.IsCompleted, "Dispose must wait for the final callback");
            Assert.False(subscription.Leaked);
            Assert.True(errors.IsEmpty, errors.TryPeek(out var err) ? err.Message : "");
            Bounded.Dispose(session);
            Bounded.Dispose(app);
            return;
        }

        Bounded.Dispose(session);
        Bounded.Dispose(app);

        Skip.If(true, "No event subscription was usable by this user on this machine: " + string.Join(" | ", denied));
    }

    [SkippableFact]
    public void Subscribe_BadQuery_ReportsErrorAndDisposeDoesNotHang()
    {
        var app = MiApplication.Initialize();
        var session = app.NewLocalSession();
        var errors = new ConcurrentQueue<Exception>();

        var subscription = SubscribeOrSkip(session, "SELECT * FROM NoSuchEventClass_NativeCim", _ => { }, errors.Enqueue);
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(10) && errors.IsEmpty)
        {
            Thread.Sleep(50);
        }

        SkipIfDenied(errors);
        Assert.True(errors.TryPeek(out var error), "a bad query should end the subscription with an error");
        output.WriteLine("error: " + error.Message);
        Assert.NotEqual(MiResult.Ok, Assert.IsType<MiException>(error).Result);

        Bounded.Dispose(subscription);
        Assert.False(subscription.Leaked);
        Bounded.Dispose(session);
        Bounded.Dispose(app);
    }

    [SkippableFact]
    public void Subscribe_RepeatedStartDispose_DoesNotCrashOrLeak()
    {
        var app = MiApplication.Initialize();
        var session = app.NewLocalSession();
        var errors = new ConcurrentQueue<Exception>();
        for (var i = 0; i < 20; i++)
        {
            var subscription = SubscribeOrSkip(session, Queries[0], _ => { }, errors.Enqueue);
            if (i % 2 == 0)
            {
                Thread.Sleep(i * 5);
            }

            Bounded.Dispose(subscription);
            Assert.False(subscription.Leaked);
        }

        Bounded.Dispose(session);
        Bounded.Dispose(app);
        SkipIfDenied(errors);
        Assert.True(errors.IsEmpty, errors.TryPeek(out var error) ? error.Message : "");
    }

    [SkippableFact]
    public void Session_Dispose_StopsLiveSubscriptions()
    {
        var app = MiApplication.Initialize();
        var session = app.NewLocalSession();
        var errors = new ConcurrentQueue<Exception>();
        MiSubscription[] subscriptions =
        [
            SubscribeOrSkip(session, Queries[0], _ => { }, errors.Enqueue),
            SubscribeOrSkip(session, Queries[0], _ => { }, errors.Enqueue),
        ];
        Thread.Sleep(500); // time for a refusal to arrive, so that a subscription that ended early is not taken for live
        var live = subscriptions.Count(s => !s.Completed.IsCompleted);

        // MI_Session_Close blocks while an operation is open, so wait here rather than for the runner's hang timeout.
        var closer = new Thread(session.Dispose) { IsBackground = true };
        closer.Start();
        var closed = closer.Join(TimeSpan.FromSeconds(15));
        if (!closed)
        {
            // Free the blocked thread so that the run can end, then fail below.
            foreach (var subscription in subscriptions)
            {
                _ = Bounded.Returns(subscription.Dispose, TimeSpan.FromSeconds(5));
            }

            closer.Join(TimeSpan.FromSeconds(15));
        }

        Assert.True(closed, "disposing the session did not dispose its subscriptions: MI_Session_Close never returned");
        SkipIfDenied(errors);
        Assert.True(errors.IsEmpty, errors.TryPeek(out var error) ? error.Message : "");
        Assert.Equal(subscriptions.Length, live);
        Assert.All(subscriptions, s =>
        {
            Assert.True(s.Completed.IsCompleted, "a subscription was still live after its session was disposed");
            Assert.False(s.Leaked);
        });
        Bounded.Dispose(app);
    }
}
