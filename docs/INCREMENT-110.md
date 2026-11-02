# Selected package-part streaming copy

`OfdPackage.CopyPartTo(location, stream, maxBytes)` and its explicit-file overload
copy one original decompressed file part. A fixed 80 KiB buffer is reused for two
passes. The first checks actual length, CRC-32 and SHA256 before any target write;
the second copies from the package's private immutable archive snapshot and checks
the same result. This avoids an additional full decoded-part array. Opening the
package still retains the existing bounded ZIP input in memory; target-stream
allocations belong to the caller. Two passes mean twice the selected decoding work.

```csharp
using var package = OfdPackage.Open("source.ofd");
var receipt = package.CopyPartTo("/Doc_0/Res/font-1.otf", "new-font.otf", 8 * 1024 * 1024);
// Or pass a caller-owned writable stream; current position is retained.
```

```sh
Ofdrw.Cli export-part source.ofd /Doc_0/Res/font-1.otf new-font.otf --max-bytes 8388608
```

The caller chooses the output path. No ZIP name becomes an output directory,
no parent is created, and an existing target is never overwritten. Source
corruption, forged DEFLATE length/prefix CRC and an exceeded selected-byte quota
fail before the output stream is touched. File export completes a unique sibling
temporary in an existing caller-trusted parent before a no-overwrite move; only a
successfully created temporary is eligible for cleanup. A caller-stream I/O failure
can leave partial output, and the stream remains caller-owned/open. Instances do
not promise concurrent or reentrant disposal safety.

Only the selected file payload is checked. Unselected corrupt bytes can remain
unread, an invalid XML part is copied literally, and directory payloads are not
file parts. CRC/SHA are not authentication. No document action, external URI,
DTD, payload or signature is executed, parsed or validated. This is not whole-ZIP
compliance, OFD-A, redaction, a mutable virtual-container hierarchy or cryptographic
verification. Existing classic single-disk, UTF-8, unencrypted STORED/DEFLATED and
package limits remain unchanged; unsupported inputs refuse explicitly.

Pinned source context is MIT [VirtualContainer.java at cfff87a](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-pkg/src/main/java/org/ofdrw/pkg/container/VirtualContainer.java).
Its `getFile(String)` resolves a file or throws and `getFile(ST_Loc)` has container
relative/root behavior. Upstream returns filesystem Paths and can use an unpacked
mutable working tree. This managed ZIP-backed selection/export is an explicit
bounded platform adaptation, with stricter path/quota/CRC/no-overwrite behavior.
It is not a claim that `VirtualContainer` is ported: that source mapping remains
Pending; the existing Partial `ZipUtil`/package adaptation gains this capability.
The retained raw source SHA256 is
`35a03e078da2e83ce2b3039bb56451560f6ac2f1b309322c225b2cd737e31b7f`.
No new library/font dependency or license is introduced. MIT, actual Apache-derived
NOTICE and OFL attributions remain.

`HundredTenthTests` checks exact bytes/aliases, zero files, nonseekable streaming,
8 MiB allocation/write-size bounds, first-pass refusal, atomic filesystem behavior,
stream failure ownership, legal data descriptors, unsupported methods/encryption and
selected-only opaque semantics. The independent Python
probe retains original corrupt and forged-prefix inputs and compares real Chinese
OFD font/image/XML bytes with zipfile/zlib/hashlib from an empty CLI cwd/PATH.
A controlled concurrent process creates the destination only after observing the
new private temporary; it must be retained while the export fails and cleans its
own temporary. This interleaving must actually be observed, not assumed.
Existing package-integrity and Chinese native/PDF flows are the affected regression;
unchanged HTML and scene-text independent receipts are inherited with source hashes.
No HTML probe or browser retry is part of this increment. HTML display remains
administrator-blocked, so this local commit chain is not pushed.

The primary inventory omitted the two already-recorded HTML Partial bindings while
the generated table had203. They are copied back without changing status or claiming
new HTML completion. Existing ClipArea/ExternalResource Partial bindings also add
the actual public Check dispatcher file; the first spelling audit failure is retained
instead of removing its member assertions. Counts remain14 modules (0Complete/9Partial/5Pending) and570
Java main source mappings (0Complete/203Partial/367Pending), not feature percentages.
Old visual failures/thresholds, NOT_VERIFIED, complex shaping/signature gaps and
untested Windows/macOS/GUI/PDF-UA/broad interoperability remain explicit.
