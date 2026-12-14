using System.Reflection;
using NativeCim.Interop;
using Xunit;

namespace NativeCim.Tests;

/// <summary>Native lifetime on the unusual paths: what is left open or allocated. Read-only against this machine.</summary>
public class MiLifetimeTests
{
    private const string ProcessCreation = "SELECT * FROM __InstanceCreationEvent WITHIN 1 WHERE TargetInstance ISA 'Win32_Process'";

    // For calls that may block for ever: the test then fails by assertion instead of hanging.
    private static bool ReturnsWithin(Action action, TimeSpan limit, out Exception? thrown)
    {
        Exception? caught = null;
        var thread = new Thread(() => caught = Record.Exception(action)) { IsBackground = true };
        thread.Start();
        var returned = thread.Join(limit);
        thrown = caught;
        return returned;
    }

    [Fact]
    public unsafe void Subscribe_BadOptions_LeavesNothingAllocated()
    {
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();
        var subscription = new MiSubscription(session);
        var handle = (MI_Session*)Pointer.Unbox(typeof(MiSession).GetField("_handle", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(session)!);

        var thrown = Record.Exception(() => subscription.Start(handle, "root/cimv2", "WQL", ProcessCreation, _ => { }, null, new MiSubscribeOptions { QueueCapacity = 0 }));

        Assert.IsType<ArgumentOutOfRangeException>(thrown);
        bool IsNull(string name) => Pointer.Unbox(typeof(MiSubscription).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(subscription)!) == null;
        Assert.True(IsNull("_operation"), "the operation struct was allocated and lost");
        Assert.True(IsNull("_callbacks"), "the callbacks struct was allocated and lost");
    }

    [Fact]
    public void Subscribe_HugeCancelTimeout_DisposesWithoutThrowing()
    {
        var app = MiApplication.Initialize();
        var session = app.NewLocalSession();
        MiSubscription subscription;
        try
        {
            subscription = session.Subscribe("root/cimv2", "WQL", ProcessCreation, _ => { }, options: new MiSubscribeOptions { CancelTimeout = TimeSpan.MaxValue });
        }
        catch (ArgumentOutOfRangeException)
        {
            session.Dispose();
            app.Dispose();
            return; // refusing the value up front is fine
        }

        var thrown = Record.Exception(subscription.Dispose);
        Assert.Null(thrown);
        session.Dispose();
        app.Dispose();
    }

    [Fact]
    public void Session_Dispose_AfterASubscriptionGaveUpWaiting_DoesNotBlock()
    {
        // A CancelTimeout of zero gives up before the provider's final callback arrives.
        // On a hang the handles are left open: closing them would block this test too.
        var app = MiApplication.Initialize();
        var session = app.NewLocalSession();
        var subscription = session.Subscribe("root/cimv2", "WQL", ProcessCreation, _ => { }, options: new MiSubscribeOptions { CancelTimeout = TimeSpan.Zero });
        Thread.Sleep(500);
        subscription.Dispose();

        Assert.True(ReturnsWithin(session.Dispose, TimeSpan.FromSeconds(20), out var thrown), "MI_Session_Close never returned");
        Assert.Null(thrown);
        app.Dispose();
    }

    [Fact]
    public void AddReference_DisposedTarget_Throws()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        var target = app.NewInstance("Win32_Process");
        target.Dispose();

        Assert.Throws<ObjectDisposedException>(() => parameters.AddReference("Target", target));
    }
}
