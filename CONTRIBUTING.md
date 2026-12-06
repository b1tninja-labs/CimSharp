# Contributing to CimSharp

CimSharp is private and unpublished (`ROADMAP.md` D5). This file is the working agreement for whoever changes it, human
or agent. `AGENTS.md` has the same commands in short form and the invariants.

## Setup

Windows, the .NET 10 SDK (`global.json` sets the floor and rolls forward within 10.0.x feature bands; prerelease SDKs are
refused), and for the NativeAOT check the Visual Studio "Desktop development with C++" workload.

    git clone https://github.com/b1tninja-labs/CimSharp
    cd CimSharp
    dotnet build CimSharp.slnx

## Before you open a pull request

    dotnet build CimSharp.slnx                          # analyzers and the PublicAPI baseline are errors
    dotnet format CimSharp.slnx --verify-no-changes     # run `dotnet format CimSharp.slnx` to fix
    dotnet test CimSharp.slnx                           # real Mi.dll, read-only
    powershell -File scripts/publish-aot-check.ps1      # NativeAOT publish of samples/MiSmoke, then run it

CI runs the same four steps on `windows-latest` (`.github/workflows/ci.yml`).

## What a change contains

- **Public API.** Editing a public member makes RS0016/RS0017 fail the build until `PublicAPI.Unshipped.txt` says so.
  Accept the code fix and read the diff of that file as the API review.
- **Docs.** Public members have XML documentation (CS1591 is an error).
- **ROADMAP.** The row flips in the same commit as the code and only when the named test would fail if the behavior
  regressed. Break it once and watch it fail; record that.
- **Sources.** Any statement about `mi.h` or a protocol cites `docs/sources.md` or `docs/design.md`.
- **Dependencies.** Versions go in `Directory.Packages.props`, exact. A new package needs a reason in the commit message.
- **Scope.** Add something only when a real consumer needs it (`PLAN.md`). No namespace-specific code.

## Unsafe and interop code

Use the checklist in `docs/dotnet-practice.md` section 20: layout against the header, blittable signatures, calling
convention, who frees what, handle lifetime, callback threads, pinning, bounds on lengths from native memory, result
checks, and AOT cleanliness. Say in the commit message that the change touches `unsafe` code.

## Commits

Plain messages that say why. No AI attribution trailer. Use the `noreply` GitHub identity
(`git config user.email` must end in `users.noreply.github.com`); do not put a real email address in the repository.
