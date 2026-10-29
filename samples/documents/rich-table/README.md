# Rich text inside automatically paginated cells

This owned Chinese form uses two explicit font references and mixed5/4/3mm runs with red/blue/green text and0.1mm spacing. Spans share a baseline and wrap together inside a cell; they are not separate paragraphs. Plain index cells and exclusive PNG/JPEG image cells occupy the same rows. Changing paper width120→60mm reflows3→4pages, with repeated rich headers.

From repository root with .NET10 SDK, use fresh destinations:

```sh
mkdir -p artifacts/rich-table-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/rich-table/input.json artifacts/rich-table-example/source.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/rich-table/logo.png --image samples/documents/rich-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/rich-table-example/source.ofd artifacts/rich-table-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render artifacts/rich-table-example/source.ofd 1 240 200 artifacts/rich-table-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/rich-table/narrow-input.json artifacts/rich-table-example/narrow.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/rich-table/logo.png --image samples/documents/rich-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/rich-table-example/narrow.ofd artifacts/rich-table-example/narrow.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region artifacts/rich-table-example/source.ofd 1 0 0 120 100 > artifacts/rich-table-example/regions.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/rich-table/edit.json artifacts/rich-table-example/edited.ofd artifacts/rich-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/rich-table-example/edited.ofd artifacts/rich-table-example/edited.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/rich-table/replace.json artifacts/rich-table-example/replaced.ofd artifacts/rich-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/rich-table-example/replaced.ofd artifacts/rich-table-example/replaced.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- merge-ofd artifacts/rich-table-example/merged.ofd artifacts/rich-table-example/source.ofd artifacts/rich-table-example/narrow.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/rich-table-example/merged.ofd artifacts/rich-table-example/merged.pdf
```

API: `new FlowTableCell("") { Spans = new[] { new FlowSpan("中文", Size:5), new FlowSpan("ABC", Size:3) } }`. Text must be empty and Image null when Spans is nonnull; plain/rich/image alternatives never silently discard one another. Null Spans means the existing plain/image mode. An empty list refuses; one or more empty text spans form a measured blank line using the first resolved span's metrics and emit no text objects. Cell Style replaces table defaults as a whole; null span Font/Size/Color inherits that resolved style. LetterSpacing is finite0..100mm after every scalar, including the final scalar in measured width; the final gap is not a separate DeltaX entry. Horizontal alignment applies to the complete line, vertical alignment to all its line boxes.

All spans are snapshotted atomically at AddStyledTable, including CRLF normalization across styled/empty span boundaries. Each span must contain complete Unicode scalars; split surrogate pairs, missing glyphs, combining/complex scripts and ambiguous content refuse. Source line offsets are normalized UTF16 positions within the concatenated cell spans. MaxSpans is shared with AddRichParagraph and counts empty spans. Repeated headers count every output run/text object, glyph, line and work unit; existing cell/image/font/page/outline budgets remain. Oversized whole rows/header pairs refuse before output, with no clipping or dropped text. Generated OFD stores fixed TextObjects, not a recoverable rich table AST; field editing does not reflow the cell. Re-run source JSON for layout changes.

CLI adds optional `spans` arrays of the same FlowSpan fields to layout-table. Existing1MiB/depth32 JSON, unknown/duplicate refusal, explicit font/image arguments and image limits remain. Unrecognized weight/italic/span alignment fields reject; no font fallback/synthetic styles. The included plans target this exact deterministic document, and all twelve output hashes are recorded. The self-generated PNG/JPEG are original MIT test assets, while embedded fonts retain the included OFL copyright/license.

Pinned upstream has no automatic Table/rich Cell/merged-cell API. This is a bounded adapter of existing Paragraph/Span behavior into the .NET automatic table extension. Original add(String) snapshots paragraph defaults; add(Span) retains Span's own defaults, rather than .NET null-field inheritance. Original line metrics, empty/newline handling and dropping of oversized content differ; these are documented adaptations, not full Java parity. Mixed image and text within one cell, merged/spanned cells, row splitting, decorations and complex shaping remain absent/refuse. Source baselines are not visible ink/OCR/redaction. Native/Cairo/Splash content checks are limited; historical visual failures and unverified Windows/macOS/GUI/PDFUA/full-library acceptance remain.

![Actual first-page native output](preview.png)
