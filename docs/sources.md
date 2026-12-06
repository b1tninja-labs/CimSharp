# Sources

Written 2026-12-06. Every source CimSharp is, or should be, checked against, with what is known about it. Refs in the
form `openspecs:MS-WMI§2.2.3` are `primarysource` refs, read through its MCP tools on 2026-12-06. Nothing here comes
from memory: a source that was not read says so.

## Served by primarysource and read

| Source | Ref read | What it is for here | Caveat |
|---|---|---|---|
| [MS-WMI] Windows Management Instrumentation Remote Protocol | `openspecs:MS-WMI§2.2.3` (return codes are HRESULTs per [MS-ERREF] 2.1), `§2.2.11` (WBEMSTATUS; a server may return any failure HRESULT), `§2.2.1.2` (WQL event query syntax), `§3.1.1.1` (synchronous, semisynchronous and asynchronous delivery), `§3.2.4.2.5` (ExecMethod) | Query language and event-query (`WITHIN`) meaning, status codes, the vocabulary for methods and delivery modes | It specifies the **DCOM remote protocol** (`IWbemServices`), not the MI API. It does not define `MI_Result`, `MI_Session` or any `mi.h` name. Use it for WMI semantics, never as the source of an MI signature. |
| [MS-WMIO] Windows Management Instrumentation Encoding Version 1.0 | `openspecs:MS-WMIO§2.3.1` (a CIM datetime is a string in the form of DMTF DSP0004 section 2.2.1, carried with a `CIMTYPE` qualifier of `datetime`), `§1.1` (MOF is a textual encoding not used by [MS-WMI] operations) | Background for `decode.datetime`; it defines the **wire encoding** of the DCOM protocol | MI hands back `MI_Datetime` structs, not strings, so this does not specify what the decoder reads; `mi.h` does. |
| [MS-DCOM] Distributed Component Object Model Remote Protocol | `openspecs:MS-DCOM§1.3.1` (activation through `IActivation` and `IRemoteSCMActivator`) | Background only: the transport under [MS-WMI] | CimSharp uses a local C API and no DCOM. Cited so nobody treats it as an obligation. |
| [MS-ERREF] Windows Error Codes | named by [MS-WMI] 2.2.3 as the HRESULT definition (section 2.1); `openspecs:MS-ERREF§2.2` was seen in a search result | `errors.mapping`: HRESULT layout for failures that surface as HRESULTs | `§2.1` itself was **not read** in this pass. |

## Local, not served by primarysource

| Source | Status | Notes |
|---|---|---|
| `mi.h`, Windows SDK 10.0.26100.0 (`C:\Program Files (x86)\Windows Kits\10\Include\10.0.26100.0\um\mi.h`) | Primary for every struct layout and function-table order. Read directly when the code was written (`docs/design.md`); **pinned 2026-12-06: 322,647 bytes, sha256 `C0C43BBDA10B59109484EC0D5569C2CD330BF1E81CE73F4182CF8FD6434492B3`.** | A header in the SDK, not a document any collection serves. The line numbers in `docs/design.md` belong to this file; a different SDK moves them. Redistributing the header is not on offer: a pointer and a hash are enough. |
| `Mi.dll` 10.0.26100.1 (`C:\Windows\System32\mi.dll`) | The behaviour the 50 tests observe. | A product, not a specification. Behaviour found only here (for example the provider hiding `Msvm_VirtualSystemManagementService` instead of denying access) is recorded in `docs/design.md` as an observation. |

## Not read, and not in any corpus

| Source | Where it would be | Status |
|---|---|---|
| DMTF DSP0004 CIM Infrastructure (datetime form, qualifiers, types) | dmtf.org/standards/cim | Not in any primarysource collection. `primarysource_collections` serves 18 collections; none is DMTF (`dtspec` at `D:\reference\dtspec` is **devicetree and FIT**, not DMTF). [MS-WMIO] 2.3.1 cites it by name only. |
| DMTF DSP0200 CIM Operations over HTTP, DSP0201 Representation of CIM in XML | dmtf.org/standards/cim | Not in any collection. Relevant to `cimxml.serialize`, whose output shape is `MI_XML`'s, not a DSP0201 claim. |
| DMTF DSP0207 WBEM URI Mapping | dmtf.org/standards/cim | Not in any collection. Would anchor object-path handling if CimSharp ever parses one. |
| Microsoft Learn: Management Infrastructure reference (`MI_Application`, `MI_Session`, `MI_Operation`, the instance and class functions) | learn.microsoft.com/en-us/windows/win32/api/ and the "Management Infrastructure" reference | Not in any collection. The `msdocs` collection exists (`D:\reference\msdocs`, 22 files: PE format, Authenticode, Windows on Arm, Hyper-V PowerShell and `pktmon` pages) and has **no MI pages**; it is not in this session's served list either. |
| WmiLight, github.com/MartinKuschnik/WmiLight | web | Not read. The README says it **states** Native AOT support; that sentence is the project's claim, not verified here. |
| dotnet/runtime#61960 (built-in COM interop and NativeAOT) | web | Linked from the README; not re-read in this pass. |
| Roslyn PublicApiAnalyzers help, .NET trimming and AOT warning documentation | web | Not read; the analyzer's behaviour here was observed by building (RS0016, RS0041). |
| `microsoft/omi` (Open Management Infrastructure) | github.com/microsoft/omi | Not read. It is Microsoft's open-source implementation of an MI-compatible API; whether its headers would be an openly licensed second reference for `mi.h` is **unverified**. |

## Gaps: what the project needs that primarysource does not serve

1. **The MI API reference (Microsoft Learn).** What it would give: argument and ownership rules in prose, next to the
   header. Cheapest route: add the pages to the `msdocs` catalogue, which is a fixed list of Learn addresses fetched as
   markdown with `Accept: text/markdown` and pinned by sha256 (`primarysource msdocs fetch`). Effort: small, one
   catalogue entry per page plus a fetch; the catalogue is hand-written, so someone chooses the page list (about the
   `MI_*` structure and function pages). Licensing: Learn page terms and the repository licence for the Win32 API
   pages were **not checked**; owner or the primarysource session decides.
2. **DMTF specifications (DSP0004, DSP0200, DSP0201, DSP0207).** What they would give: the datetime form, type
   system and the CIM-XML shape. Route: a new small `dmtf` collection, or a fixed-catalogue entry in an existing one;
   the files are PDFs from dmtf.org, which the `ecma` and `iso` collections already show a pattern for ("the user's own
   imported PDFs"). Effort: medium (PDF structure extraction, clause refs). Licensing: DMTF publishes them freely but
   with a copyright notice and its own terms of use; **not read**, so unknown whether a local import is fine. An
   import from the owner's own download would follow the `can` and `ecma` model.
3. **`mi.h` itself.** A catalog entry that records the header's version and hash and extracts its comments by line
   number would let a row cite `mi.h:6715` the way it cites RFC sections. It is a Windows SDK file, so the licensing
   question is the SDK's and the repository cannot hold a copy; a local-only importer (like `chm`: "the user's own
   files") is the fit. Effort: small to medium. Until then, `docs/design.md` carries the line numbers.
4. **MS-WSMV and WS-Management** (the WinRM route to the same classes) are not read here; they matter only if CimSharp
   ever grows a remote session beyond what `MI_Application_NewSession` offers. Listed so nobody searches twice.
