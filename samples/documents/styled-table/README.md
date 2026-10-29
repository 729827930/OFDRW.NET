# Automatically paginated styled cells

This owned Chinese form uses two explicit OFL font references, independent cell sizes/colors/horizontal alignment and top/center/bottom placement. It generates three pages at120mm paper width and four at60mm. Rows grow to measured text or the largest cell `minimumHeight`; a row stays whole and the first header repeats. No coordinates are supplied for individual text lines.

From repository root with .NET10 SDK, use fresh destinations:

```sh
mkdir -p artifacts/styled-table-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/styled-table/input.json artifacts/styled-table-example/source.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/styled-table-example/source.ofd artifacts/styled-table-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render artifacts/styled-table-example/source.ofd 1 240 200 artifacts/styled-table-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/styled-table/narrow-input.json artifacts/styled-table-example/narrow.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/styled-table-example/narrow.ofd artifacts/styled-table-example/narrow.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region artifacts/styled-table-example/source.ofd 1 0 0 120 100 > artifacts/styled-table-example/regions.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/styled-table/edit.json artifacts/styled-table-example/edited.ofd artifacts/styled-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/styled-table-example/edited.ofd artifacts/styled-table-example/edited.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/styled-table/replace.json artifacts/styled-table-example/replaced.ofd artifacts/styled-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/styled-table-example/replaced.ofd artifacts/styled-table-example/replaced.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- merge-ofd artifacts/styled-table-example/merged.ofd artifacts/styled-table-example/source.ofd artifacts/styled-table-example/narrow.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/styled-table-example/merged.ofd artifacts/styled-table-example/merged.pdf
```

`layout-table input.json output.ofd font1 [font2 ... font16]` accepts bounded UTF8 JSON (1MiB, depth32), rejects duplicate/unknown members, and uses1-based explicit font indices. Enums use named strings (`left`, `center`, `right`; `top`, `center`, `bottom`) with the standard .NET case-insensitive matching; numeric enums refuse. Colors are3/4 integer byte arrays. Optional `info.docId` fixes package identity for reproducibility; absent identity is generated. The included edit plans refer to the stable object IDs in this exact input. `expected-outputs.json` records all twelve actual output hashes.

API: `AddStyledTable(rows, weights, defaults, padding, repeatHeader)` with immutable `FlowTableCell(Text, Style?, VerticalAlignment=Center, MinimumHeight=0)`. A cell Style replaces the default style as a whole; null uses table defaults. MinimumHeight is whole-cell millimetres including padding, finite0..5000. Content can grow beyond it; no truncation. Existing `AddTable` retains top alignment and legacy bytes, including the old four-argument `TableTextStyle` constructor/deconstruction. Source/work/prepared/emitted-line/glyph/text-object/page/font/cell limits count repeated headers. Oversized rows/header pairs and unsupported glyphs/scripts fail before output.

Pinned upstream has only paragraph left/right/center, so this is not a justification port. Original Cell's fixed Canvas baseline uses `(fontSize+lineSpace)*lineCount`; this adapter uses font/outline-measured line boxes and automatic whole-row pagination. It rejects invalid/null vertical values and overflow, where original Java may draw outside the cell. Empty strings keep a measured blank line and minimum height, and emit no text object. Trailing blank lines and CRLF retain the existing flow contract. Row splitting, spanning/merging cells, rich/image cell content, fixed-height clipping, synthesized bold/italic, decorations, full Cell/Canvas API and complex shaping remain unsupported or absent.

Source-baseline extraction is not visible ink/OCR/redaction. PDF uses selected vector outlines and hidden searchable Unicode, not original font programs. Independent pypdf ToUnicode/TJ decoding preserves exact source characters; ordinary PDF extraction can infer extra spaces between columns. Native/Cairo/Splash colored-line checks prove actual content presence, not full visual parity. All historical visual failures remain; Windows/macOS/GUI/PDFUA/full-library acceptance is unverified. See [increment47 evidence](../../../docs/INCREMENT-47.md) and the included font copyright/license.

![Actual first-page native render](preview.png)
