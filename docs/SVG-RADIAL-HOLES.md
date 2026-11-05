# SVG radial inner holes

The existing Direct concentric circular radial Path subset now supports a positive
start radius when the inner end is unextended. Extend0 paints only the annulus;
Extend2 paints outside the inner circle, including the outer padded color. Extend1/3,
zero start radii, knot normalization, alpha and the old circle/pad output routes remain.
This closes an SVG conversion refusal; Native and PDF paint algorithms are unchanged.

The inner-hole extent is a `userSpaceOnUse` clipPath containing one evenodd compound
path. Each circle uses two SVG elliptical arcs, keeping its declared radius, rather
than polygon or producer-flattened approximations. Circle coordinates are centered at
zero and translated to the declared center, avoiding `center +/- tinyRadius` endpoint
cancellation in the producer. The enclosing object CTM maps both gradient and extent
once. This still uses binary64 coordinates and the existing SVG precision bounds.

For Extend0 the outer circle and inner circle form an annulus. For Extend2 a rectangle
enclosing the cubic fill control hull with one-unit padding surrounds the inner circle.
That rectangle adds no visible fill boundary: all original path ink is inside it.
Evenodd portions of the inner circle outside this enclosure cannot create ink because
the clipped original fill has none there. Existing physical/Composite/ApplicationBox
and object clips still apply. The new extent affects only fill; the full path stroke,
its alpha, and the source fill rule remain independent.

New arc/rectangle path commands are charged to the existing500,000 command and work
budgets; clip/path nodes and serialized output retain existing200,000-node/16MiB limits.
No cap is raised. Thin normalized knot intervals, nonconcentric/elliptical source
geometry, Repeat/Reflect, bad paint/CTM and unsupported colors still refuse. Empty
`PathData` remains invalid in Core; a legal Move-only path is tested without claiming
visible fill. Semantic refusals precede caller output; final stream I/O may still
produce partial output. No new system dependency or browser is required.

The padded enclosure's four local corners and their complete object-CTM coordinates
are also checked against the existing finite +/-1e9 SVG precision bound, with explicit
work charging. A regression has source points and paint within that bound while the
extra one-unit padding would cross it. Final output refuses before changing a sentinel
stream; this is a real guard correction discovered during review, not a pixel fix.

Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, core `CT_RadialShd.java`
and `Extend.java`, supplies the two-end extension model already used by managed Native
and PDF sampling. SVG representation follows [SVG1.1 clipping](https://www.w3.org/TR/SVG11/masking.html#EstablishingANewClippingPath)
and [elliptical arc paths](https://www.w3.org/TR/SVG11/paths.html#PathDataEllipticalArcCommands).
This is an independent bounded implementation, not full Batik/Java equivalence.

`SvgRadialHoleTests` checks rings, exterior padding, tiny radii at large centers,
reflections/shear, cubic control hulls, no-fill strokes, both fill rules, inherited
parameters, nested Composite/templates and edited/merged pages. Previous valid inner
radius Unsupported assertions now check the same inputs' actual evenodd structure;
unsupported geometry checks remain. Original failures are retained: test API spelling
compiler errors; a4/5 target from constructing invalid empty PathData; a1494/1495 suite
whose inherited-paint test still expected the newly implemented refusal; and a test
edit's closing brace hidden by an inline comment. None changes a pixel threshold.

The independent test-only raw-OFD/FontTools reader has its own fixed far outer enclosure
for small owned fixtures, not the product control hull, and never reads product SVG to
construct a reference. Old reference scripts/images remain available; the older CLI
harness now uses genuinely unsupported eccentricity for its negative case. Historical
gate records remain frozen. Existing PNG16/Pillow and all other old strict visual
failures, cryptographic NOT_VERIFIED, browser policy and untested platforms remain.
No full workspace restore, binary reproducibility run, push or deployment is claimed.

## Strict results and bounded rotation diagnosis

The original seven independent RSVG comparisons have **five zero pairs and two failures**:
rotated merged pages1/3 each have20 differing channels, maximum5, at unchanged tolerance0.
The original images, references and exit1 are retained. All seven PDF/source Unicode
checks, isolated safe-interior inner-hole/annulus/outer-extension predicates across
Native/Cairo/RSVG, and three frozen legacy SVG byte comparisons pass. They do not
establish full-image equality between those three renderers.

Separate diagnostic copies show two conditions: removing the three new extent clip
references on both sides produces zero difference; changing only two product-side
Extend2 outer enclosures to the independent reference's far enclosure also produces
zero. Original outputs and the original independent reference are not changed. This
isolates sensitivity to the enclosure representation in this tested rendering path;
the geometric point-set argument alone does not prove raster equivalence or uniquely
establish a renderer defect. No runtime geometry was changed merely to fit that
reference. Library version metadata was unavailable through pkg-config; the conclusion
is limited to this installed rendering environment. No further identical isolation
experiments are claimed. See `rotation-*.json` in `artifacts/local-increment-198`.

Final guard-version verification: full suite1495/0, ordinary publish acceptance23
checks and targeted5/0. The main SVG probe made23 CLI calls (21 successes,2 expected
refusals) and keeps exit1 for the two strict failures. A separate final guard probe
made13 calls: one old-version baseline accepts the exact overflow input; the final
version refuses it and preserves absent/existing outputs. Seven normal SVGs and three
legacy SVGs remain byte-identical, inheriting the original pixel comparisons without
rerendering identical bytes or changing their verdicts. The first guard-probe attempt
used a relative legacy path from its fresh working directory; its failure is retained
and the harness now resolves that path before invoking CLI.

[Owned Chinese samples and all failure/diagnostic images](../samples/documents/svg-radial-holes/README.md)
retain the original false comparisons. Final version supports the bounded geometry;
full strict visual acceptance remains false. No module promotion is claimed.
