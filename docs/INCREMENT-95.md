# Increment 95: bounded embedded-outline text paint

The pure .NET drawing pipeline now accepts `TextObject Stroke=true`, with or
without fill, using embedded supported glyf/CFF1 outlines. `TextObject` preserves
both flags in the typed projection and XML writer. Additive `AddPaintedText` and
`AddOrientedPaintedText` APIs retain all existing CLR signatures. PageBlock and
Composite builders expose the painted-text operation too. Existing ordinary
filled-text rendering and serialized XML retain their previous path.

The fixed upstream is `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`:

- `ofdrw-core/.../text/text/CT_Text.java`: Stroke defaults false, Fill true.
- `ofdrw-converter/.../style/StyleResolver.java`: explicit/inherited colors,
  enabled stroke's black fallback and independent object alpha.
- `ofdrw-converter/.../AWTMaker.java` `renderChar`: each glyph is stroked before
  it is filled. That AWT branch actually uses `DrawStyle.defaultStyle()` rather
  than its resolved pen. This port uses the existing OFD millimetre pen semantics
  already implemented for stroked Text clipping; it does not claim AWT pixel or
  complete API parity.

Glyph size, horizontal scale and character direction act on outlines before
the pen. The object/ancestor transform then acts on glyph and pen together.
Native rendering uses bounded `StrokeGeometry`; PDF emits actual vector paths
plus the existing single invisible Unicode search layer. SVG emits actual
object-coordinate paths, so glyph scaling does not incorrectly scale pen width.
The new stroked SVG text uses opaque geometric clip unions/intersections rather
than an intermediate RGBA mask. A retained independent FontTools control found
100 one-unit channel differences in that initial mask implementation; the same
unmodified control is zero after this correction. Legacy SVG branches remain
unchanged, including their retained visual failures.

Positive widths and already supported solid pen/outline/clip/resource subsets
apply. Hairlines, unsupported paints/font appearances/complex shaping and
existing annotation-text/replacement restrictions are explicit refusals.
Native treats both flags false as no ink; PDF/SVG still reject that invisible
text combination. Annotations are not expanded into arbitrary text appearances.
PDF text remains untagged, with Type3 Unicode mapping rather than the original
binary font embedding. SVG Unicode metadata is not selectable text. Signed input
remains rejected; `NOT_VERIFIED` is not cryptographic verification.

`NinetyFifthTests` covers flag/default round trips, inherited pen/default black,
HScale0.5/1/2, stroke-before-fill, clipped CJK, template/Composite instances,
rotation/merge and atomic hairline refusal. `tests/reference/text_paint_probe.py`
uses a clean published CLI, parses actual OFD XML and its embedded font with
FontTools, constructs an independent SVG and raw vector PDF, renders with system
tools, checks PDF text with pypdf and Poppler, and exercises editing/merging and
failure exit behaviour. No Java or external rendering service is a product
dependency. FontTools/Pillow/pypdf/librsvg/Cairo/Poppler are test-only tools with
their previously audited licenses; no new runtime dependency was introduced.

The independent SVG control is strict zero. At120×80 the retained cross-renderer
zero observations are native378 different channels/max9, PDF Cairo433/max75;
the independent raw PDF reproduces433/max75 against its SVG. Actual versus
independent PDF Cairo still differs in2 channels/max1, so that zero gate remains
false. These bounded observations do not prove all backend arithmetic or exclude
all possible product defects. Full visual acceptance is not claimed. The earlier
SVG quarter-turn382/max16, color99/100, TIFF/GIF/Splash and other failures retain
their original thresholds and evidence. Windows/macOS/GUI/PDFUA are unverified.

Capacity preparation validates the preserved93 shared native cache (30,622
unique payloads versus94's31,867), preserving all94 assets as a separate recovery
point. Closed store-resident inputs feed the new provider through a pinned,
nofollow, regular-file, bounded FD reader rather than duplicating a whole
staging copy. Outside-store inputs still stage. Mutation/FIFO and actual recovery
after source removal tests guard the new route. Physical providers remain the
final recovery source, never a working-tree path. This is a bounded active-cache
selection and peak reduction, not a permanent capacity solution.

Whole-module parity remains unproved:14 modules,0 Complete/8 Partial/6 Pending;
570 main Java source-file mappings,0 Complete/175 Partial/395 Pending. These are
inventory statuses, not a completion percentage. Full recovery/history/runtime
and same-commit/SDK10.0.403/Linux raw publication verification are separate
delivery gates, with local evidence under `artifacts/local-increment-95`.
