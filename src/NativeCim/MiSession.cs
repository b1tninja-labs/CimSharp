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

    /// <summary>
    /// Gets an embedded-instance (or reference) property as its own snapshot, or null if it is missing, null
    /// or not an instance. For indications this reads TargetInstance and PreviousInstance.
    /// </summary>
    public CimInstance? GetInstance(string name) => this[name] as CimInstance;
}

/// <summary>Owns an MI_Session. Not thread-safe; use one session per thread.</summary>
public sealed unsafe class MiSession : IDisposable
{
    private MI_Session* _handle;
    private readonly HashSet<MiSubscription> _subscriptions = [];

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
        ArgumentNullException.ThrowIfNull(target);
        target.ThrowIfDisposed();
        return InvokeCore(namespaceName, null, target, methodName, parameters);
    }

    /// <summary>
    /// Invokes a class (static) method synchronously, with no target instance, for example
    /// MSFT_HgsGuardian.NewByGenerateCertificates in "root/Microsoft/Windows/Hgs" or
    /// StdRegProv.GetStringValue in "root/default". Returns the output parameters
    /// (ReturnValue plus any out parameters). The parameter set is only read: MI copies what it needs.
    /// </summary>
    /// <param name="namespaceName">The namespace that holds the class.</param>
    /// <param name="className">The class that declares the static method.</param>
    /// <param name="methodName">The method name.</param>
    /// <param name="parameters">The in parameters (from <see cref="MiApplication.NewParameterSet"/>), or null for none.</param>
    public CimInstance InvokeStatic(string namespaceName, string className, string methodName, MiInstance? parameters)
    {
        ArgumentException.ThrowIfNullOrEmpty(className);
        return InvokeCore(namespaceName, className, null, methodName, parameters);
    }

    private CimInstance InvokeCore(string namespaceName, string? className, MiInstance? target, string methodName, MiInstance? parameters)
    {
        ArgumentException.ThrowIfNullOrEmpty(namespaceName);
        ArgumentException.ThrowIfNullOrEmpty(methodName);
        ObjectDisposedException.ThrowIf(_handle == null, this);
        parameters?.ThrowIfDisposed();
        var operation = (MI_Operation*)NativeMemory.AllocZeroed((nuint)sizeof(MI_Operation));
        try
        {
            fixed (char* ns = namespaceName)
            fixed (char* cls = className)
            fixed (char* method = methodName)
            {
                // MI_Session_Invoke takes the class name only when there is no target instance.
                _handle->Ft->Invoke(
                    _handle, 0, null, ns, cls, method,
                    target is null ? null : target.Handle, parameters is null ? null : parameters.Handle,
                    null, operation);
            }

            CimInstance? output = null;
            var what = className is null ? $"{methodName} in {namespaceName}" : $"{className}.{methodName} in {namespaceName}";
            Drain(operation, what, instance => output ??= CimDecoder.Snapshot((MI_Instance*)instance));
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
                throw new MiException(call, $"{what}: MI_Operation_GetInstance failed", MiInterop.TrySnapshot(completionDetails));
            }

            if (instance != null)
            {
                try
                {
                    onInstance((nint)instance);
                }
                catch
                {
                    if (moreResults != 0)
                    {
                        CancelAndConsume(operation);
                    }

                    throw;
                }
            }

            if (moreResults == 0 && result != MiResult.Ok)
            {
                // completionDetails belongs to the operation (mi.h declares it const): copy it now, never delete it.
                throw new MiException(result, $"{what} failed: {MiInterop.ReadString(errorMessage) ?? "no message"}", MiInterop.TrySnapshot(completionDetails));
            }
        }
    }

    /// <summary>
    /// A synchronous operation cannot be closed until its results are consumed (MI_Operation_Close remarks), so
    /// an abandoned one is cancelled and then read to its final result. Errors are ignored: the caller is
    /// already throwing the exception that made it give up.
    /// </summary>
    private static void CancelAndConsume(MI_Operation* operation)
    {
        operation->Ft->Cancel(operation, 0);
        byte moreResults = 1;
        while (moreResults != 0)
        {
            MI_Instance* instance = null;
            MiResult result = MiResult.Ok;
            char* errorMessage = null;
            MI_Instance* completionDetails = null;
            if (operation->Ft->GetInstance(operation, &instance, &moreResults, &result, &errorMessage, &completionDetails) != MiResult.Ok)
            {
                return;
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

    /// <summary>
    /// Subscribes to indications with a WQL event query. Each indication is copied into a
    /// <see cref="CimInstance"/> on the MI thread and handed to <paramref name="onIndication"/> on a
    /// dedicated managed thread, one at a time and in order; the native pointer is never exposed. For
    /// __InstanceModificationEvent-style indications use <see cref="CimInstance.GetInstance"/> to read
    /// TargetInstance and PreviousInstance. Dispose the result to cancel; it waits for the provider's
    /// final callback before freeing native state. Disposing the session disposes its subscriptions.
    /// </summary>
    /// <param name="namespaceName">For example "root/cimv2".</param>
    /// <param name="queryDialect">The query language, "WQL".</param>
    /// <param name="query">The event query. Never build this from untrusted input.</param>
    /// <param name="onIndication">Runs on the subscription's thread. An exception it throws goes to <paramref name="onError"/> and the subscription continues.</param>
    /// <param name="onError">Receives a <see cref="MiException"/> if the subscription ends with an error (not for a Dispose you asked for), and handler exceptions.</param>
    /// <param name="options">Queue and shutdown limits; null for the defaults.</param>
    public MiSubscription Subscribe(
        string namespaceName,
        string queryDialect,
        string query,
        Action<CimInstance> onIndication,
        Action<Exception>? onError = null,
        MiSubscribeOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(namespaceName);
        ArgumentException.ThrowIfNullOrEmpty(queryDialect);
        ArgumentException.ThrowIfNullOrEmpty(query);
        ArgumentNullException.ThrowIfNull(onIndication);
        ObjectDisposedException.ThrowIf(_handle == null, this);

        var subscription = new MiSubscription(this);
        subscription.Start(_handle, namespaceName, queryDialect, query, onIndication, onError, options ?? new MiSubscribeOptions());
        lock (_subscriptions)
        {
            _subscriptions.Add(subscription);
        }

        return subscription;
    }

    internal void Forget(MiSubscription subscription)
    {
        lock (_subscriptions)
        {
            _subscriptions.Remove(subscription);
        }
    }

    /// <summary>Closes the session synchronously.</summary>
    public MiResult Close()
    {
        if (_handle == null)
        {
            return MiResult.Ok;
        }

        MiSubscription[] live;
        lock (_subscriptions)
        {
            live = [.. _subscriptions];
        }

        foreach (var subscription in live)
        {
            subscription.Dispose();
        }

        var result = _handle->Ft->Close(_handle, null, null);
        NativeMemory.Free(_handle);
        _handle = null;
        return result;
    }

    /// <inheritdoc />
    public void Dispose() => Close();
}
