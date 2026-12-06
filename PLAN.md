# CimSharp plan

Written 2026-12-06. CimSharp is the former `nativecim` (renamed from `b1tninja-labs/nativecim` by the owner on
2026-12-06; the GitHub repository is private and stays private until the owner says otherwise). It was a directory
inside hyperward, folded in with its history, and is its own project again. `ROADMAP.md` holds the obligation matrix
and the open decisions; `docs/sources.md` holds every source with its status; `docs/design.md` holds what was
verified against `mi.h` while the code was written.

## Scope

A typed WMI/CIM client for .NET that works under NativeAOT, built directly on the Management Infrastructure C API
in `Mi.dll` (function-pointer tables, no COM, no `System.Management`). Mechanism only: sessions, queries, method
calls, instances, subscriptions. Namespace-agnostic.

## Admission rule

Add something only when a real consumer needs it. The only consumer is hyperward, a Hyper-V management library for
agents, and every addition so far (`uint8[]` arrays, `AddReferenceArray`, `InvokeStatic`, embedded instances,
`Subscribe`) came from a real Hyper-V need. A row in `ROADMAP.md` that no consumer asked for is a decision row, not a
promise.

## Boundaries

- No Hyper-V code, or code for any other namespace, in this repository. `samples/HyperVSpike` was removed for that
  reason on 2026-12-06; it lives on in hyperward.
- Package boundaries: the core library is one package. A typed binding generator (C# and Python) would be a separate
  optional package and never part of the core. Hyper-V helpers belong to hyperward.
- The C# namespace and assembly stay `NativeCim` (decided 2026-12-06): hyperward's in-tree copy shares them, and a
  rename buys nothing until a package is published. It is revisited with `pkg.nuget`.
- Hyperward keeps its in-tree copy until this repository is consumable. This repository does not edit hyperward.

## Name (checked 2026-12-06 only against the repository)

`CimSharp` is the repository name the owner chose. Not checked: NuGet package id availability, trademarks. WmiLight
(MartinKuschnik/WmiLight) is an existing WMI library for .NET that states Native AOT support; it is named in the README
so the niche is not presented as empty.

## Ladder

M0 sources and matrix written (this commit). M1 the API baseline and build gates (public API, AOT/trim cleanliness,
CI). M2 error mapping and the interop surface. M3 the asynchronous surface and subscription delivery options. M4
decisions that need the owner: bindings generator, Python story, NuGet publishing, going public.
