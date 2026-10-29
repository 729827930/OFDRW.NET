# Increment41 upstream and preservation evidence

The bounded general affine Composite change has direct support in the object/container coordinate rules. The inspected material does **not** establish an isolated group opacity algorithm, so wrapper Alpha remains255. No new complete-class or visual-parity claim is made.

Pinned source: `/workspace/ofdrw-upstream-reference`, commit `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. Exact Java paths, line ranges, hashes and commit links are in `source-evidence.json`; the retained standard PDF hash and inspected pages are recorded there. No downloads or copied implementation were needed.

## Coordinate and opacity conclusions

GB/T33190 §8.1.4 and table20 use object-local coordinates and general six-parameter CTM, including rotation/skew. Table34 places external Boundary in the current container and clips overflow there; the CTM acts on internal primitives. The Composite resource table makes nominal Width/Height clipping limits, rather than an instruction to fit the content into Boundary. These rules justify general affine placement under the existing bounded, nonsingular contract.

With row vectors, a nested leaf point follows:

`pWorld = p × C_leaf × T_leafBoundary × C_inner × T_innerBoundary × C_outer × T_outerBoundary`.

`affine-geometry.json` independently evaluates a noncommuting example using exact rational arithmetic: point(4,2) becomes(51.67,51.76), identically through sequential and flattened matrices. An ancestor transforms the inner external Boundary into a parallelogram; point(70,39) lies inside its bounding envelope but outside the true polygon. Retaining polygon clips is necessary. Each external Boundary is clipped before its own object's CTM; its ancestors still transform that boundary. The current expansion/composition implements these separate constraints and sets flattened clips TransFlag=false to avoid double application. Existing actions/Region restrictions were not broadened.

Composite extends GraphicUnit, whose original Java Alpha getter defaults255. The inspected §13/table34/annex passages do not specify isolated buffering or resolve overlapping-child group opacity. The printed table34 default0 also conflicts with the annex default255 and Java getter. Java PDFBox recursion replaces wrapper state and overrides leaf alpha; AWT recursion uses per-draw states and explicitly omits wrapper Boundary translation. Those implementations are evidence of actual Java behavior, not a complete geometry/isolated-opacity oracle. In particular, the AWT coordinate comments differ from the normative local-origin interpretation used by this bounded adaptation.

Per-leaf multiplication and isolated group opacity differ for overlapping leaves; implementing isolation would require preserved hierarchy, offscreen premultiplied composition and a PDF transparency-group boundary. Inferring that entire contract merely from GraphicUnit inheritance would be unsupported. Alpha255-only remains explicit.

## Retained numeric failure investigation

The retained increment40 numeric OFD has **zero Composite objects**. `numeric-geometry.json` inspects all8pages: page origin/units, external Boundary before CTM, original sheared local axis, EvenOdd hole, TransFlag=true clip exactly once, one shading paint, normalized alpha25600/65025, every FunctionType3 bound/encode and adjacent linear RGB piece match the inspected source fields. No mismatch was found in these checked fields; this is not a proof of the raster algorithm or all PDF semantics.

`numeric-classification.json` classifies the existing5632 external rows using independently computed exact 64-subsample geometry. It preserves the original **1824 strict-zero failures/max25** and their original RGB values. All3680 unpainted backend rows remain exact. Both max25 rows are Splash Radial16, fully covered at64/64 samples and crossing adjacent stop intervals: pixel(33,26), intervals12/13, expected(109,91,149), actual(84,93,152); pixel(54,33), intervals5/6, expected(76,102,201), actual(51,110,203). Thus the largest discrepancies cannot all be classified as shape-clip boundary antialiasing. Interval labels use floating source positions after exact geometry; they do not set any pass/fail result. Exact backend cause remains unproven here. No new renderer execution or altered oracle/threshold was used for this classification. The earlier109/225 and other strict visual failures remain unchanged.

## Actual final-publish historical replay

The final cohort actually exercised is `artifacts/local-increment-41/publish-frozen/published`, after the real upcoming-ID snapshot and Composite-only geometric selection refinements. `history-final/harness-provenance.json` hashes its files; `publish-cohorts.json` preserves the earlier verified/final DLL comparison. The final result is based on actual replay, not inferred from library similarity.

| Check | Actual scoped result |
|---|---:|
| Historical PDF exports, clean empty PATH |50/50 byte-exact|
| Independent pypdf page/text/baseline/geometry/alpha/image/font/attachment/navigation comparison |50/50 exact|
| Precision native source4+edited5 pages |9/9 decoded RGB buffers exact|
| The same9 native PNG files |9/9 byte-exact|
| Original tracked sample files versus HEAD blobs |275/275 unchanged|
| Specified historical payload subset |273/273 unchanged|

The50PDF baseline comprises46 increment40 verified actual exports plus4 manifested multistop PDFs from the original832691ea tracked samples. It is not a comparison against pre-precision increment35 output. The273 subset is previous260 tracked files plus13 multistop manifest payloads; its README and manifest make the full tracked count275. No tracked sample was replaced. The per-sample impact table, commands, pypdf inspections and hashes are under `history-final/`; `sample-preservation.json` contains every original tracked file receipt. The earlier `history-audit/` cohort remains retained separately. Native replay covers exactly9 unique pages, not an exhaustive historical native library.

## Migration bindings and remaining limits

`coverage-bindings.json`/CSV records9 existing Partial expansions: CT_Composite, CT_GraphicUnit, CT_VectorG, Clips, ResourceManage, OFDReader, DrawContext, OFDDoc and OFDMerger. Targets and named FortyFirstTests functions identify the actual geometric model/order/clipping, scoped resources, failure budgets, writer identity atomicity and merge/editor behavior. DrawContext is a bounded fixed-writer adaptation; OFDDoc documents the allocator role, without claiming Java failure-atomicity parity. The editor permits Composite only through TransformObject; appearance/text operations retain their prior refusal. Parent reports507/507 tests and23 clean CLI checks; this agent did not rerun that suite.

`coverage-final-audit.json` verifies all570 source SHA256 values, CSV/JSON/master overrides, exact9 changed rows, unchanged other561 rows, retained note history, targets/evidence paths,14module aggregates and clean `git diff --check`. Counts remain121Partial/449Pending/0Complete and7Partial/7Pending/0Complete modules; they are not completion percentages.

Wrapper Alpha<255, ambiguous resource shadowing/PageRes-only closure, cycles/depth/work overflow, general action-region transformation, substitution/thumbnail and complete original API/render parity remain unsupported or unverified. No runtime source, Git history, upstream files, historical thresholds or references were changed by this agent.
