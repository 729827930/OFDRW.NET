# Existing package snapshots

`OfdPackageBuilder.FromPackage(package)` creates a detached bounded draft from
every decoded file and explicit empty directory. It closes the previous fresh
builder-only gap: callers can open an existing ZIP, import it, close the source,
then use the mutable directory API and whole-package `Flush`.

All metadata and declared sizes are preflighted before decoding. The same draft
limits apply:16MiB per part,64MiB total,10000 records and existing path/node/work
limits. Nonempty directory payloads refuse. Every file and empty directory has
its decoded length/CRC checked, including unreferenced data, before a draft is
returned. The source stays usable after failure; no partial result is returned.
Verification and copying can decode file data twice (at most128MiB total decoded
work and twice the source archive's compressed-byte extent budget). The source
ZIP and draft remain memory buffered; no constant-memory promise is made.

This low-level API preserves decoded part bytes and decoded canonical names,
including opaque XML. It does not parse that XML, execute content or resolve
external targets. Original compressed bytes, ZIP flags/comments/time attributes,
encoding details and signature validity are not preserved promises. It is not an
OFD graph editor, schema validator, permission enforcement or signature verifier.

For OFD, `reader.CreatePackageDraft()` additionally refuses **all** root signature
markers (including empty, duplicate and foreign-namespace declarations), then
checks permissions of every document before importing. Restrictions or any
ValidPeriod refuse. No signature target, certificate or private key is read.
Its separate XML reads precede the raw snapshot; the whole guarded entry is not
limited to the raw factory's128MiB decoding-work figure. Bounds:128 documents,
2MiB OFD.xml,4096-character document references,4MiB per
document XML and32MiB aggregate unique document XML. Unknown page/resource graphs
are copied as raw parts; arbitrary later mutations can invalidate them.

```csharp
using var source = OfdReader.Open("existing.ofd");
var draft = source.CreatePackageDraft();
// Explicitly edit an appropriate detached XML snapshot, if needed.
draft.Flush("new.ofd"); // no overwrite by default
```

`Ofdrw.Cli repack-ofd existing.ofd new.ofd` uses only the guarded OFD entry point.
It preserves all decoded payloads and explicit empty directories, with deterministic
builder ordering/timestamps. Target stream I/O can partially write; file Flush
uses a sibling temporary file and requires a trusted parent directory. No durable
transaction, signature preservation or automatic reference repair is implied.

Pinned MIT VirtualContainer.java (upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3,
SHA25635a03e078da2e83ce2b3039bb56451560f6ac2f1b309322c225b2cd737e31b7f)
constructs a mutable filesystem container around existing contents and later
flushes its live XML/file cache. This is a bounded memory-snapshot adaptation,
not complete cache/filesystem/API parity. No new dependency or font was added.
MIT, actual Apache-origin notices and existing test-font OFL remain unchanged.

Validation includes whole-payload ZIP checks, raw import ownership/corruption/
budget cases, all-document signature/permission refusal and published Chinese
OFD→repack→PDF/native comparisons. No browser/HTML probe is run. Original Cairo
extent/170-channel and other visual failures, NOT_VERIFIED, untested Windows/macOS/
GUI/PDFUA and broad interoperability gaps remain; the local chain is not pushed.
