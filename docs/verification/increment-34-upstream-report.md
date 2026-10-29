# Increment34: PageBlock roots in vectors and annotation appearances

Source-only investigation from product `46e6aead5891ed264d2fea97b0c32506049495a8`.
The existing upstream checkout was observed clean at
`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. All inspected inputs are hashed in
`source-manifest.json`. No product/Git mutation, download, service, new dependency,
reference renderer execution or product test suite was used in this investigation.

## Recommended usable slice

Allow the existing bounded, identity-only PageBlock tree inside vector Content,
retaining the current maximum64 Path/Text/Image leaves and every existing
composite transform/resource/clip restriction. For annotation Appearance, allow
that tree to wrap **exactly one existing supported leaf**, including bounded empty
groups. Retain the three finite adapters: canonical filled rectangle Path,
full-appearance PNG Watermark, and plain Latin/Han Text Watermark. This closes a
container dependency without pretending to support arbitrary mixed annotations.

Use the existing depth8/group1024 rules together with each context's stricter
leaf/XML limits and aggregate reader/output accounting. Groups introduce no
coordinate, resource, style, clipping, visibility or opacity state. Reject unknown
group/root attributes and unsupported leaves even in hidden records. No nested
composites, Actions/Region, thumbnail/substitution behavior, group alpha or
annotation subtype/interactive behavior is added by this proposal.

## Root attributes and identity: keep the three cases separate

| Root/element | Direct evidence | Bounded rule |
|---|---|---|
| Ordinary PageBlock element | Local standard Page.xsd, PDF124–125 / printed117–118: element extends CT_PageBlock with required ST_ID ID | Required ID, unique with all containing document/resource/annotation definitions; existing explicit anonymous-page compatibility must not silently extend to these new strict contexts. |
| Vector Content | `compositeObj/Content.java` extends CT_PageBlock; `CT_VectorG.java` stores/gets it as Content. Standard Res.xsd PDF111 / printed104 gives Content CT_PageBlock type directly | No ID requirement follows from the separate PageBlock element. Current .NET permits an optional Content ID: retain/validate/rebind it as an existing bounded tolerance if chosen, but do not call that an attribute required or explicitly declared by the inspected schema. |
| Annotation Appearance | `Appearance.java` extends CT_PageBlock and adds Boundary; standard Annotation.xsd PDF106 / printed99 extends CT_PageBlock with Boundary | Current .NET requires an explicit finite Boundary. Appearance itself has no declared ID in this schema; Annot has its own required ID. Do not apply the vector Content optional-ID tolerance to Appearance by accident. |

Boundary qualification matters: the Java constructor/setBoundary rejects null,
and the .NET finite adapters require it. However, the inspected AnnexA.4
Boundary attribute does **not** carry `use=required`; its XSD default is optional.
Therefore requiring an explicit Boundary is the proposed supported-subset rule,
not a normative requirement proved by that declaration. No default for absent
Appearance Boundary is invented here.

The grammar allows repeated mixed graphic/group children in CT_PageBlock.
`getPageBlocks()` appends/returns them in DOM order. The annotation single-leaf
restriction and vector64-leaf restriction are deliberate .NET subsets, not Java
or standard limits. Empty structural groups still consume budget and IDs.

## Coordinates and order

An ordinary PageBlock contributes identity. Vector leaf order is the same
depth-first order already implemented for page blocks. Preserve vector Content's
tree in `ToXml`; derive its flattened Objects view from that tree, not vice versa.
The existing .NET vector frame choice remains:

`pWorld = p * C_leaf * T_leafBoundary * C_wrapper * T_wrapperBoundary`.

No Width/Height auto-fit or group translation is added. The existing nominal
vector rectangle, wrapper Boundary and primitive clips continue to intersect
through the current clip representation. Width/Height overflow clipping is
documented in CT_VectorG setters/getters and the local standard, rather than an
instruction to resize content. Original AWT's composite Boundary omission remains
a known disagreement, not a behavior corrected by introducing transparent groups.

For the existing annotation subset, the sole leaf continues to have local
Boundary `(0,0,Appearance.Width,Appearance.Height)`. Keep existing canonical leaf
CTMs, text baselines, viewport rules and image unit-square mapping. Its mapping is

`pWorld = p * C_leaf * T_leafBoundary * T_appearanceBoundary`.

Thus adding groups does not enlarge the current coordinate subset. Appearance
translation is applied once; the group chain never adds another translation.
Current DrawingObject adapters replace the zero-origin leaf Boundary with the
appearance's page-world Boundary, which implements that existing selected case.
Arbitrary nonzero child Boundary, general appearance clipping, multiple leaves,
arbitrary parent CTM and general print/zoom/rotation behavior remain unsupported.
The inspected annotation type/schema says static presentation via CT_PageBlock;
it is not an independently verified universal GUI coordinate formula.

`geometry-equations.json` contains four independently calculated Fraction controls:
an annotation point maps to(47,42) through two identity groups; translating the
appearance by(5,-7) gives(52,35); a page90 transform and canonical reframe both
give(38,47); a grouped vector example gives(43,75). These are equations preserving
the existing adaptation choices, not renderer acceptance tests.

## Style, resources and actual Java consumer paths

`AWTMaker.writePage` starts annotation Appearance with an independent ANNOTATION
style scope; `writeContent` translates its Boundary before visiting children.
Only CT_Layer adds a layer DrawParam scope. Ordinary PageBlock recursion adds no
draw parameter. `StyleResolver` documents that parent Fill/Stroke switches and
Alpha do not inherit; container scope draw-parameter merging is also deliberately
different from Layer/Object merging. A valid plain group has none of those
attributes, so preserving the enclosing context is sufficient for this slice.

Retain composite wrapper Alpha255 and parent-style refusals. Do not interpret
Annotation.Visible or a new group Alpha as isolated group opacity. Two overlapping
half-alpha leaves produce3/4 coverage at overlap; half opacity applied to an opaque
isolated group produces1/2. Those are different operations. Existing single-leaf
object/color alpha is unchanged; no new transparency groups should be introduced.

Resource scope is also unchanged. Vector groups keep the definition/host closure
checks and alias/shadow refusals already in Reader.Composites. Annotation finite
adapters intentionally use document resources independently of page overrides and
layers; `OfdMerger.CopyAnnotations` states that policy explicitly. Group placement
does not introduce a BaseLoc or PageRes. The original Java ResourceManage ignores
PageRes, so it cannot establish a broader normative host-versus-definition lookup
rule. PageRes-only references and scope-dependent shadowing must not become
silently accepted merely because the tree parser now sees nested leaves.

Java backends are not interchangeable coordinate oracles:

- AWT lines402–406 starts Appearance independently; lines437–441 adds its raw
  Boundary translation. The same generic hook also accepts a raw Boundary on an
  ordinary PageBlock; the strict subset rejects that nonstandard group property.
- PDFBox lines248–251 passes Appearance Boundary as annotBox, and322–323 carries
  it through block recursion. Path lines617–621 adds annotBox origin to child
  Boundary; image lines774–778 may draw directly into the whole annotBox.
- PDFBox's Text branch at286–304 does not pass annotBox to writeText; writeText
  has sealBox handling rather than an annotation-origin argument. This source
  route does not prove general annotation text-offset correctness. No new actual
  rendering failure is claimed without execution.
- AWT composite traversal applies its wrapper CTM and parent matrix but omits
  wrapper Boundary translation and nominal clipping in the examined branch.
  Those previously measured limitations remain, even though recursive group
  enumeration itself is usable as a model/order reference.

## Concrete implementation gaps at the inspected baseline

1. `PageBlockTree.Measure` seeds PageBlock, Layer or Page/Content/Layer roots.
   Passing vector Content or Appearance directly currently measures XML cost but
   traverses **no structural children**. Add an explicit context/content-root
   traversal mode: root is depth0 and not a PageBlock; child PageBlocks start at1.
   Preflight the actual source before cloning. Do not manufacture a Layer clone
   to trigger validation or silently allow Layer children inside Content/Appearance.
2. Composite parsing currently validates only direct leaves; Objects takes direct
   Content elements. Replace that assumption with a bounded ordered tree and
   flattened leaf view. Validate leaf shapes with existing restrictions and count
   every root/group/leaf ID against resource ID plus optional Content ID. Preserve
   4096-node/256Ki-character definition costs,64 leaves and expansion estimates;
   empty groups and repeated instances must contribute before retained clones.
3. PathAnnotation, ImageAnnotation and TextAnnotation currently select direct
   leaf children in constructors, Parse, DrawingObject, date updates and Reframe.
   Preflight the full tree, then locate its unique allowed leaf by validated
   ancestry. Reader's direct `Appearance.Element(TextObject)` type dispatch must
   use that same result, or grouped text will incorrectly fall into image parsing.
   Do not use an unrestricted Descendants().First/Single before structural checks.
   `PathAnnotation.Check` currently forces each allowed child name to be unique;
   merely adding PageBlock to that allowlist would wrongly reject repeated groups.
   Keep single Remark/Appearance checks separate from repeatable container choices.
4. Reader currently registers only annotation Id and GraphicId. Add all group IDs
   to collisions against document/resource/page/template/other annotation IDs.
   Editor maximum-ID discovery also currently looks only at those two IDs; it
   must include groups. Local subtree uniqueness is not document uniqueness.
5. Path/Text Reframe and editor Update paths currently rebuild/find direct leaves;
   Image Reframe replaces the complete Appearance. Preserve the ancestor tree and
   empty groups while replacing the validated leaf, root Boundary and metadata.
   Basic merge already rebinds every descendant ID and can retain groups if its
   validation accepts them. Composition currently allocates just Annot/Graphic
   IDs to ReframePage: repeated instances need a whole-tree ID map/allocation
   path for group IDs too. Retaining old group IDs in a duplicated instance is
   unsafe; deriving IDs arithmetically or omitting them is not a solution.
6. A central annotation structure/cost view should cover hidden annotations too.
   Preserve existing count/metadata/resource policies and additionally reserve
   aggregate group/node/character and expanded-instance work before snapshots,
   caching, document reframe and output. Per-annotation1024 groups times4096
   annotations must not bypass reader/output aggregate limits. Scene rendering
   still emits one graphic per supported annotation, but admission must charge
   all its structural containers.

A document-owned wrapping/tree API can allocate group IDs and preserve the one
existing graphic identity; parsing imported grouped appearances needs the same
finite validation. New arbitrary XElement setters or a GeneralAnnotation class
would imply unsupported capability. Tests should cover nested and empty groups,
single-leaf type dispatch, duplicate IDs against font/media and other notes,
hidden unknown attributes, context-root budget checks, overflow/repeated failures,
group-preserving update/reframe/merge and independent page-world point equations.

All affected upstream types already have Partial mappings at this baseline:
CT_PageBlock, composite Content/CT_VectorG, Annot and Appearance. Extend actual
behavior evidence after implementation; do not manufacture new completed files
or call this general annotation/API parity.

## Existing failures remain independent

Increment33's actual no-font AWT/native image transition disagreement remains
false (max109 in6400 PNG pixels); nested-versus-flat outputs were identical within
each Java backend. CJK/Composite visual parity was not established by that model
control. Increment32's four Splash mask edge gates, the original Java Region-first
getter defect and previously recorded visual failures are unaffected. This
investigation changes no coordinates, renderer, tolerance, reference image or
acceptance outcome, and makes no Windows/macOS/GUI claim.
