# Design notes

## Verified against `mi.h`

Source: `C:\Program Files (x86)\Windows Kits\10\Include\10.0.26100.0\um\mi.h` (Windows SDK 10.0.26100.0). Line numbers refer to that file.

| Fact | Where |
|---|---|
| `MI_CHAR_TYPE` defaults to 2, so `MI_Char` is `wchar_t` (UTF-16 on Windows). | lines 59–65, 702–706 |
| `MI_MAIN_CALL` is `__cdecl`; `MI_CALL` (function-table entries) is `__stdcall`. On x64 both are the platform convention. | lines 220, 236 |
| `MI_RESULT_OK = 0`, `MI_RESULT_INVALID_PARAMETER = 4`. | lines 382, 394 |
| `MI_Application_InitializeV1(MI_Uint32 flags, const MI_Char* applicationID, MI_Instance** extendedError, MI_Application* application)` is the exported entry point. `flags` must be 0. | lines 6715–6722 |
| `struct _MI_Application { MI_Uint64 reserved1; ptrdiff_t reserved2; const MI_ApplicationFT* ft; }` | lines 6557–6562 |
| `struct _MI_Session` has the same shape, with `const MI_SessionFT* ft`. | lines 6576–6580 |
| `MI_ApplicationFT` starts with `Close`, then `NewSession`, `NewHostedProvider`, `NewInstance`, `NewDestinationOptions`, `NewOperationOptions`, ... | lines 6042–6080 |
| `MI_Application_Close` is an inline wrapper: it calls `application->ft->Close(application)`, or returns `MI_RESULT_INVALID_PARAMETER` when `ft` is null. | lines 6737–6748 |

So, apart from initialization, everything is called through function tables. This is what makes the API NativeAOT-friendly: C# reads the table and calls through `delegate* unmanaged[Stdcall]` pointers.

## Plan

1. **Sessions and queries: done (2026-11-07).** Bound `MI_ApplicationFT.NewSession`, `MI_SessionFT.QueryInstances` and `Close`, `MI_OperationFT.GetInstance` and `Close`, and the `MI_InstanceFT` accessors (`GetClassName`, `GetElementCount`, `GetElementAt`, `Delete`). Synchronous operations (null callbacks). Under a NativeAOT publish, with no trimming or AOT warnings, the smoke app lists `Win32_OperatingSystem` and Hyper-V's `Msvm_ComputerSystem` from a non-elevated process on this host. Not decoded yet: datetime, embedded instances, references, and some array types.
2. **Method calls with embedded instances:** `MI_SessionFT.Invoke`, building `MI_Instance` arguments. Exit: Hyper-V `DefineSystem` on a test host, followed by job polling.
3. **Generator:** read class definitions (`MI_SessionFT.GetClass`) and emit typed C# classes and Python bindings.
4. **Async:** MI supports asynchronous operations with callbacks; map them to `Task` in C#.

## Open questions

- Whether Microsoft's own `Microsoft.Management.Infrastructure` .NET wrapper works under NativeAOT. If it does, this project becomes mostly the generator.
- Performance compared with `System.Management` and the PowerShell CIM cmdlets.
