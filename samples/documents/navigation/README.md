# Inline bookmarks, hierarchical outlines and internal PDF destinations

Self-generated Chinese/English document navigation over the previous MIT/OFL mixed text/Path/PNG/attachment sample. No personal data/new font. `source.ofd` has six pages; `edited.ofd`/`edited.pdf` have seven pages after reorder, duplication and quarter turns. Two named bookmarks, nested open/closed outlines and five attachments coexist. `preview.png` is the actual first edited page, not a viewer UI. All eight payload hashes are in manifest.json; FONT-LICENSE.txt preserves the existing asset notice.

From the repository root with `.NET10`, choose new output files:

```sh
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/cli
artifacts/cli/Ofdrw.Cli edit-navigation samples/documents/navigation/navigation-plan.json artifacts/navigation-source.ofd samples/documents/attachment-pipeline/edited.ofd
artifacts/cli/Ofdrw.Cli inspect-navigation artifacts/navigation-source.ofd
artifacts/cli/Ofdrw.Cli edit-ofd samples/documents/navigation/page-plan.json artifacts/navigation-edited.ofd artifacts/navigation-source.ofd
artifacts/cli/Ofdrw.Cli convert-pdf artifacts/navigation-edited.ofd artifacts/navigation.pdf --flatten-annotations --embed-attachments
artifacts/cli/Ofdrw.Cli edit-navigation samples/documents/navigation/clear-plan.json artifacts/navigation-cleared.ofd artifacts/navigation-source.ofd
```

The navigation plan **replaces both whole arrays**; empty arrays explicitly clear them. Plan Page values are one-based current input page numbers, converted to actual PageIDs. XYZ Left/Top are both required, in existing page world millimetres; Zoom0/omitted retains zoom, otherwise0.1..64. Fit has no coordinates. Outline nodes can be targetless containers, direct Page targets, or Bookmark name targets; Children/Expanded/optional advisory Count are preserved. Named bookmark names are exact case-sensitive strings; outline titles may repeat.

Merge appends each participating reader/document's tree once, rebinds actual page IDs and points, and chooses the **first surviving output occurrence** when a page is duplicated. Cross-document bookmark Name conflicts refuse; no automatic rename or overwrite. Reorder/move and whole-page quarter turns preserve references, translating XYZ points with the page. Body-object transforms leave document coordinates fixed. Crop preserves world coordinates and rejects a point outside the resulting physical/application viewport. Deleting/not selecting any targeted page rejects Build; it never jumps to a nearby page or silently drops entries.

To intentionally remove navigation before such edits, put `{"action":"clear-navigation"}` in an edit-ofd plan. It clears all output navigation, including later inserted sources. Base and successfully inserted navigation documents remain registered, so deleting all their pages cannot silently discard navigation. Overlay with navigation is currently Unsupported until explicitly cleared. This does not clear attachments or redact underlying text/parts. Inputs must have valid supported navigation even when clearing. The dedicated editor retains OFD.xml/DocID/dates and other part bytes; general page editing continues its existing new-identity/date policy. Existing leaf annotation/attachment editors explicitly refuse navigation-bearing documents.

PDF writes named destinations and a hierarchical outline tree, not page hit-region links or scripts. Named destinations and EmbeddedFiles share one Catalog Names dictionary. PDF coordinates subtract target PhysicalBox origin, convert mm→pt and flipY; zoom is not multiplied. Signed visible-descendant Counts are computed from actual hierarchy/Expanded flags, not the source advisory Count999/77. Independent pypdf/PDFBox resolve pages/coordinates; Poppler still extracts every attachment. No GUI click/PDFUA/standard certification is claimed.

Limits:256bookmarks/512outline occurrences/depth16/64KiB text per model and merged output; reader shared distinct128definitions/4096outline occurrences/2048bookmarks/1MiB text plus128MiB cumulative Document.xml model-input work (including failed reads). Canonical part aliases share one immutable model/validation; known validation failures are cached too. Missing/foreign/duplicate targets, unsupported FitH/V/R or partial XYZ, DO/PO/external/Region/multiple actions fail explicitly. Windows/macOS/GUI/full format compatibility/signatures are unverified; old rendering failures remain in docs/INCREMENT-26.md.
