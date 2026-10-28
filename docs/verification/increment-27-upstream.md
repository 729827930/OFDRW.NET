# Increment27 upstream action investigation

Read-only investigation of product baseline `29973b4400d729e3e8ee9183ddffd1bfa263ce0a` and pinned public upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. No network, new dependency, Java implementation import, product edit or Git mutation. Only this report and its source-hash manifest were written.

## Primary source evidence

Paths below are relative to `/workspace/ofdrw-upstream-reference`.

| Evidence | Finding |
| --- | --- |
| `ofdrw-core/src/main/java/org/ofdrw/core/action/Actions.java:29-60` | Ordered action sequence; multiple actions execute in order. Supporting one action is a bounded subset. |
| `.../action/CT_Action.java:60-83` | Optional Region; exact comment: “该参数不出现时以所在图元或页面的外接矩形作为启动区域”. Thus an omitted Region uses the host graphic/page external rectangle. |
| `.../action/CT_Action.java:108-114` | `getAction()` blindly chooses the first child. A valid Region-before-Goto structure can therefore confuse this Java getter. Parse the named Goto child and validate exact multiplicities, rather than copying this bug. |
| `.../action/EventType.java` | DO=document open, PO=page open, CLICK=region click. |
| `.../basicStructure/pageObj/Page.java:179-208` | Page Actions explicitly described as PO. Excluding all Page.Actions avoids implying user-click semantics for page-open actions. |
| `.../pageDescription/CT_GraphicUnit.java:40-82,149-168,486-513` | Boundary is in current page/container space and clips overflowing graphics; CTM transforms internal graphics; Actions belong to the graphic. |
| `.../graph/tight/CT_Region.java:10-15,36-59` and `CT_Area.java:28-47,75-110` | Region is one or more closed Area paths. Area Start is a point attribute; commands are Move/Line/QuadraticBezier/CubicBezier/Arc/Close. This is not a Box lexical string or clip Area. Explicit Region remains outside this increment. |
| `.../action/actionType/actionGoto/Goto.java:9-12,44-78` | Same-document target is exactly one Dest or Bookmark. |
| `.../action/actionType/actionGoto/Bookmark.java:28-47` and `.../basicStructure/doc/bookmark/Bookmark.java` | Bookmark target Name references a document-defined bookmark. Name is not a page ID or package path. |
| `.../action/actionType/actionGoto/CT_Dest.java` and `DestType.java` | Type/PageID attributes; Java scalar Left/Top/Right/Bottom/Zoom child elements. Upstream supports XYZ/Fit/FitH/FitV/FitR. Existing .NET Fit/complete-XYZ subset can be reused. |

The bundled scanned primary standard `GBT_33190-2016_电子文件存储与交换格式版式文档.pdf` was rendered **in memory** with the already available PyMuPDF; `pdftotext` returned no searchable text. Pages are 1-based PDF pages, followed by printed page numbers:

- PDF32 / printed25, §8.1.3–8.1.5: page space is mm, top-left origin, rightward X/downward Y. §8.1.4 says graphic internal data use the external rectangle's top-left as origin, then drawing applies transform/clipping within object space. Exact short excerpt: “图元对象使用其外接矩形属性确定在页面或其他容器中的绘制位置”. This separates current-container Boundary from internal CTM.
- PDF61 / printed54, §9.3.1 / figure49 / table37: Region/Area path syntax and Start/current-point semantics corroborate the Java structure.
- PDF80 / printed73, figure73 / tables51–52: Region-before-action-choice schema; omitted Region uses the host external rectangle; DO/PO/CLICK meanings.
- PDF81 / printed74, §14.2 / figures74–75: same-document Dest versus named Bookmark. Figure75 groups Left/Top/etc with attributes, whereas pinned Java serializes scalar children. Existing increment26 child-wire behavior is Java-compatible evidence, not proof of complete normative schema equivalence. Do not silently broaden/change destination wire in this increment.

## Recommended exact subset

Direct supported host graphic objects only, with one `Actions`, exactly one `Action Event="CLICK"`, no Region, and one Goto containing one existing supported direct Dest or declared named Bookmark. Reject page Actions, template-instance actions, multiple actions, DO/PO, external URI/GotoA/media, explicit Region, unknown/foreign children/attributes and malformed mixed content. No automatic execution.

The hit rectangle is the graphic's external **Boundary in current container/page coordinates**. Do not apply that graphic's CTM to this implicit rectangle: CTM transforms internal graphics, while the default action rule explicitly selects external Boundary. Nonzero page origin remains part of world coordinates. Arbitrary original graphic CTM need not distort this default box. Explicit Region's CTM participation remains unresolved here and is excluded.

Page/object quarterturn transformations map a rectangle exactly; translation, independent axis scales/reflections and axis swaps can also preserve axis alignment. Existing arbitrary affine editing envelopes a transformed Boundary and adds a visual quadrilateral clip. That does **not** preserve an implicit action rectangle under shear/non-quarterturn rotation: the envelope has extra clickable corners. Such link-host edits must refuse unless future exact Region preservation is implemented.

## PDF link expectations and evidence limit

Reuse source-scoped Fit/XYZ resolution and page-object references from `src/Ofdrw.Converter/PdfNavigation.cs:17-23`. For world rectangle `(x,y,w,h)` and target PDF page PhysicalBox `P`, use `k=72/25.4` and rectangle `[(x-P.X)k, (P.Y+P.Height-y-h)k, (x+w-P.X)k, (P.Y+P.Height-y)k]`. Rectangles belong to PDF default page space, not the content stream's millimetre/negative-Y CTM. Resolve named targets in their source document before export; actual target must be an exported PDF page object.

Expected bounded representation: page `/Annots` containing `/Subtype /Link`, explicit `/Rect`, borderless styling and an internal `/Dest` **or** `/A << /S /GoTo /D ... >>`, not both. Reuse existing destination arrays; no URI, JavaScript, OpenAction or additional actions. Rectangular clipping to physical/application page viewport needs an explicit product rule and empty-intersection handling. Object visibility/visual clips and overlapping-link precedence also need stated policy: the cited sources do not establish that the default external-rectangle hit area equals visible painted pixels.

Existing audited PDFBox2.0.27 JAR contains primary `PDAnnotationLink` APIs get/setAction, get/setDestination, get/setQuadPoints, BorderStyle, and `PDActionGoTo`'s diagnostic “Destination of a GoTo action must be a page dictionary object”. Constant-pool inspection confirms these bounded API facts. `javap` was unavailable, so no bytecode execution/decompilation or new installation occurred. Existing increment26 Java/PDFBox probes validate named/direct destinations, not page link annotations. Full PDF32000 text remains unread; this is not a formal PDF conformance claim. Independent PDFBox/pypdf annotation inspection should be added by the implementation owner.

## Preservation hazards in baseline product

1. `OfdMerger.CopyPage:308-332` and `PageContent:335-366` currently reject Actions. Allowing Actions only in one check is insufficient; nested action/target structure and unknown nodes require exact validation and budgets.
2. `OfdMerger.Rebind:254-266` rewrites graphic/resource IDs, not Goto Dest PageID. Bind destinations by reader identity + document index + original page ID. IDs/resource IDs/ordinals must not be conflated. Forward targets require a deferred final binding pass.
3. Repeated/reordered pages need declared first-surviving-copy destination policy, consistent with `NavigationCollector:19-29`. Every copied source link survives on each selected source-page occurrence; its target need not be that same occurrence.
4. Deleted/nonselected target pages must refuse retained links rather than disappear/redirect. Removing a source page legitimately removes that page's links. Distinguish full-source structure validation from retained-link target availability.
5. `PageComposition:158-190` rebuilds page root/content, expands templates and assigns fresh host IDs. Page actions could otherwise vanish; template links would multiply into instances. Keep both outside the selected subset. Direct host Actions carried by `GraphicObject.ToXml()` still need target rebinding after staged IDs are discarded.
6. `PageComposition.Transform:206-235` adjusts Boundary/internal CTM/visual clips but not action geometry. Quarterturn cases preserve implicit rectangular bounds; arbitrary affine envelope inflation must refuse on linked hosts. Appearance/text-only edits should leave external hit geometry stationary unless they change Boundary.
7. Source link rectangle and destination point are independent: moving a link object does not move the target page point; rotating the target page does. Crop changes accepted source hit extent and destination viewport separately; never clamp XYZ destinations silently.
8. Overlays/compositions can place linked objects beneath/above other content. Retaining active hidden/covered rectangles and choosing overlap order are semantic decisions, not visual preservation. Keep unsupported compositions explicit until tested.
9. `ClearNavigation` currently removes document bookmarks/outlines only. Clearing/replacing bookmarks can strand existing named object links. Either fail that operation, explicitly clear links too, or preserve required names under a clearly distinct user choice. Fresh output validation must check links, not just GetNavigation.
10. `OfdNavigationEditor.Build:32-37` rewrites Document.xml but copies page bytes. A missing bookmark after Set/Clear is therefore an immediate dangling-link risk. Attachment aliases to modified page parts also need the existing byte-preservation/role guard extended if link editing rewrites those parts.
11. AnnotationEditor/AttachmentEditor shared preflight must not accidentally opt into general Actions when merge checks broaden. Preserve their existing explicit scope or validate/copy supported links without altering original bytes. Signature refusal and unsupported version/permission checks stay intact.
12. `PdfExporter.PreflightPage:134-142` and Draw allowlists currently reject Actions, while page serialization at104 has no Annots. Annotation objects must be staged before output, bounded, attached to the correct page and validated against all exported targets. Existing flattened annotation visuals and attachment consent must remain independent.
13. Extend per-document and aggregate count/byte/work limits, canonical-part alias caching and cached failure behavior to links. Do not parse the same aliased action model per DocBody or charge only successful parses. Validate old/raw links before selection or clearing can hide unsupported action forms, according to an explicit documented policy.

No product tests were run or changed by this source-only investigation. Source hashes and existing reference-artifact identity are recorded in `source-manifest.json` beside this report.
