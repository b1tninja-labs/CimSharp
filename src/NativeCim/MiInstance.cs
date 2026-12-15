using System.Runtime.InteropServices;
using System.Text;
using NativeCim.Interop;

namespace NativeCim;

/// <summary>
/// An MI_Instance owned by the caller: a clone of a query result, a new instance, or a
/// parameter set. Disposing deletes it. Not thread-safe.
/// </summary>
public sealed unsafe class MiInstance : IDisposable
{
    internal MiInstance(MI_Instance* handle) => Handle = handle;

    internal MI_Instance* Handle { get; private set; }

    /// <summary>A managed copy of the current values.</summary>
    public CimInstance Snapshot()
    {
        ThrowIfDisposed();
        return CimDecoder.Snapshot(Handle);
    }

    /// <summary>Adds a string element (for new instances and parameter sets).</summary>
    public void AddString(string name, string value)
    {
        ThrowIfDisposed();
        fixed (char* n = name)
        fixed (char* v = value)
        {
            MI_Value mv = default;
            mv.String = v;
            Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.String, 0), $"AddElement {name}");
        }
    }

    /// <summary>
    /// Adds a string-array element. Hyper-V passes embedded instances this way, as CIM-XML strings.
    /// A null element is rejected with <see cref="ArgumentNullException"/>: MI stores it, and serializing the instance then faults.
    /// </summary>
    public void AddStringArray(string name, IReadOnlyList<string> values)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(values);
        for (var i = 0; i < values.Count; i++)
        {
            ArgumentNullException.ThrowIfNull(values[i], nameof(values));
        }

        var handles = new GCHandle[values.Count];
        var pointers = new nint[values.Count];
        try
        {
            for (var i = 0; i < values.Count; i++)
            {
                handles[i] = GCHandle.Alloc(values[i], GCHandleType.Pinned);
                pointers[i] = handles[i].AddrOfPinnedObject();
            }

            fixed (char* n = name)
            fixed (nint* data = pointers)
            {
                MI_Value mv = default;
                mv.ArrayData = data;
                mv.ArraySize = (uint)values.Count;
                Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.StringArray, 0), $"AddElement {name}");
            }
        }
        finally
        {
            foreach (var h in handles)
            {
                if (h.IsAllocated)
                {
                    h.Free();
                }
            }
        }
    }

    /// <summary>Adds a uint32-array element (for example GetSummaryInformation's RequestedInformation).</summary>
    public void AddUInt32Array(string name, IReadOnlyList<uint> values)
    {
        ThrowIfDisposed();
        var copy = values.ToArray();
        fixed (char* n = name)
        fixed (uint* data = copy)
        {
            MI_Value mv = default;
            mv.ArrayData = data;
            mv.ArraySize = (uint)copy.Length;
            Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.UInt32Array, 0), $"AddElement {name}");
        }
    }

    /// <summary>
    /// Adds a uint8-array element, for example Msvm_SecurityService.SetKeyProtector's KeyProtector
    /// argument. The bytes are copied into the instance by AddElement, so the caller's buffer may
    /// be reused or cleared afterwards. An empty span adds an empty array.
    /// </summary>
    public void AddUInt8Array(string name, ReadOnlySpan<byte> values)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(name);
        fixed (char* n = name)
        fixed (byte* data = values)
        {
            MI_Value mv = default;
            mv.ArrayData = data;
            mv.ArraySize = (uint)values.Length;
            Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.UInt8Array, 0), $"AddElement {name}");
        }
    }

    /// <summary>Sets an existing uint8-array element (the SetElement counterpart of <see cref="AddUInt8Array"/>).</summary>
    public void SetUInt8Array(string name, ReadOnlySpan<byte> values)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(name);
        fixed (char* n = name)
        fixed (byte* data = values)
        {
            MI_Value mv = default;
            mv.ArrayData = data;
            mv.ArraySize = (uint)values.Length;
            Check(Handle->Ft->SetElement(Handle, n, &mv, MiType.UInt8Array, 0), $"SetElement {name}");
        }
    }

    /// <summary>Adds a uint16 element (for example RequestStateChange's RequestedState).</summary>
    public void AddUInt16(string name, ushort value)
    {
        ThrowIfDisposed();
        fixed (char* n = name)
        {
            MI_Value mv = default;
            mv.UInt16 = value;
            Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.UInt16, 0), $"AddElement {name}");
        }
    }

    /// <summary>Adds a boolean element (for example InitiateShutdown's Force).</summary>
    public void AddBoolean(string name, bool value)
    {
        ThrowIfDisposed();
        fixed (char* n = name)
        {
            MI_Value mv = default;
            mv.Boolean = value ? (byte)1 : (byte)0;
            Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.Boolean, 0), $"AddElement {name}");
        }
    }

    /// <summary>Adds a reference element pointing at another instance (for example DestroySystem's AffectedSystem).</summary>
    public void AddReference(string name, MiInstance target)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(target);
        target.ThrowIfDisposed();
        fixed (char* n = name)
        {
            MI_Value mv = default;
            mv.Instance = target.Handle;
            Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.Reference, 0), $"AddElement {name}");
        }
    }

    /// <summary>
    /// Adds a reference-array element: an array of instances that each identify a target by its key
    /// properties (for example RemoveResourceSettings's ResourceSettings, which is an array of
    /// references to the settings to remove). The targets are copied into the parameter set by
    /// AddElement, as <see cref="AddReference"/> does for one, so they may be disposed afterwards.
    /// </summary>
    public void AddReferenceArray(string name, IReadOnlyList<MiInstance> targets)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(targets);
        var pointers = new nint[targets.Count];
        for (var i = 0; i < targets.Count; i++)
        {
            ArgumentNullException.ThrowIfNull(targets[i]);
            targets[i].ThrowIfDisposed();
            pointers[i] = (nint)targets[i].Handle;
        }

        fixed (char* n = name)
        fixed (nint* data = pointers)
        {
            // MI_ReferenceA is { MI_Instance** data; MI_Uint32 size; }, the same layout as MI_StringA.
            MI_Value mv = default;
            mv.ArrayData = data;
            mv.ArraySize = (uint)pointers.Length;
            Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.ReferenceArray, 0), $"AddElement {name}");
        }
    }

    /// <summary>Adds a uint32 element (for example StdRegProv.GetStringValue's hDefKey).</summary>
    public void AddUInt32(string name, uint value)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(name);
        fixed (char* n = name)
        {
            MI_Value mv = default;
            mv.UInt32 = value;
            Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.UInt32, 0), $"AddElement {name}");
        }
    }

    /// <summary>
    /// Adds an embedded-instance element (MI_INSTANCE), for example MSFT_HgsKeyProtector.NewByGuardians's
    /// Owner, an MSFT_HgsGuardian. This is for parameters whose CIM type is a real embedded object;
    /// Hyper-V's string-typed EmbeddedInstance parameters still take <see cref="ToCimXml"/> text.
    /// MI_Instance_AddElement deep-copies the value, so <paramref name="value"/> stays owned by the
    /// caller and may be disposed afterwards; the copy is freed with this instance.
    /// </summary>
    public void AddInstance(string name, MiInstance value)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        value.ThrowIfDisposed();
        fixed (char* n = name)
        {
            MI_Value mv = default;
            mv.Instance = value.Handle;
            Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.Instance, 0), $"AddElement {name}");
        }
    }

    /// <summary>
    /// Adds an embedded-instance array element (MI_INSTANCEA), for example MSFT_HgsKeyProtector.NewByGuardians's
    /// Guardian[]. Ownership is the same as <see cref="AddInstance"/>: the elements are deep-copied,
    /// so the caller keeps and disposes its own. An empty list adds an empty array; null elements are rejected.
    /// </summary>
    public void AddInstanceArray(string name, IReadOnlyList<MiInstance> values)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(values);
        var pointers = new nint[values.Count];
        for (var i = 0; i < values.Count; i++)
        {
            ArgumentNullException.ThrowIfNull(values[i]);
            values[i].ThrowIfDisposed();
            pointers[i] = (nint)values[i].Handle;
        }

        fixed (char* n = name)
        fixed (nint* data = pointers)
        {
            // MI_InstanceA is { MI_Instance** data; MI_Uint32 size; }, the same layout as MI_ReferenceA.
            MI_Value mv = default;
            mv.ArrayData = data;
            mv.ArraySize = (uint)pointers.Length;
            Check(Handle->Ft->AddElement(Handle, n, &mv, MiType.InstanceArray, 0), $"AddElement {name}");
        }
    }

    /// <summary>Sets an existing string element (for example Msvm_VirtualSystemSettingData.ElementName).</summary>
    public void SetString(string name, string value)
    {
        ThrowIfDisposed();
        fixed (char* n = name)
        fixed (char* v = value)
        {
            MI_Value mv = default;
            mv.String = v;
            Check(Handle->Ft->SetElement(Handle, n, &mv, MiType.String, 0), $"SetElement {name}");
        }
    }

    /// <summary>Sets an existing uint64 element (for example Msvm_MemorySettingData.VirtualQuantity).</summary>
    public void SetUInt64(string name, ulong value)
    {
        ThrowIfDisposed();
        fixed (char* n = name)
        {
            MI_Value mv = default;
            mv.UInt64 = value;
            Check(Handle->Ft->SetElement(Handle, n, &mv, MiType.UInt64, 0), $"SetElement {name}");
        }
    }

    /// <summary>
    /// Serializes this instance to CIM-XML with the MI_XML serializer. This is the form Hyper-V
    /// expects for string parameters marked EmbeddedInstance.
    /// </summary>
    public string ToCimXml(MiApplication application)
    {
        ThrowIfDisposed();
        return application.SerializeInstance(Handle);
    }

    internal void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Handle == null, this);

    private static void Check(MiResult result, string what)
    {
        if (result != MiResult.Ok)
        {
            throw new MiException(result, what);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Handle != null)
        {
            MiInterop.DeleteInstance(Handle);
            Handle = null;
        }
    }
}

/// <summary>Copies MI values into managed objects.</summary>
internal static unsafe class CimDecoder
{
    private const int MaxDepth = 8;

    public static CimInstance Snapshot(MI_Instance* instance, int depth = 0)
    {
        char* className = null;
        instance->Ft->GetClassName(instance, &className);

        uint count = 0;
        instance->Ft->GetElementCount(instance, &count);

        var properties = new Dictionary<string, object?>((int)count, StringComparer.OrdinalIgnoreCase);
        for (uint i = 0; i < count; i++)
        {
            char* name = null;
            MI_Value value = default;
            MiType type = default;
            uint flags = 0;
            if (instance->Ft->GetElementAt(instance, i, &name, &value, &type, &flags) != MiResult.Ok || name == null)
            {
                continue;
            }

            properties[new string(name)] = (flags & (uint)MiFlags.Null) != 0 ? null : Decode(in value, type, depth);
        }

        return new CimInstance(MiInterop.ReadString(className) ?? string.Empty, properties);
    }

    internal static object? Decode(in MI_Value value, MiType type, int depth = 0) => type switch
    {
        MiType.Boolean => value.Boolean != 0,
        MiType.UInt8 => value.UInt8,
        MiType.SInt8 => value.SInt8,
        MiType.UInt16 => value.UInt16,
        MiType.SInt16 => value.SInt16,
        MiType.UInt32 => value.UInt32,
        MiType.SInt32 => value.SInt32,
        MiType.UInt64 => value.UInt64,
        MiType.SInt64 => value.SInt64,
        MiType.Real32 => value.Real32,
        MiType.Real64 => value.Real64,
        MiType.Char16 => value.Char16,
        MiType.DateTime => ReadDateTime(in value),
        MiType.String => MiInterop.ReadString(value.String),
        // References and embedded instances (for example a method's Job output) become nested snapshots.
        MiType.Reference or MiType.Instance =>
            value.Instance == null || depth >= MaxDepth ? null : Snapshot(value.Instance, depth + 1),
        MiType.BooleanArray => ReadBooleanArray(value),
        MiType.UInt8Array => ReadArray<byte>(value),
        MiType.SInt8Array => ReadArray<sbyte>(value),
        MiType.UInt16Array => ReadArray<ushort>(value),
        MiType.SInt16Array => ReadArray<short>(value),
        MiType.UInt32Array => ReadArray<uint>(value),
        MiType.SInt32Array => ReadArray<int>(value),
        MiType.UInt64Array => ReadArray<ulong>(value),
        MiType.SInt64Array => ReadArray<long>(value),
        MiType.Real32Array => ReadArray<float>(value),
        MiType.Real64Array => ReadArray<double>(value),
        MiType.Char16Array => ReadArray<char>(value),
        MiType.DateTimeArray => ReadDateTimeArray(value),
        MiType.StringArray => ReadStringArray(value),
        // For example GetSummaryInformation's SummaryInformation output.
        MiType.ReferenceArray or MiType.InstanceArray => ReadInstanceArray(value, depth),
        _ => null,
    };

    /// <summary>
    /// MI_Datetime: a uint32 isTimestamp, then either a timestamp (year, month, day, hour, minute,
    /// second, microseconds as uint32 and utc offset in minutes as int32) or an interval (days,
    /// hours, minutes, seconds, microseconds). Returns a <see cref="DateTimeOffset"/> or a <see cref="TimeSpan"/>.
    /// </summary>
    private static object? ReadDateTime(in MI_Value value)
    {
        fixed (MI_Value* v = &value)
        {
            return ConvertDateTime((MI_Datetime*)v);
        }
    }

    private static object? ConvertDateTime(MI_Datetime* d)
    {
        if (d->IsTimestamp == 1)
        {
            if (d->W1 is < 1 or > 9999 || d->W2 is < 1 or > 12 || d->W3 is < 1 or > 31 || d->UtcMinutes is < -14 * 60 or > 14 * 60)
            {
                return null;
            }

            try
            {
                return new DateTimeOffset((int)d->W1, (int)d->W2, (int)d->W3, (int)d->W4, (int)d->W5, (int)d->W6, TimeSpan.FromMinutes(d->UtcMinutes))
                    .AddTicks(d->W7 * 10L);
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }
        }

        try
        {
            return new TimeSpan((int)d->W1, (int)d->W2, (int)d->W3, (int)d->W4).Add(TimeSpan.FromTicks(d->W5 * 10L));
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException)
        {
            return null;
        }
    }

    private static object?[] ReadDateTimeArray(in MI_Value value)
    {
        if (value.ArrayData == null || value.ArraySize > Array.MaxLength)
        {
            return [];
        }

        var data = (MI_Datetime*)value.ArrayData;
        var items = new object?[value.ArraySize];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = ConvertDateTime(&data[i]);
        }

        return items;
    }

    private static bool[] ReadBooleanArray(in MI_Value value)
    {
        // MI_Boolean is one byte; any nonzero byte is true.
        var bytes = ReadArray<byte>(value);
        var items = new bool[bytes.Length];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = bytes[i] != 0;
        }

        return items;
    }

    private static T[] ReadArray<T>(in MI_Value value) where T : unmanaged =>
        value.ArrayData == null || value.ArraySize > Array.MaxLength
            ? []
            : new ReadOnlySpan<T>(value.ArrayData, (int)value.ArraySize).ToArray();

    private static CimInstance?[] ReadInstanceArray(in MI_Value value, int depth)
    {
        if (value.ArrayData == null || depth >= MaxDepth || value.ArraySize > Array.MaxLength)
        {
            return [];
        }

        var data = (MI_Instance**)value.ArrayData;
        var items = new CimInstance?[value.ArraySize];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = data[i] == null ? null : Snapshot(data[i], depth + 1);
        }

        return items;
    }

    private static string?[] ReadStringArray(in MI_Value value)
    {
        if (value.ArrayData == null || value.ArraySize > Array.MaxLength)
        {
            return [];
        }

        var data = (char**)value.ArrayData;
        var items = new string?[value.ArraySize];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = MiInterop.ReadString(data[i]);
        }

        return items;
    }
}

internal static class Utf16
{
    public static string FromBytes(ReadOnlySpan<byte> bytes)
    {
        var text = Encoding.Unicode.GetString(bytes);
        return text.TrimEnd('\0');
    }
}
