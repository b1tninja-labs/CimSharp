using NativeCim.Interop;

namespace NativeCim;

/// <summary>An MI failure with its MI_Result code.</summary>
public sealed class MiException(MiResult result, string message) : Exception($"{message} (MI_Result {(uint)result})")
{
    /// <summary>The MI_Result returned by the call.</summary>
    public MiResult Result { get; } = result;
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
        var handle = (MI_Application*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)sizeof(MI_Application));
        nint extendedError = 0;
        var result = MiNative.ApplicationInitializeV1(0, applicationId, &extendedError, handle);
        if (result != MiResult.Ok)
        {
            System.Runtime.InteropServices.NativeMemory.Free(handle);
            // TODO: read and delete the extended error instance once MI_Instance is bound.
            throw new MiException(result, "MI_Application_InitializeV1 failed");
        }

        if (handle->Ft == null)
        {
            System.Runtime.InteropServices.NativeMemory.Free(handle);
            throw new MiException(MiResult.InvalidParameter, "MI_Application_InitializeV1 returned no function table");
        }

        return new MiApplication(handle);
    }

    /// <summary>True until the handle is closed.</summary>
    public bool IsOpen => _handle != null;

    /// <summary>Closes the handle through ft->Close, the same way mi.h's inline MI_Application_Close does.</summary>
    public MiResult Close()
    {
        if (_handle == null)
        {
            return MiResult.Ok;
        }

        var result = _handle->Ft->Close(_handle);
        System.Runtime.InteropServices.NativeMemory.Free(_handle);
        _handle = null;
        return result;
    }

    /// <inheritdoc />
    public void Dispose() => Close();
}
