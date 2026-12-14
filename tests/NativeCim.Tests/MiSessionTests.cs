using System.Reflection;
using System.Security.Principal;
using NativeCim.Interop;
using Xunit;
using Xunit.Abstractions;

namespace NativeCim.Tests;

public class MiSessionTests(ITestOutputHelper output)
{
    [Fact]
    public void QueryInstances_Win32OperatingSystem_ReturnsOneInstance()
    {
        using var app = MiApplication.Initialize("nativecim/tests/0.0.1");
        using var session = app.NewLocalSession();

        var results = session.QueryInstances("root/cimv2", "SELECT Caption, Version, BuildNumber FROM Win32_OperatingSystem");

        var os = Assert.Single(results);
        Assert.Equal("Win32_OperatingSystem", os.ClassName);
        Assert.IsType<string>(os["Caption"]);
        Assert.False(string.IsNullOrWhiteSpace((string?)os["Version"]));
        output.WriteLine($"{os["Caption"]} {os["Version"]} build {os["BuildNumber"]}");
    }

    [SkippableFact]
    public void QueryInstances_RawSmbiosTables_DecodesUInt8ArrayProperty()
    {
        // MSSmBios_RawSMBiosTables.SMBiosData is a real, large uint8[] served by a read-only local
        // provider. Only a denial skips: the class ships with Windows, so any other failure is the library's.
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();

        IReadOnlyList<CimInstance> results;
        try
        {
            results = session.QueryInstances("root/wmi", "SELECT * FROM MSSmBios_RawSMBiosTables");
        }
        catch (MiException ex) when (ex.Result is MiResult.AccessDenied)
        {
            Skip.If(true, $"SMBIOS table class is denied to this user: {ex.Message}");
            return;
        }

        var tables = Assert.Single(results);
        var data = Assert.IsType<byte[]>(tables["SMBiosData"]);
        Assert.NotEmpty(data);
        Assert.Equal(Convert.ToInt64(tables["Size"]), data.Length);
        output.WriteLine($"SMBiosData: {data.Length} bytes");
    }

    [Fact]
    public void Query_CallbackThrowsWithResultsPending_ThrowsInsteadOfHanging()
    {
        // A synchronous operation cannot be closed with results still unread. The query returns many
        // instances and the first one throws, so the rest are pending when the operation is closed.
        var app = MiApplication.Initialize();
        var session = app.NewLocalSession();
        var runQuery = typeof(MiSession).GetMethod("RunQuery", BindingFlags.NonPublic | BindingFlags.Instance)!;
        Action<nint> fail = _ => throw new InvalidDataException("first instance");

        Exception? thrown = null;
        var worker = new Thread(() => thrown = Record.Exception(
            () => runQuery.Invoke(session, ["root/cimv2", "SELECT * FROM Win32_Process", fail])))
        {
            IsBackground = true,
        };
        worker.Start();

        // On a hang the session and application are left open: closing them would block this test too.
        Assert.True(worker.Join(TimeSpan.FromSeconds(30)), "closing the operation blocked");
        Assert.IsType<InvalidDataException>(Assert.IsType<TargetInvocationException>(thrown).InnerException);
        Assert.NotEmpty(session.QueryInstances("root/cimv2", "SELECT Name FROM Win32_OperatingSystem"));
        session.Dispose();
        app.Dispose();
    }

    [Fact]
    public void QueryInstances_BadClass_ThrowsMiException()
    {
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();

        var ex = Assert.Throws<MiException>(() => session.QueryInstances("root/cimv2", "SELECT * FROM NoSuchClass_NativeCim"));
        Assert.Equal(MiResult.InvalidClass, ex.Result);
        output.WriteLine(ex.Message);
    }

    [SkippableFact]
    public void QueryInstances_HyperV_ListsComputerSystems_WhenAccessible()
    {
        // Read-only. Skips when this user is denied, or when the namespace is missing because Hyper-V's
        // management service (vmms.exe) is not installed. A missing namespace on a Hyper-V host fails.
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();

        IReadOnlyList<CimInstance> results;
        try
        {
            results = session.QueryInstances(
                "root/virtualization/v2",
                "SELECT Name, ElementName, EnabledState, Caption FROM Msvm_ComputerSystem");
        }
        catch (MiException ex) when (ex.Result is MiResult.AccessDenied
            || (ex.Result is MiResult.InvalidNamespace && !File.Exists(Path.Combine(Environment.SystemDirectory, "vmms.exe"))))
        {
            Skip.If(true, $"Hyper-V namespace not usable here: {ex.Message}");
            return;
        }

        // The host itself is always one Msvm_ComputerSystem (Caption "Hosting Computer System").
        Assert.NotEmpty(results);
        foreach (var cs in results)
        {
            Assert.Equal("Msvm_ComputerSystem", cs.ClassName);
            output.WriteLine($"{cs["ElementName"]}  name={cs["Name"]}  enabledState={cs["EnabledState"]}  caption={cs["Caption"]}");
        }
    }

    [SkippableFact]
    public void InvokeStatic_StdRegProvGetStringValue_ReadsAProductName()
    {
        // A class (static) method with no target instance. StdRegProv.GetStringValue only reads the
        // registry; HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion is readable by any user.
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();
        using var parameters = app.NewParameterSet();
        parameters.AddUInt32("hDefKey", 0x80000002u);
        parameters.AddString("sSubKeyName", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        parameters.AddString("sValueName", "ProductName");

        CimInstance result;
        try
        {
            result = session.InvokeStatic("root/default", "StdRegProv", "GetStringValue", parameters);
        }
        catch (MiException ex) when (ex.Result is MiResult.AccessDenied)
        {
            // Only a denial skips: InvalidClass or InvalidNamespace here would mean the call was built wrongly.
            Skip.If(true, $"StdRegProv not accessible here: {ex.Message}");
            return;
        }

        Assert.Equal(0u, result["ReturnValue"]);
        var name = Assert.IsType<string>(result["sValue"]);
        Assert.False(string.IsNullOrWhiteSpace(name));
        output.WriteLine(name);
    }

    [Fact]
    public void InvokeStatic_UnknownMethod_ThrowsMiException()
    {
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();

        Assert.Throws<MiException>(() => session.InvokeStatic("root/default", "StdRegProv", "NoSuchMethod_NativeCim", null));
        Assert.Throws<MiException>(() => session.InvokeStatic("root/default", "NoSuchClass_NativeCim", "GetStringValue", null));
    }

    [Fact]
    public void Invoke_Win32ProcessGetOwner_OnTheCurrentProcess_ReturnsTheCurrentUser()
    {
        // Instance methods, with this test process's own Win32_Process instance as the target. GetOwner and
        // GetOwnerSid only report who owns the process, and need no elevation for a process of your own.
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();
        var processes = session.QueryOwned("root/cimv2", $"SELECT * FROM Win32_Process WHERE ProcessId = {Environment.ProcessId}");
        using var self = Assert.Single(processes);
        using var identity = WindowsIdentity.GetCurrent();

        var owner = session.Invoke("root/cimv2", self, "GetOwner", null);
        var ownerSid = session.Invoke("root/cimv2", self, "GetOwnerSid", null);

        Assert.Equal(0u, owner["ReturnValue"]);
        Assert.Equal(identity.Name, $"{owner["Domain"]}\\{owner["User"]}", ignoreCase: true);
        Assert.Equal(0u, ownerSid["ReturnValue"]);
        Assert.Equal(identity.User?.Value, ownerSid["Sid"]);
    }

    [Fact]
    public void InvokeStatic_AndInvoke_ValidateArguments()
    {
        using var app = MiApplication.Initialize();
        var session = app.NewLocalSession();
        using var parameters = app.NewParameterSet();
        var gone = app.NewParameterSet();
        gone.Dispose();

        Assert.Throws<ArgumentException>(() => session.InvokeStatic("root/default", "", "M", null));
        Assert.Throws<ArgumentNullException>(() => session.InvokeStatic("root/default", null!, "M", null));
        Assert.Throws<ArgumentException>(() => session.InvokeStatic("", "C", "M", null));
        Assert.Throws<ArgumentException>(() => session.InvokeStatic("root/default", "C", "", null));
        Assert.Throws<ObjectDisposedException>(() => session.InvokeStatic("root/default", "C", "M", gone));
        Assert.Throws<ArgumentNullException>(() => session.Invoke("root/default", null!, "M", null));

        session.Dispose();
        Assert.Throws<ObjectDisposedException>(() => session.InvokeStatic("root/default", "C", "M", parameters));
    }
}
