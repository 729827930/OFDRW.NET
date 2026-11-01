# Bounded PDF page selection

`PdfExporter.BuildWithOptions` / `WriteWithOptions` accept the init property `PdfExportOptions.PageIndexes`, an ordered zero-based list within one OFD document. The original three-boolean CLR constructor and three-item Deconstruct remain. Null/empty retains the original all-pages behavior and output bytes. An explicit list retains repeats and order, at most1000 occurrences within existing object/text/image/link/work bounds. Multi-document input requires `documentIndex` when a nonempty list is supplied. The CLI uses one-based values:

```sh
Ofdrw.Cli convert-pdf source.ofd selected.pdf --pages 4,2,1,4
Ofdrw.Cli convert-pdf multiple.ofd selected.pdf --document 2 --pages 2,1
```

Complete document metadata, bookmarks/outlines and explicitly consented attachments/custom XML remain once per selected document. A repeated page appears as a new PDF page with its own link annotations; internal destinations bind to the first selected occurrence. A destination not exported is an explicit failure before writing a stream prefix or destination file. This is a deliberate conservative policy, not silent removal of navigation. Annotation flattening still requires `--flatten-annotations`; attachment embedding requires `--embed-attachments`. Signatures, restrictions, external actions and unsupported drawing/content retain their existing refusals. Export selection is not redaction.

Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, `ofdrw-converter/src/main/java/org/ofdrw/converter/export/PDFExporterPDFBox.java` (SHA256 `cd4ee677b02dc912f4bcecb724d9cd219054f05e0b6bc6cf4c6d1e9fd7cfe4aa`) and `PDFExporterIText.java` declare zero-based `export(int... indexes)`, with null/empty meaning all. Both construct a selected list, skip invalid indexes, and then overwrite it with `getPageList()` immediately before conversion. The .NET implementation honors explicit order and rejects invalid indexes. This is a useful adaptation of the declared contract, not a claim to reproduce those bugs or to port IText/PDFBox dependencies. Existing MIT and separate third-party NOTICE/OFL attributions remain.

The independent probe uses real Chinese pages and pypdf to inspect page order/text/boxes, named destinations and all repeated link destinations, attachments and atomic failures. Same-backend selected-versus-baseline pixels check selection only, not absolute visual parity or GUI clicks. Original Cairo170channels/max187 at tolerance0 and other historical false gates remain. Windows/macOS/GUI/PDF-UA/broad interoperability, full shaping/signatures and complete OFD-A remain unverified or unimplemented.

The107 package probe timer now uses its own monotonic variable; compressed-data offsets no longer overwrite it. Original107 timing reports stay frozen and remain invalid for that nested field. No past duration is retroactively recalculated.

Recovery uses a full validated logical index with actual bounded serial materialization of every path; cohort union identity is proven. It does not claim a simultaneous historical tree, original shared-inode layout or rerunning all old consumers. Source is independently reconstructed and built in fresh directories. The128MiB reserve and existing object/dependency caps remain unchanged.
