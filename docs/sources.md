# Sources

Written 2026-12-06. Every source CimSharp is, or should be, checked against, with what is known about it. Refs in the
form `openspecs:MS-WMI§2.2.3` are `primarysource` refs, read through its MCP tools on 2026-12-06. Nothing here comes
from memory: a source that was not read says so. The Microsoft Learn, DMTF and `mi.h` entries were re-checked on
2026-12-12.

## Served by primarysource and read

| Source | Ref read | What it is for here | Caveat |
|---|---|---|---|
| [MS-WMI] Windows Management Instrumentation Remote Protocol | `openspecs:MS-WMI§2.2.3` (return codes are HRESULTs per [MS-ERREF] 2.1), `§2.2.11` (WBEMSTATUS; a server may return any failure HRESULT), `§2.2.1.2` (WQL event query syntax), `§3.1.1.1` (synchronous, semisynchronous and asynchronous delivery), `§3.2.4.2.5` (ExecMethod) | Query language and event-query (`WITHIN`) meaning, status codes, the vocabulary for methods and delivery modes | It specifies the **DCOM remote protocol** (`IWbemServices`), not the MI API. It does not define `MI_Result`, `MI_Session` or any `mi.h` name. Use it for WMI semantics, never as the source of an MI signature. |
| [MS-WMIO] Windows Management Instrumentation Encoding Version 1.0 | `openspecs:MS-WMIO§2.3.1` (a CIM datetime is a string in the form of DMTF DSP0004 section 2.2.1, carried with a `CIMTYPE` qualifier of `datetime`), `§1.1` (MOF is a textual encoding not used by [MS-WMI] operations) | Background for `decode.datetime`; it defines the **wire encoding** of the DCOM protocol | MI hands back `MI_Datetime` structs, not strings, so this does not specify what the decoder reads; `mi.h` does. |
| [MS-DCOM] Distributed Component Object Model Remote Protocol | `openspecs:MS-DCOM§1.3.1` (activation through `IActivation` and `IRemoteSCMActivator`) | Background only: the transport under [MS-WMI] | CimSharp uses a local C API and no DCOM. Cited so nobody treats it as an obligation. |
| [MS-ERREF] Windows Error Codes | named by [MS-WMI] 2.2.3 as the HRESULT definition (section 2.1); `openspecs:MS-ERREF§2.2` was seen in a search result | `errors.mapping`: HRESULT layout for failures that surface as HRESULTs | `§2.1` itself was **not read** in this pass. |
| Microsoft Learn: Management Infrastructure API reference for `mi.h` (read 2026-12-12) | `msdocs:mi-overview` (first page), `msdocs:mi-header` (outline and `§callback-functions`), `msdocs:nf-mi_application_initializev1`, `msdocs:nf-mi_application_close`, `msdocs:nf-mi_session_invoke`, `msdocs:ns-mi_datetime`, `msdocs:ns-mi_clientft_v1` | Argument and ownership rules in prose, next to the header: `flags` must be 0 and the application must be closed; `MI_Application_Close` cancels active sessions and operations and deadlocks if called from an asynchronous callback; `className` should be null when `MI_Session_Invoke` gets an instance | `msdocs_info` also lists other `nf-`, `ns-`, `ne-` and `nc-mi_*` pages and `mi-guide-*` how-tos; only those named here were read. The index's callback list has only `MI_Deserializer_ClassObjectNeeded`, so no page for `MI_OperationCallback_Indication` was found. `msdocs:ns-mi_datetime` words the condition for `u.interval` as "nonzero", contradicting its own `isTimestamp` text (0 means interval). Learn terms (from `msdocs_info`): personal, non-commercial use and no redistribution, so cite, do not copy pages here. |
| DMTF CIM Schema 2.55.0 class definitions (read 2026-12-12) | `cimschema:CIM_X509CRL§Expires`, `cimschema:CIM_ReplicationSettingData§DeltaUpdateInterval`, `cimschema:CIM_CIMXMLCapabilities`, `cimschema:CIM_MethodAction§Query` | Examples of a CIM datetime and interval string; which DSPs DMTF's own classes point at | Class definitions, **not** DSP0004, DSP0200, DSP0201 or DSP0207: they name those documents and do not contain their rules. No row may take a DSP's wording from them. |

## Local, not served by primarysource

| Source | Status | Notes |
|---|---|---|
| `mi.h`, Windows SDK 10.0.26100.0 (`C:\Program Files (x86)\Windows Kits\10\Include\10.0.26100.0\um\mi.h`) | Primary for every struct layout and function-table order. Read directly when the code was written (`docs/design.md`); **pinned 2026-12-06: 322,647 bytes, sha256 `C0C43BBDA10B59109484EC0D5569C2CD330BF1E81CE73F4182CF8FD6434492B3`.** | Size and sha256 re-verified 2026-12-12, and the line numbers in `docs/design.md` re-checked against the file. A header in the SDK, not a document any collection serves (`msdocs` serves the Learn pages about it, not the file). The line numbers in `docs/design.md` belong to this file; a different SDK moves them. Redistributing the header is not on offer: a pointer and a hash are enough. |
| `Mi.dll` 10.0.26100.1 (`C:\Windows\System32\mi.dll`) | The behaviour the 50 tests observe. | A product, not a specification. Behaviour found only here (for example the provider hiding `Msvm_VirtualSystemManagementService` instead of denying access) is recorded in `docs/design.md` as an observation. |

## Not read, and not in any corpus

| Source | Where it would be | Status |
|---|---|---|
| DMTF DSP0004 CIM Infrastructure (datetime form, qualifiers, types) | dmtf.org/standards/cim | Not served. On 2026-12-12 `primarysource_collections` served 23 collections and listed a `dmtf` collection among those not served ("no data in D:\reference\dmtf"). [MS-WMIO] 2.3.1 and `cimschema` class text cite it by name. |
| DMTF DSP0200 CIM Operations over HTTP, DSP0201 Representation of CIM in XML | dmtf.org/standards/cim | Not served (as above). Relevant to `cimxml.serialize`, whose output shape is `MI_XML`'s, not a DSP0201 claim. |
| DMTF DSP0207 WBEM URI Mapping | dmtf.org/standards/cim | Not served (as above). Would anchor object-path handling if CimSharp ever parses one. |
| WmiLight, github.com/MartinKuschnik/WmiLight | web | Not read. The README says it **states** Native AOT support; that sentence is the project's claim, not verified here. |
| dotnet/runtime#61960 (built-in COM interop and NativeAOT) | web | Linked from the README; not re-read in this pass. |
| Roslyn PublicApiAnalyzers help, .NET trimming and AOT warning documentation | web | Not read; the analyzer's behaviour here was observed by building (RS0016, RS0041). |
| `microsoft/omi` (Open Management Infrastructure) | github.com/microsoft/omi | Not read. It is Microsoft's open-source implementation of an MI-compatible API; whether its headers would be an openly licensed second reference for `mi.h` is **unverified**. |

## Gaps: what the project needs that primarysource does not serve

1. **The MI API reference (Microsoft Learn): closed.** It is served by `msdocs` (see "Served by primarysource and read";
   pages retrieved 2026-12-06). It was not in the collection when this list was first written.
2. **DMTF specifications (DSP0004, DSP0200, DSP0201, DSP0207): still open.** What they would give: the datetime form,
   type system and the CIM-XML shape. A `dmtf` collection is registered in primarysource but holds no data, and
   `cimschema` does not stand in for it. What that collection can import was not checked. Licensing: DMTF's terms of
   use were **not read**. The owner or the primarysource session supplies the documents.
3. **`mi.h` itself.** A catalog entry that records the header's version and hash and extracts its comments by line
   number would let a row cite `mi.h:6715` the way it cites RFC sections. It is a Windows SDK file, so the licensing
   question is the SDK's and the repository cannot hold a copy; a local-only importer (like `chm`: "the user's own
   files") is the fit. Effort: small to medium. Until then, `docs/design.md` carries the line numbers.
4. **MS-WSMV and WS-Management** (the WinRM route to the same classes) are not read here; they matter only if CimSharp
   ever grows a remote session beyond what `MI_Application_NewSession` offers. Listed so nobody searches twice.
