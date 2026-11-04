# Padded axial fills in static SVG

`SvgPageExporter` and the existing `export-svg` CLI now export inline Path fills
with Direct axial shading, **Extend=3**, and2..16 opaque direct unprofiled RGB8
knots. An axis uses local millimetres and follows the object's full affine CTM,
including the existing template, nested Composite, page-edit and merge expansion.
The gradient is not scaled to the path bounding box.

```sh
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
```

Each occurrence gets a bounded `linearGradient` with `userSpaceOnUse`, `pad` and
explicit sRGB interpolation. A single path fill-opacity retains the existing
FillColor.Alpha × object Alpha precision; opaque knots are not prequantized.
The independent solid stroke keeps its own color/alpha. Filled clip Areas union
within a clip and clip entries intersect. New axial shapes use geometric
clipPaths, avoiding intermediate RGBA-mask sampling/quantization; other existing
solid SVG paths retain their previous representation.

Extend=0/1/2, Repeat/Reflect/MapUnit, radial/pattern paints, profiled/non-RGB knots,
alpha-varying knots, malformed/unstable axes and singular object transforms still
refuse. Gradient text/strokes and arbitrary style inheritance are not added.
Existing document-level SVG refusals (attachments, business XML, links, signatures,
permissions) remain. Output is static outlined text plus source Unicode metadata,
not selectable SVG text, OCR, visible-text extraction or redaction.

The pinned upstream is `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`:

- `ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/color/color/CT_AxialShd.java`
  defines the local axis, perpendicular equal-color lines and terminal-color
  extension for Direct mapping (its comments refer to §8.3.4.2).
- `ofdrw-converter/src/main/java/org/ofdrw/converter/SVGMaker.java` delegates to
  AWT/Batik. This implementation is an original bounded adaptation, not verified
  Batik/Java pixel parity or a copied general Java gradient implementation.
- [SVG1.1 linear gradients](https://www.w3.org/TR/SVG11/pservers.html#LinearGradients)
  defines `userSpaceOnUse`, transformed gradient coordinates and `pad`.

## Actual checks and remaining failures

`SvgAxialTests` tests structure,16 knots/resources, nonzero page origin, independent
alpha/stroke, affine axes, template/nested Composite, clipping, duplicate/rotate/
merge, hidden invalid paints and atomic output-budget refusal. The real two-page
Chinese/English fixture is under [samples/documents/svg-axial](../samples/documents/svg-axial/README.md).
`scripts/acceptance_svg_axial.py` independently reads original OFD XML and embedded
fonts with FontTools, constructs nominal SVG geometry and uses installed librsvg
for strict whole-buffer comparisons. It never calls a browser or loads HTML.

During development, the first mask-based output differed from geometric controls:
page1 had1009 different RGB channels, maximum57; page2 was0. This was localized to
the clipped path and nested Composite. Selecting geometric clipping for the new
axial subset makes both source pages and the rotated merged page **0 different
channels at tolerance0**. This proves the tested geometries on the installed
librsvg/Cairo combination, not every renderer or page. The original failed report
is preserved under `artifacts/svg-axial-165-final-probe/report.json`; final evidence
is under `artifacts/svg-axial-165-complete-probe/report.json`.

The probe also executes native previews, real PDF export and independent pypdf
Unicode/page checks, real edit/merge CLI and unsupported-extension atomic refusal.
Native/PDF are not claimed pixel-identical to SVG. The test-only SVG rasterizer's
preflight now rejects unknown/namespaced attributes, escaped/uppercase external
paint URLs, XML bases and nonlocal references before loading the native library.
Pure parsing negative controls run without network or rendering.

Earlier failed drafts are retained: a fixture used a Han character absent from
the deliberately small OFL font; the first helper refactor lost its `raw` local;
the independent merge reader initially lacked absolute package references and
`TransFlag=false` clip handling. None was reclassified as a product pass. Final
probe references use the original source fixture and unchanged tolerance0.

Unresolved prior strict visual gates remain, including the default full-page
8ppm gate and dotted-line Splash differences. Signature status remains
NOT_VERIFIED. Windows/macOS, browser/GUI, PDF/UA and broad interoperability remain
unverified. No full OFD-A, complete converter/module parity, complex shaping,
cryptographic verification, push or deployment is claimed.

Later[non-padded H/V axial support](SVG-AXIAL-EXTENTS.md) extends the earlier165
subset to Extend0/1/2. The165 data and historical strict results above remain
unchanged; new168 strict residuals are recorded separately.
