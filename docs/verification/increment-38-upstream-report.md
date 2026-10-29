# Increment38: bounded nested Composite source evidence

**Nested Composite content is structurally permitted and a useful bounded extension of the existing vertical chain.** The pinned public source is `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. Fourteen exact Java file hashes/ranges/commit links are in `source-evidence.json`; they match the fixed570-file inventory. This investigation changes no runtime or inventory and executes no Java or renderer. The parent reported its first38 runtime patch after the initial source inspection: implementation risks below identify what must be verified, not findings that the new patch necessarily remains defective.

## What the original structure and renderer actually permit

The explicit type chain is `CT_VectorG.Content` → `org.ofdrw.core.compositeObj.Content extends CT_PageBlock` → ordered `PageBlockType` members including **CompositeObject** and PageBlock. `CT_VectorG.addContent(PageBlockType)` imposes no separate single-level restriction. `CT_PageBlock.getPageBlocks()` traverses original child order; PageBlockType maps CompositeObject to its typed model. Thus a resource may contain a wrapper referring to another resource, inside transparent PageBlocks or directly under Content.

The local GB/T33190-2016 §7.7/Annex Page.xsd and §13/Annex Res.xsd have the same recursive shape. The schema does not itself provide a cycle algorithm or expansion budget. Root vector Content is CT_PageBlock without a newly required memberID; ordinary PageBlock members retain requiredID. Resource/graphic/group IDs remain document-wide definition identities in the selected strict subset, not dynamically allocated for every use of one vector.

Pinned AWT recursively invokes `writeContent`→`writeUnit`→`writeComposite`→`writeContent`. It threads its parentMatrix/style scope but **omits each wrapper Boundary translation**, as documented in prior31/35 controls. PDFBox's nested branch passes only the current inner compositeBoundary/CTM/Alpha into recursion, **replacing** the outer arguments. It also has known text/image/path differences. These are real reference limitations, not a geometry specification or a justification to copy the behavior. No complete nested visual equivalence is claimed.

## Geometry and clips

Apply the accepted general §8.1 object-internal/current-container rule recursively; it is not a separate explicit Java-rendered nested equation. With row-vector matrices:

`pWorld = p * Cleaf * TleafBoundary * Cinner * TinnerBoundary * Couter * TouterBoundary * Mpage`

Preserve every intermediate frame. No Width/Height auto-fit, centering or normalization is introduced: §13 table50 and CT_VectorG say out-of-range content is clipped. For each wrapper:

- Its **external Boundary** rectangle is already in its parent container and is transformed by ancestor placements, excluding that wrapper's own graphic CTM.
- Its vector nominal `[0,0,Width,Height]` rectangle is in that wrapper's internal vector frame and receives its own CTM+Boundary placement and all ancestors.
- Its original Clips keep their own Area/shape matrices and the selected TransFlag behavior before placement by all ancestors. Leaf Boundaries and Clips are treated in their respective frames too.

Intersect these independent constraints. Within one Clip, Areas union; successive Clip groups intersect. CT_Clip and the standard support that rule; the pinned Clips class has a contradictory getter comment saying union, while its class comment says intersection and AWT applies each clip successively. Do not use the erroneous comment to union ancestor clips. TransFlag is described by the pinned model as a post1.2 extension defaultfalse; preserve the established selected implementation instead of pretending the scanned2016 text defines that extension. AWT also contains normalized-unit clip heuristics that are not the selected general millimetre geometry.

`geometry-controls.json` independently composes an outer90°+translation, an inner nonuniform scale+Boundary and a translated leaf, yielding worldpoint **(103,222)**. It records separate nominal/external clip boxes. This is own exact Fraction math, not product/reference renderer output. Orthogonal examples happen to remain rectangles; arbitrary clip shapes, holes or unions cannot be replaced by a bounding box. Each ancestor clip needs the correct original frame, not an already flattened boundary accidentally transformed twice.

Existing axial paints keep raw local axes and receive the same final local-to-device matrix as their path; inverse-sample that matrix as in37. Do not move an axis into a world Euclidean projection. Internal leaf CTMs may remain the existing accepted general invertible subset; a conservative first nested-wrapper slice can retain the existing bounded rectilinear/nonsingular wrapper requirement.

## Drawing order, inherited state and identity

Expand a nested reference **at its location in the parent's ordered content**: preceding leaf, the complete nested sequence, following leaf. Resource definition order and cache reuse must not move or batch those leaves. Transparent PageBlocks do not introduce a new style, transform, resource scope or group opacity.

For each property actually present, leaf inline/colour wins, then leafDP, then the nearest wrapper inline/DP, successively outer wrapper inline/DP, then hostLayerDP and the selected type default. Resolve each Relative base-to-derived first; replace colours as whole values. This is the general nearest-property rule applied to the actual recursive AWT scope chain; it is not full Java default-reset parity. Keep scope state immutable/per-branch so a sibling cannot inherit a previous sibling's wrapper pen. Each leaf can have a different nearest parent model even inside the same vector. Image channels/alpha do not take pen colours; Fill/Stroke switches and objectAlpha are not inherited.

Require **Alpha255 on every wrapper**. No inspected local evidence establishes isolated composite group opacity, and per-leaf multiplication cannot replace it. AncestorVisiblefalse suppresses painting but must not bypass source validation, cycles, IDs, dependency/type or cost checks. Continue refusing Actions on vector members/wrappers and the existing unsupported group/annotation forms.

Render snapshots need identity that distinguishes the complete instance path (source document, host/template, every wrapper occurrence, source resource and terminal definition). Definition IDs alone are insufficient for stroke, clip, paint or failure caches when one resource appears under different transformations/styles. Preserve raw package definition IDs/tree through editing; render-only flattened instances are not duplicate package objects to serialize as definitions.

## Resource scope and merge/edit preservation

Composite/vector models introduce no PageRes field or independent resource declaration scope. Pinned ResourceManage loads PublicRes thenDocumentRes and **ignores PageRes**; this proves only that actual Java lookup, not general page-shadow correctness. Retain the existing safe .NET policy: all nested definitions, fonts/media, DrawParams/Relative and colourspaces must be declared in the selected document catalog, and effective host lookup must resolve the identical descriptor/path/data. Reject PageRes-only dependencies and cross-scope shadow/alias ambiguity at **every descendant**, including gradient stop ColorSpace refs and host/wrapper pen closures.

`ResourceID` is contextual: a CompositeObject edge targets CompositeGraphicUnit; an ImageObject targets image MultiMedia. The initial fb600ac closure scanner treated graphic ResourceID as MultiMedia because nested vectors were refused. Merely allowing CompositeObject in the parser without changing this resolver is insufficient.

Copy each unique scoped definition once on merge; reserve all fresh destination resource/definition IDs before rebinding forward nested edges. Then rebind every nested ResourceID, Font, DrawParam/Relative and colourspace. Keep source-default colourspace materialization from37 on nested Color stops before moving into the destination context. Package hierarchy, sibling ordering, repeated sharing and raw input objects must survive basic editing, duplication, rotation, template instancing and composition. Reuse existing page/link/attachment/navigation checks; this is not an authorization to silently flatten those semantics. Reject invalid source closure before creating any output, not only when an output reader later sees a differently interpreted reference.

## Bounded graph and clone-work requirements

A real useful first subset is an acyclic document-scoped graph, opaque bounded wrappers, transparent PageBlocks, and existing Path/Text/Image/axial leaves. Choose and document a finite wrapper-depth bound (for example8, rootwrapper=1) independently of PageBlock depth. Every edge, including hidden/unrendered resources in the selected validation scope, needs original type/scope/geometry validation. Keep thumbnails/substitution, cycles, recursive actions, groupopacity, arbitrary scope shadowing and broader paint forms unsupported.

Use an active/gray **shared traversal stack** keyed by canonical document/definition identity to detectA→B→A and self-reference. A completed/black cache can reuse validated closures, but a genericseen set must not suppress an active-cycle check. Calling a fresh BoundVector traversal that recreates the active set on each edge is not cycle detection. Cache deterministic failures and charge admissions/traversal so repeated aliases/failures cannot keep doing free work.

Preflight descendant placement counts and cumulative XML/clip costs **before cloning**. The own fanout control has only3unique definitions: Ahas4B edges, eachBhas4C edges, eachChas64leaves. It produces **21wrapper instances and1024leaf placements**, not4objects or3instances. Unique definition/model caching does not discount per-placement work. The initial single-level ExpansionCost and root-only instance count therefore need a recursive, overflow-safe/saturating plan; they are not sufficient simply by removing a parser refusal.

Account for wrapper edges, terminal leaf placements, all XML nodes/comments/PI/characters, returned snapshots, inherited style copies, ancestor clip replication/Areas/segments, dependency scans/cache keys, final output and native/PDF scratch work. A DAG with small depth can still exceed per-page4096 leaves or reader aggregate limits; stop before allocation. Check final composed matrices/coordinates/clip group counts too: individually bounded transforms can multiply beyond bounds. Repeated definition/branch usage must be counted repeatedly for output, even when lookup/parse work is cached once. No partially expanded scene should enter success caches after an admission failure.

Preserve public constructor ABI used by retained before/current probes when adding limits; adding an optional positional record parameter can still change the emitted constructor signature. An init property or compatible overload can avoid that break. Actual API/probe replay is separate acceptance work.

## Source mappings and required acceptance

`mapping-candidates.json` gives13 **existing Partial→Partial** bindings: CT_VectorG, CT_Composite, composite Content, CT_PageBlock, PageBlockType, CT_GraphicUnit, Clips, CT_Clip, ResourceManage, OFDReader, StyleResolver, PdfboxMaker and OFDMerger. Bind notes to actual new source symbols and named38 tests only after inspection. AWTMaker remains Pending; nested adaptation does not port its complete backend. No Pending→Partial promotion follows from this investigation. Current570files remain **120Partial/450Pending/0Complete**;14modules remain7Partial/7Pending/0Complete.

Acceptance should include noncommuting transforms at2+levels, all ancestor clips/nominal boxes, source/order/identity preservation, closest style with sibling reuse, CJK and intrinsic-alpha image, inline axial paint, template+host reuse, document/pageres shadow refusals, self/mutual cycle, depth boundary, fanout/clip/XML budget failures, stable repeated failures, and real writer/native/vectorPDF/merge/edit paths. Independent geometry and PDF structure/pixels must be distinguished from root/flat same-backend controls. Preserve the known109/225/29 and other failed visual references; Java nesting does not make those old failures pass.

This is the source-phase report. Subsequent authorized frozen-publish executions are separately recorded in `history-audit/report.md` (38PDF exports and9Native buffers) and `java-read/report.md` (original Java structural getters). They do not change the source/visual limitations above or claim a suite rerun, deployment or upload.
