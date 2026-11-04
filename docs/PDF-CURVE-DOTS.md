# Source-circle glyph strokes and explicit curve flattening

The original161 two-page dotted sample now converts completely when the caller
explicitly selects source circles **and** a local curve flatness. No page is
removed. FontTools shows the page2 `A` has ten line segments and two cubic
curves; removing only the old text refusal would not have been correct.

```sh
Ofdrw.Cli convert-pdf samples/documents/round-dots/dots.ofd new.pdf \
  --round-dots source --round-dot-flatness .001
```

```csharp
var bytes = PdfExporter.BuildWithOptions(reader, new PdfExportOptions {
    RoundDots = PdfRoundDotMode.SourceCircles,
    RoundDotFlatnessMm = .001
});
```

`RoundDotFlatnessMm` is optional, finite0.00001..0.1, and only valid with
SourceCircles. Null retains strict curve refusal. Default PdfDashes and all
existing constructor/method defaults remain unchanged. Linear glyph outlines
now work in SourceCircles without a curve tolerance, but the original curved
`A` still refuses without it. The old synthetic-linear-glyph refusal assertion
is superseded by that new capability; a real curved glyph remains the negative
control. Old source and failed records are retained.

## Approximation and scope

Glyph size, HScale, CharDirection and origin first transform the outline into
the text object's local millimetres. The existing object/template/Composite/page
CTM applies afterward. Pen width and dot spacing remain local millimetres,
not font units. Q/B curves use de Casteljau subdivision until the computed
control-point distance to the chord segment is within flatness. Dot placement
then follows the polygonal path, with existing phase/subpath/half-open rules.

This is **not exact curve arc length**. Flatness is neither a certified total
placement-error bound nor a device-pixel tolerance. Later scale/shear can
magnify approximation error. Four cubic segments still approximate each circle.

The flatness applies to admitted body Q/B paths and stroked glyphs. Elliptical
A arcs, other zero dash arrays/caps, hairlines and zero-dashed clip pens remain
unsupported. Filled-and-stroked body paths still refuse; glyph text may stroke
then fill. Unsupported cases do not silently select another representation.

Each glyph stroke uses q/Q so its Stroke RGB/opacity cannot leak into the
following ordinary fill. Circle contours union before one alpha application
per glyph, retaining stroke-before-fill order. Unicode, searchable text, font
identity and input XML remain; no shaping, OCR or redaction is added.

Depth16,32,768 source-point and16,384 candidate limits per expansion and caller
work/content/output caps remain. Recursion nodes/accepted points are charged;
controls are checked for finite bounded coordinates. Invalid flatness/mode,
dense dots or deep curves reject during Build before touching caller output.

## Actual results

Linux/SDK10.0.403/.NET10.0.14, env42, disabled certificate generation:

- Final targeted6/0, full suite1285/0 and23 published CLI checks. Tests cover
  explicit/strict admission, Q/B/arcs, alpha, directions/HScale/clip/template,
  edits/merge, budgets and unchanged streams on failure.
- The unchanged original OFD exports both pages and searchable `中文表单` /
  `中文测试A`. Real duplicate/rotate and merge yield3/5 pages with all source
  pages and Unicode retained; there is no unsupported-page removal.
- FontTools independently builds nominal PathObject outlines from the actual
  embedded CFF glyph. Stroke-only, red-stroke/blue-fill and90°/.75HScale cases
  produce8 full-buffer same-backend pairs, all tolerance0, across Cairo25.03.0
  and Splash25.03.0. Separate stroke/fill PathObjects detect color/alpha leakage.
  Nominal controls replace the glyph with paths and do not retain searchable
  `A`; the actual source exports do. These are visual, not source-text controls.
- Independently sampled Bernstein curves (65,536 intervals for each of two
  curves) give the same36 glyph-dot count. Maximum observed dot-position
  distance is0.0003898375017757795mm at flatness0.001mm. This is one sample check,
  not a global bound or exact-arclength proof.
- Default whole-PDF bytes match163; both native PNGs match161. Strict-linear
  selected first-page PDF bytes also match163. Actual first-page Cairo/Splash
  buffers match163 without an additional renderer invocation for this check.

The first-page [Splash93/99/81/150 strict false gates](PDF-SOURCE-DOTS.md) and
other inherited visual failures remain unchanged. The completed probe exits1
with `functionalPassed=true`, `strictLibraryVisualPassed=false`. Source/nominal
same-backend equality does not mean native/Cairo/Splash all agree. No original
image, sample predicate or zero pixel tolerance changed.

Draft errors remain: Path initially shadowed System.IO.Path in a test, and
positional OfdColor arguments selected palette indices rather than Alpha.
Named alpha corrected the fixture. An initial full run started before noticing
that error recorded1284/1285; it is not final acceptance. Final verification ran
serially after those managed processes closed. No runtime workaround was added
for these fixture errors.

Replay: `scripts/acceptance_pdf_glyph_dots.py`; evidence is under
`artifacts/local-increment-164`, `artifacts/pdf-curve-dots-164-final` and
`artifacts/pdf-curve-dots-164-probe`. Small whole-document and filled-glyph
samples: [pdf-glyph-dots](../samples/documents/pdf-glyph-dots/README.md).

No full recovery tree, source bundle, binary-reproduction run, push or deployment.
Local Git and the existing154 baseline remain. Signatures are NOT_VERIFIED;
Windows/macOS, GUI/HTML, PDF-UA and broad interoperability remain unverified.
14 modules stay0 Complete/9 Partial/5 Pending;570 source mappings stay
212 Partial/358 Pending/0 Complete. These are not completion percentages.
