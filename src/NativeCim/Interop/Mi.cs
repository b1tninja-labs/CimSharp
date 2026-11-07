using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NativeCim.Interop;

// Raw MI types, mirrored from mi.h (Windows SDK 10.0.26100.0). See docs/design.md for line references.
// Function tables are declared in mi.h order. Entries not bound yet are nint placeholders so
// later entries keep the right offsets. Never reorder fields.

/// <summary>MI_Result values. Only the ones used so far are named.</summary>
public enum MiResult : uint
{
    /// <summary>MI_RESULT_OK.</summary>
    Ok = 0,
    /// <summary>MI_RESULT_FAILED.</summary>
    Failed = 1,
    /// <summary>MI_RESULT_ACCESS_DENIED.</summary>
    AccessDenied = 2,
    /// <summary>MI_RESULT_INVALID_NAMESPACE.</summary>
    InvalidNamespace = 3,
    /// <summary>MI_RESULT_INVALID_PARAMETER.</summary>
    InvalidParameter = 4,
    /// <summary>MI_RESULT_INVALID_CLASS.</summary>
    InvalidClass = 5,
    /// <summary>MI_RESULT_NOT_FOUND.</summary>
    NotFound = 6,
    /// <summary>MI_RESULT_NOT_SUPPORTED.</summary>
    NotSupported = 7,
    /// <summary>MI_RESULT_NO_SUCH_PROPERTY.</summary>
    NoSuchProperty = 12,
    /// <summary>MI_RESULT_INVALID_QUERY.</summary>
    InvalidQuery = 15,
}

/// <summary>MI_Type (mi.h line 625).</summary>
public enum MiType : uint
{
#pragma warning disable CS1591 // names match mi.h
    Boolean = 0, UInt8 = 1, SInt8 = 2, UInt16 = 3, SInt16 = 4, UInt32 = 5, SInt32 = 6,
    UInt64 = 7, SInt64 = 8, Real32 = 9, Real64 = 10, Char16 = 11, DateTime = 12,
    String = 13, Reference = 14, Instance = 15,
    BooleanArray = 16, UInt8Array = 17, SInt8Array = 18, UInt16Array = 19, SInt16Array = 20,
    UInt32Array = 21, SInt32Array = 22, UInt64Array = 23, SInt64Array = 24, Real32Array = 25,
    Real64Array = 26, Char16Array = 27, DateTimeArray = 28, StringArray = 29,
    ReferenceArray = 30, InstanceArray = 31,
#pragma warning restore CS1591
}

/// <summary>Element flags used so far.</summary>
[Flags]
public enum MiFlags : uint
{
    /// <summary>MI_FLAG_NULL: the element's value is null.</summary>
    Null = 1u << 29,
}

/// <summary>struct _MI_Application (line 6557).</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_Application
{
    /// <summary>Reserved.</summary>
    public ulong Reserved1;
    /// <summary>Reserved.</summary>
    public nint Reserved2;
    /// <summary>Function table.</summary>
    public MI_ApplicationFT* Ft;
}

/// <summary>Leading entries of MI_ApplicationFT (line 6042).</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_ApplicationFT
{
    /// <summary>Close(application)</summary>
    public delegate* unmanaged[Stdcall]<MI_Application*, MiResult> Close;

    /// <summary>NewSession(application, protocol, destination, options, callbacks, extendedError, session)</summary>
    public delegate* unmanaged[Stdcall]<MI_Application*, char*, char*, void*, void*, MI_Instance**, MI_Session*, MiResult> NewSession;
}

/// <summary>struct _MI_Session (line 6575).</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_Session
{
    /// <summary>Reserved.</summary>
    public ulong Reserved1;
    /// <summary>Reserved.</summary>
    public nint Reserved2;
    /// <summary>Function table.</summary>
    public MI_SessionFT* Ft;
}

/// <summary>Leading entries of MI_SessionFT (line 6146).</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_SessionFT
{
    /// <summary>Close(session, completionContext, completionCallback). Synchronous when the callback is null.</summary>
    public delegate* unmanaged[Stdcall]<MI_Session*, void*, void*, MiResult> Close;
    /// <summary>GetApplication. Not bound.</summary>
    public nint GetApplication;
    /// <summary>GetInstance. Not bound.</summary>
    public nint GetInstance;
    /// <summary>ModifyInstance. Not bound.</summary>
    public nint ModifyInstance;
    /// <summary>CreateInstance. Not bound.</summary>
    public nint CreateInstance;
    /// <summary>DeleteInstance. Not bound.</summary>
    public nint DeleteInstance;
    /// <summary>Invoke. Not bound yet (next spike).</summary>
    public nint Invoke;
    /// <summary>EnumerateInstances. Not bound.</summary>
    public nint EnumerateInstances;

    /// <summary>QueryInstances(session, flags, options, namespace, dialect, query, callbacks, operation)</summary>
    public delegate* unmanaged[Stdcall]<MI_Session*, uint, void*, char*, char*, char*, void*, MI_Operation*, void> QueryInstances;
}

/// <summary>struct _MI_Operation (line 6592).</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_Operation
{
    /// <summary>Reserved.</summary>
    public ulong Reserved1;
    /// <summary>Reserved.</summary>
    public nint Reserved2;
    /// <summary>Function table.</summary>
    public MI_OperationFT* Ft;
}

/// <summary>Leading entries of MI_OperationFT (line 6301).</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_OperationFT
{
    /// <summary>Close(operation)</summary>
    public delegate* unmanaged[Stdcall]<MI_Operation*, MiResult> Close;
    /// <summary>Cancel. Not bound.</summary>
    public nint Cancel;
    /// <summary>GetSession. Not bound.</summary>
    public nint GetSession;

    /// <summary>GetInstance(operation, instance, moreResults, result, errorMessage, completionDetails)</summary>
    public delegate* unmanaged[Stdcall]<MI_Operation*, MI_Instance**, byte*, MiResult*, char**, MI_Instance**, MiResult> GetInstance;
}

/// <summary>struct _MI_Instance (line 3227).</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_Instance
{
    /// <summary>Function table.</summary>
    public MI_InstanceFT* Ft;
    /// <summary>Class declaration.</summary>
    public void* ClassDecl;
    /// <summary>Server name (optional).</summary>
    public char* ServerName;
    /// <summary>Namespace (optional).</summary>
    public char* NameSpace;
    /// <summary>Reserved (ptrdiff_t[4]).</summary>
    public nint Reserved0, Reserved1, Reserved2, Reserved3;
}

/// <summary>Leading entries of MI_InstanceFT (line 3107).</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_InstanceFT
{
    /// <summary>Clone. Not bound.</summary>
    public nint Clone;
    /// <summary>Destruct. Not bound.</summary>
    public nint Destruct;
    /// <summary>Delete(self). Frees instances the caller owns, such as extended errors.</summary>
    public delegate* unmanaged[Stdcall]<MI_Instance*, MiResult> Delete;
    /// <summary>IsA. Not bound.</summary>
    public nint IsA;
    /// <summary>GetClassName(self, className)</summary>
    public delegate* unmanaged[Stdcall]<MI_Instance*, char**, MiResult> GetClassName;
    /// <summary>SetNameSpace. Not bound.</summary>
    public nint SetNameSpace;
    /// <summary>GetNameSpace. Not bound.</summary>
    public nint GetNameSpace;
    /// <summary>GetElementCount(self, count)</summary>
    public delegate* unmanaged[Stdcall]<MI_Instance*, uint*, MiResult> GetElementCount;
    /// <summary>AddElement. Not bound.</summary>
    public nint AddElement;
    /// <summary>SetElement. Not bound.</summary>
    public nint SetElement;
    /// <summary>SetElementAt. Not bound.</summary>
    public nint SetElementAt;
    /// <summary>GetElement(self, name, value, type, flags, index)</summary>
    public delegate* unmanaged[Stdcall]<MI_Instance*, char*, MI_Value*, MiType*, uint*, uint*, MiResult> GetElement;
    /// <summary>GetElementAt(self, index, name, value, type, flags)</summary>
    public delegate* unmanaged[Stdcall]<MI_Instance*, uint, char**, MI_Value*, MiType*, uint*, MiResult> GetElementAt;
}

/// <summary>
/// union _MI_Value (line 1053). The largest member is MI_Datetime (about 36 bytes); 64 bytes leaves room.
/// Array members are { T* data; MI_Uint32 size; }.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 64)]
public unsafe struct MI_Value
{
    /// <summary>MI_Boolean.</summary>
    [FieldOffset(0)] public byte Boolean;
    /// <summary>MI_Uint8.</summary>
    [FieldOffset(0)] public byte UInt8;
    /// <summary>MI_Sint8.</summary>
    [FieldOffset(0)] public sbyte SInt8;
    /// <summary>MI_Uint16.</summary>
    [FieldOffset(0)] public ushort UInt16;
    /// <summary>MI_Sint16.</summary>
    [FieldOffset(0)] public short SInt16;
    /// <summary>MI_Uint32.</summary>
    [FieldOffset(0)] public uint UInt32;
    /// <summary>MI_Sint32.</summary>
    [FieldOffset(0)] public int SInt32;
    /// <summary>MI_Uint64.</summary>
    [FieldOffset(0)] public ulong UInt64;
    /// <summary>MI_Sint64.</summary>
    [FieldOffset(0)] public long SInt64;
    /// <summary>MI_Real32.</summary>
    [FieldOffset(0)] public float Real32;
    /// <summary>MI_Real64.</summary>
    [FieldOffset(0)] public double Real64;
    /// <summary>MI_Char16.</summary>
    [FieldOffset(0)] public char Char16;
    /// <summary>MI_Char* (UTF-16).</summary>
    [FieldOffset(0)] public char* String;
    /// <summary>MI_Instance* (instance or reference).</summary>
    [FieldOffset(0)] public MI_Instance* Instance;
    /// <summary>Array data pointer.</summary>
    [FieldOffset(0)] public void* ArrayData;
    /// <summary>Array element count.</summary>
    [FieldOffset(8)] public uint ArraySize;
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
        MI_Instance** extendedError,
        MI_Application* application);
}
