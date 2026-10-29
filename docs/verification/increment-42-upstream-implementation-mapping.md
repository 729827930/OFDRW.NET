# Increment42 bounded Pattern semantics and migration mapping

The current source implements a real inline Path tiling paint. This document records source-inspected behavior. Runtime tests, published workflows and independent visual acceptance remain pending main-thread verification; no new pass is claimed here.

The pinned source is `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. Primary-source hashes and the directly inspected retained GB/T33190 clauses are in `increment-42-upstream-source-evidence.json`;16 actual original Java getter/model checks are recorded separately. Those controls establish model defaults and wire behavior, not renderer parity.

## Implemented floor

`TilingPattern` accepts one CellContent containing one named PathObject. Width/Height are finite0.01..1000mm; finite step magnitudes are bounded by10000mm and effective XStep/YStep are clamped to at least Width/Height. The pattern is RelativeTo=Object, ReflectMethod=Normal, with absent or identity Pattern CTM. The other anchoring/reflection/transform modes explicitly refuse.

CellContent is attribute-free: no root ID, Boundary, transform, Alpha, DrawParam or Thumbnail is admitted. This follows the annex distinction between the attribute-free CT_PageBlock base type and the named PageBlock extension that adds requiredID. The sole inner named PathObject requires a positive ID, and its Boundary must equal exactly(0,0,Width,Height). It must be explicitly filled and unstroked, visible and opaque, with no CTM/Clips/DrawParam/actions or nested content.

The inner shape is a single explicitly closed simple polygon: initialM/S, straightL edges and finalC;3..64 vertices, optionally a repeated closing start point. All vertices lie inside the cell. Zero-length/degenerate edges and touching or crossing nonadjacent edges refuse. NonZero and Even-Odd fill rules are accepted. Curves, multiple contours, self-intersection and arbitrary cell objects are outside this floor. Cell ink is opaque direct RGB8; its resolved colour space must be unprofiled and unpaletted RGB8. Independent source/default colour-space resolution is retained rather than inheriting the outer FillColor colour-space reference into the child.

Outer FillColor Alpha is the existing constant paint factor, combined with owner Alpha by the existing high-precision paint policy. No CellContent Alpha is invented and no Composite isolation rule is inferred. Composite wrapper Alpha remains255-only. DP-, text- and stroke-based Pattern paints remain unsupported.

## Actual pipeline

The owner uses its existing stable invertible object CTM and clipping. Native rendering inverse-maps each covered sample to owner-local coordinates, uses floor to obtain tile indices (including negative positions), rejects step gaps, and evaluates the cell polygon. It charges polygon/sample work and enforces local-coordinate precision bounds; it does not enumerate an unlimited lattice.

PDF export emits coloured vector PatternType1/PaintType1/TilingType1 with the true cell box and steps. Its Matrix maps the complete owner placement to the initial PDF default user space, including page-origin and millimetre conversion. The cell contains a vector RGB polygon, without a bitmap fallback. Existing owner hard bounds, drawing clips and constant alpha states remain separate. Pattern count, conservative aggregate repeated-cell work and serialized/path work are bounded; cache reuse does not remove per-occurrence work charges.

The writer snapshots actual upcoming owner and inner-cell IDs before consuming either. Reusing a caller Pattern model therefore does not reuse its inner ID in document output. The caller model remains immutable. Direct Pattern pages trigger the existing bounded document numeric-ID audit even without a CompositeObject. Vector-resource validation also accepts the same bounded Pattern shape. Merge/composition copy the nested IDs and rebind source colour-space/default-space references, then perform output numeric closure validation. These are implementation findings, with their runtime acceptance still pending.

## Source mappings

Only CT_Pattern and CellContent move Pending→Partial: their new immutable wire/model, actual periodic paint and owned inner identity behavior are present. Ten existing Partial mappings gain bounded Pattern notes: CT_Color, CT_Path, PathObject, CT_VectorG, ResourceManage, OFDReader, OFDDoc, ImageMaker, PdfboxMaker and OFDMerger. Exact C# targets/symbols and named FortySecondTests functions are listed in the mapping receipt. The named tests were inspected; their existence is not a claim that they passed.

ReflectMethod and RelativeTo stay Pending because recognizing only Normal/Object is not a general implementation of those enums. AWTMaker stays Pending; its original bitmap Pattern renderer is primary-source context rather than a newly ported class. ImageMaker retains the existing bounded native-preview mapping. The new .NET vector PDF paint is a format adaptation: pinned PDFBox has no active tiling Pattern handler and the corresponding iText branch is commented out. No original Java visual parity is asserted.

The baseline was121Partial/449Pending/0Complete across570 main source files. This update produces123Partial/447Pending/0Complete;14modules remain7Partial/7Pending/0Complete. Counts describe source mappings, not API completion or visual acceptance. Group opacity and every earlier failed visual gate remain unsupported or failed as previously recorded.

Increment42 generic-audit follow-up corrects one additional existing Partial PageInfo binding: GetDrawingSequence belongs to PageStructures.cs and SceneLayer to ResourceCatalog.cs, retaining OfdReader.cs for metadata. This is a declaration-path correction of earlier behavior, not a new feature or promotion. Total changed rows are13:2newPartial,10Pattern expansions and1existing-binding correction; other557 rows remain unchanged. The original failed generic receipt and the intermediate one-error receipt are preserved.

Final supplementary checks now record actual54historical PDF exports,9native precision pages and290prior tracked files preserved, plus30independent original-Java package structural checks across3owned Pattern OFDs. These receipts do not establish new Pattern pixel parity. The generic migration audit also passes after correct semicolon parsing and the real PageInfo declaration-target correction. See increment-42-upstream-final-evidence.json for all paths/hashes.
