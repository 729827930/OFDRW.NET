# Immutable package directory views

```csharp
using var package = OfdPackage.Open("source.ofd");
var root = package.GetDirectory();              // Location="", AbsoluteLocation="/"
var resources = root.GetDirectory("Doc_0/Res");
foreach (var name in resources.Files) { /* direct child file names */ }
resources.CopyPartTo("image-2.png", "new-image.png");
var pageXml = root.GetDirectory("Doc_0/Pages/Page_0").ReadXml("Content.xml");
```

```sh
Ofdrw.Cli inspect-directory source.ofd
Ofdrw.Cli inspect-directory source.ofd /Doc_0/Res
```

`OfdPackage.DirectoryView` is borrowed and immutable. It exposes canonical package
locations/names, explicit directory records and directories inferred from file
ancestors, plus sorted direct child file/directory names. Sorting is Ordinal UTF-16,
case-sensitive and independent of host locale/filesystem; names are not normalized
to NFC or repaired by case. Root has empty Name/Location and AbsoluteLocation `/`.
The default root is not an explicit ZIP record. Repeated explicit/inferred ancestors
are listed once, irrespective of central-directory order.

References normalize using existing PackagePath rules, then must remain in the
view's subtree. Absolute package paths inside that subtree are allowed; siblings,+ancestors, root escapes, URI/drive syntax and excessive references reject. A missing
directory throws; it never creates a container or filesystem directory. `ContainsFile`
and `ContainsDirectory` are metadata-existence checks, not validity checks. Null,
empty/self file references reject explicitly. A caller holding the whole package
can intentionally obtain another root view; views are not an authentication system.

`ReadPart`, `ReadXml` and `CopyPartTo` reuse the original CRC/length/byte/XML quotas.
XML results are fresh detached XDocuments: mutations do not update a cache, the ZIP
or another read. No write/delete/flush/object-cache/subclass-factory/system-path API
is implied. List/data methods require a live owner; earlier read-only name snapshots
and immutable Name/Location metadata remain usable after disposal. A view does not
own or dispose the package.

The ZIP input remains privately buffered in memory. `ReadPart` still returns an
allocated decoded byte array. `CopyPartTo` retains its two-pass80KiB-buffer contract,
caller-owned target position/ownership, potential partial output on target-stream
I/O failure, and explicit atomic no-overwrite file target in a trusted parent. This
increment is not a full streaming archive or transactional stream implementation.

Index construction only uses already-buffered archive metadata and does not
decompress/verify payloads, parse XML/OFD, execute actions or follow external targets.
It is capped at10000 entries,16384 directory nodes (including root),32 canonical
path components,4096 UTF-16 characters per name/reference,1048576 total input-name
UTF-16 characters and4194304 prefix-character work units. Work is charged before prefix allocation;
partial indexes are not published and structural failures are cached. File/inferred
directory collisions reject the view API without changing existing flat part reads.
These are deliberate stricter feature bounds; raising PackageLimits does not raise
them. CLI additionally precharges4096 direct children and2MiB JSON output. It reports
`archiveInputBuffered=true`, `payloadsDecompressedOrVerified=false` and NOT_VERIFIED.

Pinned MIT [VirtualContainer.java](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-pkg/src/main/java/org/ofdrw/pkg/container/VirtualContainer.java)
provides name/absolute container location, existing-container/file/object lookup
and `exist`, but operates on an unpacked mutable filesystem/cache. The retained raw
source SHA is35a03e078da2e83ce2b3039bb56451560f6ac2f1b309322c225b2cd737e31b7f.
This explicit .NET adaptation rejects escapes instead of copying every upstream
null/path/case behavior. Mutable state, automatic creation, object identity/cache,
parent changes, typed factories, writes, deletes, flush and full API parity remain
pending. No original Java runtime comparison or full class/module parity is claimed.
The source mapping becomes bounded Partial; counts are204Partial/366Pending/0Complete
among570Java main files, with14modules still0Complete/9Partial/5Pending. These are
source mappings, not feature counts or completion percentages. No dependency/font
license changes; MIT, actual Apache NOTICE and OFL notices remain.

Tests include explicit/inferred ordering, Unicode and absolute subtree escapes,
fresh XML, byte-copy delegation, owner disposal, collisions and all metadata budgets.
The independent Python oracle uses ZIP/PurePosixPath and UTF-16 sorting, real Chinese
OFD template/resource scopes and two readable DocBody scopes. Corrupt payloads may
still be listed but must fail a selected read/copy. Existing package-copy/integrity
and Chinese PDF/native/merge controls are affected regressions. Unchanged HTML/scene
receipts and all original visual failures are inherited with source hashes. No HTML
or browser probe runs; administrator-blocked display and the unpushed local chain
remain. Complex shaping/cryptographic signatures, Win/mac/GUI/PDFUA/broad interop
and complete migration are not declared finished.
