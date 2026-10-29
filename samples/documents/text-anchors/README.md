# Inherited text anchors in a real form

This owned two-page form contains Chinese/Latin multi-TextCode text, an empty anchor reset, a template, image and two-level vector resource. Page2 also exercises HScale1.1. Four host codes are `中文` (X2,Y7), `测试` (Y19 only), empty text (X22 only), and `ABC123` (Y35 only). Thus `测试` begins at world(7,31), and the empty code moves the final field to(27,47). Per-character advances never become the next code's origin.

From repository root with .NET10 SDK, use fresh output paths:

```sh
mkdir -p artifacts/text-anchors-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region samples/documents/text-anchors/source.ofd 1 5 29 20 6 > artifacts/text-anchors-example/second-line.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region samples/documents/text-anchors/source.ofd 1 25 43 25 10 > artifacts/text-anchors-example/field.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region samples/documents/text-anchors/source.ofd 1 0 0 100 80 --include-templates > artifacts/text-anchors-example/expanded.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf samples/documents/text-anchors/source.ofd artifacts/text-anchors-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render samples/documents/text-anchors/source.ofd 1 200 160 artifacts/text-anchors-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/text-anchors/edit.json artifacts/text-anchors-example/edited.ofd samples/documents/text-anchors/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region artifacts/text-anchors-example/edited.ofd 2 27 25 10 25 --include-templates > artifacts/text-anchors-example/rotated-field.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/text-anchors/replace.json artifacts/text-anchors-example/replaced.ofd samples/documents/text-anchors/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/text-anchors-example/replaced.ofd artifacts/text-anchors-example/replaced.pdf
```

The first query returns `测试`; the second returns `ABC123`; the replacement changes only the selected host field to `XYZ789`. Plans apply to the included source, because editing rebinds numeric object IDs. The expanded query returns seven nonempty runs: template1, host3, nested vector3. Empty codes update state but do not emit empty hits. APIs, result shapes and CLI arguments are unchanged from increment45.

Missing X/Y inherit independently from the previous declared origins in the same TextObject. State is reset for every object/instance/query/reader. Both axes must be established before nonempty content: this avoids guessing the renderer's initial-zero fallback. Empty axes must still be finite/bounded, and all original repeat/work/snapshot/output limits remain. Source selection is half-open baseline-point filtering, not glyph ink, visibility, OCR, visual reading order or redaction; hidden/clipped/off-page source text can match. CGTransform and unsupported geometry/directions still refuse. No font lookup is required for source coordinates.

Original pinned TextCode documentation and original AWT recording confirm declaration inheritance, including empty resets and no final-cursor carry. Original Java RegionTextExtractorFilter instead defaults each omitted coordinate to0; that discrepancy is retained. The recording asserts coordinates only, not glyph ink. All prior PDF/visual failures remain unmodified; Windows/macOS/GUI/PDFUA/full-library acceptance is unverified. See docs/INCREMENT-46.md and the exact OFL copyright/license files.

![Actual native source](preview.png)
