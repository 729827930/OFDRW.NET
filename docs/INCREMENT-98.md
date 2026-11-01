# Increment98 — image magic and color resource archive checks

Adds IMAGE_FORMAT, COLOR_SPACE and COLOR_PROFILE to the existing bounded archive
preflight:11 of23 pinned default rules,12 still deferred. This is not full OFD-A
conformance, archival conversion, image validity, ICC color management or signature
verification. All reports retain FullConformanceChecked=false and NOT_VERIFIED.

IMAGE_FORMAT scans only Image declarations in the default document's CommonData
PublicRes/DocumentRes. It ignores untrusted Format/filename guesses and recognizes
pinned PNG/JPEG/BMP/JBIG2/TIFF prefixes. At least4 bytes are required:2-byte BM and
3-byte JPEG prefixes remain UNKNOWN/WARN. JPEG2000 is in the upstream allowed list
but has no implemented detector; real JPEG2000 and GIF remain UNKNOWN/WARN, not a
format support claim. A truncated4-byte PNG can pass this **magic check** while
independent full image decoding fails. Missing payload is ERROR; absent/blank
MediaFile is skipped like the pinned detector. No page resources/template image
closure, full decoder, resource shadowing or full format API parity is claimed.

Unlike the upstream detector's12-byte stream read, the existing package reader
fully decompresses a selected part and verifies its ZIP length/CRC before inspecting
at most12 header bytes. Per-invocation budgets/cache prevent repeated alias reads:
128 unique image attempts,8MiB per part,32MiB total declared uncompressed work by
default; configurable C# init properties have hard maxima256/32MiB/64MiB. No raw
body/header is retained in the report/cache, only part, format and counts. Corrupt
CRC/deflate becomes Failed, never UNKNOWN. Limit exhaustion aborts with no partial
JSON. `.pfx .p12 .pem .key .cer .crt .der` references fail before payload reservation
or reading. All paths stay inside the package; no host certificate or key store
operation, external action, program or network access is performed.

COLOR_SPACE checks declared Type only:ASCII trimming (characters≤U+0020), ASCII
case-insensitive Gray/RGB/CMYK. Missing/blank/unknown types fail evaluation, matching
the real upstream enum getter rather than its unreachable null-type warning.
Wider Java Unicode case-folding is outside this bounded subset; no palette,
component-count or rendered-color validation is claimed. Duplicate/malformed checked
containers and canonical-namespace limits retain the previous stricter refusal.

COLOR_PROFILE examines the **Profile attribute**. Absent/ASCII-blank yields INFO;
NBSP is a declaration. It does not resolve/open the target or verify file existence,
ICC structure, embedded rights or color accuracy. Unlike the upstream rule, parse
errors are not silently swallowed. INFO-only results have Information status;
INFO/WARN can accompany SelectedRulesPassed=true. Old enum values remain0..4 and
Information is appended5. Existing primary constructors/deconstruction signatures
remain unchanged; new limit/usage/report fields use init properties.

Default JSON now contains11 rule rows (including skipped rows) and12 deferred IDs,
new image accounting/observations and Information. This is an intentional report
extension, not byte-identical97 JSON. The original eight-rule tests are explicitly
selected to retain their old semantics; historical97 report files are unchanged.
Current97 scenario probe is updated for the expanded report inventory, not to
weaken any failure/CRC/path/signature expectation. See the source diff and inventory.

Independent acceptance uses Python ZIP/XML, the source-inspected prefix oracle,
Pillow actual decoding (including real JPEG2000), stored CRC/corrupt deflate,
late default budget refusals, empty-PATH published CLI, real four-page Chinese
OFD/PDF/native controls and ordered page-selection merge. A declared OFD-A file
still explicitly refuses PDF conversion: this increment is not an archival converter.
Pinned Java source is SHA-verified and inspected, not runtime-executed.

Full standalone/function suite and publish checks run from fresh restored source,
plus both archive probes and same-commit/SDK10.0.403/Linux27-file raw publication
reproducibility. Unchanged97 SM3/OpenSSL,80/43/44/95/94 independent evidence and
95 full116 history are inherited with source-equivalence proof, not reexecuted
or declared all visual passing. Existing visual failures/thresholds, Windows,
macOS, GUI, PDF/UA, broad interoperability and complex shaping/signatures remain.

Reproduce: configure the existing env42/CLI Home and disable certificate generation,
then publish the CLI and run both `tests/reference/archive_resource_probe.py` and
`tests/reference/archive_preflight_probe.py` with --published and a new --output.
See `samples/documents/archive-resources/README.md` for small reproducible artifacts.
