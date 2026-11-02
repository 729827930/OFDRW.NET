# Bounded removal of body drawing objects

`OfdEditor.RemoveObject(pageNumber, originalObjectId)` and edit plan operation
`{"action":"remove-object","page":1,"object":12}` remove one supported original
body TextObject, PathObject, ImageObject or CompositeObject wrapper. Inspect IDs in
the input snapshot; pages are1-based. Supported nested PageBlock leaves are included.
Template drawing remains under the existing composition flattening policy. Template
leaves, annotation graphics and nested contents inside a Composite resource
are not selected. Mixed page pieces require Build/reopen/inspect first.

Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` exposes
`DefaultElementProxy.remove(Element)` and OFDElement child removal; CT_PageBlock
explicitly allows zero children. The .NET editor applies this underlying mutable
node behavior within its existing safe composition adapter. Java does not expose
this same OfdEditor API; this is not full mutable DOM/Java API parity. Exact source
copies/SHA256 are retained in local115 upstream evidence; MIT and existing notices
remain, with no dom4j or new runtime dependency.

Removal retains the order/style/geometry of remaining leaves and the empty
PageBlock hierarchy. It drops that original ordinal's prior transform, appearance
and text replacement; repeated removal or later editing of the removed ordinal
rejects. Duplicate-page snapshots are isolated. Rotation, cropping and whole-scene
overlay carry deletion sets. Removed host actions disappear with the owner;
remaining template/page links and existing mixed-scene link restrictions remain.

Source graph/resource/action validation and staging merge run before output. A
missing source image/font, invalid target or other unsupported source cannot be
repaired or concealed by deleting its owner. Composition staging defers link
reconstruction: removing a valid linked owner and its otherwise unreferenced target
page together is supported. Malformed targets in the original input still reject;
any surviving link must resolve in the final document.
Object/node/operation/resource budgets remain conservative over the original
input. Invalid selections and operation-budget failures do not mutate the editor;
CLI preflight failures do not replace destinations.

**This is drawing deletion, never redaction or secure erasure.** Shared or unused
resource bytes, Composite definitions, templates, annotations, attachments and
metadata can retain related data. The original source file is unchanged. Signed
inputs still reject; no signature authenticity is established.

Validation is recorded separately in local115. Focused tests cover all four kinds,
nested/last/all leaves, empty groups/templates, duplicate isolation, patch/delete
order, quarter-turns/crop/overlay, owner links, retained annotations/attachments,
resource retention and malformed/budget/signature refusal. The actual published
CLI probe makes a real licensed Chinese two-page OFD, independently edits XML as a
control, compares full native pixels and independent pypdf text, exercises partial
deletion/rotation/duplication/merge and failures. It is not an OCR, PDF GUI, whole
visual, cross-platform or general interoperability acceptance. Original visual
failures and the administrator-blocked HTML chain remain unchanged and local.
