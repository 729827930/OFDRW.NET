# Concentric radial SVG fills

Current scope also includes [bounded outer extents](SVG-RADIAL-EXTENTS.md) and
[positive-inner-radius holes](SVG-RADIAL-HOLES.md).
The166 padded-Extend3 implementation and evidence below remain a historical
snapshot; its former inner-hole refusal was closed in198 within the documented subset.

`SvgPageExporter` and the existing `export-svg` command now export the shared
inline-Path Direct concentric circular radial subset: Extend=3,2..16 opaque direct
unprofiled RGB8 knots, zero eccentricity and zero angle. Zero and nonzero inner
radii are supported. SVG text/strokes with gradients, nonconcentric/elliptical
source paints, Repeat/Reflect/MapUnit, other extensions, profiled/alpha-varying
knots and pattern paints still refuse. The existing bounded SVG document-level
refusals remain unchanged.

SVG1.1 has a center/focus and outer radius. With the focus equal to the center,
source knot position `p` becomes `(r0 + (r1-r0)*p) / r1`. The first color remains
constant inside `r0`, the final color pads outside `r1`, and the final knot is
explicitly1. Object-local `userSpaceOnUse` carries the circle through the full
object CTM, so shear/nonuniform scale produce the corresponding ellipse without
Boundary fitting. Template/nested Composite/page-edit/merge expansion is reused.
FillColor.Alpha × object Alpha is applied once to the path fill; the solid stroke
retains its own color/opacity. The165 geometric clip union/intersection route is
also used for radial paths, avoiding an intermediate RGBA mask.

Mapped knot intervals must remain at least1e-6. Thin/lossy normalized ramps refuse
rather than silently merging stops. This is an explicit exporter bound, not an
OFD/SVG specification requirement or a relaxed visual threshold. Geometry must
also fit the existing finite SVG coordinate limits after the object's CTM; the
outer circle's enclosing box is conservatively checked. Normalization uses
serialized doubles, not a claim of exact real-number or binary arithmetic parity.

## Source evidence

The pinned upstream commit is `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`.
`ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/color/color/CT_RadialShd.java`
describes start/end circles, centers, eccentricity/angle and Direct extension
(its comments refer to §8.3.4.3). The managed shared model remains intentionally
concentric/circular. `SVGMaker.java` delegates to AWT/Batik; this original bounded
mapping does not claim complete Java/Batik gradient, API or pixel parity.
[SVG1.1 radial gradients and stops](https://www.w3.org/TR/SVG11/pservers.html#RadialGradients)
define center/focus, outer radius, local coordinates and normalized radial offsets.

## Actual verification

`SvgRadialTests` checks zero/nonzero inner radius, exact known normalized positions,
16 knots and explicit resource color spaces, nonzero page origin and affine local
frames, templates/nested Composite, real duplicate/rotate/merge, hidden invalid
paints, malformed input, thin mapped ramps and output-budget atomic refusal.

The two-page [Chinese/English sample](../samples/documents/svg-radial/README.md)
actually exports SVG/PDF/native previews. `scripts/acceptance_svg_axial.py` now also
accepts `--paint-kind radial`. Its shared test-only raw XML/FontTools reader is in
`tests/reference/ofd_svg_gradient_control.py`; the radial control normalizes with
independent Fraction arithmetic before serializing SVG. This remains an M/L/C
fixture reader, not a general OFD decoder. Source Unicode and PDF2/5 page counts
are independently checked with pypdf, and actual edit/merge plus unsupported
extension failure are exercised through the published CLI.

All three full-buffer comparisons (two source pages and the rotated merged page)
are0 different channels at tolerance0 on installed librsvg2.60.0/Cairo1.18.4.
The inner-disk and outer-padding colors are independently sampled. The refactored
reader regenerates all three165 axial controls byte-identically; current axial
SVG outputs and selected earlier OFD/PDF/SVG fixtures are also byte-identical.
No duplicate rendering of those unchanged buffers is counted as new evidence.
Pure SVG parsing guards retain external-reference/unknown-attribute refusal.

Final complete suite1297/0, targeted6/0 and23 ordinary published checks pass. The
new radial probe executes10 CLI calls with their expected statuses (9 successes,
1 explicit refusal); this is not a full-library visual pass. Evidence:
`artifacts/local-increment-166/` and `artifacts/svg-radial-166-probe/report.json`.

Native/PDF paint algorithms are unchanged. Earlier radial PDF9/48 failures,
Splash dotted-line differences, the unresolved default8ppm gate and old SVG
rotation382/max16 failure remain recorded at their original thresholds. Those
unchanged visual experiments are inherited, not rerun or reclassified. Signature
status remains NOT_VERIFIED; Windows/macOS, GUI/HTML, PDF/UA and broad interchange
are unverified. No module/file promotion, full OFD-A, full shaping, new full
recovery replay, binary reproduction, push or deployment is claimed this round.
