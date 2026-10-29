# Horizontal spans in an automatically paginated table

This owned Chinese form has four logical columns. Its repeated header is one cell spanning all four; body rows mix three physical cells (1+2+1) and two (2+2). Covered vertical dividers disappear within each row while horizontal boundaries remain. Text/image/caption blocks wrap to the combined column width. Width120→60mm reflows3→4pages; the duplicated/rotated edit has4pages and the merge7. Actual products: [OFD](source.ofd), [PDF](source.pdf), [native preview](preview.png).

**Full visual acceptance remains false.** Limited native/Cairo/Splash colored-text and image-interior checks pass here. The separate increment50 regression retains three failed Splash whitespace-underline samples (255 versus required<235) and its intentional workflow exit1. Historical PDF visual failures remain.

From repository root with .NET10 SDK, use fresh destinations. Disable SDK development-certificate generation before building; keep your existing CLI home. These twelve CLI commands reproduce the twelve hashes in [expected-outputs.json](expected-outputs.json):

```sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
mkdir -p artifacts/column-span-table-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/column-span-table/input.json artifacts/column-span-table-example/source.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/column-span-table/logo.png --image samples/documents/column-span-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/column-span-table-example/source.ofd artifacts/column-span-table-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render artifacts/column-span-table-example/source.ofd 1 240 240 artifacts/column-span-table-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/column-span-table/narrow-input.json artifacts/column-span-table-example/narrow.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/column-span-table/logo.png --image samples/documents/column-span-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/column-span-table-example/narrow.ofd artifacts/column-span-table-example/narrow.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region artifacts/column-span-table-example/source.ofd 1 0 0 120 120 > artifacts/column-span-table-example/regions.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/column-span-table/edit.json artifacts/column-span-table-example/edited.ofd artifacts/column-span-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/column-span-table-example/edited.ofd artifacts/column-span-table-example/edited.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/column-span-table/replace.json artifacts/column-span-table-example/replaced.ofd artifacts/column-span-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/column-span-table-example/replaced.ofd artifacts/column-span-table-example/replaced.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- merge-ofd artifacts/column-span-table-example/merged.ofd artifacts/column-span-table-example/source.ofd artifacts/column-span-table-example/narrow.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/column-span-table-example/merged.ofd artifacts/column-span-table-example/merged.pdf
```

API: `new FlowTableCell("标题") { ColumnSpan = 4 }`. ColumnSpan is an init property, defaults to1 and accepts integers1..16. JSON uses `"columnSpan":4`. Each row lists only its actual physical cells, and the sum of their spans must exactly equal columnWeights.Count; do not add covered-cell placeholders. Holes, overflow, invalid span values and vertical-span fields refuse.

A spanned cell uses the sum of covered base-column widths, with padding applied once. Its plain/rich/image/content-block mode retains existing rules. Row-local vertical borders omit covered dividers; horizontal borders remain. FlowLine.Column reports the logical starting column; ContentIndex and per-block source offsets retain their existing meaning. MaxCells still charges rows×logical-column-count, so spanning cannot bypass that budget. Whole unsplit rows, repeated-header fit and all shared font/image/text/block/decoration/work budgets remain.

This is a bounded geometric adapter: the pinned upstream has no column-span/Table API. Wider original Cell/Paragraph/Img controls support geometry comparisons, not a claim to port a nonexistent colspan model. RowSpan, arbitrary merge editing, nested tables, row splitting, complex shaping and full Table parity remain absent. Generated OFD has fixed objects rather than a recoverable layout AST; edits do not reflow cells. Rerun JSON for layout changes.

The functional workflow has68steps (66CLI calls plus2PDF renders), including a full16-column single-cell control. Independent grid geometry, ordered PDF Unicode/TJ and image payload checks pass; native quarter-turn/merge buffers have zero error. Ordinary PDF extraction may infer spaces. Windows/macOS/GUI/PDFUA and full-library compatibility remain unverified. MIT image assets and font OFL/copyright notices are retained. See [increment52](../../../docs/INCREMENT-52.md).

![Actual first-page native output](preview.png)
