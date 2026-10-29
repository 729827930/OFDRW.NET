# Increment 33: PageBlock evidence and bounded API advice

Read-only investigation at product HEAD `5796754ed88137c789f6dcd06f9fe3e7c7dd31fe`;
source observations are hashed in `source-manifest.json`. Upstream is the existing
`/workspace/ofdrw-upstream-reference` checkout at
`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. No downloads, product edits, Git
mutations, test-suite runs, deployment, or new dependencies were performed.

## Existing behavior must receive credit

This increment does not start nested PageBlock support from zero.

| Existing input path | Observed behavior before increment33 |
|---|---|
| `Core/Graphics.cs`, `GraphicXml.Flatten` | Iterative stack traversal descends OFD PageBlock elements in XML depth-first order, transparently yielding their leaves; unknown leaves remain snapshots. It does not validate group attributes or impose a group-specific depth/count limit. |
| `Core/PageModels.cs`, `OfdPage` | Raw `ToXml` preserves the original XML hierarchy; `Layers`, `Objects`, `TextObjects` use that flattened projection. No public immutable PageBlock tree or typed construction API is present. |
| `Reader/OfdReader.cs:189–226` | Scene/literal-text extraction already consumes flattened leaf objects. Template/host source order and layer order are separate existing policies. |
| `Tool/OfdMerger.cs:287–294,350–395` | Allows PageBlock with ID-only attributes and permitted graphic/group children, preserves hierarchy, traverses descendants for resource references, rejects duplicate present IDs within a page/template, and reallocates every present ID. It does not currently require every group's ID. |
| `tests/IncrementTests.cs`, `DrawingOrder` | Already exercises an anonymous PageBlock containing a PathObject and Unknown leaf; verifies flattened ordering and ordinary object transformation. This is a permissive-projection regression, not proof that anonymous blocks satisfy the standard. |
| `Core/Composites.cs:33–44,55–78` | Reusable vector Content currently permits at most64 **direct** Path/Text/Image children and explicitly refuses nested blocks/actions/composites. This is a real remaining dependency if increment33 is intended to include vector Content. |
| `Writer/FixedDocumentBuilder.cs` | A flat ordered object list builds each page. No PageBlock builder exists. `FixedCompositeBuilder.Objects()` currently takes `page.Build().Objects`, so it would discard any newly added group hierarchy unless changed deliberately. |

Existing input bounds are also real: secure XML IO has 16Mi-character and
depth256 defaults; reader page-model input has a cumulative128MiB bound;
drawing scenes cap expanded layers/leaf objects. The missing constraints are
group-specific depth/container work, preserving typed tree provenance, and
consistent validation before projections/clones. A direct caller-supplied
XDocument does not automatically pass through the XML reader's depth guard.

The inventory's `CT_PageBlock`/`PageBlockType` entries are currently Pending
because their class/API adaptation has not been claimed. This does not erase
the already implemented traversal/merge behavior. New typed APIs may justify
Partial mappings, never Complete or “all nested rendering is newly implemented.”

## Normative wire shape versus Java conveniences

The existing local scanned GB/T33190-2016 was inspected in memory, with no page
image copied into deliverables. Relevant physical PDF / printed pages:

- 27 /20: layer attributes Type(default Body), DrawParam; layer order discussion.
- 28 /21: figure17/table16, recursive ordered PageBlock content choice.
- 123–125 /116–118: Page.xsd, Layer/CT_PageBlock declarations.
- 111 /104: CT_VectorG.Content directly has CT_PageBlock type.

The Page.xsd declaration on physical124–125 is decisive: CT_PageBlock is a
zero-or-more choice of TextObject, PathObject, ImageObject, CompositeObject and
PageBlock. The **PageBlock element** extends CT_PageBlock with a required
ST_ID `ID`. The type itself is only the child sequence. Layer extends the type
with Type and DrawParam, and its page Content element adds a required ID.

| Container | Standard-bounded attributes/children | Consequence |
|---|---|---|
| PageBlock element | Required positive document-unique ID; ordered zero-or-more choice of the five kinds above | Empty groups are representable and must count toward limits. A Layer is not an allowed child. |
| Layer element | Required ID; optional Type(default Body), DrawParam; CT_PageBlock child choice | The enclosing layer's draw parameters remain available to descendant leaves. |
| Page Content | Layer sequence; no group transform/style | Do not admit nested Layer merely because Java's dispatcher can instantiate one. |
| CT_VectorG.Content | CT_PageBlock type directly | Do not infer a required Content ID from the separate PageBlock-element extension. The current .NET tolerance of a direct Content ID is an existing adaptation, not a requirement established by this schema. |

Neither standard PageBlock declaration nor the pinned CT_PageBlock API defines
Boundary, CTM, DrawParam, Alpha, Visible, Type, resources, Clips or Actions on an
ordinary PageBlock. It is a structural container, not a graphic unit,
coordinate frame, clipping group, visibility state, or isolated-opacity group.
Reject such group properties in a strict supported subset rather than silently
dropping them. Namespace declarations may be retained; namespaced attributes
and non-whitespace character content need an explicit unsupported policy.

Pinned Java `CT_PageBlock.java:42–78` appends children and iterates them in DOM
order. It does not enforce ID presence, uniqueness, leaf validity or a budget.
`PageBlockType.java:20–49` dispatches recognized qualified names and additionally
Layer; an unknown name returns null and `getPageBlocks` silently omits it. The
dispatcher recognizes `ofd:` or no prefix, not arbitrary namespace prefixes.
.NET should preserve its namespace-URI checks and visible-unknown behavior;
these deliberate differences are safer than copying Java's permissive skipping.
Generic inherited OFDElement ID setters are not proof of a required attribute.

## Order, coordinates, inheritance and resource scope

**Order.** Within a layer/group, visit each child in DOM order and recursively
finish that child's subtree before visiting its next sibling. For
`A, Group(B, Group(C), D), E`, leaf order is `A,B,C,D,E`; no sorting by group ID,
kind or descendant ID is justified. A group adds no z-order category. Preserve
the existing independent template/layer ordering policy. `Content.getLayers`
returns DOM order, whereas `getOrderedLayers` explicitly sorts layer Type;
do not conflate these APIs. Literal text extraction is not visual reading order.

**Coordinates.** For an ordinary graphic local point p, retain the existing
`pWorld = p * C_leaf * T_leafBoundary` (followed by enclosing template/composite
world mapping where applicable). Inserting any number of valid PageBlocks adds
only identity mappings. A point(1,2), CTM(2,0,0,3,4,5), Boundary origin(10,20)
remains(16,31) at every group depth. Do not add group ID, nominal dimensions,
automatic fit, centering or another Boundary translation. A PageBlock inside
vector Content has the vector's existing nominal coordinate context; the vector
wrapper mapping/nominal clip still applies exactly once after group traversal.

**Style.** Pinned `CT_Layer.java:16–79` defines Type/DrawParam; ordinary
CT_PageBlock does not. A valid group introduces no inherited paint or alpha.
Leaf own fields and own DrawParam/Relative chain retain their existing precedence
over the enclosing layer DrawParam. Current `ResourceCatalog.ResolveStyle`
already resolves those levels using the same PageLayer after flattening.
Do not implement wrapper group opacity by multiplying child alphas or by
introducing a PDF transparency form. Composite wrapper/layer style refusals are
separate existing restrictions and must remain unless independently implemented.

**Resources/identity.** A PageBlock has no local resource catalog or BaseLoc.
All leaves resolve through the same existing host/template/vector scope as
before grouping. Keep child Font/media/DrawParam/ColorSpace closure bindings;
never resolve them relative to a group's position or ID. Group ID participates
in document uniqueness but does not namespace its children: reused IDs in two
different groups still collide. Standalone parsing can validate a subtree;
document-wide uniqueness needs writer/import/merge context. A clone inserted
twice needs fresh group/leaf IDs, not shared mutable XML.

## Actual Java consumer paths and discrepancies

- `ContentExtractor.java:117–137,147–169` performs recursive depth-first group
  text extraction. It does not recurse Composite resources in those branches.
- `PdfboxMaker.java:210–221,286–323` keeps the current drawParam/composite
  arguments when recursing a CT_PageBlock. Ordinary grouping creates no new
  coordinate or style parameters in this branch.
- `AWTMaker.java:420–443,495–498` recurses with a PAGEBLOCK style scope without
  adding a draw parameter, keeping the existing parent matrix. However,
  lines437–441 also apply **any raw block Boundary** as a translation. That is
  an extra permissive implementation behavior, unsupported by the inspected
  ordinary PageBlock declaration; reject the attribute in the initial slice.
- `PdfboxMaker.java:694–717` has an immediate-parent CT_PageBlock scaling hook
  used in seal-target paths. With no sealBox, its target is null and scale is1;
  do not claim ordinary grouping auto-fits or general seal parity.
- `OFDMerger.java:552–586` migrates resource-reference attributes through XPath
  descendants and reallocates every present ID; structural grouping remains in
  the DOM. This does not prove arbitrary external references to a group are
  rebound, nor validate missing/duplicate IDs.
- `archive/.../PageBlockDepthRule.java` and `PageBlockFlattenHandler.java` cite
  a separate2022 archival rule and constant3. Their entry scan is
  `page.elements("PageBlock")`, not the normative Page/Content/Layer path, so
  they are not a reliable general-depth oracle. Do not call a proposed depth8
  policy a2016 standard limit, or claim archival conformance from it.

These are inspected source branches, not newly executed Java renderer/getter
controls. Existing Java Composite backend and Region-first getter discrepancies
remain unrelated and unresolved; no parity claim is implied here.

## Proposed bounded implementation contract

1. Provide immutable typed PageBlock `Parse/Create/ToXml`, ID and ordered
   `Children`, plus a discriminated graphic/group child model or equivalent.
   Keep `PageLayer.Objects` as the compatible flattened projection and expose
   a separate tree view. Return cloned XML; do not leak mutable internals.
2. One iterative traversal should power tree projection, leaf enumeration and
   provenance. Carry sibling-index ancestry (and group IDs when available),
   source part/template instance and leaf ID. A flattened leaf index alone
   cannot safely locate a nested child for edits. Existing raw `OfdPage.ToXml`
   is already hierarchy-preserving and should remain so.
3. Strict typed PageBlock ID is required. Decide explicitly whether the old
   anonymous raw page projection remains a documented permissive read view or
   becomes rejected at the supported rendering/edit boundary. Do not silently
   allocate IDs during reading or claim the old anonymous test is normative.
4. Preflight before deep cloning, materialization and caching. Proposed bounds
   are depth8 (outermost PageBlock=1), per-page container+leaf count and existing
   XML character/node ceilings. Count empty groups; bound direct IEnumerable
   consumption with limit+1; charge repeated template/vector instances before
   expanding arrays. Depth must not reset when traversing vector Content.
   Existing64 vector leaf limit and nominal clip/matrix semantics should stay;
   group containers additionally consume definition/expansion XML work budgets.
5. If vector Content is included, its tree/ID validation and snapshot creation
   must use the same traversal. `FixedCompositeBuilder.Objects()` must consume
   raw ordered content rather than already-flattened page.Objects; otherwise
   the writer can appear to accept groups while serializing them away. Keep
   nested composites/cycles/actions and ambiguous resource scope refused.
6. Add `AddPageBlock(callback)` with document-issued group/leaf IDs and a scoped
   builder; a failed callback should not append a partial group. Preserve the
   order of groups and ordinary siblings. Seal/snapshot captured child builders
   so later mutation cannot change retained tree state. Do not expose arbitrary
   raw group attributes through the typed builder.
7. Preserve hierarchy for basic merge/page edits and nested original-object
   edits. Composition may deliberately flatten into its existing final scene,
   retaining correct leaf IDs/resources/source provenance; do not describe that
   as hierarchy preservation. Nested ordinary links already have ancestor checks
   in `Core/ObjectLinks.cs:48–67`; group-level Actions remain unsupported and
   link edit/merge destination rebinding must retain existing behavior.

Acceptance should compare equivalent nested and flat **independently authored**
leaf orders/coordinates/text/resources; include empty groups, mixed siblings,
two nested depths, template/vector placement, duplicate group/leaf IDs,
unknown namespaces/attributes, missing ID, depth/count/empty-group budgets,
captured-builder mutation, merge hierarchy and nested object edits. Reuse the
existing independent renderer constraints: this structural increment does not
fix increment32's four Splash mask edge failures or justify changing tolerance.

The two exact new source mappings may become Partial only after actual typed
behavior and these bounds land: `CT_PageBlock.java` and `PageBlockType.java`.
Content/CT_Layer/CT_VectorG/reader/converter/tool mappings should extend their
existing evidence as applicable; no counts are promoted by this investigation.
