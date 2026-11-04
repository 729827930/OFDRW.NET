# Filled text clip Areas in static SVG

SVG page export now accepts a bounded filled, unstroked, boundaryless `Text`
inside a clip Area. Native/PDF already evaluate these glyph outlines; previously
SVG refused the document. The SVG output uses the existing embedded glyf/CFF1
decoder, positioning and licensed outline cache, without a system font or
selectable SVG text. Actual color glyphs and unsupported font appearances still
refuse, including when used only for clipping.

Each glyph directly references one cached `defs/path` through a `use`, with an
explicit nonzero clip rule. A ClipSet containing Text uses geometric `clipPath`
for **all** its Clip groups, including enclosing Composite viewports. Separate
glyphs and Areas form a union; nested Clip groups intersect. Empty glyphs add
no silhouette: an all-empty Clip clips everything away, while another Area in
the same Clip still contributes its geometry. Pure filled Path-only sets retain their
previous output mode and visible text retains its previous serialized output.

This representation follows the SVG1.1
[clipPath model](https://www.w3.org/TR/SVG11/masking.html#ClipPathElement), which
permits direct references to paths and unions the child silhouettes. No nested
`use` chain, external href, font discovery, script or browser is introduced.

## Supported input and coordinate order

Text permits `Font Size HScale CharDirection ReadDirection CTM Fill Stroke`,
one or more TextCode children and the existing bounded CGTransform mappings.
Fill defaults true and Stroke false; Boundary, inline pen fields, nested clips
and unsupported properties refuse. Stroked Text clip Areas remain outside the SVG subset. Increment175 adds the
separate [straight stroked Path subset](SVG-STROKE-CLIPS.md). Area CTM and a valid Area DrawParam remain supported. Pen color
and its Alpha do not color or fade an opaque clipping silhouette.

The existing DeclaredOffsets policy applies: multi-scalar TextCode needs an
explicit DeltaX or DeltaY, or an explicit FontMetrics option. This is not new
shaping. HScale, four character directions, explicit read-direction metadata,
Unicode scalar boundaries and selected one-output-glyph clusters reuse the
existing layout contract. The independent FontTools fixture has no CGTransform;
cluster placement is separately checked by synthetic managed tests.

Order: glyph size/HScale/direction/baseline → Text CTM → Area CTM → owner CTM
only for TransFlag=true → owner Boundary translation. It does not fit the glyph
to the Boundary or infer image-normalized coordinates. Existing page/template,
Composite, resource scope and edit/merge transforms apply around this frame.

Preplanning is bounded to128 Clip groups and128 Areas each, with at most2
children read to establish that an Area has exactly1 supported shape. Plans
consume work before use. Existing32-font,100,000 glyph-instance,4,096 unique
outline,500,000 command,200,000 SVG-node,64Mi work and16MiB output limits remain
shared with visible text. Cache hits still pay per-instance work and validate
transformed bounds. Empty glyphs and singular matrices do not bypass font,
DrawParam, attribute or mapping validation. These caps are not total CPU/RSS or
full XSD validation guarantees.

Clip glyphs do not add visible source-text metadata or PDF searchable text.
Existing visible metadata may itself be clipped/invisible; this is not OCR,
visible-ink extraction, accessibility tagging or redaction.

## Evidence and actual results

Pinned `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`:
`ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/clips/Area.java` models
Text/Path and Area transforms. `AWTMaker.clipPath` explicitly skips Text clips;
its normalization/transform handling is also different. It is **not** a rendering
reference for this feature. This adapts the managed Native/PDF clipping contract
with independent glyph geometry; no Java renderer or complete OFD parity claim.

[Two-page Chinese samples](../samples/documents/svg-text-clips/README.md) include
nonzero page/owner origins, both TransFlag values, shear, transparent PNG,
templates, nested vectors, clipped visible text, empty glyph Areas, a color
Alpha0 Area parameter, and a second intersecting Clip. Page-only fonts, warm
shadowed font failure, duplicate/quarter-turn/merge, cached glyph coordinate
limits,32-font success/33-font refusal, malformed/missing/unsupported inputs,
and unchanged caller output on failure have actual tests.

Final logical suite1349/0 and23 ordinary published checks pass. Targeted7/0
passed before the final added color/32-font/page-shadow subcases, which are
included in the full run. Initial test-only XName compile errors and the first
5/7 receipt remain: SVG/OFD path-token syntax was corrected in the harness,
and the original Composite no-mask assertion exposed the need to select
geometric clipping for the whole Text ClipSet. That assertion was retained.
No original pixel reference or threshold was changed.

Ten fresh-directory CLI calls have9 successes and1 expected stroked-text-clip
refusal without a new SVG. Pypdf reads2 source and5 merged source-text pages.
A fixture-only reader builds independent SVG from raw OFD and FontTools,
without product SVG/pixels as input: each page has5 painted objects,8 text
clip Areas and8 nonempty clip glyphs (12 glyph instances including spaces).
Both actual SVGs directly reference8 glyph paths and omit clip text from
visible-source metadata. Standalone librsvg/Cairo rendering, not a browser,
compares both whole SVG buffers at200x160: **0 differing channels, tolerance0**.

The strict cross-backend comparisons remain **failed**, with probe exit1:

| Comparison to independent SVG | Page1 channels/max | Page2 channels/max |
|---|---:|---:|
| Native | 2070/63 | 2152/63 |
| PDF Cairo | 721/63 | 734/63 |

At the shared maximum point(140,74), Native/PDF exactly match the independently
calculated nearest blue PNG pixel composited over white with173×201/65025 alpha:
(140,188,231). SVG/reference give(183,138,168) at the two-pixel image transition.
This supports a resampling explanation **at that point only**; the four whole
differences are not fully attributed or dismissed as backend-only. Native/PDF
code and image sampling were not modified. The original images, controls,
strict receipts and location/numeric evidence remain in
`artifacts/svg-text-clip-174-probe/` and `artifacts/local-increment-174/`.

All earlier strict failures keep their own original thresholds/version scopes.
Signatures remain NOT_VERIFIED. Windows/macOS, GUI/HTML, PDF/UA, broad OFD
interoperability and full visual acceptance remain unverified/incomplete.
No full restoration, binary reproduction, push or deployment was repeated.

The follow-up [role and causal-control investigation](TEXT-CLIP-DIAGNOSIS.md)
retains all four original failures and does not establish a Native/PDF fix.
