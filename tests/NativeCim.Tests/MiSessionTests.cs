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

    [Fact]
    public void QueryInstances_RawSmbiosTables_DecodesUInt8ArrayProperty()
    {
        // MSSmBios_RawSMBiosTables.SMBiosData is a real, large uint8[] served by a read-only local
        // provider. If the machine does not expose it to this user the test reports that and returns.
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();

        IReadOnlyList<CimInstance> results;
        try
        {
            results = session.QueryInstances("root/wmi", "SELECT * FROM MSSmBios_RawSMBiosTables");
        }
        catch (MiException ex) when (ex.Result is MiResult.AccessDenied or MiResult.InvalidNamespace or MiResult.NotFound or MiResult.InvalidClass)
        {
            output.WriteLine($"SMBIOS table class not accessible here: {ex.Message}");
            return;
        }

        var tables = Assert.Single(results);
        var data = Assert.IsType<byte[]>(tables["SMBiosData"]);
        Assert.NotEmpty(data);
        Assert.Equal(Convert.ToInt64(tables["Size"]), data.Length);
        output.WriteLine($"SMBiosData: {data.Length} bytes");
    }

    [Fact]
    public void QueryInstances_BadClass_ThrowsMiException()
    {
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();

        var ex = Assert.Throws<MiException>(() => session.QueryInstances("root/cimv2", "SELECT * FROM NoSuchClass_NativeCim"));
        output.WriteLine(ex.Message);
    }

    [Fact]
    public void QueryInstances_HyperV_ListsComputerSystems_WhenAccessible()
    {
        // Read-only. Hyper-V access needs Hyper-V Administrators or elevation; without it the
        // namespace query fails with a known code, which this test accepts and reports.
        using var app = MiApplication.Initialize();
        using var session = app.NewLocalSession();

        IReadOnlyList<CimInstance> results;
        try
        {
            results = session.QueryInstances(
                "root/virtualization/v2",
                "SELECT Name, ElementName, EnabledState, Caption FROM Msvm_ComputerSystem");
        }
        catch (MiException ex) when (ex.Result is MiResult.AccessDenied or MiResult.InvalidNamespace or MiResult.NotFound)
        {
            output.WriteLine($"Hyper-V namespace not accessible here: {ex.Message}");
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
}
