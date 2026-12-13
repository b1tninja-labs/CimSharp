using NativeCim.Interop;
using System.Xml.Linq;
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

        using var parameters = app.NewParameterSet();
        parameters.AddString("String", "text");
        parameters.AddUInt16("UInt16", 65535);
        parameters.AddUInt32("UInt32", uint.MaxValue);
        parameters.AddBoolean("Boolean", true);

        var scalars = parameters.Snapshot();
        Assert.Equal("text", scalars["String"]);
        Assert.Equal((ushort)65535, scalars["UInt16"]);
        Assert.Equal(uint.MaxValue, scalars["UInt32"]);
        Assert.Equal(true, scalars["Boolean"]);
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

        // The whole document, not just its start: a short or padded copy of the serializer's buffer fails here.
        Assert.EndsWith("</INSTANCE>", xml);
        var property = Assert.Single(XElement.Parse(xml).Elements("PROPERTY"));
        Assert.Equal("ElementName", (string?)property.Attribute("NAME"));
        Assert.Equal("test-vm", (string?)property.Element("VALUE"));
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

    [Fact]
    public void AddUInt8Array_SnapshotRoundTrips_AndCopiesTheBuffer()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        var buffer = new byte[] { 0, 1, 2, 254, 255 };
        parameters.AddUInt8Array("KeyProtector", buffer);
        Array.Clear(buffer);
        var numbers = new uint[] { 0, 103 };
        parameters.AddUInt32Array("Numbers", numbers);
        Array.Clear(numbers);
        var strings = new[] { "<a/>", "<b/>" };
        parameters.AddStringArray("Strings", strings);
        Array.Clear(strings);

        var snapshot = parameters.Snapshot();
        Assert.Equal(new byte[] { 0, 1, 2, 254, 255 }, Assert.IsType<byte[]>(snapshot["KeyProtector"]));
        Assert.Equal(new uint[] { 0, 103 }, Assert.IsType<uint[]>(snapshot["Numbers"]));
        Assert.Equal(new[] { "<a/>", "<b/>" }, Assert.IsType<string?[]>(snapshot["Strings"]));
    }

    [Fact]
    public void AddUInt8Array_Large_AndEmpty()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        var big = new byte[100_000];
        new Random(1).NextBytes(big);
        parameters.AddUInt8Array("Big", big);
        parameters.AddUInt8Array("Empty", []);

        var snapshot = parameters.Snapshot();
        Assert.Equal(big, Assert.IsType<byte[]>(snapshot["Big"]));
        Assert.Empty(Assert.IsType<byte[]>(snapshot["Empty"]));
    }

    [Fact]
    public void SetUInt8Array_ReplacesAnExistingElement()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        parameters.AddUInt8Array("Data", [1, 2, 3]);
        parameters.SetUInt8Array("Data", [9, 8]);
        parameters.AddString("Name", "before");
        parameters.SetString("Name", "after");

        var snapshot = parameters.Snapshot();
        Assert.Equal(new byte[] { 9, 8 }, Assert.IsType<byte[]>(snapshot["Data"]));
        Assert.Equal("after", snapshot["Name"]);
    }

    [Fact]
    public unsafe void SetUInt64_ReplacesAnExistingElement()
    {
        using var app = MiApplication.Initialize();
        var parameters = app.NewParameterSet();

        // There is no public way to add a uint64, so the element to replace is added through the function table.
        fixed (char* name = "VirtualQuantity")
        {
            MI_Value value = default;
            value.UInt64 = 1;
            Assert.Equal(MiResult.Ok, parameters.Handle->Ft->AddElement(parameters.Handle, name, &value, MiType.UInt64, 0));
        }

        // Above 32 bits, so a narrowed write does not pass.
        parameters.SetUInt64("VirtualQuantity", 0xFEDC_BA98_7654_3210);
        Assert.Equal(0xFEDC_BA98_7654_3210, Assert.IsType<ulong>(parameters.Snapshot()["VirtualQuantity"]));

        Assert.Throws<MiException>(() => parameters.SetUInt64("NoSuchElement", 1));
        parameters.Dispose();
        Assert.Throws<ObjectDisposedException>(() => parameters.SetUInt64("VirtualQuantity", 1));
    }

    [Fact]
    public void UInt8Array_OnDisposedInstance_Throws()
    {
        using var app = MiApplication.Initialize();
        var parameters = app.NewParameterSet();
        parameters.Dispose();
        Assert.Throws<ObjectDisposedException>(() => parameters.AddUInt8Array("X", [1]));
        Assert.Throws<ObjectDisposedException>(() => parameters.SetUInt8Array("X", [1]));
    }

    [Fact]
    public void AddReferenceArray_SnapshotRoundTrips_AndCopiesTargets()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        var first = app.NewInstance("Msvm_StorageAllocationSettingData");
        first.AddString("InstanceID", "Microsoft:vm\\disk-1");
        var second = app.NewInstance("Msvm_StorageAllocationSettingData");
        second.AddString("InstanceID", "Microsoft:vm\\disk-2");

        parameters.AddReferenceArray("ResourceSettings", [first, second]);

        // AddElement copies, so the targets can change and go away before the parameter set is read.
        first.SetString("InstanceID", "changed");
        second.SetString("InstanceID", "changed");
        first.Dispose();
        second.Dispose();

        var items = Assert.IsType<CimInstance?[]>(parameters.Snapshot()["ResourceSettings"]);
        Assert.Equal(2, items.Length);
        Assert.Equal("Msvm_StorageAllocationSettingData", items[0]!.ClassName);
        Assert.Equal("Microsoft:vm\\disk-1", items[0]!["InstanceID"]);
        Assert.Equal("Microsoft:vm\\disk-2", items[1]!["InstanceID"]);

        // A snapshot reads references and embedded instances alike, so ask MI for the element's type.
        Assert.Equal(MiType.ReferenceArray, ElementType(parameters, "ResourceSettings"));
    }

    private static unsafe MiType ElementType(MiInstance instance, string name)
    {
        MI_Value value = default;
        MiType type = default;
        uint flags = 0;
        uint index = 0;
        fixed (char* n = name)
        {
            Assert.Equal(MiResult.Ok, instance.Handle->Ft->GetElement(instance.Handle, n, &value, &type, &flags, &index));
        }

        return type;
    }

    [Fact]
    public void AddReferenceArray_Empty_AndBadTargets()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        parameters.AddReferenceArray("ResourceSettings", []);
        Assert.Empty(Assert.IsType<CimInstance?[]>(parameters.Snapshot()["ResourceSettings"]));

        var gone = app.NewInstance("Msvm_StorageAllocationSettingData");
        gone.Dispose();
        Assert.Throws<ObjectDisposedException>(() => parameters.AddReferenceArray("Other", [gone]));
        Assert.Throws<ArgumentNullException>(() => parameters.AddReferenceArray("Other", [null!]));
    }

    private static MiInstance NewGuardian(MiApplication app, string name)
    {
        var guardian = app.NewInstance("MSFT_HgsGuardian");
        guardian.AddString("Name", name);
        return guardian;
    }

    [Fact]
    public void AddInstance_SnapshotRoundTrips_AndCopiesTheValue()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        var owner = NewGuardian(app, "Owner1");
        parameters.AddInstance("Owner", owner);

        // The element is a deep copy: changing and disposing the source must not affect it.
        owner.SetString("Name", "changed");
        owner.Dispose();

        var nested = Assert.IsType<CimInstance>(parameters.Snapshot()["Owner"]);
        Assert.Equal("MSFT_HgsGuardian", nested.ClassName);
        Assert.Equal("Owner1", nested["Name"]);
    }

    [Fact]
    public void AddInstanceArray_SnapshotRoundTrips_AndCopiesTheValues()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        var first = NewGuardian(app, "G1");
        var second = NewGuardian(app, "G2");
        parameters.AddInstanceArray("Guardian", [first, second]);
        first.Dispose();
        second.Dispose();

        var items = Assert.IsType<CimInstance?[]>(parameters.Snapshot()["Guardian"]);
        Assert.Equal(2, items.Length);
        Assert.Equal("G1", items[0]!["Name"]);
        Assert.Equal("G2", items[1]!["Name"]);
    }

    [Fact]
    public void AddInstanceArray_ParameterSetDisposalLeavesTheSourceUsable()
    {
        using var app = MiApplication.Initialize();
        using var source = NewGuardian(app, "Keep");
        var parameters = app.NewParameterSet();
        parameters.AddInstance("Owner", source);
        parameters.AddInstanceArray("Guardian", [source]);

        // Copies, not references: these sources are changed and disposed before the parameter set is read.
        var gone = NewGuardian(app, "Gone");
        parameters.AddInstance("Copied", gone);
        parameters.AddInstanceArray("CopiedArray", [gone]);
        gone.SetString("Name", "changed");
        gone.Dispose();

        var snapshot = parameters.Snapshot();
        Assert.Equal("Gone", Assert.IsType<CimInstance>(snapshot["Copied"])["Name"]);
        Assert.Equal("Gone", Assert.Single(Assert.IsType<CimInstance?[]>(snapshot["CopiedArray"]))!["Name"]);
        Assert.Equal("Keep", Assert.IsType<CimInstance>(snapshot["Owner"])["Name"]);
        Assert.Equal("Keep", Assert.Single(Assert.IsType<CimInstance?[]>(snapshot["Guardian"]))!["Name"]);
        parameters.Dispose();

        Assert.Equal("Keep", source.Snapshot()["Name"]);
    }

    [Fact]
    public void AddInstance_AndArray_RejectBadArguments()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        parameters.AddInstanceArray("Empty", []);
        Assert.Empty(Assert.IsType<CimInstance?[]>(parameters.Snapshot()["Empty"]));

        var gone = NewGuardian(app, "gone");
        gone.Dispose();
        Assert.Throws<ArgumentNullException>(() => parameters.AddInstance("Owner", null!));
        Assert.Throws<ObjectDisposedException>(() => parameters.AddInstance("Owner", gone));
        Assert.Throws<ArgumentNullException>(() => parameters.AddInstanceArray("G", null!));
        Assert.Throws<ArgumentNullException>(() => parameters.AddInstanceArray("G", [null!]));
        Assert.Throws<ObjectDisposedException>(() => parameters.AddInstanceArray("G", [gone]));

        var disposed = app.NewParameterSet();
        disposed.Dispose();
        using var live = NewGuardian(app, "live");
        Assert.Throws<ObjectDisposedException>(() => disposed.AddInstance("Owner", live));
        Assert.Throws<ObjectDisposedException>(() => disposed.AddInstanceArray("G", [live]));
    }

    [Fact]
    public void AddUInt32_SnapshotRoundTrips()
    {
        using var app = MiApplication.Initialize();
        using var parameters = app.NewParameterSet();
        parameters.AddUInt32("hDefKey", 0x80000002u);

        Assert.Equal(0x80000002u, parameters.Snapshot()["hDefKey"]);
    }
}
