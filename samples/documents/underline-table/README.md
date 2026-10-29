# Underlined rich text in paginated cells

**Visual acceptance fails:** at 240×200, three whitespace underline samples are native159/Cairo0/Splash255; each must be below235. Splash fails all three. The workflow intentionally returns1 even though all44CLI calls reach expected exits and functionalPassed is true. No threshold, padding or reference was changed.

This owned Chinese form combines plain, rich and exclusive PNG/JPEG cells, mixed fonts/sizes/RGBA, spacing and repeated underlined headers. Width120→60mm reflows3→4pages; the duplicated/rotated edit has4pages and the merge7. Actual products: [OFD](source.ofd), [PDF](source.pdf), [preview](preview.png). The preview is native rendering, not proof of PDF parity.

From repository root with .NET10 SDK, use fresh destinations. These twelve CLI commands reproduce the twelve hashes in [expected-outputs.json](expected-outputs.json):

```sh
mkdir -p artifacts/underline-table-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/underline-table/input.json artifacts/underline-table-example/source.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/underline-table/logo.png --image samples/documents/underline-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/underline-table-example/source.ofd artifacts/underline-table-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render artifacts/underline-table-example/source.ofd 1 240 200 artifacts/underline-table-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/underline-table/narrow-input.json artifacts/underline-table-example/narrow.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/underline-table/logo.png --image samples/documents/underline-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/underline-table-example/narrow.ofd artifacts/underline-table-example/narrow.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region artifacts/underline-table-example/source.ofd 1 0 0 120 100 > artifacts/underline-table-example/regions.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/underline-table/edit.json artifacts/underline-table-example/edited.ofd artifacts/underline-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/underline-table-example/edited.ofd artifacts/underline-table-example/edited.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/underline-table/replace.json artifacts/underline-table-example/replaced.ofd artifacts/underline-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/underline-table-example/replaced.ofd artifacts/underline-table-example/replaced.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- merge-ofd artifacts/underline-table-example/merged.ofd artifacts/underline-table-example/source.ofd artifacts/underline-table-example/narrow.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/underline-table-example/merged.ofd artifacts/underline-table-example/merged.pdf
```

API: `new FlowSpan("中文", Size:5) { Underline = new FlowUnderline(Offset:1.2, Width:0) }`. JSON accepts `"underline": {"offset":1.2,"width":0}`; `{}` selects defaults. Offset is finite−100..100mm; width0 means automatic5%of resolved font size, otherwise finite0.001..100mm. The butt-ended path follows the text object, uses the same RGBA and covers the complete run advance including final letter spacing. Positive offset is below the baseline. Stroke-aware line boxes include the underline extent; this is a bounded adaptation from original TextBoundary clipping.

Paragraphs and rich cells share the implementation. Empty or zero-advance runs add no decoration path/height. Tiny unrepresentable geometry rejects; MaxDecorations defaults to20000 and aggregates paragraphs/cells/repeated headers. Budget failures raise explicit errors before writing output; unrepresentable or unfit geometry returns Unsupported. Strict JSON still rejects unknown/duplicate fields and ambiguous plain/rich/image content; no synthetic styles or font fallback.

Generated OFD contains fixed TextObjects and independent PathObjects, without a recoverable layout AST. Editing decorated text does not update its underline path or reflow it: rerun the source JSON. The replacement plan intentionally edits a plain number. Rotation and merge preserve existing geometry. Original Cell underline uses different original-font/30 and offset×3.2 rules and is not implemented here. Strikeout, merged cells, mixed image/text cells and complex shaping remain unsupported.

Independent PDF Unicode/TJ and image payload checks pass; native quarter-turn and merge comparisons have zero differences. These checks and cropped RGB samples do not establish complete visual compatibility. A raw independent PDF using the exact5.94mm clip also loses the Splash underline while the unclipped control is visible; this is diagnostic evidence, not grounds to waive the gate. Windows/macOS/GUI/PDFUA and full-library acceptance remain unverified. Original MIT images and font OFL/copyright notices are included; see [increment50](../../../docs/INCREMENT-50.md).

![Actual first-page native output](preview.png)
