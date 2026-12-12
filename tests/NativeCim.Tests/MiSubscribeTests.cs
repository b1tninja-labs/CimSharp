using System.Diagnostics;
using NativeCim.Interop;
using Xunit;
using Xunit.Abstractions;

namespace NativeCim.Tests;

/// <summary>Subscribes through the real Mi.dll. Read-only: it only watches for a short-lived child process.</summary>
public class MiSubscribeTests(ITestOutputHelper output)
{
    private static readonly string[] Queries =
    [
        "SELECT * FROM __InstanceCreationEvent WITHIN 1 WHERE TargetInstance ISA 'Win32_Process'",
        "SELECT * FROM Win32_ProcessStartTrace",
    ];

    private static bool IsCmdStart(CimInstance i) =>
        string.Equals((i.GetInstance("TargetInstance")?["Name"] ?? i["ProcessName"]) as string, "cmd.exe", StringComparison.OrdinalIgnoreCase);

    [SkippableFact]
    public void Subscribe_ProcessCreation_DeliversSnapshotAndDisposeIsClean()
    {
        using var app = MiApplication.Initialize("nativecim/tests/0.0.1");
        using var session = app.NewLocalSession();

        var denied = new List<string>();
        foreach (var query in Queries)
        {
            var got = new System.Collections.Concurrent.ConcurrentQueue<CimInstance>();
            var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
            var subscription = session.Subscribe("root/cimv2", "WQL", query, got.Enqueue, errors.Enqueue);
            using (subscription)
            {
                // WITHIN 1 is polled, so the process must outlive a poll: cmd runs a ~3 second ping, then exits.
                var deadline = DateTime.UtcNow.AddSeconds(15);
                CimInstance? hit = null;
                while (DateTime.UtcNow < deadline && hit is null && errors.IsEmpty)
                {
                    using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul") { CreateNoWindow = true, UseShellExecute = false }))
                    {
                        p!.WaitForExit();
                    }

                    Thread.Sleep(500);
                    hit = got.FirstOrDefault(IsCmdStart);
                }

                if (hit is null)
                {
                    // Only a denial is a reason to try the next query or skip. Silence or any other error is a failure.
                    var reason = errors.TryPeek(out var e) ? e.Message : "no error";
                    Assert.True(e is MiException { Result: MiResult.AccessDenied }, $"{query}: no indication ({reason})");
                    denied.Add($"{query}: {reason}");
                    continue;
                }

                output.WriteLine($"Query: {query}");
                output.WriteLine($"Indication class: {hit.ClassName}; properties: {string.Join(", ", hit.Properties.Keys)}");
                var inner = hit.GetInstance("TargetInstance");
                if (inner is not null)
                {
                    Assert.Equal("Win32_Process", inner.ClassName);
                    Assert.False(string.IsNullOrEmpty(inner["Name"] as string));
                    output.WriteLine($"TargetInstance.Name = {inner["Name"]}");
                }
                else
                {
                    Assert.False(string.IsNullOrEmpty(hit["ProcessName"] as string));
                }
            }

            Assert.True(subscription.Completed.IsCompleted, "Dispose must wait for the final callback");
            Assert.False(subscription.Leaked);
            Assert.True(errors.IsEmpty, errors.TryPeek(out var err) ? err.Message : "");
            return;
        }

        Skip.If(true, "No event subscription was usable by this user on this machine: " + string.Join(" | ", denied));
    }

    [SkippableFact]
    public void Subscribe_BadQuery_ReportsErrorAndDisposeDoesNotHang()
    {
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();
        var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();

        MiSubscription subscription;
        try
        {
            subscription = session.Subscribe("root/cimv2", "WQL", "SELECT * FROM NoSuchEventClass_NativeCim", _ => { }, errors.Enqueue);
        }
        catch (MiException ex)
        {
            output.WriteLine("Rejected synchronously: " + ex.Message);
            return;
        }

        using (subscription)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < TimeSpan.FromSeconds(10) && errors.IsEmpty && !subscription.Completed.IsCompleted)
            {
                Thread.Sleep(50);
            }

            output.WriteLine(errors.TryPeek(out var e) ? "error: " + e.Message : "no error before timeout");
            Assert.True(errors.TryPeek(out _) || subscription.Completed.IsCompleted, "a bad query should end the subscription with an error");
        }

        Assert.False(subscription.Leaked);
    }

    [Fact]
    public void Subscribe_RepeatedStartDispose_DoesNotCrashOrLeak()
    {
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();
        for (var i = 0; i < 20; i++)
        {
            MiSubscription subscription;
            try
            {
                subscription = session.Subscribe("root/cimv2", "WQL", Queries[0], _ => { });
            }
            catch (MiException ex)
            {
                output.WriteLine("Subscribe unavailable: " + ex.Message);
                return;
            }

            if (i % 2 == 0)
            {
                Thread.Sleep(i * 5);
            }

            subscription.Dispose();
            Assert.False(subscription.Leaked);
        }
    }

    [Fact]
    public void Session_Dispose_StopsLiveSubscriptions()
    {
        using var app = MiApplication.Initialize();
        var session = app.NewLocalSession();
        MiSubscription subscription;
        try
        {
            subscription = session.Subscribe("root/cimv2", "WQL", Queries[0], _ => { });
        }
        catch (MiException ex)
        {
            session.Dispose();
            output.WriteLine("Subscribe unavailable: " + ex.Message);
            return;
        }

        session.Dispose();
        Assert.False(subscription.Leaked);
        Assert.True(subscription.Completed.IsCompleted);
    }
}
