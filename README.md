# nativecim

A NativeAOT-compatible, typed WMI/CIM client for .NET, built on Windows' Management Infrastructure (MI) C API in `Mi.dll`, plus (planned) a generator that turns WMI class definitions into typed C# and Python bindings.

**Status: Phase 0.** `MiApplication` initializes and closes the MI client API, and that works in a NativeAOT build. Sessions, queries and method calls come next.

## Why it exists

- .NET's `System.Management` relies on built-in COM interop, which NativeAOT doesn't support ([dotnet/runtime#61960](https://github.com/dotnet/runtime/issues/61960), milestone "Future").
- WMI's COM interfaces (`IWbemServices` and friends) can be bound with source-generated COM, but every value is a VARIANT or SAFEARRAY to marshal by hand.
- The MI API is a plain C API: one exported entry point, then function-pointer tables on each handle. That maps directly to C# function pointers (`delegate* unmanaged`), with no COM, and to Python `ctypes`.

The first consumer is [hyperward](../hyperward), which needs Hyper-V's `root\virtualization\v2` namespace under NativeAOT. The design is namespace-agnostic: storage, networking, BitLocker, Defender and anything else WMI exposes.

## Layout

| Path | What it is |
|---|---|
| `src/NativeCim` | The library. `Interop/` holds the raw MI structs and calls, mirrored from `mi.h`. |
| `samples/MiSmoke` | A NativeAOT console app that initializes and closes MI, then prints the results. |
| `tests/NativeCim.Tests` | xUnit tests. These call the real `Mi.dll` (read-only). |
| `docs/design.md` | What has been verified against `mi.h`, and the plan. |

## Building

Needs the .NET 10 SDK and, for the NativeAOT sample, the Visual Studio C++ tools.

```bash
dotnet build
dotnet test
```

The NativeAOT build looks for `vswhere.exe`, so put the Visual Studio Installer folder on the PATH first:

```bash
dotnet publish samples/MiSmoke -c Release -r win-x64
```
