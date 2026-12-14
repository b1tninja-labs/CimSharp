using System.Runtime.InteropServices;
using NativeCim.Interop;

namespace NativeCim;

/// <summary>An MI failure with its MI_Result code and, when MI supplied one, the extended-error instance.</summary>
public sealed class MiException(MiResult result, string message) : Exception($"{message} (MI_Result {(uint)result} {result})")
{
    /// <summary>A failure that came with an extended-error instance.</summary>
    /// <param name="result">The MI_Result.</param>
    /// <param name="message">What failed.</param>
    /// <param name="extendedError">A managed copy of the extended-error instance, or null if MI supplied none.</param>
    public MiException(MiResult result, string message, CimInstance? extendedError)
        : this(result, message) => ExtendedError = extendedError;

    /// <summary>The MI_Result returned by the call.</summary>
    public MiResult Result { get; } = result;

    /// <summary>
    /// A managed copy of the extended-error instance MI returned with the failure, or null if it returned none.
    /// Which class it is and which properties it has are the provider's choice.
    /// </summary>
    public CimInstance? ExtendedError { get; }
}

/// <summary>
/// Owns an MI_Application handle. Initialize once per process and dispose before exit;
/// mi.h warns that skipping MI_Application_Close can cause crashes and leaks.
/// </summary>
public sealed unsafe class MiApplication : IDisposable
{
    private MI_Application* _handle;

    private MiApplication(MI_Application* handle) => _handle = handle;

    /// <summary>Initializes the MI client API.</summary>
    /// <param name="applicationId">Optional id, a GUID or "company/product/version".</param>
    public static MiApplication Initialize(string? applicationId = null)
    {
        var handle = (MI_Application*)NativeMemory.AllocZeroed((nuint)sizeof(MI_Application));
        MI_Instance* extendedError = null;
        var result = MiNative.ApplicationInitializeV1(0, applicationId, &extendedError, handle);
        if (result != MiResult.Ok || handle->Ft == null)
        {
            var details = MiInterop.TakeInstance(extendedError);
            NativeMemory.Free(handle);
            throw new MiException(result == MiResult.Ok ? MiResult.Failed : result, "MI_Application_InitializeV1 failed", details);
        }

        MiInterop.DeleteInstance(extendedError);

        return new MiApplication(handle);
    }

    /// <summary>True until the handle is closed.</summary>
    public bool IsOpen => _handle != null;

    /// <summary>
    /// Opens a session to the local machine with the default protocol. Remote destinations,
    /// options and credentials come later.
    /// </summary>
    public MiSession NewLocalSession()
    {
        ObjectDisposedException.ThrowIf(_handle == null, this);
        var session = (MI_Session*)NativeMemory.AllocZeroed((nuint)sizeof(MI_Session));
        MI_Instance* extendedError = null;
        var result = _handle->Ft->NewSession(_handle, null, null, null, null, &extendedError, session);

        if (result != MiResult.Ok || session->Ft == null)
        {
            var details = MiInterop.TakeInstance(extendedError);
            NativeMemory.Free(session);
            throw new MiException(result == MiResult.Ok ? MiResult.Failed : result, "MI_Application_NewSession failed", details);
        }

        MiInterop.DeleteInstance(extendedError);

        return new MiSession(session);
    }

    /// <summary>Creates an empty client-side instance of a class (no schema), for building embedded arguments.</summary>
    public MiInstance NewInstance(string className)
    {
        ObjectDisposedException.ThrowIf(_handle == null, this);
        MI_Instance* instance = null;
        MiResult result;
        fixed (char* name = className)
        {
            result = _handle->Ft->NewInstance(_handle, name, null, &instance);
        }

        if (result != MiResult.Ok || instance == null)
        {
            throw new MiException(result == MiResult.Ok ? MiResult.Failed : result, $"MI_Application_NewInstance {className} failed");
        }

        return new MiInstance(instance);
    }

    /// <summary>Creates a method parameter set (mi.h's MI_Application_NewParameterSet is NewInstance("Parameters")).</summary>
    public MiInstance NewParameterSet() => NewInstance("Parameters");

    /// <summary>Serializes an instance to CIM-XML using the MI_XML serializer. The output is UTF-16.</summary>
    internal string SerializeInstance(MI_Instance* instance)
    {
        ObjectDisposedException.ThrowIf(_handle == null, this);
        var serializerFT = MiNative.ClientFT->SerializerFT;
        MI_Serializer serializer = default;
        MiResult result;
        fixed (char* format = "MI_XML")
        {
            result = _handle->Ft->NewSerializer(_handle, 0, format, &serializer);
        }

        if (result != MiResult.Ok)
        {
            throw new MiException(result, "MI_Application_NewSerializer(MI_XML) failed");
        }

        try
        {
            uint needed = 0;
            serializerFT->SerializeInstance(&serializer, 0, instance, null, 0, &needed);
            if (needed == 0)
            {
                throw new MiException(MiResult.Failed, "MI_Serializer_SerializeInstance reported no size");
            }

            var buffer = new byte[needed];
            fixed (byte* p = buffer)
            {
                result = serializerFT->SerializeInstance(&serializer, 0, instance, p, needed, &needed);
            }

            if (result != MiResult.Ok)
            {
                throw new MiException(result, "MI_Serializer_SerializeInstance failed");
            }

            return Utf16.FromBytes(buffer.AsSpan(0, (int)needed));
        }
        finally
        {
            serializerFT->Close(&serializer);
        }
    }

    /// <summary>Closes the handle through ft->Close, the same way mi.h's inline MI_Application_Close does.</summary>
    /// <remarks>Dispose every session first: this call blocks until all of them are closed.</remarks>
    public MiResult Close()
    {
        if (_handle == null)
        {
            return MiResult.Ok;
        }

        var result = _handle->Ft->Close(_handle);
        NativeMemory.Free(_handle);
        _handle = null;
        return result;
    }

    /// <inheritdoc />
    public void Dispose() => Close();
}

internal static unsafe class MiInterop
{
    /// <summary>Deletes an instance the caller owns (for example an extended error). Null is ignored.</summary>
    public static void DeleteInstance(MI_Instance* instance)
    {
        if (instance != null && instance->Ft != null)
        {
            instance->Ft->Delete(instance);
        }
    }

    /// <summary>
    /// Copies an instance that MI still owns (an operation's completionDetails, a callback's errorDetails) and does
    /// not free it. Null when there is none, and when it cannot be read: the failure being reported matters more.
    /// </summary>
    public static CimInstance? TrySnapshot(MI_Instance* instance)
    {
        if (instance == null || instance->Ft == null)
        {
            return null;
        }

        try
        {
            return CimDecoder.Snapshot(instance);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Copies an instance the caller owns (an extendedError out parameter), then deletes it.</summary>
    public static CimInstance? TakeInstance(MI_Instance* instance)
    {
        var copy = TrySnapshot(instance);
        DeleteInstance(instance);
        return copy;
    }

    public static string? ReadString(char* value) => value == null ? null : new string(value);
}
