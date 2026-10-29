# Native Pattern precision reproducer

`minimal.ofd` is a two-page, five-XML, no-font/no-image document with nested shared vectors and two placements of a green polygon pattern. Page2 is page1 quarter-turned. `minimal.pdf` is a real vector PDF. The CSV preserves the original70 coordinates, expected Fraction64 RGBs, old native values and corrected values:60 failures repaired,10 previous passes retained. No original reference was edited.

From repository root with .NET10 SDK, use new output paths:

```sh
mkdir -p artifacts/pattern-precision-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- inspect samples/documents/pattern-precision/minimal.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf samples/documents/pattern-precision/minimal.ofd artifacts/pattern-precision-example/minimal.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render samples/documents/pattern-precision/minimal.ofd 1 200 160 artifacts/pattern-precision-example/source-native.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render samples/documents/pattern-precision/minimal.ofd 2 160 200 artifacts/pattern-precision-example/quarter-native.png
```

These exact published-CLI equivalents were actually run from a clean cwd/empty PATH, with independent pypdf/ZIP-CRC checks and full native quarter-turn RGB comparison. Existing output files are protected. The original Chinese/image/mixed-content functional workflow was also rerun; its OFD/PDF bytes remain unchanged. Earlier samples and preview bitmaps are preserved as historical evidence.

The correction uses rational pixel centers and canonical declared CTM/Boundary factors, exact floor phase and source-local half-open polygon rules. Bounded joint straight-path/clip eligibility additionally repairs the32 residual witnesses. An unchanged9,480-pixel ROI/606,720-subsample oracle haszero current mismatches versus218 before. This is not a claim that the OFD format dictates one antialiasing tie rule. Generic curves/text/stroked/pen clips retain approximate legacy eligibility; original hierarchy precision already lost in double resource composition is not recovered.

All original failed image gates stay visible: current native-versus-old finite expansion534channels/max8 (the finite reference has178 independently verified wrong ROI pixels); fixed old quarter bitmap654channels/max8; main PDF Cairo59/50 and Splash72/110 at tolerance1. Current same-source native quarter covariance and original70 exact oracle pass, not every old bitmap/PDF gate. All older visual/Java differences remain. No Windows/macOS/OFD GUI/PDFUA acceptance is claimed.519 suite/23 clean-publish checks pass; full library remains incomplete. See docs/INCREMENT-43.md.

![Corrected native first page](source-native.png)
