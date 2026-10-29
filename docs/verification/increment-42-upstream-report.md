# Increment42 source recommendation

Implement the bounded **Pattern/CellContent Path-fill chain**. Keep Composite wrapper Alpha255-only. This introduces a useful paint family with explicit cell and repetition rules; the inspected retained format does not settle isolated Composite opacity.

## What was actually checked

The retained GB/T33190-2016 PDF has135 scanned pages and no extractable text. I visually read the relevant full passages, including page/layer/resource structure, object coordinates, DrawParam inheritance, basic/complex colour, clipping, the full GraphicUnit and Composite descriptions, Pattern, and their annex schemas. `source-evidence.json` records each inspected clause/page and the PDF SHA256, plus16 pinned Java paths/hashes/line ranges/commit links. The temporary page images are outside the deliverable; no scan or third-party implementation is redistributed.

Layer table14 and the following paragraph (PDF27/printed20) describe ordered rendering and transparent default layer colour. They do not define a layer opacity multiplier or isolated buffer. DrawParam inheritance (§8.2.1, PDF34/printed27) concerns the actual line/colour fields; Alpha is absent from that model. GraphicUnit Alpha is a separate object property. The full Composite paragraph/table49 (§13, PDF78/printed71) inherits GraphicUnit and adds ResourceID, without an overlap/compositing algorithm. Table34's printed Alpha default0 conflicts with figure45/annex and the original Java getter default255. These observations are stronger than inheritance alone, but still do not justify silently choosing isolated versus per-child opacity. This is a bounded finding about the inspected material, not proof that no external authoritative interpretation exists.

Actual pinned Java implementations disagree: PDFBox passes the current Composite alpha recursively and uses it as the path alpha state, overriding child alpha; AWT excludes parent Alpha from StyleResolver and sets each path's own alpha. Neither checked branch constructs a Composite transparency group. AWT also omits wrapper Boundary translation. The retained increment35 minimal control already demonstrates childAlpha160/wrapper255 producing opaque PDFBox output where the independent single-layer result is(233,120,108); its original receipts are hashed in `retained-java-differences.json`. They were not rerun or retargeted. Per-draw SRC_OVER states are not evidence of isolated grouping.

An explicit opt-in isolated-group policy could be documented as a .NET adaptation, but it would require retained hierarchy and offscreen premultiplied composition, plus corresponding PDF group Forms. It would not establish generic OFD Alpha semantics. Pattern is the clearer next core chain.

## Exact Pattern and CellContent contract

| Field | Retained format and original model evidence |
|---|---|
| Width/Height | Required cell dimensions. |
| XStep/YStep | Default to the respective cell dimension; a smaller specified value is treated as that default. |
| ReflectMethod | DefaultNormal; format also defines Column, Row and RowAndColumn. SupportNormal initially. |
| RelativeTo | DefaultObject, relative to the object's coordinate origin; Page is a separate option. SupportObject initially. |
| Pattern CTM | Lattice arrangement occurs first, followed by the common Pattern CTM. The format default is identity; the actual absent Java getter returnsnull. Restrict to identity initially. |
| Cell frame | Independent origin(0,0), millimetres, X right/Y down. No fit into the owner's Boundary. |
| CellContent attributes | Direct annex schema PDF129/printed122 extends CT_PageBlock and adds only optional Thumbnail. It does **not** declare a root ID, Boundary, CTM, Alpha or DrawParam. Initially reject attributes, including Thumbnail. |
| Inner PathObject ID | Required on the named leaf extension. Allocate fresh document IDs when placing/cloning, and rebind them in merge/edit output. |

The root-ID distinction matters: PDF125/printed118 adds requiredID to the **named PageBlock element**, not to the base CT_PageBlock type. CellContent extends that base type. Requiring a CellContent root ID would invent a schema requirement. Its original Java constructor has no attributes, and the actual getter retains the ordered inner leaf IDs.

CT_Color has Alpha(default255) alongside the Pattern choice (PDF133/printed126), so outer FillColor Alpha belongs to the complex colour. The inner PathObject FillColor has its own distinct colour Alpha; CellContent itself has none. With exactly one opaque inner Path and nonoverlapping cell periods, the initial chain can preserve the existing constant paint/object-alpha policy without choosing overlapping-child group semantics. This does not claim a newly proven universal viewer algorithm. Do not copy the outer alpha into each inner colour definition.

## Useful bounded implementation

Use one opaque, explicitly coloured RGB8 filled Path in an attribute-free CellContent. Require Fill=true, Stroke=false, identity inner CTM, no inner DrawParam/Clips/actions/complex paint/nested objects, and a finite positive inner Boundary contained in the cell. This containment avoids relying on an unstated cell-overflow clipping rule. Reuse the existing finite path parser/flattening budgets, including any explicitly supported curve commands; do not silently accept and discard unsupported commands.

Allow the owner's existing general invertible CTM and clipping. For the Object/Normal/identity-Pattern-CTM floor, inverse-map a world sample to owner-local coordinates, compute tile indices with **floor**, subtract tile translation, reject gaps, then evaluate the inner Path in its Boundary-local frame. Negative coordinates need floor rather than truncation. `pattern-geometry.json` gives independently calculated exact rational examples and transform order. XStep>=Width and YStep>=Height ensure no nominal cell overlaps.

PDF output should use a real coloured Tiling Pattern (PatternType1/PaintType1), with the full owner millimetre-to-PDF-default-space matrix, cell-local path and true steps. Retain independent owner Boundary/clip constraints. This is a proposed implementation target, not a claim that this agent implemented or verified PDF tiling output.

Validate and count all nested XML, path work, paint cache entries and returned clones before allocation. Allocate/rebind every inner leaf ID; inspect/rebind nested colour-space/default-space dependencies in the source scope. A solid explicit inner colour avoids unresolved parent style inheritance. Do not enumerate an unbounded number of cells; inverse periodic sampling or a native PDF Pattern is naturally bounded by output work. Keep recursion, resource shadowing, images/fonts, thumbnails, stroke paints, DP patterns, Page anchoring, reflect modes and nonidentity Pattern CTM explicitly unsupported until independently implemented.

## Reference and migration limits

The existing audited Java classpath was reused for16 actual getter/model checks. All passed: step defaults/clamps/raw preservation/setter serialization, Normal/Object, absent CTM=null, attribute-free CellContent/no rootID, leaf order101→102, and colour/object defaultAlpha255. `java-read/attempt-01.json` retains an own-harness incorrect FillColor import compile error; attempt02 fixes it. No renderer was invoked and no dependency was installed or fetched.

AWT's active Pattern branch rasterizes the cell into an ARGB bitmap and uses TexturePaint. It is useful source evidence, not a vector or complete sampling oracle. That branch receives own-object Alpha but does not pass outer FillColor Alpha into resolvePatternPaint; this is a source observation, not a new pixel control. PDFBox has no active tiling Pattern handler, while iText's tiling parser/call is commented out. Do not change product alpha or geometry merely to match these omissions.

At the initial investigation CT_Pattern and CellContent were Pending. After the main thread implemented the bounded chain, the authorized source-mapping update promotes only those two files to Partial and expands ten existing Partial Pattern entries and corrects one earlier PageInfo target list. See implementation-mapping.md and coverage-bindings.json for exact current constraints, targets and named test functions. Counts are now123Partial/447Pending/0Complete; modules remain7Partial/7Pending/0Complete. Runtime/published/visual acceptance is pending main-thread verification, so the mapping is a source-inspected implementation receipt rather than a claimed runtime pass. ReflectMethod, RelativeTo and AWTMaker stay Pending. Documentation/inventory and the generic binding-audit helper were changed with parent authorization; no runtime/test or Git mutation was made. All original visual failures remain explicit. The original pre-mapping report is retained as report-before-mapping.md.


## Final published preservation and original Java package checks

The stable `artifacts/local-increment-42/publish-final/published` was actually exercised once over all54 prior manifested same-stem OFD/PDF pairs. All54 PDFs were byte-exact:50 compared with increment41 verified actual exports,4 affine pairs with the HEAD164efcd manifested PDFs. Independent pypdf inspected both sides for page count, text/baselines, content geometry, alpha states, images/fonts, attachments and navigation. Nine unique precision native pages (source4+edited5) retained exact RGB buffers and PNG bytes. All290 prior tracked sample files remain byte-identical to explicit commit164efcd04e0c59b43450444d51914e1f5185fff1. These are measured preservation results, not an all-history or new-pattern visual pass.

Original Java OFDReader/CT_Pattern/CellContent read the three owned Pattern files without invoking a renderer: source2pages/6physicalpatterns/7expandedinstances; edited3pages/9physicalpatterns/12expandedinstances; merged4pages/12physicalpatterns/14expandedinstances. Independent ZIP/ElementTree traversal cross-checked every emitted getter field, page/leaf order and complete global-ID lists:30 checks passed,27physical definitions/33expanded instances. Original getter defaults16checks remain separately retained. No dependency was fetched and inputs were unchanged.

The generic binding audit originally reported31errored rows; its original JSON/log are preserved with before-target-splitting names. Splitting semicolon targets correctly left one real PageInfo omission. Its current GetDrawingSequence declaration is in PageStructures.cs and SceneLayer in ResourceCatalog.cs; those real targets and an explicit earlier-binding correction note were added. Final generic audit passes123Partial/447Pending/0Complete with zero errors and records matched target files instead of skipping missing symbols. This makes13 changed rows:2newPartial,10Pattern expansions and1existing PageInfo correction; other557 source rows are unchanged.

`final-evidence.json` is the single aggregation receipt with paths/hashes for sample preservation,54PDF/9native replay,Java30checks,coverage,deterministic regeneration and generic-audit before/intermediate/final receipts. Exact commands are recorded in the per-run JSONs. For another actual replay, copy the historical helpers into an unused output directory; they deliberately refuse to replace existing generated outputs. No original visual threshold, failure or reference was changed.
