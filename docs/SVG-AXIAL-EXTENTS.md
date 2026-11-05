# Non-padded axial SVG fills

Current update209: local diagonal Extend0/1/2 is now supported; the historical
implementation scope and frozen failure results below describe increment168.
See docs/SVG-DIAGONAL-EXTENTS.md for the current bounded behavior.

Static SVG now exports Direct RGB8 axial Path fills with Extend=0/1/2 when the
**local** axis is horizontal or vertical. Both directions work. Omitted Extend
keeps the existing model default0, rather than implicitly padding. Arbitrary
stable object CTMs still transform the axis, fill and extent domain together,
including template/Composite/page-edit/merge frames. Extend=3 retains its existing
arbitrary-local-axis subset and representation; radial extension support remains
unchanged.

Extend bits retain the shared source semantics: bit1 permits the region before
the start, bit2 permits the region after the end. The endpoint colors pad only in
permitted directions. Nonextended directions are clipped at the declared endpoint
planes. The fill clip does not affect the separate solid stroke; stroke color,
alpha, original geometry and fill-then-stroke order remain. A fully outside
nonextended fill has an empty clip and still retains its stroke.

The cubic control hull encloses the represented fill geometry. A1 local-mm margin
keeps irrelevant enclosure edges outside the ink; it is not an input repair,
render tolerance, enlarged paint domain or revised reference. Active clipping
planes use the declared endpoint coordinates directly in a polygon, avoiding
width-subtraction rounding that could move the second plane. Existing object,
page and user clipping still apply. The enclosure and transformed corners must
fit the existing finite coordinate limits; path conversion/iteration, nodes,
output bytes and aggregate work remain bounded.

Non-padded **local diagonal** axes still refuse, including hidden definitions.
General radial extensions, repeated/reflected paints, gradient strokes/text,
profiled/alpha-varying knots and complete OFD/SVG/Batik parity are not added.
Source Unicode remains metadata rather than selectable SVG text, OCR, visible
text extraction or redaction. Existing document/payload/signature restrictions
remain.

## Evidence

Pinned `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` includes
`ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/color/color/CT_AxialShd.java` and its Direct-extension description;
the managed `ResolvedAxialShading.Sample` uses the same before-start/after-end bits.
[SVG1.1 gradients](https://www.w3.org/TR/SVG11/pservers.html#LinearGradients) and
[clipping paths](https://www.w3.org/TR/SVG11/masking.html#ClippingPaths) provide the
local gradient and geometric clipping representation. No unique PDF/backend
internal behavior or full normative OFD conformance is inferred.

`SvgExtentTests` verifies12 positive nonpad direction combinations, default0,
empty fill with independent stroke, exact0.1/0.3 plane spellings, a cubic hull,
explicit diagonal/precision/output-budget refusals, real Chinese templates/vectors,
rotation and merging. Final targeted6/0, standalone logical suite1309/0 and23
ordinary published checks pass. Earlier165 nonpad refusal assertions are now
superseded; they continue to test unsupported diagonal definitions, while new
positive cases prove the expanded domain. Their frozen historical source/results
are not rewritten.

The [two-page sample](../samples/documents/svg-extents/README.md) actually converts
through native/PDF/SVG and duplicate/rotate/merge to five PDF pages. The independent
raw-OFD/FontTools SVG control uses a fixed+-1000 enclosure after asserting fixture
path coordinates lie within+-500; it does not call the product control-hull code.
Per-mode color/transparent-region/stroke checks pass, and all10 CLI statuses match
(9 success,1 explicit unsupported refusal).

**Strict whole-buffer gates remain false**: source pages1/2 each have1 differing
channel, maximum1; rotated merged page has2 channels, maximum1, all tolerance0.
The actual probe exits1. Original pixel140,12 on page1 is RGB234/176/195 versus
235/176/195; page2 shares that template pixel. These are not reclassified as passes.

Two additional controls narrow the finding without changing the original gate:

- Removing strokes from17 gradient Paths still produces2/max1 on page1, so the
  difference cannot be attributed only to stroke overlap.
- Changing only7 perpendicular clip-enclosure bounds in a copy of the product
  page1 SVG to+-1000 leaves its declared axial planes and all possible fixture ink
  unchanged. Its image differs from the original by1/max1 and matches the original
  independent control with0 difference. This supports a representation-dependent
  difference for this sample; it does not establish a unique renderer internal
  cause, prove all3 differences share that cause, or justify replacing the product
  enclosure/reference to force green.

The product's hull margin and the original inputs, outputs, control and tolerance
remain unchanged. Evidence: `artifacts/svg-extent-168-probe/report.json`,
`artifacts/local-increment-168/stroke-isolation/` and `enclosure-control/`.
The six old165/166 axial/radial control SVGs regenerate byte-identically.

Draft build logs retain two ordinary harness/code mistakes (switch-case local
variable scope and a positional ClipSet argument); they executed no test cases.
An independent review's read-only SHA command briefly failed before process start
with `exec-server transport disconnected`; the original workspace was verified
readable before continuing. No uncertain write was repeated.

Native/PDF paint algorithms,167 ideal-circle96/max8, earlier8ppm/Splash/radial and
SVG rotation gates are unchanged; old strict probes are inherited, not rerun or
promoted. Signatures remain NOT_VERIFIED. Windows/macOS, browser/GUI/HTML, PDF/UA
and broad interoperability remain unverified. No module promotion, new full
restore/binary reproduction, push or deployment is claimed.
