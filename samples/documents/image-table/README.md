# Automatically paginated text and image cells

This owned Chinese form mixes real PNG/JPEG resources and measured text. It generates three pages at120mm and four at60mm width. The header logo repeats; body images exercise top/center/bottom and left/center/right. Both image dimensions are explicit,8x6mm; the4x2PNG and8x8grayJPEG deliberately demonstrate independent dimensions rather than implicit aspect fitting. Source assets are self-generated MIT fixtures, not personal photographs.

From repository root with .NET10 SDK, use fresh destinations:

```sh
mkdir -p artifacts/image-table-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/image-table/input.json artifacts/image-table-example/source.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/image-table/logo.png --image samples/documents/image-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/image-table-example/source.ofd artifacts/image-table-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render artifacts/image-table-example/source.ofd 1 240 200 artifacts/image-table-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/image-table/narrow-input.json artifacts/image-table-example/narrow.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf --image samples/documents/image-table/logo.png --image samples/documents/image-table/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/image-table-example/narrow.ofd artifacts/image-table-example/narrow.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region artifacts/image-table-example/source.ofd 1 0 0 120 100 > artifacts/image-table-example/regions.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/image-table/edit.json artifacts/image-table-example/edited.ofd artifacts/image-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/image-table-example/edited.ofd artifacts/image-table-example/edited.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/image-table/replace.json artifacts/image-table-example/replaced.ofd artifacts/image-table-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/image-table-example/replaced.ofd artifacts/image-table-example/replaced.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- merge-ofd artifacts/image-table-example/merged.ofd artifacts/image-table-example/source.ofd artifacts/image-table-example/narrow.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/image-table-example/merged.ofd artifacts/image-table-example/merged.pdf
```

`layout-table input.json output.ofd font1 [font2 ... font16] [--image path ...]` retains old text-only inputs. All fonts precede image flags. Each image JSON contains only1-based `resource`, explicit positive `width`, `height`, optional named `alignment` (default left). It refers to an explicitly provided image argument; there are no JSON paths/URLs, hidden file lookup or external fetch. Missing/out-of-range/unused resources reject, including unused files before opening them. UTF8 JSON remains1MiB/depth32 with unknown/duplicate members refused, named case-insensitive enums, numeric enums refused and RGB/A byte colors. Plans refer to object IDs in this exact deterministic input; twelve outputs have exact hashes in expected-outputs.json.

API: construct `FlowImageAsset(encodedBytes)` once, then use `new FlowTableCell("") { Image = new(asset, width, height, FlowAlignment.Center) }`. Assets actually decode before snapshotting and expose only dimensions. Reuse one asset for one resource per Build, including repeated headers. A cell retains common VerticalAlignment/MinimumHeight; Image owns its horizontal alignment. Text must be empty and Style null for image cells, so text/style is never silently discarded. A valid table default font is still required. The original four-argument cell constructor/deconstruction remains. FlowResult.Lines reports text lines, not fictitious image lines.

Both dimensions must be finite, positive and<=5000mm. The row grows to image height+padding or minimum height. Images must fit inner column width and complete row/header pair must fit a fresh page; no clipping/implicit scaling. PNG/JPEG are limited to the existing decoder subsets,32MiB/4MP per asset. Input table image occurrences, including duplicate asset references, count toward existing64MiB aggregate binary/8MP/MaxImages limits with fonts and ordinary image blocks. Every emitted image occurrence—including repeated headers and ordinary image blocks—also counts against MaxImages and8MP; no budget increase. Constructor/cell failures leave document reservations/output streams intact. Resource identity and caches are per Build.

Pinned Java Cell allows explicit independent dimensions and equivalent alignment. Its natural/partial size fallback uses3.78pixels/mm plus XML rounding; that fallback, automatic fit/aspect preservation and overflow drawing are not implemented here. Null alignments, mixed text/image, rich/spanned/merged cells, row splitting, decoration and general Canvas parity remain absent or refuse. Source-baseline text is not visible ink/OCR/redaction. Existing PDF vector outline/hidden Unicode and font license limits remain. Exact interior image samples and colored text presence on native/Cairo/Splash are limited checks, not full visual parity; every historical failed visual gate remains. Windows/macOS/GUI/PDFUA/full-library acceptance is unverified.

![Actual first page](preview.png)
