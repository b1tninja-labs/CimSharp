using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NativeCim.Interop;

// Raw MI types, mirrored from mi.h (Windows SDK 10.0.26100.0). See docs/design.md for line references.
// Function tables are declared in mi.h order. Entries not bound yet are nint placeholders so
// later entries keep the right offsets. Never reorder fields.

/// <summary>MI_Result (mi.h line 379): every value the header defines. 18 and 19 are not defined.</summary>
public enum MiResult : uint
{
    /// <summary>MI_RESULT_OK: the operation succeeded.</summary>
    Ok = 0,
    /// <summary>MI_RESULT_FAILED: a failure that no more specific code covers.</summary>
    Failed = 1,
    /// <summary>MI_RESULT_ACCESS_DENIED: the client may not access the CIM resource.</summary>
    AccessDenied = 2,
    /// <summary>MI_RESULT_INVALID_NAMESPACE: the target namespace does not exist.</summary>
    InvalidNamespace = 3,
    /// <summary>MI_RESULT_INVALID_PARAMETER: a parameter value is not valid.</summary>
    InvalidParameter = 4,
    /// <summary>MI_RESULT_INVALID_CLASS: the class does not exist.</summary>
    InvalidClass = 5,
    /// <summary>MI_RESULT_NOT_FOUND: the requested object was not found.</summary>
    NotFound = 6,
    /// <summary>MI_RESULT_NOT_SUPPORTED: the operation is not supported.</summary>
    NotSupported = 7,
    /// <summary>MI_RESULT_CLASS_HAS_CHILDREN: refused because the class has subclasses.</summary>
    ClassHasChildren = 8,
    /// <summary>MI_RESULT_CLASS_HAS_INSTANCES: refused because the class has instances.</summary>
    ClassHasInstances = 9,
    /// <summary>MI_RESULT_INVALID_SUPERCLASS: refused because the superclass does not exist.</summary>
    InvalidSuperclass = 10,
    /// <summary>MI_RESULT_ALREADY_EXISTS: refused because the object already exists.</summary>
    AlreadyExists = 11,
    /// <summary>MI_RESULT_NO_SUCH_PROPERTY: the property does not exist.</summary>
    NoSuchProperty = 12,
    /// <summary>MI_RESULT_TYPE_MISMATCH: the value does not fit the type.</summary>
    TypeMismatch = 13,
    /// <summary>MI_RESULT_QUERY_LANGUAGE_NOT_SUPPORTED: the query language is not recognized or supported.</summary>
    QueryLanguageNotSupported = 14,
    /// <summary>MI_RESULT_INVALID_QUERY: the query is not valid in its query language.</summary>
    InvalidQuery = 15,
    /// <summary>MI_RESULT_METHOD_NOT_AVAILABLE: the extrinsic method cannot be invoked.</summary>
    MethodNotAvailable = 16,
    /// <summary>MI_RESULT_METHOD_NOT_FOUND: the extrinsic method does not exist.</summary>
    MethodNotFound = 17,
    /// <summary>MI_RESULT_NAMESPACE_NOT_EMPTY: the namespace is not empty.</summary>
    NamespaceNotEmpty = 20,
    /// <summary>MI_RESULT_INVALID_ENUMERATION_CONTEXT: the enumeration context is not valid.</summary>
    InvalidEnumerationContext = 21,
    /// <summary>MI_RESULT_INVALID_OPERATION_TIMEOUT: the server does not support the requested operation timeout.</summary>
    InvalidOperationTimeout = 22,
    /// <summary>MI_RESULT_PULL_HAS_BEEN_ABANDONED: the pull operation was abandoned.</summary>
    PullHasBeenAbandoned = 23,
    /// <summary>MI_RESULT_PULL_CANNOT_BE_ABANDONED: a concurrent pull operation could not be abandoned.</summary>
    PullCannotBeAbandoned = 24,
    /// <summary>MI_RESULT_FILTERED_ENUMERATION_NOT_SUPPORTED: the server does not support a filter on enumeration.</summary>
    FilteredEnumerationNotSupported = 25,
    /// <summary>MI_RESULT_CONTINUATION_ON_ERROR_NOT_SUPPORTED: the server does not support continuing after an error.</summary>
    ContinuationOnErrorNotSupported = 26,
    /// <summary>MI_RESULT_SERVER_LIMITS_EXCEEDED: a server limit was exceeded.</summary>
    ServerLimitsExceeded = 27,
    /// <summary>MI_RESULT_SERVER_IS_SHUTTING_DOWN: the server is shutting down.</summary>
    ServerIsShuttingDown = 28,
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
    /// <summary>NewHostedProvider. Not bound.</summary>
    public nint NewHostedProvider;
    /// <summary>NewInstance(application, className, classRTTI, instance). "Parameters" makes a parameter set.</summary>
    public delegate* unmanaged[Stdcall]<MI_Application*, char*, void*, MI_Instance**, MiResult> NewInstance;
    /// <summary>NewDestinationOptions. Not bound.</summary>
    public nint NewDestinationOptions;
    /// <summary>NewOperationOptions. Not bound.</summary>
    public nint NewOperationOptions;
    /// <summary>NewSubscriptionDeliveryOptions. Not bound.</summary>
    public nint NewSubscriptionDeliveryOptions;
    /// <summary>NewSerializer(application, flags, format, serializer)</summary>
    public delegate* unmanaged[Stdcall]<MI_Application*, uint, char*, MI_Serializer*, MiResult> NewSerializer;
}

/// <summary>struct _MI_Serializer (line 5914). It has no function table; calls go through mi_clientFT_V1.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct MI_Serializer
{
    /// <summary>Reserved.</summary>
    public ulong Reserved1;
    /// <summary>Reserved.</summary>
    public nint Reserved2;
}

/// <summary>struct _MI_SerializerFT (line 5926).</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_SerializerFT
{
    /// <summary>Close(serializer)</summary>
    public delegate* unmanaged[Stdcall]<MI_Serializer*, MiResult> Close;
    /// <summary>SerializeClass. Not bound.</summary>
    public nint SerializeClass;
    /// <summary>SerializeInstance(serializer, flags, instance, buffer, bufferLength, bufferNeeded)</summary>
    public delegate* unmanaged[Stdcall]<MI_Serializer*, uint, MI_Instance*, byte*, uint, uint*, MiResult> SerializeInstance;
}

/// <summary>
/// Leading entries of MI_ClientFT_V1 (line 6667). mi.dll exports a pointer to it as the data
/// symbol mi_clientFT_V1 (line 6682); the serializer is only reachable through it.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_ClientFT_V1
{
    /// <summary>applicationFT.</summary>
    public nint ApplicationFT;
    /// <summary>sessionFT.</summary>
    public nint SessionFT;
    /// <summary>operationFT.</summary>
    public nint OperationFT;
    /// <summary>hostedProviderFT.</summary>
    public nint HostedProviderFT;
    /// <summary>serializerFT.</summary>
    public MI_SerializerFT* SerializerFT;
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
    /// <summary>Invoke(session, flags, options, namespace, className, methodName, inboundInstance, inboundProperties, callbacks, operation)</summary>
    public delegate* unmanaged[Stdcall]<MI_Session*, uint, void*, char*, char*, char*, MI_Instance*, MI_Instance*, void*, MI_Operation*, void> Invoke;
    /// <summary>EnumerateInstances. Not bound.</summary>
    public nint EnumerateInstances;

    /// <summary>QueryInstances(session, flags, options, namespace, dialect, query, callbacks, operation)</summary>
    public delegate* unmanaged[Stdcall]<MI_Session*, uint, void*, char*, char*, char*, void*, MI_Operation*, void> QueryInstances;
    /// <summary>AssociatorInstances. Not bound.</summary>
    public nint AssociatorInstances;
    /// <summary>ReferenceInstances. Not bound.</summary>
    public nint ReferenceInstances;

    /// <summary>
    /// Subscribe(session, flags, options, namespace, queryDialect, query, deliveryOptions, callbacks, operation)
    /// (mi.h line 6251).
    /// </summary>
    public delegate* unmanaged[Stdcall]<MI_Session*, uint, void*, char*, char*, char*, void*, MI_OperationCallbacks*, MI_Operation*, void> Subscribe;
}

/// <summary>
/// struct _MI_OperationCallbacks (mi.h line 5575): the context pointer, four CIM-extension callbacks,
/// then the result callbacks. Only <see cref="IndicationResult"/> is used.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct MI_OperationCallbacks
{
    /// <summary>User callback context, passed back to every callback.</summary>
    public void* CallbackContext;
    /// <summary>promptUser.</summary>
    public nint PromptUser;
    /// <summary>writeError.</summary>
    public nint WriteError;
    /// <summary>writeMessage.</summary>
    public nint WriteMessage;
    /// <summary>writeProgress.</summary>
    public nint WriteProgress;
    /// <summary>instanceResult.</summary>
    public nint InstanceResult;
    /// <summary>
    /// indicationResult(operation, context, instance, bookmark, machineID, moreResults, resultCode,
    /// errorString, errorDetails, resultAcknowledgement) (MI_OperationCallback_Indication, line 5523).
    /// </summary>
    public delegate* unmanaged[Stdcall]<MI_Operation*, void*, MI_Instance*, char*, char*, byte, MiResult, char*, MI_Instance*, delegate* unmanaged[Stdcall]<MI_Operation*, MiResult>, void> IndicationResult;
    /// <summary>classResult.</summary>
    public nint ClassResult;
    /// <summary>streamedParameterResult.</summary>
    public nint StreamedParameterResult;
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
    /// <summary>Cancel(operation, reason). Takes an MI_CancellationReason (0 = MI_REASON_NONE).</summary>
    public delegate* unmanaged[Stdcall]<MI_Operation*, uint, MiResult> Cancel;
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
    /// <summary>Clone(self, newInstance). The clone is owned by the caller and freed with Delete.</summary>
    public delegate* unmanaged[Stdcall]<MI_Instance*, MI_Instance**, MiResult> Clone;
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
    /// <summary>AddElement(self, name, value, type, flags). Copies the value unless MI_FLAG_BORROW is set.</summary>
    public delegate* unmanaged[Stdcall]<MI_Instance*, char*, MI_Value*, MiType, uint, MiResult> AddElement;
    /// <summary>SetElement(self, name, value, type, flags)</summary>
    public delegate* unmanaged[Stdcall]<MI_Instance*, char*, MI_Value*, MiType, uint, MiResult> SetElement;
    /// <summary>SetElementAt. Not bound.</summary>
    public nint SetElementAt;
    /// <summary>GetElement(self, name, value, type, flags, index)</summary>
    public delegate* unmanaged[Stdcall]<MI_Instance*, char*, MI_Value*, MiType*, uint*, uint*, MiResult> GetElement;
    /// <summary>GetElementAt(self, index, name, value, type, flags)</summary>
    public delegate* unmanaged[Stdcall]<MI_Instance*, uint, char**, MI_Value*, MiType*, uint*, MiResult> GetElementAt;
}

/// <summary>
/// MI_Datetime: a uint32 isTimestamp, then a union of a timestamp (year, month, day, hour, minute,
/// second, microseconds, utc offset in minutes) and an interval (days, hours, minutes, seconds,
/// microseconds). 36 bytes, 4-aligned, so an MI_DatetimeA is an array with a 36-byte stride.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct MI_Datetime
{
    /// <summary>1 for a timestamp, 0 for an interval.</summary>
    public uint IsTimestamp;
    /// <summary>Year, or interval days.</summary>
    public uint W1;
    /// <summary>Month, or interval hours.</summary>
    public uint W2;
    /// <summary>Day, or interval minutes.</summary>
    public uint W3;
    /// <summary>Hour, or interval seconds.</summary>
    public uint W4;
    /// <summary>Minute, or interval microseconds.</summary>
    public uint W5;
    /// <summary>Second (timestamp only).</summary>
    public uint W6;
    /// <summary>Microseconds (timestamp only).</summary>
    public uint W7;
    /// <summary>UTC offset in minutes, signed (timestamp only).</summary>
    public int UtcMinutes;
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
    /// <summary>MI_Datetime (36 bytes).</summary>
    [FieldOffset(0)] public MI_Datetime DateTime;
    /// <summary>MI_Char* (UTF-16).</summary>
    [FieldOffset(0)] public char* String;
    /// <summary>MI_Instance* (instance or reference).</summary>
    [FieldOffset(0)] public MI_Instance* Instance;
    /// <summary>Array data pointer.</summary>
    [FieldOffset(0)] public void* ArrayData;
    /// <summary>Array element count.</summary>
    [FieldOffset(8)] public uint ArraySize;
}

/// <summary>The exported entry point and the exported client function table.</summary>
public static unsafe partial class MiNative
{
    private const string Library = "mi.dll";

    private static MI_ClientFT_V1* s_clientFT;

    /// <summary>
    /// Reads the mi_clientFT_V1 data export: the address of a pointer to MI_ClientFT_V1.
    /// </summary>
    public static MI_ClientFT_V1* ClientFT
    {
        get
        {
            if (s_clientFT == null)
            {
                var module = NativeLibrary.Load(Library);
                var variable = (MI_ClientFT_V1**)NativeLibrary.GetExport(module, "mi_clientFT_V1");
                s_clientFT = *variable;
            }

            return s_clientFT;
        }
    }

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
