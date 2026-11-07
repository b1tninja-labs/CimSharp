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

    /// <summary>Runs a WQL query synchronously and returns managed snapshots of every result.</summary>
    /// <param name="namespaceName">For example "root/cimv2" or "root/virtualization/v2".</param>
    /// <param name="wql">A WQL query. Never build this from untrusted input.</param>
    public IReadOnlyList<CimInstance> QueryInstances(string namespaceName, string wql)
    {
        var results = new List<CimInstance>();
        RunQuery(namespaceName, wql, instance => results.Add(CimDecoder.Snapshot((MI_Instance*)instance)));
        return results;
    }

    /// <summary>
    /// Runs a WQL query and returns owned clones of the results, for use as method targets,
    /// references or embedded arguments. Dispose each one.
    /// </summary>
    public IReadOnlyList<MiInstance> QueryOwned(string namespaceName, string wql)
    {
        var results = new List<MiInstance>();
        try
        {
            RunQuery(namespaceName, wql, address =>
            {
                var instance = (MI_Instance*)address;
                MI_Instance* clone = null;
                var result = instance->Ft->Clone(instance, &clone);
                if (result != MiResult.Ok || clone == null)
                {
                    throw new MiException(result == MiResult.Ok ? MiResult.Failed : result, "MI_Instance_Clone failed");
                }

                results.Add(new MiInstance(clone));
            });
            return results;
        }
        catch
        {
            foreach (var r in results)
            {
                r.Dispose();
            }

            throw;
        }
    }

    /// <summary>
    /// Invokes an instance method synchronously and returns the output parameters
    /// (ReturnValue plus any out parameters such as Job or ResultingSystem).
    /// </summary>
    public CimInstance Invoke(string namespaceName, MiInstance target, string methodName, MiInstance? parameters)
    {
        ObjectDisposedException.ThrowIf(_handle == null, this);
        var operation = (MI_Operation*)NativeMemory.AllocZeroed((nuint)sizeof(MI_Operation));
        try
        {
            fixed (char* ns = namespaceName)
            fixed (char* method = methodName)
            {
                _handle->Ft->Invoke(
                    _handle, 0, null, ns, null, method,
                    target.Handle, parameters is null ? null : parameters.Handle,
                    null, operation);
            }

            CimInstance? output = null;
            Drain(operation, $"{methodName} in {namespaceName}", instance => output ??= CimDecoder.Snapshot((MI_Instance*)instance));
            return output ?? throw new MiException(MiResult.Failed, $"{methodName} returned no output parameters");
        }
        finally
        {
            CloseOperation(operation);
        }
    }

    private void RunQuery(string namespaceName, string wql, Action<nint> onInstance)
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

            Drain(operation, $"Query in {namespaceName}", onInstance);
        }
        finally
        {
            CloseOperation(operation);
        }
    }

    private static void Drain(MI_Operation* operation, string what, Action<nint> onInstance)
    {
        if (operation->Ft == null)
        {
            throw new MiException(MiResult.Failed, $"{what}: no operation returned");
        }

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
                throw new MiException(call, $"{what}: MI_Operation_GetInstance failed");
            }

            if (instance != null)
            {
                onInstance((nint)instance);
            }

            if (moreResults == 0 && result != MiResult.Ok)
            {
                throw new MiException(result, $"{what} failed: {MiInterop.ReadString(errorMessage) ?? "no message"}");
            }
        }
    }

    private static void CloseOperation(MI_Operation* operation)
    {
        if (operation->Ft != null)
        {
            operation->Ft->Close(operation);
        }

        NativeMemory.Free(operation);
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
