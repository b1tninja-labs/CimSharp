# Instructions for coding agents

`CimSharp` is a .NET 10 library: a NativeAOT-compatible, typed WMI/CIM client on the Management Infrastructure C API in
`Mi.dll` (function-pointer tables, no COM, no `System.Management`). `PLAN.md` is the scope and the admission rule,
`ROADMAP.md` the obligation matrix and the open owner decisions, `docs/sources.md` the sources and what is unverified,
`docs/design.md` what was checked against `mi.h`, and `docs/dotnet-practice.md` why the build is set up as it is.

## Commands

Run these from this directory (the repository root); all four must pass before a change is done. They need Windows and
the .NET 10 SDK (`global.json` pins the floor).

    dotnet build CimSharp.slnx
    dotnet format CimSharp.slnx --verify-no-changes
    dotnet test CimSharp.slnx
    powershell -File scripts/publish-aot-check.ps1

The last one publishes `samples/MiSmoke` with NativeAOT, fails on any warning and runs the result. It needs the Visual
Studio C++ tools; the script puts the Visual Studio Installer folder (for `vswhere.exe`) on the PATH itself.
The tests call the real `Mi.dll`, read-only; a test that cannot run on this machine skips with a reason
(`Skip.If(..., reason)`), and a skip is not a pass.

## Invariants

- `TreatWarningsAsErrors` is on and analysis runs at `AnalysisMode Recommended`. Do not lower either to make something
  compile. A suppression is a per-folder entry in `.editorconfig` or a `NoWarn` with a comment at its line saying what is
  true that makes the warning wrong.
- Never run `dotnet format` (without `--verify-no-changes`) from `D:\code`, and never without naming `CimSharp.slnx`:
  it rewrites whatever it can reach. Change into this directory first.
- Package versions live in `Directory.Packages.props`, exact. No `*`, no `[1.0, )`, no `Version=` on a `PackageReference`.
  Say why in the commit message when a package is added.
- The public API is a baseline: any change to a public member updates `src/NativeCim/PublicAPI.Unshipped.txt` in the same
  commit. Nothing moves to `PublicAPI.Shipped.txt` before the first package (`pkg.nuget`).
- The C# namespace and assembly stay `NativeCim` (decision of 2026-12-06, `PLAN.md`); do not rename them, and do not edit
  hyperward's in-tree copy.
- `IsPackable` is `false` on the library; do not run `dotnet pack` or `dotnet nuget push`.
- Interop code (`src/NativeCim/Interop/`, every `delegate* unmanaged` call, `fixed`, `stackalloc`) follows the checklist
  in `docs/dotnet-practice.md` section 20. A layout claim cites the `mi.h` line and has a size/offset test.
- `Interop/` mirrors the header: its C names (`MI_Session`, `UInt8`) are the contract, so naming analyzers are off there
  and nowhere else.
- No Hyper-V (or any other namespace) specific code here; add a feature only when a real consumer needs it (`PLAN.md`).
- No claim about `mi.h`, a struct layout or a provider's behavior from memory: cite it in `docs/sources.md` or
  `docs/design.md` in the same change, and say "not verified" when it is not.
- Rows are `Status | Obligation | Anchor | Test` in `ROADMAP.md`; the Test cell is `file::method` in
  `tests/NativeCim.Tests`. A row is `[ok]` only when that test exists and would fail if the behavior regressed. The
  projecthub evidence checker reads Python tests only, so it does not see these: say so in the issue, do not invent a
  Python test.
- Write scratch output outside the repository; `git add -A` will commit it.
- Commit messages carry no AI attribution trailer. Check `git config user.email` ends in `users.noreply.github.com`
  before committing, and never override the identity.
- Do not push, change the repository's visibility or publish anything without the owner's word in chat. The repository
  is private and stays private until the owner says otherwise (`ROADMAP.md` D5).
- GitHub Actions are pinned to a full commit SHA with the release in a comment (see `docs/ci.md` in hyperward for the
  convention); do not add a workflow that needs a secret.
