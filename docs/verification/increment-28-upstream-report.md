# Increment28: rectangular Region versus reusable template links

Source-only investigation of product baseline `ea4002a502d00cbc74d1710b73424d42925bb229`, pinned public upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. No network, installation, dependency, product/Git edit or product tests. Only this report directory was written. Exact source identities are in `source-manifest.json`.

## Recommendation

**Reusable template default-Boundary CLICK links are the stronger next interoperable slice.** Reuse the existing one-CLICK/Goto, absent-Region representation, resolve each template occurrence in its host document/page, and continue rejecting nested templates, page-open actions, explicit Region, hidden/Clips-bearing linked objects and link-bearing overlays. An explicit template Set/Remove operation may edit a shared definition and therefore affect **all host references**; identify that definition plus its object, validate every affected host, and never select it accidentally through a colliding host ObjectId. A static document PageID/named destination stays the same across hosts; no implicit “current host page” target is defined.

Rectangular Region authoring is technically useful, but exact action-Region CTM behavior lacks an independent hit-test oracle in the existing local evidence. If Region is the next product priority, use the **identity-CTM rectangle slice below**, with translation-only edits and explicit refusal of quarterturn/scale/shear transformations on Region hosts. Do not claim generic transformed-Region support from the model serializer alone.

## Exact Region wire and its limits

Pinned paths are relative to `ofdrw-core/src/main/java/org/ofdrw/core/`:

- `graph/tight/CT_Region.java:10-15,36-59`: Region consists of one or more closed Area paths. `addArea`/`getAreas` preserve their sequence.
- `graph/tight/CT_Area.java:28-47,75-110`: required `Start` point attribute; ordered Move/Line/QuadraticBezier/CubicBezier/Arc/Close child commands. No Region/Area Boundary, CTM or Rule attribute is defined by these wrappers.
- `graph/tight/method/Line.java:39-62`: required `Point1` attribute is the endpoint. `Close.java:8-10` closes back to the current subpath's starting point.
- `action/CT_Action.java:60-83`: absent Region uses the owning graphic/page external rectangle. `setRegion` plus `setAction` normally writes Region before Goto. `getAction:108-114` blindly takes the first child and can mistake Region for an action; an original-Java reference must select the named Goto child, not use this getter as an execution oracle.

Canonical rectangle example, with exactly three Lines plus Close:

```xml
<ofd:Action Event="CLICK" xmlns:ofd="http://www.ofdspec.org/2016">
  <ofd:Region>
    <ofd:Area Start="2 3">
      <ofd:Line Point1="12 3"/>
      <ofd:Line Point1="12 8"/>
      <ofd:Line Point1="2 8"/>
      <ofd:Close/>
    </ofd:Area>
  </ofd:Region>
  <ofd:Goto><ofd:Dest Type="Fit" PageID="7"/></ofd:Goto>
</ofd:Action>
```

This is path XML, not `Region="x y w h"`, `Area Boundary`, clip `Area/Path`, or AbbreviatedData. A parser can accept any starting corner and either winding when four distinct corners form one positive axis-aligned rectangle. A repeated closing Line back to Start can be an explicitly supported additional lexical form; do not accept extra Move, curves, self-crossing, repeated corners or nearly rectangular polygons and silently envelope them.

The already bundled scanned GB/T33190 PDF was rendered in memory, without retaining redistributed page images. PDF61/printed54 §9.3.1 figure49/table37 corroborates Start and command syntax; PDF62/printed55 table37/figure51/table39 corroborates Close and Line/Point1. PDF32/printed25 §8.1.3–.5 establishes page mm coordinates and the object's Boundary-top-left local space plus internal transforms. PDF80/printed73 table51 describes action Region but **does not specify its CTM participation explicitly**. The object-local reading is an inference from the general object-space rule; applying or ignoring a nonidentity graphic CTM to explicit Region is not independently settled by the action-specific material examined here.

A bounded scan read6,837,312XML bytes from upstream top-level `ofdrw-*/src/test/resources/*.ofd` ZIPs, with2MiB per XML entry/32MiB total caps. No Region-bearing XML was found. This is not an exhaustive scan of every asset, and there is no existing fixture proving Region viewer hit behavior. `CT_AreaTest` demonstrates mixed curves/moves, not rectangular activation semantics.

## Viable identity-CTM Region slice

One internal CLICK/Goto, direct Path/Text/Image owner, no drawing Clips, visible host, absent or exactly identity CTM, and1–16 finite positive rectangles. Keep generic Region/curves outside scope. Use object-local rectangle coordinates and add Boundary translation once; for Boundary `(40,50,...)`, the example above maps to world `(42,53,10,5)`. Require every rectangle inside the host Boundary and supported physical/application viewport. This local-frame rule must be documented as the bounded interpretation supported by the general coordinate section, not a claim of measured third-party GUI behavior.

For multiple Areas initially require pairwise interior-disjoint rectangles. This avoids making unverified assumptions about overlapping path winding, holes or even-odd versus nonzero Region activation. Touching edges can be allowed under a documented boundary-inclusive hit convention. Emit one PDF `/Link` rectangle per Area; a single envelope would wrongly activate gaps. Avoid new PDF QuadPoints/viewer assumptions. Each annotation uses the same already scoped destination and actual owner-page reference.

Editing can set/remove a complete immutable rectangle list; no polygon API placeholder. Merge/reorder/copy can preserve local geometry and rebind destinations. Pure translation keeps internal CTM identity and local Region coordinates unchanged. Page/object quarterturn, scale, shear and arbitrary rotation generally produce nonidentity CTM in the existing composition code: refuse before output until a tested transformed-Region rule exists. Crop must retain every full hit rectangle or explicitly refuse; do not drop/clip an Area silently. Existing omitted-Region behavior remains unchanged.

## Why template default links have firmer geometry

`basicStructure/pageObj/Template.java` exposes TemplateID and optional ZOrder only; `CT_TemplatePage.java` exposes ID/Name/BaseLoc/ZOrder. Neither supplies placement, CTM or scale. Its introductory comment says template page structure matches ordinary pages and templates are referenced from CommonData; nested template reference semantics are inactive in template descriptions.

`ofdrw-reader/.../OFDReader.java:315-320` loads drawing references and overrides order. Its separate `getPageArea:507-544` uses host Area first, then the highest **definition** template order with a usable Area, then CommonData, then A4 fallback. It uses strict `>`: the first reference wins equal-order ties. It does **not** consult reference ZOrder for Area selection. `getTemplate:373-395` constructs a fresh entity initialized from the definition; the drawing instance's earlier override does not leak into this new Area entity.

Pinned drawing uses **explicit reference ZOrder, otherwise Body**, not the definition's order. Active `layer/Type.java:getInstance` maps null/blank to Body; `getPageInfo:318-319` passes that nonnull result to `TemplatePageEntity.setOrder`. The fact that `setOrder:92-97` ignores null does not help because its caller has already normalized missing input. Current .NET `reference.Order ?? Body` therefore matches actual pinned drawing behavior. Header comments/default descriptions suggest Background in places, but they do not override the executed getters. Area's definition-order priority remains separate.

Template Area is **a host viewport fallback**, not a directive to fit/translate template graphics to differently sized host boxes. `CT_PageArea.java:97-151` says ApplicationBox outside PhysicalBox is ignored, with a completely disjoint display region becoming blank; current link validation deliberately refuses partial hit clipping rather than claiming all those rendering semantics.

The scanned standard PDF25/printed18 table12 and PDF26/printed19 figure14/table13 corroborate TemplateID/ZOrder, reference order and Background default. Table12 specifies host Area→template Area→CommonData but does not resolve a conflict between multiple template Areas. Thus changing Area priority to highest effective reference order is a deliberate product policy/fix, not established pinned parity. The Page action row is PO, so template page Actions must not become CLICK annotations.

Current `Reader.GetDrawingSequence:169-189` uses unchanged source objects/resources in one shared world space. Thus a template link's default graphic Boundary is reused unchanged on each host; validate it against that **host's resolved** viewport, including nonzero origins. Never subtract template PhysicalBox origin and add host origin automatically. If a small host excludes the rectangle, refuse that instance. The same template can appear repeatedly or through aliases: every occurrence is an instance, not one physical definition.

## Implementation hazards and budgets

1. **Identity:** use `(reader identity, document part/index, host page occurrence, template reference ordinal/path, source object ordinal/ID)` for template instances. Existing `ResolvedObjectLink(ObjectId,...)` and host-ID lookup are insufficient when host and templates reuse IDs, or a template is repeated. Source document scope owns named/direct targets; template ID is not target PageID.
2. **Order and Area:** follow actual drawing source order and stable occurrence order. Pinned Java drawing and current .NET both use explicit host Template/@ZOrder else Body. `GetPageArea` uses definition.Order. Preserve/record Area priority separately; the standard does not establish highest-effective-reference-order Area priority. Changing drawing fallback to definition order would change existing behavior/pixels and is not required for template links.
3. **Merge:** `CopyPage(template)` currently refuses template links, and deferred collection currently scans host owners. Enabling one allowlist alone loses target remapping. A physically shared output template may be referenced from many hosts; rebind its target once per source document, but validate/charge each retained host occurrence and defer target availability until all output pages are known.
4. **Composition:** existing staging strips links, flattens drawing sources and uses host ordinals to restore links. Template instances need their own immutable source occurrence map before ID import. Never restore an inherited link by a colliding host ObjectId. The first surviving target-page copy policy stays independent from every source link occurrence.
5. **Transforms:** default-Boundary template links can reuse rectilinear whole-page mapping; arbitrary affine envelopes remain unsupported. Template-specific object editing remains unsupported unless explicitly materialized into host content. Region geometry cannot merely ride along with Boundary/CTM changes. For future full semantics, local→world→edited world→new local needs an explicit tested rule.
6. **Serialization loss:** `ObjectLinkCollector.Finish` currently replaces the complete Actions tree through `OfdObjectLink.Actions(target)`; that would erase Region. Region-aware merge must preserve/rebuild geometry when making named targets direct. `OfdLinkEditor.Set` similarly replaces Actions and needs an explicit replace-versus-preserve Region contract.
7. **Area name collision:** `OfdMerger.PageContent` currently treats every `Area` as clip geometry (`CTM DrawParam`, one Path/Text). Region Area needs contextual validation with Start/Line/Close, not a globally broadened Area allowlist. Reject foreign children, duplicate Region and mixed unknown XML early.
8. **Caches:** preserve physical canonical-part interning separately from document/host occurrence resolution. No caching resolved template links solely by template part, source page part, ObjectId or DocID. Cache failures with the same admitted scope cap; attempts rejected by the cap must not fill more failure entries. Count all references before expansion/allocation.
9. **Geometry budgets:** retain existing256links/page and4096aggregate limits. For Region add explicit caps on Areas, parsed commands/points, retained physical rectangles and expanded resolved/output rectangles. Suggested16Areas/link,256rectangles/page and4096expanded rectangles/output; each Area counts even when target/bytes deduplicate. Precharge exact4vertices+up to4Lines+Close before building arrays. Any pairwise overlap check is bounded by16² per link; charge repeated editor operations cumulatively.
10. **Template budgets:**256resolved links/host and4096resolved/output link occurrences still apply even for one tiny shared template. Keep physical definition counts separate from expanded instances; resolve stable order without unbounded intermediate lists. Cross-document aliases must not collapse destination scope. Repeated source pages multiply emitted annotations.
11. **Atomicity and roles:** unchanged page/template parts aliased as attachment payloads must remain byte-exact. Editing shared template geometry changes all references, so leave it outside direct-host LinkEditor. Preserve failed-operation state, source identity/dates/MaxUnitID, output no-write-on-error, signature/permission refusal and leaf editor scope.
12. **Independent evidence:** Java can verify exact Region model wire only, with the getter caveat above. Existing PDFBox/pypdf can verify every emitted annotation and unactivated gaps between rectangles; they do not prove an OFD viewer's Region coordinate frame. For templates independently verify host instances, repeated references, nonzero/different Areas, effective order, source-scoped targets, transformed/cropped/merged outputs and actual PDF page references. Preserve existing body pixels/Unicode/attachment bytes and unsupported controls.

## Executed isolated primary Java controls

`TemplateOrderProbe.java` ran successfully through the already available Java21 source launcher and existing audited compiled pinned Java classes/dependencies. No install or download. `java-probe.json` retains the exact command/stdout/stderr; `probe-checks.json` records assertions on all controls:

- `Type.getInstance(null)` and blank return Body. `new Template().getZOrder()` with missing reference order returns Body. A definition-Foreground entity starts Foreground but becomes Body through the exact missing-reference getPageInfo call sequence.
- Definitions A=Foreground/111×112 and B=Background/222×223; references reverse them to A=Background/B=Foreground: actual Area stays A111×112, actual draw order is A,HOST,B.
- Omit both reference orders: Area stays A111×112, while draw order is A,B,HOST (all Body, stable reference order).
- Give both definitions Foreground: the first reference A wins Area even though its reference order is Background and the second is Foreground.
- Explicit host Area333×334 wins. With no template Areas, CommonData210×297 wins; with no CommonData area, A4 fallback is210×297.

An initial source-only inference stopped at `setOrder(null)` and incorrectly suggested definition-order fallback for drawing. Tracing `Type.getInstance(null)` and executing these controls corrected that inference. No product drawing-order change is recommended. These tests confirm primary Java model/Area/order behavior, not Region viewer activation or GUI hyperlink precedence.

No full Region fill rule/CTM, GUI hit testing, overlapping-link priority, nested templates or normative-schema completeness is established by this assessment.
