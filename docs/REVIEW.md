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
