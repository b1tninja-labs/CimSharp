using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NativeCim.Interop;

// Raw MI types, mirrored from mi.h (Windows SDK 10.0.26100.0). See docs/design.md for line references.

/// <summary>MI_Result values used so far.</summary>
public enum MiResult : uint
{
    /// <summary>MI_RESULT_OK.</summary>
    Ok = 0,
    /// <summary>MI_RESULT_INVALID_PARAMETER.</summary>
    InvalidParameter = 4,
}

/// <summary>struct _MI_Application { MI_Uint64 reserved1; ptrdiff_t reserved2; const MI_ApplicationFT* ft; }</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_Application
{
    /// <summary>Reserved.</summary>
    public ulong Reserved1;
    /// <summary>Reserved.</summary>
    public nint Reserved2;
    /// <summary>The function table.</summary>
    public MI_ApplicationFT* Ft;
}

/// <summary>
/// The leading entries of MI_ApplicationFT. Only fields up to the last one used are declared;
/// the order must match mi.h exactly.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_ApplicationFT
{
    /// <summary>MI_Result (MI_CALL *Close)(MI_Application* application)</summary>
    public delegate* unmanaged[Stdcall]<MI_Application*, MiResult> Close;

    /// <summary>NewSession. Not bound yet; kept so later fields line up.</summary>
    public nint NewSession;
}

/// <summary>The one exported entry point.</summary>
public static unsafe partial class MiNative
{
    private const string Library = "mi.dll";

    /// <summary>
    /// MI_Result MI_MAIN_CALL MI_Application_InitializeV1(MI_Uint32 flags, const MI_Char* applicationID,
    /// MI_Instance** extendedError, MI_Application* application). MI_Char is UTF-16 on Windows.
    /// </summary>
    [LibraryImport(Library, EntryPoint = "MI_Application_InitializeV1", StringMarshalling = StringMarshalling.Utf16)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial MiResult ApplicationInitializeV1(
        uint flags,
        string? applicationId,
        nint* extendedError,
        MI_Application* application);
}
