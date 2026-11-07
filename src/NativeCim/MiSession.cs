using System.Runtime.InteropServices;
using NativeCim.Interop;

namespace NativeCim;

/// <summary>
/// A managed snapshot of one CIM instance. MI instances returned by an operation are only
/// valid until the next result is read, so values are copied out immediately.
/// </summary>
/// <param name="ClassName">The instance's class, for example "Msvm_ComputerSystem".</param>
/// <param name="Properties">Property values by name. Null for null values and for types not decoded yet.</param>
public sealed record CimInstance(string ClassName, IReadOnlyDictionary<string, object?> Properties)
{
    /// <summary>Gets a property, or null if it is missing or null.</summary>
    public object? this[string name] => Properties.TryGetValue(name, out var value) ? value : null;
}

/// <summary>Owns an MI_Session. Not thread-safe; use one session per thread.</summary>
public sealed unsafe class MiSession : IDisposable
{
    private MI_Session* _handle;

    internal MiSession(MI_Session* handle) => _handle = handle;

    /// <summary>
    /// Runs a WQL query synchronously and returns every result.
    /// </summary>
    /// <param name="namespaceName">For example "root/cimv2" or "root/virtualization/v2".</param>
    /// <param name="wql">A WQL query. Never build this from untrusted input.</param>
    public IReadOnlyList<CimInstance> QueryInstances(string namespaceName, string wql)
    {
        ObjectDisposedException.ThrowIf(_handle == null, this);
        var operation = (MI_Operation*)NativeMemory.AllocZeroed((nuint)sizeof(MI_Operation));
        try
        {
            fixed (char* ns = namespaceName)
            fixed (char* dialect = "WQL")
            fixed (char* query = wql)
            {
                // Null callbacks make the operation synchronous: results are pulled with GetInstance.
                _handle->Ft->QueryInstances(_handle, 0, null, ns, dialect, query, null, operation);
            }

            if (operation->Ft == null)
            {
                throw new MiException(MiResult.Failed, "MI_Session_QueryInstances returned no operation");
            }

            var results = new List<CimInstance>();
            byte moreResults = 1;
            while (moreResults != 0)
            {
                MI_Instance* instance = null;
                MiResult result = MiResult.Ok;
                char* errorMessage = null;
                MI_Instance* completionDetails = null;
                var call = operation->Ft->GetInstance(operation, &instance, &moreResults, &result, &errorMessage, &completionDetails);
                if (call != MiResult.Ok)
                {
                    throw new MiException(call, "MI_Operation_GetInstance failed");
                }

                if (instance != null)
                {
                    results.Add(Snapshot(instance));
                }

                if (moreResults == 0 && result != MiResult.Ok)
                {
                    var message = MiInterop.ReadString(errorMessage) ?? "query failed";
                    throw new MiException(result, $"Query in {namespaceName} failed: {message}");
                }
            }

            return results;
        }
        finally
        {
            if (operation->Ft != null)
            {
                operation->Ft->Close(operation);
            }

            NativeMemory.Free(operation);
        }
    }

    private static CimInstance Snapshot(MI_Instance* instance)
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

            properties[new string(name)] = (flags & (uint)MiFlags.Null) != 0 ? null : Decode(in value, type);
        }

        return new CimInstance(MiInterop.ReadString(className) ?? string.Empty, properties);
    }

    private static object? Decode(in MI_Value value, MiType type) => type switch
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
        MiType.String => MiInterop.ReadString(value.String),
        MiType.UInt16Array => ReadArray<ushort>(value),
        MiType.UInt32Array => ReadArray<uint>(value),
        MiType.UInt64Array => ReadArray<ulong>(value),
        MiType.StringArray => ReadStringArray(value),
        // TODO: datetime, instance, reference and the remaining array types.
        _ => null,
    };

    private static T[] ReadArray<T>(in MI_Value value) where T : unmanaged =>
        value.ArrayData == null ? [] : new ReadOnlySpan<T>(value.ArrayData, (int)value.ArraySize).ToArray();

    private static string?[] ReadStringArray(in MI_Value value)
    {
        if (value.ArrayData == null)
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

    /// <summary>Closes the session synchronously.</summary>
    public MiResult Close()
    {
        if (_handle == null)
        {
            return MiResult.Ok;
        }

        var result = _handle->Ft->Close(_handle, null, null);
        NativeMemory.Free(_handle);
        _handle = null;
        return result;
    }

    /// <inheritdoc />
    public void Dispose() => Close();
}
