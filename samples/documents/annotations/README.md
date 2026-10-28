# Owned rectangle annotation sample

This folder contains self-generated two-page OFD files with real Chinese text, a template, an authored image and three separate filled rectangle Path annotations. No personal data or upstream test asset with uncertain rights is included. Code/graphics use the repository MIT license; the unchanged embedded renamed LayoutCJK font uses the complete [SIL OFL1.1](FONT-LICENSE.txt), Adobe copyright and provenance in [the test fixture](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json). The manifest records every payload hash and font hash.

- [source.ofd](source.ofd): original body/template/font/image.
- [edit-plan.json](edit-plan.json): explicit dates, Unicode Remark metadata, RGB8+alpha and editable ReadOnly=false.
- [edited.ofd](edited.ofd): separate index and PageAnnot files, page-ID references, ordered appearance overlays; body/resources remain byte-identical.
- [edited.pdf](edited.pdf): actual two-page searchable vector PDF with visible rectangles statically flattened; no interactive PDF comments.
- [preview.png](preview.png): page1 rendered independently by Poppler Cairo.

From the repository root, create `artifacts`, then run:

```sh
dotnet run --project samples/Ofdrw.Cli -- edit-annots samples/documents/annotations/edit-plan.json artifacts/annotated.ofd samples/documents/annotations/source.ofd
dotnet run --project samples/Ofdrw.Cli -- inspect-annots artifacts/annotated.ofd
dotnet run --project samples/Ofdrw.Cli -- convert-pdf artifacts/annotated.ofd artifacts/annotated.pdf --flatten-annotations
```

The output OFD/PDF are deterministic and match the committed sample hashes. Existing targets are protected. Use `inspect-annots` IDs before update/move/remove; these IDs belong only to this source. Plan keys are case-sensitive. Add/update require all Boundary[4], Color[r,g,b,a], Creator and LastModDate fields; omit Remark to clear it. Move requires Action/Page/Id/Destination; remove requires Action/Page/Id. Page numbers start at1, stored PageID is the document's actual ID. Update keeps order, move appends, same-page move does nothing. ReadOnly defaults true and cannot be bypassed by an update that attempts to unlock it. Date inputs here are canonical yyyy-MM-dd.

Only the selected rectangle Path appearance and default print/zoom/rotation behavior are supported. Other annotations and signed input reject. PDF conversion without `--flatten-annotations` rejects annotated input. Removing/hiding/cropping is not redaction; unused resources may remain. Win/macOS/GUI/PDFUA and general annotation interoperability remain unverified. The historical text-edit samples and their fixed commit links remain unchanged.

Original Java reference boundary: page1 canonical PathObject.Alpha overlays pass the same pixel gate with the embedded CJK font. Its current AWT renderer draws the nonzero PhysicalBox origin on page2 with an offset; that separate original-renderer comparison remains failed and is documented in [increment18](../../../docs/INCREMENT-18.md). Managed preview and independent PDF renderers retain the correct tested page-world viewport. Full Java visual agreement is not claimed.
