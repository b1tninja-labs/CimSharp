using NativeCim.Interop;
using Xunit;

namespace NativeCim.Tests;

/// <summary>Decodes hand-built MI_Value arrays, so no WMI provider or Hyper-V host is involved.</summary>
public unsafe class CimDecoderTests
{
    private static object? DecodeArray<T>(T[] source, MiType type, uint? size = null) where T : unmanaged
    {
        fixed (T* p = source)
        {
            MI_Value v = default;
            v.ArrayData = p;
            v.ArraySize = size ?? (uint)source.Length;
            return CimDecoder.Decode(in v, type);
        }
    }

    [Fact]
    public void UInt8Array_DecodesToByteArray()
    {
        byte[] bytes = [0, 1, 127, 128, 255];
        Assert.Equal(bytes, Assert.IsType<byte[]>(DecodeArray(bytes, MiType.UInt8Array)));
    }

    [Fact]
    public void UInt8Array_ReadsOnlyTheReportedLength()
    {
        byte[] bytes = [1, 2, 3, 4, 5, 6];
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.IsType<byte[]>(DecodeArray(bytes, MiType.UInt8Array, 3)));
        Assert.Empty(Assert.IsType<byte[]>(DecodeArray(bytes, MiType.UInt8Array, 0)));
    }

    [Fact]
    public void NullDataOrAbsurdSize_YieldsEmptyArray_NotAFault()
    {
        MI_Value v = default;
        v.ArraySize = 10;
        Assert.Empty(Assert.IsType<byte[]>(CimDecoder.Decode(in v, MiType.UInt8Array)));

        byte b = 7;
        v.ArrayData = &b;
        v.ArraySize = uint.MaxValue;
        Assert.Empty(Assert.IsType<byte[]>(CimDecoder.Decode(in v, MiType.UInt8Array)));
        Assert.Empty(Assert.IsType<string?[]>(CimDecoder.Decode(in v, MiType.StringArray)));
        Assert.Empty(Assert.IsType<CimInstance?[]>(CimDecoder.Decode(in v, MiType.InstanceArray)));
        Assert.Empty(Assert.IsType<object?[]>(CimDecoder.Decode(in v, MiType.DateTimeArray)));
    }

    [Fact]
    public void NumericArrays_DecodeToTheirClrTypes()
    {
        Assert.Equal(new sbyte[] { -128, 0, 127 }, DecodeArray(new sbyte[] { -128, 0, 127 }, MiType.SInt8Array));
        Assert.Equal(new short[] { -2, 2 }, DecodeArray(new short[] { -2, 2 }, MiType.SInt16Array));
        Assert.Equal(new ushort[] { 1, 65535 }, DecodeArray(new ushort[] { 1, 65535 }, MiType.UInt16Array));
        Assert.Equal(new int[] { int.MinValue, 5 }, DecodeArray(new int[] { int.MinValue, 5 }, MiType.SInt32Array));
        Assert.Equal(new uint[] { uint.MaxValue }, DecodeArray(new uint[] { uint.MaxValue }, MiType.UInt32Array));
        Assert.Equal(new long[] { long.MinValue, 9 }, DecodeArray(new long[] { long.MinValue, 9 }, MiType.SInt64Array));
        Assert.Equal(new ulong[] { ulong.MaxValue }, DecodeArray(new ulong[] { ulong.MaxValue }, MiType.UInt64Array));
        Assert.Equal(new float[] { 1.5f, -2f }, DecodeArray(new float[] { 1.5f, -2f }, MiType.Real32Array));
        Assert.Equal(new double[] { 1.25, -2 }, DecodeArray(new double[] { 1.25, -2 }, MiType.Real64Array));
        Assert.Equal(new[] { 'a', 'é' }, DecodeArray(new[] { 'a', 'é' }, MiType.Char16Array));
    }

    [Fact]
    public void BooleanArray_NonzeroBytesAreTrue()
    {
        Assert.Equal(new[] { true, false, true }, DecodeArray(new byte[] { 1, 0, 2 }, MiType.BooleanArray));
    }

    [Fact]
    public void DateTimeArray_DecodesTimestampsAndIntervals_WithA36ByteStride()
    {
        Assert.Equal(36, sizeof(MI_Datetime));
        MI_Datetime[] items =
        [
            new() { IsTimestamp = 1, W1 = 2026, W2 = 12, W3 = 3, W4 = 10, W5 = 30, W6 = 15, W7 = 500, UtcMinutes = -300 },
            new() { IsTimestamp = 0, W1 = 2, W2 = 3, W3 = 4, W4 = 5, W5 = 6 },
            new() { IsTimestamp = 1, W1 = 0, W2 = 13, W3 = 40 },
        ];
        var result = Assert.IsType<object?[]>(DecodeArray(items, MiType.DateTimeArray));
        Assert.Equal(3, result.Length);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 10, 30, 15, TimeSpan.FromMinutes(-300)).AddTicks(5000), result[0]);
        Assert.Equal(new TimeSpan(2, 3, 4, 5).Add(TimeSpan.FromTicks(60)), result[1]);
        Assert.Null(result[2]);
    }

    [Fact]
    public void ScalarDateTime_StillDecodes()
    {
        MI_Value v = default;
        v.DateTime = new MI_Datetime { IsTimestamp = 1, W1 = 2026, W2 = 1, W3 = 2, UtcMinutes = 0 };
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero), CimDecoder.Decode(in v, MiType.DateTime));
    }
}
