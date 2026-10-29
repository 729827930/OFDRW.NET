# Region text extraction from a real form

The owned two-page OFD contains Chinese and Latin text, a shared text template, PageBlock content and a nested text Composite. The PDF is real searchable vector output. The embedded font uses the existing audited OFL CJK subset; see OFL.txt and repository font provenance.

From the repository root with .NET10 SDK, use fresh output paths:

```sh
mkdir -p artifacts/region-text-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region samples/documents/region-text/source.ofd 1 5 20 70 10 > artifacts/region-text-example/field.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region samples/documents/region-text/source.ofd 1 0 0 100 80 --include-templates > artifacts/region-text-example/expanded.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf samples/documents/region-text/source.ofd artifacts/region-text-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render samples/documents/region-text/source.ofd 1 200 160 artifacts/region-text-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/region-text/edit.json artifacts/region-text-example/edited.ofd samples/documents/region-text/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/region-text-example/edited.ofd artifacts/region-text-example/edited.pdf
```

field.json contains `ABC123`. Expanded source order is `中文`, `中文测试`, `ABC123`, `ABC123`: one template run, two body runs and one nested vector run. The plan duplicates and quarter-turns page1. The same field moves from rectangle(5,20,70,10) to(50,5,10,70) on page2. Coordinates are world millimetres; page numbers start at1, the optional document index at0. Expected output hashes are recorded separately.

The API is `reader.GetPageTextInRegion(1, new Box(5,20,70,10))`. Returned immutable hits identify source part, scope occurrence, object, TextCode and selected Unicode scalars with UTF16 offsets/baseline points. SourceInstance distinguishes occurrences within this query; it is not a persistent edit selector. Default scope matches direct host/PageBlock extraction. `--include-templates` additionally includes supported template/vector instances; annotation text is excluded and existing scene preflight restrictions still apply.

Selection tests baseline origins: left/top inclusive, right/bottom exclusive. It is source text extraction, not glyph ink intersection, visual reading order, OCR or redaction. Hidden, clipped and off-page source text may be returned; crop does not remove source content. Each nonempty TextCode requires explicit X/Y; inherited anchors, CGTransform and unsupported read/character direction semantics refuse. DeltaX/Y support bounded positive g repeats, last-value padding and absent-axis zero. Whole supplementary scalars remain intact. No font/system fallback is needed for this source-coordinate query, even though rendering this sample uses its embedded font.

Native source/rotated/merged buffers and independent PDF text/order checks pass. Fixed upstream Java sources independently extracted `ABC123` from both form pages; seven direct model controls also pass. .NET intentionally preserves whole Unicode scalars and whitespace, uses bounded doubles instead of Java Float deltas, and accepts double regions instead of integer Rectangle. No unqualified Java filter parity is claimed. 529suite/23clean-publish checks and32actual lifecycle calls pass; query/work/snapshot/output and reader aggregate limits are explicit. The positive tiny-region/large-origin edge is covered without epsilon or snapping.

All older PDF/backend visual failures remain; this feature does not modify painting. Windows/macOS/GUI/PDFUA/full library acceptance remain unverified. See docs/INCREMENT-45.md.

![Actual native form](preview.png)
