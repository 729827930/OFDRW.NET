# Independent foundation review

Review date: 2026-10-27 UTC. Reviewer: a separate `gpt-6.1-sol` agent, as requested. It read the new project and public pinned upstream reference, and did not edit project sources or Git. Its isolated build outputs and probes were placed under `/tmp`.

| Finding | Resolution and regression evidence |
| --- | --- |
| P2: omitted `TextCode.X/Y` projected as zero | Preserve nullable coordinates; `NestedPageText` asserts omitted coordinates stay null. Inheritance/position metrics remain out of scope. |
| P2: fixed decimal formatting rounded tiny valid values to zero | Format finite values with roundtrip precision and expand exponents to decimal notation; `NumberPrecision` includes epsilon, tiny boxes, maximum finite values and negatives. |
| P2: default structs could emit zero IDs/boxes in low-level generation | Validate at page/document/font generation boundaries; `DefaultValueTypes` rejects default IDs/boxes. |
| Allocation caveat: ZIP entry count was checked after BCL metadata allocation | Add classic central-directory preflight before constructing `ZipArchive`, with count/extent/record checks and explicit unsupported ZIP64/multidisk behavior. |
| P2 found during guard review: ambiguous EOCD caused guard/BCL parser disagreement | Select the same last EOCD signature and reject invalid comment extent without falling back to a different directory. `AmbiguousEndRecord` directly tests guard rejection before BCL entry allocation. |
| CLI unsupported ZIP diagnostics | Catch `NotSupportedException`; independent ZIP64 probe returned exit 1 with a concise diagnostic and no stack trace. |

After fixes, independent Release build succeeded with **0 warnings, 0 errors** and the current suite passed **36/36**. The reviewer reported no remaining actionable code findings from this review and confirmed the document cache retained index/disposal validation and immutable results. Its final JUnit report is preserved in [verification/independent-tests.xml](verification/independent-tests.xml).

The reviewer also checked README/migration claims remained bounded to actual structure and literal text behavior. This review does not establish visual fidelity, exhaustive security verification, formal OFD conformance, cryptographic certification or full upstream parity. The final validation document was added after the review's documentation housekeeping note identified its missing README target.

## Increment 02 independent review

A separate `gpt-6.1-sol` review compared resource, template, area, ordering, matrix, path and image semantics against the same pinned source. It identified and rechecked the following fixes:

- Full QName checks prevent foreign path objects and foreign/unknown resource collections from aliasing OFD projections. Raw unknown XML is still retained. `NamespaceIsolation` covers both cases.
- Omitted OFD DeltaX means no horizontal movement; generated multi-character text now uses explicit uniform one-em advances unless caller advances are supplied. `WriterParameters` tests the output; this spacing is not font measurement.
- Page resource overlays now share immutable document entries; parsed resource documents are cached by canonical path. The reviewer verified lookup overrides and page-to-document DrawParam inheritance remain correct. `SharedResources` covers identity sharing and scoped inheritance.

Final fresh independent Release build had **0 warnings/errors**, with **56/56 tests passed**. [JUnit evidence](verification/increment-02-independent-tests.xml). No blocking findings or unresolved previous P2 remained. Independent Python CRC/scanline checks and Pillow pixel decoding confirmed the generated two-pixel PNG. The final scope documentation was reviewed and distinguished the current increment from historical results.

The review still does not establish an OFD viewer render, Java output interoperability, complete schema conformance, full font support, or complete upstream migration. The reviewer made no source or Git edits.
