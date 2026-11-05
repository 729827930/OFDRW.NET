# Diagonal axial SVG extent clipping

SVG page export now accepts the existing Direct RGB8 axial Path fills with
Extend=0/1/2 for diagonal local axes as well as horizontal/vertical axes. This
closes a consumer gap: the shared reader, native renderer and PDF exporter already
handle those source paints. It adds no new paint model or external runtime.

The direction from StartPoint to EndPoint defines the endpoint planes. Bit1
permits paint before the start, bit2 permits paint after the end. The permitted
paint region clips only the fill; the complete independent solid stroke, its
alpha, fill rule, enclosing object CTM and existing page/template/Composite clips
remain. Gradient interpolation still uses the existing SVG sRGB stops and pad
representation inside the permitted region.

The diagonal route intersects the existing padded cubic-control-hull enclosure
with the endpoint half planes. Classification and intersection arithmetic use
exact rationals of the binary64 input coordinates; final vertices round once to
nearest binary64, ties to even, including subnormal output. This avoids epsilon
classification and intermediate double-intersection cancellation. It does not
make final SVG coordinates or external rasterization arbitrary precision.
Arithmetic operands are capped at8192bits and charged to the existing aggregate
work budget before multiplication/GCD/division. At most8 intermediate polygon
vertices are admitted. Existing output, element, path and finite-coordinate
limits remain; budget/unsupported failures occur before caller output writes.
Stream I/O failures after a successful build retain their existing partial-write
possibility.

The horizontal/vertical and Extend3 representations remain unchanged. Repeat,
Reflect, gradient text/strokes, arbitrary color profiles and complete Batik/OFD
parity are not added. Signatures remain NOT_VERIFIED. This is not full OFD-A,
selectable SVG text, OCR, browser acceptance or completion of a module.

## Source and validation

Pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3:
`ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/color/color/CT_AxialShd.java`
describes Direct endpoint extension. `ResolvedAxialShading.Sample` already uses
the dot-product projection and the same two bits. Existing Partial SVGMaker and
SVGExporter mappings are extended; no file or module is promoted.

`SvgDiagonalTests` exercises signs, reversal, all nonpad modes, a known six-vertex
intersection, empty/tangent/thin/subnormal inputs, atomic budgets, and a Chinese
form with nested composites, template, affine clipping, rotation and merging.
Old refusal assertions for newly supported diagonal input become positive cases;
unsupported Repeat/hidden singular cases and atomic output assertions remain.
The first full run retained a test-construction failure: the writer rejected the
new singular fixture before it reached the exporter. The corrected fixture edits
raw package XML so the intended export failure is actually exercised.

`scripts/acceptance_svg_diagonal.py` exercises the published CLI from a fresh empty
PATH directory. The independent raw-OFD/FontTools control constructs a large
axis-frame parallelogram, not the product's clipped control hull. A separate
Fraction oracle enumerates every pair of boundary lines and retains feasible
intersections; it checks exact final rounded vertex sets for30 seeded axes.
Neither oracle reads product pixels as its expected output. Actual test results
are recorded in the accompanying verification JSON and sample README.

Old visual gates remain their recorded results. In particular earlier nonpad SVG
1/1/2-channel failures and JPEG strict failures are not rerun or reclassified by
this change. Remote Actions result reading remains blocked by the previously
returned Forbidden; no alternative access route is attempted. Windows/macOS,
GUI/HTML, PDF/UA and broad third-party interoperability remain unverified.

Final functional suite:1573/0; four dedicated cases passed;23 ordinary packaged
checks and57 targeted CLI checks (53success/4expected refusals) matched. Ten PDF
pages retained independent source-Unicode/order checks,30 Fraction geometry cases
matched exact rounded vertices, and the frozen168 page1 SVG remained byte-identical.

Strict visual acceptance **is not complete**. The original16 comparisons failed
at maximum189. A minimal standalone red-rectangle SVG, with no product code or
OFD input, showed that the initial reference's +-10000 parameter enclosure made
librsvg/Cairo render known interior/exterior points oppositely. Both points are
far from the endpoint boundary. The source reference used mathematically valid
but excessively large clip coordinates; the exact backend-internal cause is not
established. Original inputs, control SVG/PNG, failures and exit1 are retained.

An additional independent reference uses a fixed+-32 parameter enclosure only
after checking every raw fixture vertex projects strictly within+-16. This is a
reference-domain correction supported by the standalone counterexample, not a
change to the product, source files or tolerance. Six simple pairs then have0
channel differences. Ten Chinese/composed pairs still fail at1channel/max1, or
4channels/max1 for the rotated page. Their cause remains unresolved. These
additional gates and the original16failed gates are reported separately; neither
are relabeled as passed. No new production change was made to chase those pixels.

Independent verification here is separate Python/Fraction/FontTools geometry and
external librsvg/Cairo/pypdf inspection, not a second model's code review. Tests
ran on the existing Linux SDK10.0.403 configuration, env42, existing CLI Home and
DOTNET_GENERATE_ASPNET_CERTIFICATE=false. No new full recovery tree, cross-platform
or binary-reproducibility run is claimed. Local Git and file SHA readback preserve
the source and selected samples; reproducible temporary build trees can retire.
