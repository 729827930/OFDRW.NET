# Text, image and caption blocks in one paginated cell

This owned Chinese form stacks rich text, an explicit PNG/JPEG image and a caption within one cell. Independent gaps, a final0.75mm gap and bottom alignment participate in the whole cell height. Changing width120→60mm reflows3→4pages; the duplicated/rotated edit has4pages and the merge7. Actual products: [OFD](source.ofd), [PDF](source.pdf), [native preview](preview.png).

**Full visual acceptance remains false.** Limited native/Cairo/Splash colored-text and image-interior checks pass for this sample; they do not prove complete visual parity. The separate increment50 regression still fails its original three whitespace-underline Splash samples (255 versus required<235), and its workflow intentionally exits1. Historical PDF visual failures remain.

From repository root with .NET10 SDK, use fresh destinations. These twelve CLI commands reproduce the twelve SHA256 values in [expected-outputs.json](expected-outputs.json):

```sh
mkdir -p artifacts/cell-block-table-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/cell-block-table/input.json artifacts/cell-block-table-example/source.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/cell-block-table/logo.png --image samples/documents/cell-block-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/cell-block-table-example/source.ofd artifacts/cell-block-table-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render artifacts/cell-block-table-example/source.ofd 1 240 240 artifacts/cell-block-table-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/cell-block-table/narrow-input.json artifacts/cell-block-table-example/narrow.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/cell-block-table/logo.png --image samples/documents/cell-block-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/cell-block-table-example/narrow.ofd artifacts/cell-block-table-example/narrow.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region artifacts/cell-block-table-example/source.ofd 1 0 0 120 120 > artifacts/cell-block-table-example/regions.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/cell-block-table/edit.json artifacts/cell-block-table-example/edited.ofd artifacts/cell-block-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/cell-block-table-example/edited.ofd artifacts/cell-block-table-example/edited.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/cell-block-table/replace.json artifacts/cell-block-table-example/replaced.ofd artifacts/cell-block-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/cell-block-table-example/replaced.ofd artifacts/cell-block-table-example/replaced.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- merge-ofd artifacts/cell-block-table-example/merged.ofd artifacts/cell-block-table-example/source.ofd artifacts/cell-block-table-example/narrow.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/cell-block-table-example/merged.ofd artifacts/cell-block-table-example/merged.pdf
```

API: `new FlowTableCell("") { Content = new[] { new FlowCellBlock(Text:"正文", After:1), new FlowCellBlock(Image:image, After:1), new FlowCellBlock(Text:"图片说明", After:0.75) } }`. Content contains1..64 nonnested blocks, each with exactly one Text, Spans or Image payload. The outer cell must have empty Text and null Spans/Image. Existing legacy plain/rich/image alternatives retain their exclusivity.

A block Style replaces the complete resolved cell style; null span Font/Size/Color fields inherit that block style. Image blocks require null Style and explicit image dimensions/alignment. After is finite0..100mm and counts even after the last block. Vertical alignment applies to the complete stack, including gaps; minimum cell height, whole unsplit rows and repeated-header fit still apply. Oversized rows/header pairs refuse rather than drop or clip content.

MaxCellContentBlocks defaults to20000, aggregating staged source blocks across tables. Existing spans/decorations/text/glyph/line/work/image/binary/font/page budgets remain. Caller content is snapshotted; invalid later blocks do not commit earlier reservations. FlowLine.ContentIndex identifies the block in this mode, with SourceStart a normalized UTF16 offset local to that block; legacy CLI JSON omits the nullable field.

The pinned upstream StreamCollect default-block subset motivates this bounded adapter; upstream Cell still selects its image over its text and has no mixed block model. DivContainer is only an empty marker interface and there is no upstream automatic Table model. This is not full Java Cell parity. Nesting, floats, inline images, spanning/merged cells, row splitting, complex shaping and a recoverable layout AST remain absent. Generated OFD stores fixed objects; editing does not reflow source blocks. Rerun JSON for layout changes.

Independent PDF Unicode/TJ and payload checks preserve ordered source text, decoded PNG RGB and original JPEG bytes. Ordinary PDF extraction may infer spaces. Native quarter-turn and merged comparisons have zero error. Windows/macOS/GUI/PDFUA and full-library compatibility remain unverified. Original MIT image assets and font OFL/copyright notices are retained. See [increment51](../../../docs/INCREMENT-51.md).

![Actual first-page native output](preview.png)
