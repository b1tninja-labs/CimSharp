# CimSharp

A NativeAOT-compatible, typed WMI/CIM client for .NET, built on Windows' Management Infrastructure (MI) C API in `Mi.dll`, plus (planned) a generator that turns WMI class definitions into typed C# and Python bindings.

**Status: early, private, not published.** Sessions, synchronous WQL queries, method calls (instance and static), instance building and CIM-XML serialization, embedded instances, arrays, and indication subscriptions are built and tested against the real `Mi.dll`. Asynchronous operations, a class-definition reader and the binding generator are not. See `ROADMAP.md` for the obligations and `docs/sources.md` for what the code is checked against.

## Why it exists

- .NET's `System.Management` relies on built-in COM interop, which NativeAOT doesn't support ([dotnet/runtime#61960](https://github.com/dotnet/runtime/issues/61960), milestone "Future").
- WMI's COM interfaces (`IWbemServices` and friends) can be bound with source-generated COM, but every value is a VARIANT or SAFEARRAY to marshal by hand.
- The MI API is a plain C API: one exported entry point, then function-pointer tables on each handle. That maps directly to C# function pointers (`delegate* unmanaged`), with no COM, and to Python `ctypes`.

The only consumer is hyperward (a Hyper-V management library for agents), which needs Hyper-V's `root\virtualization\v2` namespace under NativeAOT. The design is namespace-agnostic: storage, networking, BitLocker, Defender and anything else WMI exposes.

## Scope and admission rule

CimSharp is a general MI/CIM client and stays namespace-agnostic. It began as a directory inside the hyperward repository (hyperward carries an in-tree copy, with history, until this repository is consumable) and is its own project again.

1. **Admission rule.** Add something here only when a real consumer needs it. Today the only consumer is hyperward, and every addition so far was driven by a real Hyper-V need: `uint8[]` arrays, `AddReferenceArray`, `InvokeStatic`, embedded instances, `Subscribe`. No speculative general-purpose features: "a general WMI interface useful for many things" is exactly the bloat to avoid.
2. **Core is mechanism only:** sessions, queries, method calls, instances and subscriptions. No Hyper-V (or any other namespace) specific code in this repository. Hyper-V specifics belong to hyperward; the Hyper-V spike that used to live in `samples/` moved there for that reason.
3. **Package boundaries.** Core (this library) is one package. The planned C#/Python binding generator, if it is ever built, is an optional separate package and never part of the core.

The C# namespace and assembly are still `NativeCim`. Only the project name changed to CimSharp; renaming the namespace would diverge from hyperward's in-tree copy, which shares it, for no gain until there is a published package to name.

## Other options

CimSharp is not the only way to reach WMI from .NET without `System.Management`. [WmiLight](https://github.com/MartinKuschnik/WmiLight) (MartinKuschnik/WmiLight) is an existing library that states it supports Native AOT; this project has not evaluated that claim. CimSharp's different bet is the MI C API instead of COM, a narrow mechanism-only core, and a planned typed binding generator. If WmiLight already covers your needs, use it.

## Layout

| Path | What it is |
|---|---|
| `src/NativeCim` | The library. `Interop/` holds the raw MI structs and calls, mirrored from `mi.h`. |
| `samples/MiSmoke` | A NativeAOT console app that initializes and closes MI, then prints the results. |
| `tests/NativeCim.Tests` | xUnit tests. These call the real `Mi.dll` (read-only). |
| `docs/design.md` | What has been verified against `mi.h`, and the plan. |
| `docs/sources.md` | The specifications and references the code is checked against, and which of them primarysource serves. |
| `docs/dotnet-practice.md` | The .NET build and review practice, with sources, and the decisions that are the owner's. |
| `scripts/publish-aot-check.ps1` | The NativeAOT publish gate. |

## Building

Needs Windows, the .NET 10 SDK (`global.json` sets the floor) and, for the NativeAOT sample, the Visual Studio C++ tools
("Desktop development with C++").

```bash
git clone https://github.com/b1tninja-labs/CimSharp
cd CimSharp
dotnet build CimSharp.slnx
dotnet format CimSharp.slnx --verify-no-changes
dotnet test CimSharp.slnx
powershell -File scripts/publish-aot-check.ps1
```

Warnings are errors and analysis runs at `AnalysisMode Recommended`; the public API is a baseline in
`src/NativeCim/PublicAPI.*.txt`. The last command publishes `samples/MiSmoke` with NativeAOT (it puts the Visual Studio
Installer folder, where `vswhere.exe` lives, on the PATH) and runs it. The tests call the real `Mi.dll`, read-only.
`CONTRIBUTING.md` has the checklist for a change, `docs/dotnet-practice.md` the reasons for each build setting.
