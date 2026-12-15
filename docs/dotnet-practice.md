# .NET practice for CimSharp

Written 2026-12-06. CimSharp is the first .NET project in a portfolio of Rust and Python projects, so this file records what a
modern .NET 10 library that must stay NativeAOT- and trim-safe looks like, what CimSharp does about each item, and which
decisions are the owner's. `AGENTS.md` carries the commands; this file carries the reasons.

Every external claim has a URL and was read on **2026-12-06** unless marked. Two kinds of mark:

- **(unverified)** I did not read a source for it; it is from memory or inferred, and should be re-checked before anyone
  builds on it.
- **(observed)** I ran it in this repository (SDK 10.0.403, Windows 11 10.0.26300) and saw the result.

`primarysource` has no .NET collections (it serves RFCs, Open Specifications and similar), so everything below comes from
Microsoft Learn, the `dotnet/*` repositories and the repositories of well-regarded libraries, fetched as raw files.

## Summary table

| # | Item | Decision for CimSharp | Done |
|---|---|---|---|
| 1 | `global.json` | Pin `10.0.100`, `rollForward: latestFeature`, `allowPrerelease: false` | applied |
| 2 | `Directory.Build.props` | One file at the root: TFM, nullable, analysis, CI-only determinism, repository metadata | applied |
| 3 | `Directory.Packages.props` | Central package management, exact versions, NuGetAudit on | applied |
| 4 | Analyzers and severity | `AnalysisLevel latest`, `AnalysisMode Recommended`, `EnforceCodeStyleInBuild`; suppress per folder in `.editorconfig` | applied |
| 5 | `TreatWarningsAsErrors` | On, everywhere, in `Directory.Build.props` (already was) | already |
| 6 | Nullable, `LangVersion` | `Nullable enable`, `LangVersion latest` | already |
| 7 | AOT and trimming | `IsAotCompatible` on the library, `PublishAot` on the sample, real publish in CI | partly applied |
| 8 | PublicApiAnalyzers | Keep; baseline in `PublicAPI.*.txt`; `require_api_files` | already + one line |
| 9 | XML docs, CS1591 | `GenerateDocumentationFile` on the library, CS1591 stays an error | already |
| 10 | SourceLink, determinism | SDK built-in SourceLink; `ContinuousIntegrationBuild` only under `GITHUB_ACTIONS` | applied |
| 11 | Package metadata | `IsPackable false` until the owner decides (D5, D6); no license expression yet | applied, rest open |
| 12 | Versioning | Not applied; recommendation MinVer when a package exists | open (owner) |
| 13 | Multi-targeting | `net10.0-windows` only | already |
| 14 | Tests | xunit v2 + SkippableFact now; xunit v3 later; no coverage gate yet | already, v3 open |
| 15 | Format gate | `dotnet format --verify-no-changes` | applied |
| 16 | LibraryImport and function pointers | `DisableRuntimeMarshalling`; the RS0041 suppression stays and is explained | applied |
| 17 | Dependabot | NuGet and github-actions, weekly | applied |
| 18 | CI | `windows-latest`, SHA-pinned actions, no secrets, AOT publish check | applied, never run on GitHub |
| 19 | SECURITY, CONTRIBUTING, AGENTS | Written for a private, unpublished library | applied |
| 20 | Interop review checklist | Below, and linked from `CONTRIBUTING.md` | applied |

## 1. `global.json`

- Microsoft's page: the `version` must be a full version (no wildcards); `rollForward` defaults to `patch` when a version
  is given; `latestFeature` "uses the highest installed feature band and patch level that matches the requested major and
  minor"; `allowPrerelease` defaults to `true` outside Visual Studio.
  <https://learn.microsoft.com/en-us/dotnet/core/tools/global-json> (2026-12-06)
- Npgsql: `11.0.100`, `latestFeature`, `allowPrerelease: false`.
  <https://raw.githubusercontent.com/npgsql/npgsql/main/global.json> (2026-12-06). CsWin32 pins `10.0.401` with `patch`
  and `allowPrerelease: false`. <https://raw.githubusercontent.com/microsoft/CsWin32/main/global.json> (2026-12-06).
  dotnet/runtime pins an alpha SDK with its own `.dotnet` folder and is not a model for a small library.
  <https://raw.githubusercontent.com/dotnet/runtime/main/global.json> (2026-12-06)
- Recommendation: keep `10.0.100` + `latestFeature` (any 10.0.x SDK at or above the floor works; CI installs from the
  file), and add `allowPrerelease: false`, because without it a machine with a preview SDK builds with the preview. The
  `disable` policy is for repositories with NuGet lock files; CimSharp has none.
- Status: **applied** (`allowPrerelease` added).

## 2. `Directory.Build.props` and `.targets`

- Everything shared lives in one `Directory.Build.props` at the root. Serilog, Npgsql, Polly, Dapper and CsWin32 all do
  this; Serilog's says its properties "are expected to be identical for all Serilog organization projects".
  <https://raw.githubusercontent.com/serilog/serilog/main/Directory.Build.props>,
  <https://raw.githubusercontent.com/npgsql/npgsql/main/Directory.Build.props>,
  <https://raw.githubusercontent.com/App-vNext/Polly/main/Directory.Build.props>,
  <https://raw.githubusercontent.com/DapperLib/Dapper/main/Directory.Build.props>,
  <https://raw.githubusercontent.com/microsoft/CsWin32/main/Directory.Build.props> (all 2026-12-06)
- Recommendation: props, not targets (CimSharp has no build logic to inject). Library-only settings
  (`IsAotCompatible`, `GenerateDocumentationFile`, `IsPackable`) stay in the library's own project file, because the test
  project and the sample must not inherit them. The sample's `PublishAot` and `InvariantGlobalization` stay in the sample.
- Status: **applied**.

## 3. Central package management

- `Directory.Packages.props` with `ManagePackageVersionsCentrally=true` and one `PackageVersion` per package; projects then
  write `PackageReference` without a version. The closest file to the project is the one evaluated.
  <https://raw.githubusercontent.com/NuGet/docs.microsoft.com-nuget/main/docs/consume-packages/Central-Package-Management.md>
  (2026-12-06). Npgsql, Polly and Dapper set it in their `Directory.Build.props`.
- What was wrong before: the test project used `17.*`, `2.*`, `3.*`, `1.*`. A floating version means two builds can test
  different code, and a CI cache keyed on project files serves stale packages. (This is hyperward's own open note in
  `docs/ci.md`: "a floating package version would be served stale from the cache".)
- Recommendation: exact versions in `Directory.Packages.props`, resolved to what the 50 tests last passed with
  (**observed**: Test.Sdk 17.14.2, xunit 2.9.3, runner 3.1.5, SkippableFact 1.5.85, PublicApiAnalyzers 5.6.0); Dependabot
  raises them. `NuGetAudit` stays on (it is the SDK default; **unverified** that a hit is an error under
  `TreatWarningsAsErrors`, which is the intent). No lock files: with one library and four dev packages they add a
  second place to update; they would also force `rollForward: disable`, per the `global.json` page above.
- Status: **applied**.

## 4. Analyzers, `AnalysisLevel`, `AnalysisMode`, style in the build

- Code analysis is on by default for net5.0+; the default mode enables few rules. `AnalysisMode` values:
  `None`, `Default`, `Minimum`, `Recommended`, `All`. `AnalysisLevel latest-Recommended` is the compound form. Style (`IDE`)
  rules do not run in command-line builds unless `EnforceCodeStyleInBuild` is `true` and each rule is given a severity in
  `.editorconfig`. <https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/overview> (2026-12-06)
- By default the rules follow the target framework; `AnalysisLevel` set to `latest` follows the SDK, and a number pins
  them. Npgsql and CsWin32 use `AnalysisLevel latest`; CsWin32 also sets `EnforceCodeStyleInBuild`.
  (same overview page; the two `Directory.Build.props` above)
- Recommendation: `AnalysisLevel latest` + `AnalysisMode Recommended` + `EnforceCodeStyleInBuild`. `latest` means a new SDK
  can add warnings, which `TreatWarningsAsErrors` turns into failures; `global.json` pins the floor and CI uses the
  file's SDK, so that happens when the file is edited, not by surprise. If it ever surprises, pin `AnalysisLevel` to `10.0`
  (the page says that locks the warning set).
- **Observed**: at `Recommended` the library produced 50 diagnostics, all in `Interop/Mi.cs` (CA1707 underscores in
  `MI_Session`, CA1720 `UInt8`/`String` in member names, CA1711 `MiFlags`); the tests added CA1707, CA1861 and CA1305. Those
  names mirror `mi.h`, so they are suppressed per folder in `.editorconfig` with the reason beside them. No source file
  was changed to satisfy an analyzer.
- Status: **applied**.

## 5. `TreatWarningsAsErrors` scope

- Serilog, Npgsql and Dapper set it for the whole repository. CimSharp already did.
- A caveat from the overview page: `CodeAnalysisTreatWarningsAsErrors=false` keeps CA warnings from becoming errors under
  `-warnaserror`; not used here, since the owner wants warnings to fail.
- Recommendation: keep it global. The cost is that an analyzer upgrade can break the build; the benefit is that nobody
  has to read a warning log. Status: **already**.

## 6. Nullable and `LangVersion`

- `Nullable enable`, `LangVersion latest` (Serilog, Npgsql; CsWin32 pins a number, Dapper pins 13). `latest` follows the
  SDK, which `global.json` already pins. Status: **already**. (Pinning a number is the alternative if a consumer's
  compiler is older; hyperward is `net10.0` so it is not a concern.)

## 7. AOT, trimming and the publish smoke check

- `IsAotCompatible=true` defaults `IsTrimmable`, `EnableTrimAnalyzer`, `EnableSingleFileAnalyzer` and `EnableAotAnalyzer` to
  true; target the latest TFM and at least net8.0; `VerifyReferenceAotCompatibility` (IL3058) is opt-in and noisy because
  `IsAotCompatible` assembly metadata only appeared in .NET 10.
  <https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/> (2026-12-06)
- The same page: on Windows NativeAOT needs Visual Studio's "Desktop development with C++" workload; `PublishAot` should
  be in the project file because it also turns on dynamic-code analysis during build; `dotnet publish -r <RID>`.
- Why a real publish is the check: the analyzers only look at the library's own IL. ILC runs over the whole program when
  the sample publishes, and it reports warnings the analyzer does not.
- Recommendation: the library keeps `IsAotCompatible`; `samples/MiSmoke` keeps `PublishAot`; CI runs
  `scripts/publish-aot-check.ps1`, which publishes `win-x64`, fails on any warning, runs the executable and requires it to
  print `NativeAOT: True`. `vswhere.exe` is not on the PATH by default; the script adds
  `%ProgramFiles(x86)%\Microsoft Visual Studio\Installer` (hyperward's `ci.yml` does the same, and says it was not
  observed on a hosted runner either).
- **Observed**: the script passed locally (publish with `-p:TreatWarningsAsErrors=true`, run, exit 0).
- Not done: a trim-only check for non-AOT consumers (`PublishTrimmed` + `TrimmerSingleWarn` on a framework-dependent
  sample). `IsAotCompatible` already enables the trim analyzer, and the only consumer is NativeAOT, so this is a row for
  when a trimmed consumer exists. Status: **partly applied**.

## 8. PublicApiAnalyzers baselines

- `Microsoft.CodeAnalysis.PublicApiAnalyzers`: `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` per project;
  RS0016 on undeclared public API; `dotnet_public_api_analyzer.require_api_files = true` makes missing files an error;
  RS0041 flags oblivious reference types and the page says to disable it only while annotating.
  <https://raw.githubusercontent.com/dotnet/roslyn-analyzers/main/src/PublicApiAnalyzers/PublicApiAnalyzers.Help.md> (2026-12-06)
- CimSharp: the package was already there (5.6.0, 243 symbols recorded as unshipped, `Shipped` empty). RS0041 is
  suppressed in the library csproj because the `LibraryImport` generator emits the public `Mi.ApplicationInitializeV1`
  stub without a nullable context, which cannot be annotated.
- Recommendation: add `require_api_files` (done), keep the baseline, move lines to `Shipped` only at the first package
  (`pkg.nuget`), and decide `api.interop-visibility` first, because making `Interop/` internal shrinks the baseline from
  243 symbols and the promise with it.
- Status: **already**, plus the one editorconfig line.

## 9. XML docs and CS1591

- `GenerateDocumentationFile` writes the XML next to the assembly and, with warnings as errors, turns CS1591 (missing XML
  comment on a public member) into a build error.
  <https://raw.githubusercontent.com/dotnet/docs/main/docs/core/project-sdk/msbuild-props.md> (2026-12-06). Serilog turns
  it on for every non-test project; Dapper for all.
- CimSharp builds with 0 warnings with it on, so the public surface is documented. Status: **already**. The sample and
  tests do not generate docs.

## 10. SourceLink, deterministic builds, `ContinuousIntegrationBuild`

- Since .NET 8 SourceLink for GitHub is part of the SDK and on by default; it sets `SourceRevisionId` so the commit lands
  in `InformationalVersion`. <https://raw.githubusercontent.com/dotnet/sourcelink/main/README.md> (2026-12-06)
- `ContinuousIntegrationBuild=true` is for CI only, because it enables `DeterministicSourcePaths`, which makes the debugger
  unable to find local sources. <https://raw.githubusercontent.com/dotnet/sourcelink/main/docs/README.md> and the
  MSBuild properties page above (2026-12-06). Polly and MessagePack-CSharp set it only when CI is detected
  (`CI`, `GITHUB_ACTIONS`); Dapper only for Release.
- Recommendation: `PublishRepositoryUrl`, `EmbedUntrackedSources`, `RepositoryUrl`/`RepositoryType` always;
  `ContinuousIntegrationBuild` only when `GITHUB_ACTIONS=true`. `Deterministic` is the SDK default. Symbol packages
  (`IncludeSymbols`, `snupkg`; Serilog, Npgsql, CsWin32) belong with the first package, not now.
- Status: **applied**.

## 11. Package metadata

- What mature libraries set in props: `PackageLicenseExpression` (Npgsql `PostgreSQL`, CsWin32 `MIT`, Dapper `Apache-2.0`,
  MessagePack `MIT`), `PackageProjectUrl`, `RepositoryUrl`, `PackageReadmeFile`, `PackageIcon`.
- **CimSharp has no `LICENSE` file**, so no license expression can be honest. That is an owner decision with the
  public/private decision (D5), not a scaffolding detail. `PackageId` is open too (D6: `CimSharp` versus the `NativeCim`
  name; the NuGet id was never checked).
- Recommendation: `IsPackable=false` on the library now, so `dotnet pack` cannot produce a package with an unchosen name;
  remove it, add the license, `PackageId`, `PackageReadmeFile` and `Description` in one commit when `pkg.nuget` is built.
  `EnablePackageValidation` (CsWin32 sets it) is worth adding then; it needs a baseline package to compare with.
- Status: **applied** (`IsPackable false`); the rest is **open (owner)**.

## 12. Versioning: MinVer, Nerdbank.GitVersioning, manual

- MinVer: no config file; the version is the latest SemVer tag, plus a height-suffixed pre-release for untagged commits;
  CI needs full tag history (`fetch-depth: 0`). <https://raw.githubusercontent.com/adamralph/minver/main/README.md>
  (2026-12-06)
- Nerdbank.GitVersioning (`version.json`, height from file history) is used by Dapper and CsWin32 (observed in their props:
  `PackageReference Include="Nerdbank.GitVersioning"` and `GitVersionBaseDirectory`). Npgsql sets `VersionPrefix` by hand.
- Recommendation (not applied): MinVer, tags like `v0.1.0`, `MinVerTagPrefix=v`, added together with the first package. It
  is the smaller thing and the tag is also the release record. Applying it now would stamp `0.0.0-alpha.0.N` on assemblies
  nobody consumes, and the CI checkout would need `fetch-depth: 0`. Unversioned until then is honest.
- Status: **open (owner)**: D8 below.

## 13. Multi-targeting

- Microsoft: target the latest TFM for analyzer quality, at least net8.0 for AOT analysis; multi-target only when
  consumers need earlier frameworks (AOT page above).
- CimSharp is `net10.0-windows` because `Mi.dll` is Windows-only and hyperward, the only consumer, is `net10.0-windows`.
  `net8.0-windows` would work technically (function pointers, `LibraryImport`) and would double the CI and test matrix.
- Recommendation: stay on one TFM until a consumer on net8 asks (admission rule). Status: **already**; revisit with
  `pkg.nuget`.

## 14. Tests: xunit v2 or v3, coverage, skipping with a reason

- xunit v3 test projects are executables, and v3 adds dynamic skipping (`Assert.SkipUnless`, `Skip`+`SkipWhen`) and
  Microsoft Testing Platform support. <https://raw.githubusercontent.com/xunit/xunit.net/main/site/docs/getting-started/v3/whats-new.md>
  (2026-12-06). .NET 10's `global.json` accepts `"test": {"runner": "Microsoft.Testing.Platform"}` (global.json page).
- CimSharp uses xunit 2.9.3 with `Xunit.SkippableFact`: `Skip.If(cond, reason)` shows the reason in the test log, which is
  the visible-skip requirement (`MiSubscribeTests` uses it).
- Recommendation: stay on v2 now. The migration changes the project to an `Exe`, the skip API and the runner, which is a
  change to every test file's attribute and the CI command, for no obligation. Take it with the next test-heavy milestone
  (M2/M3), then drop `Xunit.SkippableFact`. No coverage gate yet: the rows' bar is a named test that fails when the
  behaviour is broken (`test.mutation`), which line coverage does not measure. Add `coverlet.collector` only to report.
- Status: **already**; v3 **open** (low priority).

## 15. The format gate

- `dotnet format --verify-no-changes` "terminates with a non zero exit code if any files would have been formatted"; it
  reads `.editorconfig`, and runs whitespace, style and analyzers subcommands.
  <https://raw.githubusercontent.com/dotnet/docs/main/docs/core/tools/dotnet-format.md> (2026-12-06). The page warns that
  it may restore, compile and run analyzers, so only run it on trusted code.
- **Observed**: before this change `dotnet format --verify-no-changes` exited 0 with no `.editorconfig`; after, a
  deliberately mis-indented line made it exit 2 (`WHITESPACE`). The trailing-whitespace setting is **not** enforced by it
  (**observed**: an appended line with trailing spaces passed), so the `.editorconfig` states it as a convention only.
- Line endings: the working tree on Windows is CRLF with `core.autocrlf=true` and the index is LF; setting
  `end_of_line` in `.editorconfig` would make the gate fail on every Windows checkout, so it is left unset and
  `.gitattributes` has `* text=auto`.
- Status: **applied**.

## 16. Warnings policy for `LibraryImport` and function pointers

- `LibraryImport` generates marshalling at compile time; `DllImportAttribute.CallingConvention` becomes
  `UnmanagedCallConv`; analyzers SYSLIB1050-1069 help. <https://raw.githubusercontent.com/dotnet/docs/main/docs/standard/native-interop/pinvoke-source-generation.md> (2026-12-06)
- `CA1420`: using features that require runtime marshalling when it is disabled fails at runtime, so the analyzer exists
  to turn it into a build warning (rule table on the overview page above).
- CimSharp's calls go through `delegate* unmanaged[Stdcall]` tables with blittable arguments plus one exported entry
  point. Recommendation applied: `[assembly: DisableRuntimeMarshalling]` (via `AssemblyAttribute` in the csproj). **Observed**:
  50/50 tests pass with it, and the NativeAOT sample runs.
- Suppress nothing broadly. The one `NoWarn` (RS0041) is explained at its line; each other suppression is a per-folder
  `.editorconfig` entry with a comment. A new `#pragma warning disable` needs a comment saying what is true that makes the
  warning wrong.
- Status: **applied**.

## 17. Dependabot (and Renovate)

- Dependabot `nuget` and `github-actions` ecosystems, weekly. **(unverified)** I could not fetch GitHub's ecosystem
  reference; it is from memory that the `nuget` ecosystem understands `Directory.Packages.props`, and that it updates
  SHA-pinned actions together with the trailing version comment. Check the first Dependabot PRs.
- Renovate is the alternative; it needs an app or token, so it is not chosen. Status: **applied**.

## 18. CI

- GitHub: pin actions to a full-length commit SHA; the page also says a workflow lockfile is the stronger option where
  available. <https://raw.githubusercontent.com/github/docs/main/content/actions/reference/security/secure-use.md>
  (2026-12-06). hyperward's `docs/ci.md` is the in-house convention: SHA plus a `# vX.Y.Z` comment,
  `permissions: contents: read`, `persist-credentials: false`, `concurrency`, `global-json-file`.
- The three SHAs used are hyperward's; each was re-resolved through `gh api repos/<owner>/<repo>/git/ref/tags/<tag>` on
  2026-12-06: `actions/checkout` v7.0.1 `3d3c42e...`, `actions/setup-dotnet` v6.1.0 `0f4a354...`, `actions/cache` v6.1.0
  `55cc834...` (**observed**).
- `windows-latest` moves to new images; hyperward notes pinning `windows-2025` as the alternative. Not pinned here;
  the SDK comes from `global.json`, so only the C++ toolchain moves.
- **Never run on GitHub.** The workflow was parsed (`yaml.safe_load`) and its steps were run locally in the same order.
  Unknown until the first run: whether the hosted image has the C++ workload and `vswhere`, and whether all the tests pass
  as the runner user (one needs event-subscription rights and skips with a reason if it lacks them; the Hyper-V one
  skips when the namespace is inaccessible).
- The job triggers on pull requests and pushes to `main` only, so pushing the `scaffold` branch spends no minutes.
- Status: **applied**, **unobserved**.

## 19. SECURITY.md, CONTRIBUTING.md, AGENTS.md

- The repository is private and unpublished, so `SECURITY.md` says what is true: no supported releases, report to the
  owner privately; it names GitHub private vulnerability reporting as the channel to enable if the repository goes public
  (no email address is written anywhere). `CONTRIBUTING.md` is the build/test/format/AOT commands and the review
  checklist. `AGENTS.md` follows `bootkit/AGENTS.md` (commands, invariants) and the workspace's rules.
- hyperward has no `AGENTS.md`, no `.editorconfig`, no `Directory.Packages.props` and no analyzer settings (**observed** at
  `D:\code\hyperward`, 2026-12-06); its `Directory.Build.props` is the same six properties CimSharp had. Its useful
  precedents are `ci.yml` and `docs/ci.md`. It was not changed.
- Status: **applied**.

## 20. `unsafe` and interop review checklist (P/Invoke and function pointers)

Use it on every change under `src/NativeCim/Interop/`, every `delegate* unmanaged` call and every `fixed`/`stackalloc`.
It is distilled from the docs cited above and from what `MiSubscription` needed; it is not an external standard.

1. **Layout.** Every struct that crosses the boundary has `[StructLayout(LayoutKind.Sequential)]` (or explicit) and a test
   asserting `sizeof` and field offsets against the numbers taken from `mi.h` (`MiApplicationTests.StructLayout_MatchesMiH`).
   Padding is the header's, not the compiler's guess. Cite the header line in `docs/design.md`.
2. **Blittable only.** No `bool`, `char`, `string`, arrays or delegates in a signature that crosses the boundary; use
   `byte`, `ushort`, pointers and `nint`. With `DisableRuntimeMarshalling` the compiler enforces part of this.
3. **Calling convention.** Function-pointer types spell the convention (`delegate* unmanaged[Stdcall]`); a missing one
   is a crash on x86 only. A callback handed to native code is `[UnmanagedCallersOnly]` or a `delegate* unmanaged`, never
   a managed delegate marshalled implicitly.
4. **Ownership.** For every pointer, say in a comment who allocates, who frees and with which function. Never free
   memory MI owns; never let MI keep a pointer into a managed buffer after the call returns (copy, or pin for the
   call's duration only).
5. **Lifetime of handles.** A handle's wrapper is `IDisposable`, idempotent, thread-safe against double dispose, and
   throws `ObjectDisposedException` instead of passing a freed pointer. No finalizer that calls into native code
   after the DLL might be unloaded.
6. **Callbacks and threads.** A native callback runs on a thread you do not own: it must not throw, must not block, must
   not take a lock the caller of `Dispose` holds. State a rule for "final callback seen" before freeing context
   (`subscribe.dispose`).
7. **Pinning.** `fixed` scopes are as short as the native call; a `GCHandle` that outlives a call is freed on every path
   including the error path, and the leak-on-timeout case is explicit (`subscribe.timeout-leak`).
8. **Size and bounds.** Every length from native memory is validated before it indexes or allocates; a reported size is
   data from outside, not a fact (`decode.numeric-arrays`: "absurd size yields an empty array").
9. **Results.** Every `MI_Result` is checked; failure becomes `MiException`, never an empty value.
10. **Trim/AOT.** No reflection over the interop types; no `Marshal.GetFunctionPointerForDelegate` on a delegate
    that can be collected; the `scripts/publish-aot-check.ps1` run is clean.
11. **Tests.** A test that exercises the real `Mi.dll` read-only, and a test of the failure path with a fake table when the
    real one cannot fail on demand. A claim "not verified against a provider" stays in the row until it is.
12. **Review.** `unsafe` additions are named in the commit message; the diff is read for the 11 points above, not just run.

## What did not work, and what was learned

- Floating package versions (`17.*`) were in place from the scaffold; fixed by item 3.
- The scaffold's `Directory.Build.props` was copied from hyperward and carried no analysis setting at all, so
  `TreatWarningsAsErrors` guarded only the compiler's own warnings. Item 4 makes it guard the analyzers.
- `dotnet format --verify-no-changes` was in the owner's gate list but could not fail, because there was no
  `.editorconfig`. A gate that cannot fail is the failure mode the workspace rules describe; the check now fails on a
  mis-indented line (**observed**).
- The ROADMAP rows `ci.windows` and `aot.publish-check` are `[open]` and name a test file that would shell out to a
  one-minute publish. A script plus a CI step is the better gate; the rows are updated to say so rather than to claim a
  test exists.

## Decisions that are the owner's

| Id | Decision | Recommendation | Why it matters |
|---|---|---|---|
| D5 | Going public, and when | not before D6, the license and the first CI run | the README's WmiLight sentence and `SECURITY.md` read differently in public |
| D6 | Package id and namespace (`CimSharp` vs `NativeCim`) | keep `NativeCim` until `pkg.nuget`; check the NuGet id first | renaming after the first package is a breaking change |
| D8 | Versioning scheme | MinVer with `v` tags | needs full tag history in CI, and tags become the release record |
| D9 | License | owner's; none is chosen | no license expression is honest without it; hyperward's license is not assumed |
| D10 | Multi-targeting (`net8.0-windows` too) | no, until a consumer needs it | doubles the matrix |
| D11 | xunit v3 | with M2/M3 | changes every test project attribute and the runner |
