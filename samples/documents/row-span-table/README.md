# Rectangular row spans in an automatically paginated Chinese table

This self-generated form uses four logical columns. Each pair of body rows has a label and image spanning both rows, alongside two ordinary wider content cells. The connected pair stays together on one page. Covered horizontal and vertical dividers are absent. Repeated headers remain independent. Width120→60mm reflows4→8pages; duplicate/quarter-turn editing gives5pages and merging12. Actual [OFD](source.ofd), [PDF](source.pdf), [native preview](preview.png).

From repository root with .NET10 SDK, use fresh destinations and an existing CLI home. Disable development-certificate generation before any SDK command. In the selected execution environment first source `/tmp/ofdrw-env42.sh`, explicitly retain `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and `DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home`; no alternate home or escalation. These twelve commands reproduce [expected-outputs.json](expected-outputs.json):

```sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
mkdir -p artifacts/row-span-table-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/row-span-table/input.json artifacts/row-span-table-example/source.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/row-span-table/logo.png --image samples/documents/row-span-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/row-span-table-example/source.ofd artifacts/row-span-table-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render artifacts/row-span-table-example/source.ofd 1 240 260 artifacts/row-span-table-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/row-span-table/narrow-input.json artifacts/row-span-table-example/narrow.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/row-span-table/logo.png --image samples/documents/row-span-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/row-span-table-example/narrow.ofd artifacts/row-span-table-example/narrow.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region artifacts/row-span-table-example/source.ofd 1 0 0 120 130 > artifacts/row-span-table-example/regions.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/row-span-table/edit.json artifacts/row-span-table-example/edited.ofd artifacts/row-span-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/row-span-table-example/edited.ofd artifacts/row-span-table-example/edited.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/row-span-table/replace.json artifacts/row-span-table-example/replaced.ofd artifacts/row-span-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/row-span-table-example/replaced.ofd artifacts/row-span-table-example/replaced.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- merge-ofd artifacts/row-span-table-example/merged.ofd artifacts/row-span-table-example/source.ofd artifacts/row-span-table-example/narrow.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/row-span-table-example/merged.ofd artifacts/row-span-table-example/merged.pdf
```

API: `new FlowTableCell("中文") { RowSpan = 2, ColumnSpan = 1 }`. JSON uses `"rowSpan":2`. Both init properties default to1 and accept integers1..16. Origins are placed at the first unoccupied logical column; a rectangle cannot cross another occupied slot. Omit covered cells in later rows; `[]` is accepted only for an entirely covered row. Every logical slot must be covered exactly once. A repeated header cannot span body rows.

Each logical row starts at max(0.2mm, twice padding) or its single-row content/minimum height, whichever is larger. Spanning requirements are then met in source order by adding only the deficit to their final covered row. MinimumHeight and vertical alignment apply to the whole spanning rectangle; padding is applied once. A connected rowspan group is unsplit; a group plus repeated header that cannot fit a fresh page fails explicitly. Source lines retain origin Row/Column and block-local ContentIndex. Source cell budget still charges rows×logicalcolumns; repeated output shares existing image/text/glyph/decoration/work budgets.

This is a bounded .NET geometry adapter. The pinned upstream has no automatic Table/rowspan API; original Cell/Paragraph/Canvas/Img behavior is the reference, not a claim of API parity. No arbitrary fixed-document table merge editing, row splitting, nested tables, inline images, complex shaping or full compatibility is claimed. OFD stores fixed objects; editing does not reconstruct/reflow cells. Rerun JSON for layout changes. Unsupported script/missing glyph and invalid spans fail rather than discarding content.

The39-step workflow includes37CLI calls and two independent PDF renders. Independent rectangular grid/FontTools metrics/ordered PDF text/image payloads and native quarter-turn/merge checks pass. Limited image-interior samples agree across native/Cairo/Splash. **Full visual acceptance remains false**: all historical thresholds and failed backend gates, including three increment50 Splash underlines and its exit1, remain unchanged. Windows/macOS/GUI/PDFUA are unverified. MIT-owned image data and OFL font rights/notices are retained. See [increment53](../../../docs/INCREMENT-53.md).

![Actual first-page native output](preview.png)
