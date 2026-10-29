# Affine lattice pattern sample

`plain.ofd` has four vector-only panels with a nonzero page origin: rotate, shear, negative determinant and translation. `source.ofd` adds actual Chinese text, a 2×2 RGB image, a template and nested clipped composite resources. The PDFs contain real vector PatternType1 cells and searchable Unicode text. Embedded CJK font use is covered by the retained OFL license; PDF glyphs are vector outlines plus a hidden Type3 Unicode layer, not original-font-file embedding.

Pattern CTM transforms the already arranged lattice, before the owner's CTM and Boundary translation. It does not transform the owner's path or clip. The existing eight-argument constructor is retained; an explicit affine overload is available:

```csharp
var pattern = new TilingPattern(new OfdId(1), 2, 2,
    PathData.Parse("M 0 0 L 1 0 L 1 1 L 0 1 C"), new OfdColor([20,160,80]),
    transform: new AffineMatrix(1,.25,.5,1,-.75,.5), xStep: 4, yStep: 3);
page.AddPath(panelPath, panelBox, stroke:false, fill:true,
    style:new GraphicStyle(FillColor:OfdColor.FromPattern(pattern)));
```

From the repository root with .NET10 SDK, use fresh output paths:

```sh
mkdir -p artifacts/pattern-affine-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- inspect samples/documents/pattern-affine/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf samples/documents/pattern-affine/source.ofd artifacts/pattern-affine-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf samples/documents/pattern-affine/plain.ofd artifacts/pattern-affine-example/plain.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render samples/documents/pattern-affine/source.ofd 1 160 120 artifacts/pattern-affine-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/pattern-affine/page-plan.json artifacts/pattern-affine-example/edited.ofd samples/documents/pattern-affine/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/pattern-affine-example/edited.ofd artifacts/pattern-affine-example/edited.pdf
```

The plan duplicates and quarter-turns page1. Current native plain/mixed quarter-turns, plain crop and merged-page comparisons pass strict0; independent lexical Fraction64 checks cover8192pixels/524288subsamples with0errors. Full524suite/23clean-publish checks and29actual workflow calls pass. Output hashes are in expected-outputs.json; existing outputs are protected.

This is bounded Object/Normal/single opaque RGB8 polygon-cell support. Pattern CTM coefficients and inverse linear coefficients must be within1000000, determinant magnitude at least1e-12; existing native precision/work/cache and PDF cell/matrix/output limits still apply. Unsupported Page anchoring, ReflectMethod, general CellContent, patterned strokes and isolated group opacity fail explicitly. Negative matrix determinant is an affine transform, not ReflectMethod support.

Full visual parity remains false. All four NEW affine Pattern PDF-versus-finite-vector comparisons fail the unchanged tolerance1 (see visual-limits.json). Public plain PDF matches an independently handwritten Type1 control on both Cairo/Splash; a separate tiny1e-16shear control still differs from exact-Fraction Type1 on7Splashpixels/max18. Independent IEEE-composition Type1 controls match all4fixture/backend combinations exactly. These distinguish finite-cell/backend tiling differences and current PDF double-composition precision limits; neither diagnostic rewrites the failed gates. All earlier visual failures remain. Windows/macOS/OFDGUI/PDFUA/full library parity are unverified. See docs/INCREMENT-44.md.

![Actual native mixed sample](preview.png)
