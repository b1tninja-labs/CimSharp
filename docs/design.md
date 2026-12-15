# Design notes

## Verified against `mi.h`

Source: `C:\Program Files (x86)\Windows Kits\10\Include\10.0.26100.0\um\mi.h` (Windows SDK 10.0.26100.0). Line numbers refer to that file.

| Fact | Where |
|---|---|
| `MI_CHAR_TYPE` defaults to 2, so `MI_Char` is `wchar_t` (UTF-16 on Windows). | lines 59–65, 702–706 |
| `MI_MAIN_CALL` is `__cdecl`; `MI_CALL` (function-table entries) is `__stdcall`. On x64 both are the platform convention. | lines 220, 236 |
| `MI_RESULT_OK = 0`, `MI_RESULT_INVALID_PARAMETER = 4`. | lines 382, 394 |
| `MI_Application_InitializeV1(MI_Uint32 flags, const MI_Char* applicationID, MI_Instance** extendedError, MI_Application* application)` is the exported entry point. `flags` must be 0. | lines 6715–6719 (declaration), 6705 (`flags`) |
| `struct _MI_Application { MI_Uint64 reserved1; ptrdiff_t reserved2; const MI_ApplicationFT* ft; }` | lines 6557–6562 |
| `struct _MI_Session` has the same shape, with `const MI_SessionFT* ft`. | lines 6575–6580 |
| `MI_ApplicationFT` starts with `Close`, then `NewSession`, `NewHostedProvider`, `NewInstance`, `NewDestinationOptions`, `NewOperationOptions`, ... | lines 6042–6080 |
| `MI_Application_Close` is an inline wrapper: it calls `application->ft->Close(application)`, or returns `MI_RESULT_INVALID_PARAMETER` when `ft` is null. | lines 6737–6748 |
| `MI_Result` defines 0 to 17 and 20 to 28; 18 and 19 are not defined. `MiResult` names all of them. | lines 379–462 |
| `NewSession` and `MI_Application_InitializeV1` return `extendedError` through a non-const `MI_Instance**`. The header has no sentence saying who frees it; NativeCim treats it as the caller's and deletes it after copying (**inference** from the missing `const`, not verified against a document). | lines 6053, 6718, 6967 |
| `MI_Operation_GetInstance`'s `completionDetails` is a `const MI_Instance**`: NativeCim copies it before the next call or `Close` and never deletes it. The header states no lifetime for the synchronous form. | lines 6314–6320, 7661–7672 |
| The indication callback's `errorDetails` is `const` and, like every parameter, valid until `resultAcknowledgement`, so it is copied before the acknowledgement. | lines 5510–5536 |

So, apart from initialization, everything is called through function tables. This is what makes the API NativeAOT-friendly: C# reads the table and calls through `delegate* unmanaged[Stdcall]` pointers.

## Extended errors

`MiException.ExtendedError` is a managed `CimInstance` copy of the extended-error instance; no native pointer is kept. It is filled from `completionDetails` (queries and method calls), the indication callback's `errorDetails` (subscriptions) and the `extendedError` out parameter (initialization and new session). Observed on this host, not elevated: a query on a missing class attaches `MSFT_ExtendedStatus` with no `errorMessage` string; a missing method and a subscription on a missing class attach `MSFT_WmiError`; `NewSession` with a protocol that does not exist returns `NotFound` and attaches nothing. The class and properties are the provider's choice. Calls that return only an `MI_Result` (the instance accessors, `Clone`, `NewInstance`, the serializer) have no such output.

## Plan

1. **Sessions and queries: done (2026-11-07).** Bound `MI_ApplicationFT.NewSession`, `MI_SessionFT.QueryInstances` and `Close`, `MI_OperationFT.GetInstance` and `Close`, and the `MI_InstanceFT` accessors (`GetClassName`, `GetElementCount`, `GetElementAt`, `Delete`). Synchronous operations (null callbacks). Under a NativeAOT publish, with no trimming or AOT warnings, the smoke app lists `Win32_OperatingSystem` and Hyper-V's `Msvm_ComputerSystem` from a non-elevated process on this host. Not decoded at that date: datetime, embedded instances, references, and some array types; all of them are decoded now (`CimDecoder` in `src/NativeCim/MiInstance.cs`; items 2 and 3 below).
2. **Method calls with embedded instances: done (2026-11-07).** Bound `MI_SessionFT.Invoke`, `MI_ApplicationFT.NewInstance` (parameter sets are `NewInstance("Parameters")`), `MI_InstanceFT.Clone`, `AddElement` and `SetElement`, and the `MI_XML` serializer. The serializer has no function table on its handle; it is reached through the `mi_clientFT_V1` data export (mi.h line 6682) via `NativeLibrary.GetExport`. Findings:
   - Hyper-V wants EmbeddedInstance parameters as CIM-XML **strings**. Passing an instance handle fails ("Unable to cast ... InstanceHandle to ... String" in the PowerShell prototype). The `MI_XML` serializer's output is byte-for-byte the form that works.
   - References (`DestroySystem`'s `AffectedSystem`) are passed as `MI_REFERENCE` with the target instance.
   - `DefineSystem` and `ModifyResourceSettings` returned 0 (synchronous) on this host; `DestroySystem` returned 4096 with a `Job` reference to poll (`Msvm_ConcreteJob.JobState` 7 = completed).
   - Without Hyper-V rights the provider **hides** `Msvm_VirtualSystemManagementService` (an empty result, not access denied), while still returning the host's `Msvm_ComputerSystem`. Callers must check for this explicitly.
   - `samples/HyperVSpike` (since moved to hyperward; it was Hyper-V specific), published with NativeAOT and run elevated: DefineSystem 38 ms, ModifyResourceSettings 5 ms (memory 1024 → 2048 MB, read back), DestroySystem 4 ms plus 3 ms of job time. One throwaway VM, cleaned up.
   - Added for hyperward's VM listing: `MiInstance.AddUInt32Array` (`GetSummaryInformation`'s `RequestedInformation`), and decoding of reference and instance arrays into `CimInstance?[]` (its `SummaryInformation` output).
   - `MiInstance.AddReferenceArray` (for `RemoveResourceSettings`'s `ResourceSettings`, an array of references). `MI_ReferenceA` is `{ MI_Instance** data; MI_Uint32 size; }` (mi.h line 900), the layout of `MI_StringA`; the array is added with `MiType.ReferenceArray` and copied by `AddElement`. Tested without Hyper-V against the real `mi.dll` (round trip through `Snapshot`). **Not verified:** that Hyper-V's provider accepts it, and what an instance built with only its key properties serializes to as an object path.
   - Class (static) methods: `MiSession.InvokeStatic(namespace, className, methodName, parameters)` passes the class name to `MI_Session_Invoke` with a null target instance (Learn says `className` should be null when an instance is passed, `msdocs:nf-mi_session_invoke`; the `mi.h` comment at line 7313 does not say). Tested against the real `mi.dll` with `StdRegProv.GetStringValue` in `root/default` (read-only). Instance methods (`MiSession.Invoke`, a target instance and a null `className`) are tested with `Win32_Process.GetOwner` and `GetOwnerSid` on the test process's own instance: observed unelevated, both return 0 and name the current user.
   - Real embedded objects as method inputs: `MiInstance.AddInstance` (`MI_INSTANCE`) and `AddInstanceArray` (`MI_INSTANCEA`, layout `{ MI_Instance** data; MI_Uint32 size; }`). `AddElement` deep-copies, so the caller keeps ownership of its instance and may dispose it straight away (tested: source mutated and disposed before the parameter set is read). Needed by the HGS WMI provider (`root\Microsoft\Windows\Hgs`: `MSFT_HgsGuardian.NewByGenerateCertificates`, `MSFT_HgsKeyProtector.NewByGuardians`'s `Owner` and `Guardian[]`). **Not verified:** that the HGS provider itself accepts them (no HGS role here); the snapshot round trip is verified. Also added `AddUInt32`.
3. **Generator:** read class definitions (`MI_SessionFT.GetClass`) and emit typed C# classes and Python bindings.
4. **Async:** MI supports asynchronous operations with callbacks; map them to `Task` in C#.

## Open questions

- Whether Microsoft's own `Microsoft.Management.Infrastructure` .NET wrapper works under NativeAOT. If it does, this project becomes mostly the generator.
- Performance compared with `System.Management` and the PowerShell CIM cmdlets.

3. **Indication subscriptions: done (2026-12-04).** `MiSession.Subscribe(namespace, "WQL", query, onIndication, onError, options)` returns an `IDisposable` `MiSubscription`. Bound `MI_SessionFT.Subscribe` (mi.h line 6251, after `AssociatorInstances` and `ReferenceInstances`), `MI_OperationFT.Cancel`, and `MI_OperationCallbacks` (line 5575, nine pointer-sized fields) with its `indicationResult` entry (`MI_OperationCallback_Indication`, line 5523).
   - The native callback is `[UnmanagedCallersOnly(Stdcall)]`, finds its state through a `GCHandle` passed as `callbackContext`, copies the instance with `CimDecoder.Snapshot` (so no `MI_Instance_Clone` is needed and no native pointer is kept), calls `resultAcknowledgement`, and swallows every exception. Embedded `TargetInstance`/`PreviousInstance` were already decoded as nested snapshots; `CimInstance.GetInstance(name)` reads one.
   - Handlers run on one dedicated managed thread, in order, from a bounded queue (`MiSubscribeOptions.QueueCapacity`, default 1024). When the handler falls behind, newer indications are **dropped and counted** (`MiSubscription.DroppedCount`); the MI thread never blocks. Callers should resync periodically.
   - `Dispose` marks the subscription stopped, calls `MI_Operation_Cancel`, waits for the callback with `moreResults == false`, and only then closes the operation and frees the callbacks struct and `GCHandle`. If the final callback does not arrive within `CancelTimeout` (default 30 s) the native context is left in place (`Leaked`), never freed under a live callback; if the callback arrives later it then closes the operation and frees the context, because `MI_Session_Close` blocks while an operation is open (`msdocs:mi-guide-native-query`). Disposing the session disposes its subscriptions.
   - Errors: a final result other than OK that we did not cause (for example `InvalidClass`) is passed to `onError` as a `MiException` (with `ExtendedError` when the callback had `errorDetails`); handler exceptions are passed to `onError` too, and the subscription continues. `Completed` is a `Task<MiResult>`.
   - Not bound: `MI_SubscriptionDeliveryOptions` (the default delivery is used).
   - Verified here, non-elevated: `SELECT * FROM __InstanceCreationEvent WITHIN 1 WHERE TargetInstance ISA 'Win32_Process'` in `root/cimv2` delivers an indication whose `TargetInstance` is a `Win32_Process`. `WITHIN 1` is polled, so a process must live longer than about a second to be seen. `Win32_ProcessStartTrace` is cancelled by the provider without elevation.
