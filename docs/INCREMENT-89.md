# Increment 89: bounded recovery providers and document usage

The fixed upstream remains `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. Full pure .NET migration remains incomplete. Fourteen Maven modules contain 570 main Java source-file mappings, not 570 modules or APIs. Current evidence moves only `DocUsage.java` from Pending to Partial: 0 Complete / 171 Partial / 399 Pending; modules remain 0 Complete / 8 Partial / 6 Pending. No completion percentage is inferred.

## Product behavior

Optional `DocumentInfo.DocUsage` retains exact absent/empty/unknown XML text; `EffectiveDocUsage` applies the upstream factory fallback. The four enum spellings are `Normal`, `EBook`, `ENewsPaper`, `EMagzine`. The tested Java factory trims UTF16 units at or below U+0020 and uses case-insensitive matching; the test oracle covers 162 cases and all 65,536 BMP characters in each of fifteen relevant ASCII-letter classes. Source and provenance are retained under `tests/reference`; Java runs only as an isolated test tool.

`WithDocUsage(null)` returns a copy with explicit `Normal`, matching the upstream typed setter. The raw property null retains absence; CLI metadata null explicitly clears the optional declaration. CLI known values serialize canonically, unsupported category plans fail before input access, and unknown existing raw XML is preserved with a separately exposed fallback. Foreign namespace, duplicate/structured values, invalid XML Unicode, per-field and aggregate metadata overflows fail explicitly.

Reader, writer, document metadata editor, page duplication/rotation and explicit-policy merge preserve the declaration. PDF preserves it in per-document OFD metadata XML, without changing page/resource content or ordered Unicode. This is descriptive classification, not permissions, DRM, a standard PDF category, or cryptographic verification. `Cover` and full mutable Java metadata APIs remain pending. Signed edits remain refused and signature reports remain `NOT_VERIFIED`.

The small self-generated sample in `samples/documents/document-usage` contains Chinese/English 4-, 5- and 9-page OFD/PDF outputs and nine reproducible commands. Font material keeps its separately documented SIL OFL terms. Upstream MIT and separately identified Apache-derived material/NOTICE retain their existing provenance.

## Recovery transport

The old checkpoint reached 120 of 128 archive identities. The new explicit provider format splits the **exact original ZIP container bytes**, without rewriting any frozen manifest or raising its limits. The initial 120 originals fit three stored provider files and 129 bounded chunks. Raw serial exports independently match all 120 original files and the original ZIP member/CRC manifests. Logical evidence remains 32,893 paths / 25,793 original unique objects before native additions. Historical identity count remains 120; physical provider count is a separate measure.

A provider-only isolated maintenance restore, full core/publish acceptance and Chinese sample replay succeeded before 23 owned old container files were retired. Other unknown-use originals remain. Fourteen older ZIP proof artifacts outside the active 120-set also remain required and hash-bound, including intentional malformed ZIP test data; they must not be parsed as container providers. This is not a claim that three files alone replace every prior handoff dependency.

`capsule_snapshot.py` uses schema 3 closed-root snapshots for future runtime evidence, reusing frozen object hashes and flat ordinary direct objects. It adds no historical ZIP identity. It validates source/output identities, nofollow bounded file reads, duplicate and raw-byte budgets, paths, source mutations and prospective disk allocation before writing. Capturing is not restoration: actual byte/mode/time rehydration is a separate mandatory gate before any owned directory retirement. Legacy readers require explicit original export; they have no implicit provider fallback. See `RECOVERY-PROVIDERS.md`.

## Validation and boundaries

The delivery record distinguishes the six new core groups, published CLI checks, 71-call workflow with 20 expected refusals, nine sample commands and 46 provider/snapshot controls. Final delivery additionally requires the complete historical replay, independent review, actual provider-only recovery and raw 27-file publish comparison for the same commit, SDK 10.0.403 and Debian Linux environment. Checkpoint artifacts record actual outcomes; expected CLI rejection is not visual acceptance.

All old TIFF/GIF/PackBits/Splash/Cairo/TTF/AWT/JPEG observations retain original inputs, thresholds and false results. The consecutive-Clear TIFF LZW JDK exception remains scoped to the tested Debian JDK public API. Metadata-only strict same-renderer controls do not resolve those independent visual failures. The 83 historical true controls and four superseded unsupported assertions remain separately classified. Windows, macOS, GUI hit testing, PDF/UA, full shaping, general signing and full visual compatibility remain unverified or unsupported.

All SDK callers must source `/tmp/ofdrw-env42.sh`, explicitly keep `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and use the existing CLI Home. Certificate stores, authentication, permissions and unrelated projects are outside this work. Sealed evidence is immutable; subsequent reviews and delivery status are appended.
