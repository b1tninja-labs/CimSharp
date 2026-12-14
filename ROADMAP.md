# CimSharp roadmap: the obligation matrix and the open decisions

Written 2026-12-06. `CimSharp` (formerly `nativecim`) is a .NET library: a NativeAOT-compatible typed WMI/CIM client on the
Management Infrastructure C API in `Mi.dll`. `PLAN.md` holds the scope and boundaries; `docs/sources.md` holds every source
with its status. Rows are `Status | Obligation | Anchor | Test`, the grammar `projecthub sync` reads; the row id leads the
Obligation cell and the milestone closes it.

Status:

- `[open]` not built, or a decision with nothing to build yet.
- `[part]` built, but the row's own bar is not met; the row says what is missing.
- `[ok]` the named test exists in `tests/NativeCim.Tests` and passed (57-test run of 2026-12-12) against the real
  `Mi.dll` (10.0.26100.1, read-only). The mutation check (the Rust projects' bar of "shown to fail
  under a one-line mutation") is row `test.mutation`.

Test cells are `file::method` in the xUnit project (`tests/NativeCim.Tests/`). One test is named per row; a row may be
covered by more. Anchors cite sources as listed in `docs/sources.md`. `mi.h` is a local Windows SDK header that no
primarysource collection serves; claims anchored to it were verified against that file when the code was written
(`docs/design.md`).

## Milestones

| Milestone | Ends with | Rows |
|---|---|---|
| M0 | Sources found and listed; this matrix; the project registered | `src.mih-pin`, `src.learn-mi`, `src.dmtf` |
| M1 | Build gates that keep the library honest: public API baseline, AOT and trim cleanliness, CI | `api.baseline`, `aot.compatible`, `aot.publish-check`, `ci.windows`, `test.mutation` |
| M2 | Error mapping and a smaller public surface | `errors.mapping`, `api.interop-visibility`, `invoke.instance` |
| M3 | Asynchronous operations and subscription delivery options | `async.surface`, `subscribe.delivery-options` |
| M4 | Decisions that need the owner | `gen.bindings`, `py.binding`, `pkg.nuget` |

## Obligations

| Status | Obligation | Anchor | Test |
|---|---|---|---|
| [ok] | `app.init`: initialize and close the MI client API (`MI_Application_InitializeV1`, flags 0, `Close` through the function table), idempotent close (M1) | `mi.h` lines 6557-6562, 6715-6722, 6737-6748 (`docs/design.md`) | `tests/NativeCim.Tests/MiApplicationTests.cs::InitializeAndClose_Succeed` |
| [ok] | `session.query`: a session on a namespace and a synchronous WQL query returning managed snapshots; `Win32_OperatingSystem` in `root/cimv2` returns one instance (M1) | `mi.h` `MI_SessionFT.QueryInstances`; WQL as MS-WMI 2.2.1 | `tests/NativeCim.Tests/MiSessionTests.cs::QueryInstances_Win32OperatingSystem_ReturnsOneInstance` |
| [ok] | `session.query.error`: a query on a class that does not exist throws `MiException` carrying the MI result, never returns empty (M1) | `mi.h` `MI_Result`; MS-WMI 2.2.3, 2.2.11 (HRESULT-based status) | `tests/NativeCim.Tests/MiSessionTests.cs::QueryInstances_BadClass_ThrowsMiException` |
| [ok] | `decode.numeric-arrays`: every numeric, boolean, char16 and datetime array decodes to its CLR type; null data or an absurd size yields an empty array, not a fault (M1) | `mi.h` `MI_*A` layouts (`docs/design.md`) | `tests/NativeCim.Tests/CimDecoderTests.cs::NumericArrays_DecodeToTheirClrTypes` |
| [ok] | `decode.uint8-array`: a `uint8[]` property decodes to `byte[]`, reading only the reported length (M1) | `mi.h` `MI_Uint8A` | `tests/NativeCim.Tests/CimDecoderTests.cs::UInt8Array_ReadsOnlyTheReportedLength` |
| [ok] | `decode.datetime`: a CIM datetime decodes to a timestamp or an interval, in arrays with the 36-byte stride; a scalar datetime still decodes (M1) | `mi.h` `MI_Datetime` union; DMTF DSP0004 datetime form (not in any corpus, `src.dmtf`); MS-WMIO 2.3.1 | `tests/NativeCim.Tests/CimDecoderTests.cs::DateTimeArray_DecodesTimestampsAndIntervals_WithA36ByteStride` |
| [ok] | `instance.build`: create an instance or parameter set (`NewInstance`) and add scalar properties; a snapshot round trips them (M1) | `mi.h` `MI_ApplicationFT.NewInstance`, `MI_InstanceFT.AddElement` | `tests/NativeCim.Tests/MiInstanceTests.cs::NewInstance_AddString_SnapshotRoundTrips` |
| [ok] | `instance.set`: replace an existing element (`SetUInt8Array`, `SetString`) (M1) | `mi.h` `MI_InstanceFT.SetElement` | `tests/NativeCim.Tests/MiInstanceTests.cs::SetUInt8Array_ReplacesAnExistingElement` |
| [ok] | `instance.arrays`: add string, `uint32[]` and `uint8[]` array parameters; the buffer is copied, so the caller may free it (M1) | `mi.h` `MI_StringA`, `MI_Uint32A`, `MI_Uint8A` | `tests/NativeCim.Tests/MiInstanceTests.cs::AddUInt8Array_SnapshotRoundTrips_AndCopiesTheBuffer` |
| [ok] | `instance.reference-array`: a reference-array parameter (`AddReferenceArray`, `MI_ReferenceA` = `{ MI_Instance** data; MI_Uint32 size; }`) round trips and copies its targets; **not verified** against a provider that accepts it (M1) | `mi.h` line 900 (`docs/design.md`) | `tests/NativeCim.Tests/MiInstanceTests.cs::AddReferenceArray_SnapshotRoundTrips_AndCopiesTargets` |
| [ok] | `instance.embedded`: an embedded instance and an array of them as method inputs (`AddInstance`, `AddInstanceArray`); `AddElement` deep-copies, so the source may be disposed at once; **not verified** against the HGS provider (M1) | `mi.h` `MI_INSTANCE`, `MI_INSTANCEA` | `tests/NativeCim.Tests/MiInstanceTests.cs::AddInstanceArray_ParameterSetDisposalLeavesTheSourceUsable` |
| [ok] | `cimxml.serialize`: `ToCimXml` serializes an instance with the `MI_XML` serializer reached through the `mi_clientFT_V1` data export; Hyper-V wants embedded instances as CIM-XML strings (M1) | `mi.h` line 6682 (`docs/design.md`); DMTF DSP0201 (not in any corpus, `src.dmtf`) | `tests/NativeCim.Tests/MiInstanceTests.cs::ToCimXml_ProducesInstanceElement` |
| [ok] | `invoke.static`: call a class (static) method with a null target instance and a class name; the output parameters come back as a snapshot (M1) | `mi.h` `MI_SessionFT.Invoke` (className honoured only without an instance) | `tests/NativeCim.Tests/MiSessionTests.cs::InvokeStatic_StdRegProvGetStringValue_ReadsAProductName` |
| [ok] | `invoke.instance`: `Invoke` on an instance target is built, but **only its argument validation is tested here**; a read-only instance method against the real provider is the missing test (M2) **Done 2026-12-12**: `Win32_Process.GetOwner` and `GetOwnerSid` on the test process's own instance name the current user (read-only, unelevated) | `mi.h` `MI_SessionFT.Invoke`; MS-WMI 3.2.4.2.5 (ExecMethod) | `tests/NativeCim.Tests/MiSessionTests.cs::Invoke_Win32ProcessGetOwner_OnTheCurrentProcess_ReturnsTheCurrentUser` |
| [ok] | `subscribe.deliver`: `Subscribe` with a WQL event query delivers an indication whose `TargetInstance` is a snapshot of the created process; `Dispose` is clean (M1) | `mi.h` `MI_SessionFT.Subscribe`, `MI_OperationCallbacks.indicationResult`; MS-WMI 2.2.1.2 (event query, WITHIN) | `tests/NativeCim.Tests/MiSubscribeTests.cs::Subscribe_ProcessCreation_DeliversSnapshotAndDisposeIsClean` |
| [ok] | `subscribe.queue`: handlers run on one dedicated thread in order from a bounded queue; a slow handler makes newer indications drop and be counted, and never blocks the MI thread (M1) | `docs/design.md` plan item 3 | `tests/NativeCim.Tests/MiSubscriptionCoreTests.cs::SlowHandler_DropsNewestAndNeverBlocksTheNativeThread` |
| [ok] | `subscribe.dispose`: `Dispose` cancels, waits for the final callback (`moreResults == false`), and only then frees the operation, callbacks struct and `GCHandle`; called from inside a handler it does not deadlock (M1) | `mi.h` `MI_Operation_Cancel`; `docs/design.md` plan item 3 | `tests/NativeCim.Tests/MiSubscriptionCoreTests.cs::Dispose_CancelsThenWaitsForFinalCallbackThenReleases` |
| [ok] | `subscribe.timeout-leak`: if the final callback never arrives within `CancelTimeout`, the native context is leaked on purpose and flagged `Leaked`, never freed under a live callback (M1) | `docs/design.md` plan item 3 | `tests/NativeCim.Tests/MiSubscriptionCoreTests.cs::Dispose_TimesOutWithoutFinalCallback_LeaksInsteadOfFreeing` |
| [ok] | `subscribe.errors`: a final result we did not cause is passed to `onError` as `MiException` and completes `Completed`; our own cancel is not reported; a handler exception is reported and the subscription continues (M1) | `docs/design.md` plan item 3 | `tests/NativeCim.Tests/MiSubscriptionCoreTests.cs::FinalErrorCausedByOurOwnCancel_IsNotReported` |
| [ok] | `subscribe.session-dispose`: disposing a session disposes its live subscriptions (M1) | `docs/design.md` plan item 3 | `tests/NativeCim.Tests/MiSubscribeTests.cs::Session_Dispose_StopsLiveSubscriptions` |
| [part] | `api.baseline`: `Microsoft.CodeAnalysis.PublicApiAnalyzers` 5.6.0 fails the build when the public API changes without `PublicAPI.Unshipped.txt`; built 2026-12-06 with 243 symbols, and **nothing is shipped yet**, so `PublicAPI.Shipped.txt` is empty; the gate is the build itself, with no test cell; CI now runs the build (M1) | Roslyn PublicApiAnalyzers (web, `docs/sources.md`) | none: gate is the build (RS0016, RS0017 are errors under `TreatWarningsAsErrors`) |
| [part] | `aot.compatible`: `IsAotCompatible` is true on the library and `dotnet build` reports 0 warnings; `samples/MiSmoke` published with NativeAOT on 2026-12-06 with no warnings and ran; the library has no trimming test of its own (M1) | .NET trimming and AOT warnings (web, `docs/sources.md`) | none: gate is the build; `aot.publish-check` is the test |
| [part] | `aot.publish-check`: CI publishes `samples/MiSmoke` with NativeAOT (`vswhere` on the PATH) and runs it, failing on any IL or AOT warning; built as `scripts/publish-aot-check.ps1`, which also requires `NativeAOT: True` and passed locally on 2026-12-06, and **ran green on GitHub on 2026-12-06** (run 47686702557); `[part]` only because an `[ok]` row needs a named test (M1) | `README.md` build notes; `docs/dotnet-practice.md` section 7 | none: gate is the script (a test that shells out to a one-minute publish was the original plan and is not worth its cost) |
| [part] | `ci.windows`: GitHub Actions on `windows-latest` runs `dotnet build` and `dotnet test` against the real `Mi.dll` (read-only tests only; Hyper-V tests skip when inaccessible), and the publish check; **written as `.github/workflows/ci.yml` (restore, build, `dotnet format --verify-no-changes`, test, AOT check; SHA-pinned actions, no secrets) and **ran green on GitHub on 2026-12-06** (run 47686702557: build, format, test, AOT check); the tests added on 2026-12-12 have not run there, and three of them need the runner's WMI to attach an extended error; `[part]` only because an `[ok]` row needs a named test (M1) | GitHub Actions workflow syntax (web); `docs/dotnet-practice.md` section 18 | none: a workflow file |
| [part] | `test.mutation`: show each `[ok]` row's test fails when the behaviour is broken once, and record the date per row, as the Rust projects do (M1) **Done for the 19 rows that were `[ok]` on 2026-12-06 (mutation-checked 2026-12-12: each named test fails under its main mutation)**. **Later on 2026-12-12** the three subscribe tests that returned early became skips on `AccessDenied` only, `subscribe.session-dispose` now fails by assertion, and the named tests catch their own clauses. **On 2026-12-13** the `cmd.exe` match and the failed `GetInstance` path were closed and the nine remaining rows were mutated (the `MI_FLAG_BORROW` mutation of `instance.reference-array` fails only by a test host crash). **On 2026-12-14** the subscribe tests got bounded disposes and the new-session failure path got a test (through a substituted function table); still `[part]` because the no-report-after-own-cancel clause of `subscribe.errors` has no deterministic test, the native frees are seen only as cleared pointers, the `Initialize` failure path of `errors.mapping` is untested, and a `Subscribe` or query call that itself blocked would be caught only by `--blame-hang-timeout` | the legend above | none: per row, in this file |
| [ok] | `errors.mapping`: every `MI_Result` code the header defines has a named `MiResult` member and a message, and `MiException` carries the extended-error instance when MI returns one; done 2026-12-12: all 27 defined values are named, `MiException.ExtendedError` is a managed snapshot on the paths that already receive one, and the exception message carries the code's name and number (there is no per-code description at run time); initialize and new-session failures are not tested end to end (M2) | `mi.h` `MI_Result` enumeration; MS-WMI 2.2.3 and MS-ERREF 2.1 (HRESULT) | `tests/NativeCim.Tests/MiResultTests.cs::EveryHeaderResultCodeIsNamed` |
| [ok] | `operation.close-on-failure`: an exception thrown while `MiSession.Drain` is reading results must reach the caller; observed on 2026-12-13 under mutation, closing the operation then blocks forever (throwing in the per-instance callback during the Hyper-V query, and skipping `Drain`); a failed `Clone` or a throwing snapshot would be realistic triggers, neither reproduced **Fixed 2026-12-13**: the operation is cancelled and read to its final result before the close; the test failed before the fix (M2) | `MiSession.Drain`; `msdocs:nf-mi_operation_close§remarks`, `msdocs:nf-mi_operation_cancel§remarks` | `tests/NativeCim.Tests/MiSessionTests.cs::Query_CallbackThrowsWithResultsPending_ThrowsInsteadOfHanging` |
| [ok] | `subscribe.late-release`: a subscription whose `Dispose` timed out must not leave its operation open, or closing the session blocks forever; **found and fixed 2026-12-14** by releasing on the late final callback, with four smaller fixes (options that made `Dispose` or `Subscribe` fail, a disposed `AddReference` target, out-of-range datetimes) (M3) | `MiSubscription`; `msdocs:mi-guide-native-query` | `tests/NativeCim.Tests/MiLifetimeTests.cs::Session_Dispose_AfterASubscriptionGaveUpWaiting_DoesNotBlock` |
| [open] | `api.interop-visibility`: `Interop/` (`Mi`, the `MI_*` structs, the function tables) is **public** today, so every raw struct is API the baseline now records; decide whether it becomes internal, which shrinks `PublicAPI.Unshipped.txt` and the promise, and breaks nobody here but hyperward's in-tree copy (M2) | `PublicAPI.Unshipped.txt`; owner decision D3 | none yet |
| [open] | `async.surface`: MI operations are asynchronous with callbacks; decide whether to map them to `Task`/`IAsyncEnumerable` or stay synchronous plus `Subscribe`, per the admission rule (a consumer must ask) (M3) | `mi.h` `MI_OperationCallbacks`; `docs/design.md` plan item 4; owner decision D1 | none yet |
| [open] | `subscribe.delivery-options`: `MI_SubscriptionDeliveryOptions` is not bound; the default delivery is used. Bind it only when a consumer needs a non-default delivery (M3) | `mi.h` `MI_SubscriptionDeliveryOptions`; admission rule | none yet |
| [open] | `gen.bindings`: a typed C# (and Python) binding generator reading class definitions (`MI_SessionFT.GetClass`) as a **separate optional package**; a decision row, not a promise (M4) | `docs/design.md` plan item 3; `PLAN.md` boundaries; owner decision D2 | none yet |
| [open] | `py.binding`: the MI API is a C API, so `ctypes` over `Mi.dll` can drive it; decide whether CimSharp ships a Python story at all, or only documents the route (M4) | `README.md` "Why it exists"; owner decision D4 | none yet |
| [open] | `pkg.nuget`: publish a package; **depends on the repository being public and on a package id check**, both owner decisions, and moves `PublicAPI.Unshipped.txt` into `Shipped` (M4) | owner decisions D5, D6 | none yet |
| [part] | `src.mih-pin`: record `mi.h`'s version and sha256 in `docs/sources.md` (done 2026-12-06: Windows SDK 10.0.26100.0, 322,647 bytes) and re-check each header line number in `docs/design.md` against it (M0) **Done 2026-12-12**: hash verified and line numbers checked; `[part]` only because an `[ok]` row needs a named test | `docs/sources.md` "Windows SDK header" | none: a document |
| [part] | `src.learn-mi`: the Management Infrastructure reference pages on Microsoft Learn are not in any primarysource collection; ask for them (`msdocs` has a fixed catalogue and a Learn-markdown fetcher) (M0) **Done 2026-12-12**: `msdocs` now serves the MI reference (`docs/sources.md`); `[part]` only because an `[ok]` row needs a named test | `docs/sources.md` "Gaps" | none: a document |
| [open] | `src.dmtf`: DMTF DSP0004, DSP0200, DSP0201 and DSP0207 are not in any primarysource collection; no row here anchors to wording from them until they are (M0) | `docs/sources.md` "Gaps" | none: a document |

## Owner decisions

- **D1, asynchronous surface.** `async.surface`: map MI's asynchronous operations to `Task`, or keep synchronous calls
  plus `Subscribe`. The admission rule says to wait for a consumer; hyperward has not asked.
- **D2, binding generator.** `gen.bindings`: build it at all, and whether in this repository as a second package or in its
  own repository. The README says planned; the admission rule says a generator with no consumer is the bloat to avoid.
- **D3, interop visibility.** `api.interop-visibility`: make the raw `Interop/` surface internal before the first
  package, or keep it public for callers who want the raw tables.
- **D4, Python.** `py.binding`: a documented `ctypes` route, a generated binding, or nothing.
- **D5, going public.** The repository is private. Not authorised. `pkg.nuget` and the README's WmiLight sentence both
  read differently in public. GitHub reports the repository
  as public on 2026-12-12, so the first sentences here are out of date; the owner has not recorded the decision in this file.
- **D6, package id and namespace.** `CimSharp` versus the `NativeCim` namespace and assembly name; check the NuGet id
  before choosing, because renaming after the first package is a breaking change.
- **D7, registration.** `projecthub` lists hand-owned projects in `HAND_OWNED` (`projecthub/src/projecthub/db/parser.py`);
  CimSharp is not in it, and the projecthub checkout was on another branch with uncommitted edits when this file was
  written, so the registration is left to the owner or the projecthub session. 2026-12-06: the `dotnet-support` branch of projecthub
  (not merged, not pushed) lists CimSharp in a new `DOTNET_OWNED` list (not `HAND_OWNED`: the language, not the table, picks the issue text) and gives .NET projects their own issue text and `shells verify --dotnet`; see `docs/dotnet-practice.md`.
- **D8, versioning.** MinVer (git tags, `v` prefix) is recommended in `docs/dotnet-practice.md` section 12 and not applied, because
  nothing is published; choose it, Nerdbank.GitVersioning or a manual `VersionPrefix` with `pkg.nuget`.
- **D9, license.** The repository has no `LICENSE` file, so no package license expression can be written. Choose one before `pkg.nuget`.
- **D10, multi-targeting.** The library is `net10.0-windows` only; add `net8.0-windows` only when a consumer needs it.
- **D11, xunit v3.** The tests are xunit v2 with `Xunit.SkippableFact`; v3 has built-in dynamic skip and an Exe test project.
  Take it with M2/M3, not before.
