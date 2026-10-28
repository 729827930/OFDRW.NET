# Owned rectangle annotation composition

Self-generated two-page Chinese/template/image source documents with separate filled rectangle Path annotations, original dates/remarks/ReadOnly and deliberate document-RGB/page-GRAY ID collisions. Text/pixels/code are MIT; embedded unchanged renamed LayoutCJK is audited SIL OFL1.1 (Adobe copyright), with [font license](FONT-LICENSE.txt) and [provenance](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json). No personal data or extra standalone font is included.

From the repository root, create `artifacts` then run:

```sh
dotnet run --project samples/Ofdrw.Cli -- edit-ofd samples/documents/annotation-composition/edit-plan.json artifacts/annotation-composed.ofd samples/documents/annotation-composition/source-a.ofd samples/documents/annotation-composition/source-b.ofd
dotnet run --project samples/Ofdrw.Cli -- inspect-annots artifacts/annotation-composed.ofd
dotnet run --project samples/Ofdrw.Cli -- convert-pdf artifacts/annotation-composed.ofd artifacts/annotation-composed.pdf --flatten-annotations
```

These commands reproduce exact [edited.ofd](edited.ofd) and [edited.pdf](edited.pdf) hashes in [manifest.json](manifest.json). [Preview](preview.png) is Cairo page1. Page1 replaces measured CJK text, transforms/recolors a body path, rotates clockwise90°, then overlays sourceB page2 using its original nonzero world coordinates plus(-20,-30). Page2 rotates270°. The resulting two-page PDF retains searchable Unicode in body source order, once per run. Annotation remarks remain metadata in the OFD and do not become searchable PDF body text or interactive PDF comments.

`annotationLayers:true` explicitly agrees to stacking all body pieces first, then all annotations. `behind` orders pieces within both tiers; it cannot interleave a source body above another source's annotation. Annotations remain separate index/PageAnnot structures with fresh page/annotation/child IDs, full rectangle boundaries and source physical/application clips. Whole-page copying preserves ReadOnly/dates; dedicated leaf editing still refuses ReadOnly. Body edits do not edit annotations. Materialize/reopen/inspect mixed output before selecting body objects.

This is a bounded supported workflow, not all-annotation or full OFDRW compatibility. The visual report remains **false**: one composed Cairo buffer has max channel error2 versus fixed tolerance1; all native/Splash annotation oracle buffers meet1. Original Java reads metadata but its actual AWT full rotation controls fail, including zero-origin pages; historical nonzero-origin, wideSplash and extraTTF failures remain. No reference coordinates or thresholds were adjusted. Cropping/deletion/hiding are not redaction; off-viewport/hidden text and unused resources can remain. Signatures, complex shaping, arbitrary appearances/clip paths, Windows/macOS/GUI/PDFUA are unverified or unsupported. See [increment20](../../../docs/INCREMENT-20.md).
