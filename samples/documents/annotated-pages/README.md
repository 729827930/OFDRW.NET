# Owned annotated page workflow

Self-generated real CJK/template/image OFDs with separate filled rectangle Path annotations, overlapping translucent rectangles, original dates/remarks/ReadOnly flags and deliberate document RGB/page GRAY16 ID collisions. No personal data is included. Code/pixels are MIT; the unchanged embedded audited renamed LayoutCJK font is SIL OFL1.1 with Adobe copyright. Full [font license](FONT-LICENSE.txt) and [provenance](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json) are retained. No extra standalone font is copied.

From the repository root, create artifacts and run:

```sh
dotnet run --project samples/Ofdrw.Cli -- merge-ofd artifacts/annotated-merged.ofd samples/documents/annotated-pages/source-a.ofd samples/documents/annotated-pages/source-b.ofd
dotnet run --project samples/Ofdrw.Cli -- edit-ofd samples/documents/annotated-pages/edit-plan.json artifacts/annotated-edited.ofd artifacts/annotated-merged.ofd samples/documents/annotated-pages/source-b.ofd
dotnet run --project samples/Ofdrw.Cli -- inspect-annots artifacts/annotated-edited.ofd
dotnet run --project samples/Ofdrw.Cli -- convert-pdf artifacts/annotated-edited.ofd artifacts/annotated-edited.pdf --flatten-annotations
```

These commands reproduce the exact committed [merged OFD](merged.ofd), [edited OFD](edited.ofd) and [four-page PDF](edited.pdf) hashes in [manifest.json](manifest.json). The plan reopens merged output, duplicates/inserts/moves/removes/reorders pages and crops page1. [Preview](preview.png) is the independently rendered cropped first page; later PDF pages include visible Chinese text. Source font/image bytes and metadata remain; no interactive PDF comments are generated and remarks do not become PDF body text. Existing files are protected.

Crop changes the viewport, retaining original world annotation bounds and even off-page text/data. ReadOnly annotation content remains locked in the dedicated annotation editor, but whole-page copying/deletion is allowed. None of this is redaction. Current increment20 also supports rectangle annotations with quarter-turn/body object/text editing, and overlay with explicit annotationLayers tier consent; see ../annotation-composition/README.md. Other annotation appearances and signed input explicitly reject. Full shaping/fonts/Win/macOS/GUI/PDFUA/signatures remain unverified.

Original Java reference rendering retains its known nonzero PhysicalBox origin bug. The cropped-page Java comparison remains false; managed native/Cairo/Splash viewport comparisons pass unchanged gates. Old samples in annotations and text-edit folders and their historical commit links remain intact. See [increment19](../../../docs/INCREMENT-19.md) for exact supported semantics, resource budgets and unresolved comparisons.
