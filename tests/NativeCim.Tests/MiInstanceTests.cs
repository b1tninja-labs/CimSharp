using Xunit;
using Xunit.Abstractions;

namespace NativeCim.Tests;

public class MiInstanceTests(ITestOutputHelper output)
{
    [Fact]
    public void NewInstance_AddString_SnapshotRoundTrips()
    {
        using var app = MiApplication.Initialize();
        using var instance = app.NewInstance("Msvm_VirtualSystemSettingData");
        instance.AddString("ElementName", "test-vm");

        var snapshot = instance.Snapshot();
        Assert.Equal("Msvm_VirtualSystemSettingData", snapshot.ClassName);
        Assert.Equal("test-vm", snapshot["ElementName"]);
    }

    [Fact]
    public void ToCimXml_ProducesInstanceElement()
    {
        // This is the embedded-instance string form Hyper-V needs for DefineSystem and friends.
        using var app = MiApplication.Initialize();
        using var instance = app.NewInstance("Msvm_VirtualSystemSettingData");
        instance.AddString("ElementName", "test-vm");

        var xml = instance.ToCimXml(app);
        output.WriteLine(xml);
        Assert.StartsWith("<INSTANCE CLASSNAME=\"Msvm_VirtualSystemSettingData\"", xml);
        Assert.Contains("<VALUE>test-vm</VALUE>", xml);
    }

    [Fact]
    public void AddStringArray_AndParameterSet_SnapshotRoundTrips()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        parameters.AddStringArray("ResourceSettings", ["<a/>", "<b/>"]);

        var values = Assert.IsType<string?[]>(parameters.Snapshot()["ResourceSettings"]);
        Assert.Equal(new[] { "<a/>", "<b/>" }, values.Select(v => v ?? ""));
    }

    [Fact]
    public void AddUInt32Array_SnapshotRoundTrips()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        parameters.AddUInt32Array("RequestedInformation", [0u, 103u]);

        Assert.Equal(new uint[] { 0, 103 }, parameters.Snapshot()["RequestedInformation"]);
    }
}
