# Increment13: right-angle page rotation and whole-scene overlay

Continues `8fb3e57b750c38e33979bb22c6e8360c591a349a` in the same independent repository. The complete pure .NET goal and pinned MIT upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` remain unchanged. Twelve projects remain BCL-only at runtime. Existing mappings are extended, **79 Partial / 491 Pending / 0 Complete**, seven Partial/seven Pending modules.

**Wide-rich Splash1x still fails `.9430892125931396 < .95`.** The original input/reference/gray128 threshold, transparency and outside1px gate are unchanged. Current rich acceptance retains `passed:false` and exits1. Further independent straight-edge controls explain more of the observed response; no product coordinates/colors or reference images are biased to pass.

## Editing semantics and upstream comparison

`OfdEditor.RotatePage(page, clockwiseDegrees)` accepts90/180/270. It rotates the current physical rectangle clockwise, then fits its axis-aligned enclosing canvas at the same top-left.90/270swap width/height. It transforms the resolved Physical/Application/Content/Bleed boxes and every source object/template/clip; original text codes, glyph mapping, alpha, colors, resources and relative geometry remain. This is an actual OFD content transform, not a PDF-only rotation hint or raster snapshot. Repeated turns, inverse turns, crop→turn and turn→crop are implemented and tested.

`OverlayPage(page, sourceReader, sourcePage, documentIndex=0, dx=0, dy=0, behind=false)` copies an **original** source page as one ordered template/content scene. `behind=false` puts it above existing pieces, true below. Coordinates are original world millimetres plus explicit dx/dy; there is no fit/scale/rebase to zero. The target physical canvas and target ApplicationBox remain global clipping for every piece. Each source additionally keeps its own resolved physical and ApplicationBox clipping. Source Content/Bleed print hints are not unioned into the target; target hints remain, or rotate with a later target turn. Template areas participate in normal source-area inheritance; they are not independently imposed as extra template viewports.

Pinned `ofdrw-tool/.../merge/OFDMerger.java` lines180–230 (`addMix`) keep the first page below later Content. Lines362–426 (`mixPage`) append layers, migrate annotations when requested and union/deduplicate template references into one target template collection. It does not scale to the second page's size. This managed API deliberately stacks each complete source scene, preserving that source's template/host phase before adding the next scene. It therefore differs from Java's global template union, refuses annotations and invalid selections and does not claim full `addMix` parity. Rotation is an explicit managed extension, not an invented claim that upstream has the same API.

Output scene layers all use Type=Body in the established visual order. This prevents a later Reader sort from raising a host Foreground above an entire overlaid source. Original layer DrawParam bindings survive through scope rebinding. Templates are flattened into direct page layers with fresh IDs: direct `GetPageText` now includes those former template strings, while source-scene literal sequence is preserved. Original template identity/role classification is not retained as a separate API abstraction.

## Coordinate and clipping implementation

The editor keeps immutable source pieces and accumulated world transforms. A bounded unique-page import first uses the existing strict merger, including source signatures/unknown-semantic refusal, scope-aware fonts/images/DrawParams, binary deduplication and globally fresh resource IDs. The composition stage clones ordered scenes with fresh layer/object/page IDs, keeps resource descriptors/binaries, materializes areas and writes a new package/content+metadata identity. Plain page editing with no rotation/overlay keeps its previous path.

For original local CTM C, Boundary origin b, world transform W and new Boundary origin b′, the emitted object transform is `C·Tb·W·T−b′` (operations applied left-to-right). Right-angle Boundary images are exact axis-aligned rectangles. Existing clip Areas normalize to TransFlag=false: append original C only when the original flag was true, then append `Tb·W·T−b′`. Shape CTMs/Area DrawParam/stroke pens remain intact; no matrix inverse is needed, including singular source C. Additional viewport rectangles form separate Clip groups (intersection), not Areas in an existing union group. Redundant viewport clips are omitted only when the object's hard Boundary is already contained. Empty/oversized Area/group counts reject.

Limits include10,000component instances,100,000expanded objects,4,096expanded layers and the unchanged merge XML/part/resource/raw-byte caps. Unique imported pages share the1,000page import cap, and adjacent reader/document groups remain bounded by128. The temporary ZIP reader allows bounded codec/header overhead `raw+raw/16+parts*1024+65536`; output/raw limits remain unchanged. A valid2048²noise PNG/5part control proves the earlier `raw+parts*512` allowance was too small by1279bytes with tight custom limits; real rotation succeeds with the corrected bound. Native8× sample/work/geometry budgets are unchanged; dense rotated/overlaid output can still explicitly refuse rather than allocate indefinitely.

All declared signed inputs refuse, including unused CLI sources. Unknown structures/rotation angles/JSON fields, unported features and bad geometry fail before semantic output. Existing outputs are protected. **Deletion/crop/overlay are not redaction**: unused resource data and invisible/clipped Unicode can remain recoverable. General object editing, annotations, arbitrary angles/transforms, automatic fitting and signature-preserving changes are not implemented.

## CLI and actual use

The existing strict `edit-ofd plan.json new.ofd base.ofd source2.ofd` accepts:

```json
{
  "modificationDate": "2026-10-28",
  "metadata": { "title": "Rotated and overlaid CJK" },
  "operations": [
    { "action": "rotate", "page": 1, "degrees": 90 },
    { "action": "overlay", "page": 2, "source": 2, "sourcePage": 2, "dx": 25, "dy": 10 },
    { "action": "overlay", "page": 3, "source": 2, "sourcePage": 1, "behind": true },
    { "action": "rotate", "page": 3, "degrees": 180 },
    { "action": "duplicate", "page": 2, "before": 5 },
    { "action": "insert", "source": 2, "pages": [1], "before": 6 }
  ]
}
```

CLI indices are1-based; library documentIndex remains0-based. `sourcePage` selects the original supplied reader, not an editor snapshot. `degrees` is an integer, only90/180/270; unsupported fit/opacity/angle properties are not silently accepted. The six-page example contains real licensed Chinese glyphs, distinct CFF font outlines/metrics with colliding original IDs, template text, RGBA DrawParams and RGB images, with mixed rotate/overlay/duplicate/insert operations. Output PDF remains searchable vector Forms/Unicode, not whole-page image conversion or original SFNT embedding.

The alternate OFL font is generated offline with FontTools from the already renamed licensed LayoutFont, scales x by.8 and renames family/CFF FD names while retaining Adobe/OFL notices. The final source also remeasures DeltaX from its hmtx/UPM. An initial fixture changed font bytes while leaving old advances, which correctly produced wide tracking and inferred spaces even in the original source PDF. That initial variant/report is retained; the final fixture checks exact source Unicode **including spaces**, exact default pypdf extraction for all three rotations and literal search words in composed output. This is a stronger oracle, not a product-font workaround or a changed Splash baseline.

## Independent evidence and current failure

Debian13 linux-x64 / SDK10.0.403/runtime10.0.14:

| Check | Result |
| --- | --- |
| Release standalone / separate sol suite |211/211 each; no build warnings/errors |
| Fresh publish apphost, empty PATH and clean working directory |23checks pass |
| New actual composition CLI/PDF/native/Cairo/Splash/Java and negatives |69checks pass |
| Existing editing |78checks pass |
| Existing raster/layout/merge/images/PDF/drawing/strokes |28/17/35/98/51/16/49 pass |
| Rich flow |28functional checks pass; overallfalse/exit1, original wide Splash gate unchanged |

For the main owned fixture, native90/180/270 images equal independently rotated source pixels byte-for-byte; inverse/crop-order and both TransFlag modes under nonuniform shear pass. Independently composed PDF source pages verify all six Cairo/Splash pages with the existing gray128 IoU≥.95/outside1px<.005 and meanRGB≤.5 gate; precise metrics/maxchannel differences remain recorded, not claimed as universal byte identity. Pinned Java reads exact6/4/4/4pages, literal text/fonts/images. Independent owned CJK/Latin fixtures further check source/host viewport boundaries, foreground scene order above/below, font-ID/DrawParam collisions, exact Unicode and world text origins. Original stroked Path/Text clipping samples rotate640×480→480×640 with native zero channel differences. Separate design/math probes cover10,000world transforms and20,000clip-flag cases including singular matrices; these math probes are distinguished from product runtime tests.

An additional composed CJK/TTF source has a retained **non-byte-exact native diagnostic**:90/180turns differ in3pixels/9channels, max13, meanRGB.0001528;270is exact. Independent225font control points agree within1.42e−14mm and16clip control points exactly; font bytes/TextCode strings and four boxes are unchanged as specified. PDF text-world origins differ at most1.42e−14mm and Cairo/Splash source-rotation maskIoU is1. The extra gray128mask is dominated by colored background and cannot replace the false byte-exact diagnostic. Independent font/curve/alpha-free4×4rectangle controls using binary-exact coordinates reproduce a non-rotation-invariant8×point-sample boundary tie (2pixels/max32), while off-boundary controls are byte-exact. The existing lower-inclusive/upper-exclusive scan convention can change which samples own an edge after rotation. Composition coordinates and old raster budgets/gates were not changed to compensate. This does not establish arbitrary native byte-for-byte rotation invariance; the failed exact diagnostic remains false alongside the independently evaluated original mask gate.

New96authored triangle controls use24seeded geometries×four colors, including alpha191. Exact subpixel-cell polygon intersection explains the previous center-sample triangle counterexamples: selected Splash pixels fit the observed response `round(255−(255−color)·alpha·(n/16)^1.5)` within1channel, with n counting4×4cells having positive intersection area. This explains the selected straight-edge family, not every curve/path/internal rasterizer rule. Old center-count failures and rectangle fastpath controls remain preserved. Original wide-rich Splash remainsfalse; PDF color/geometry and FreeType references are unchanged.

The first actual composition run failed5tests because canonical resource paths lacked their leading package-root slash and became `Doc_0/Doc_0/...`. The implementation was fixed, the initial205/210report retained, and resource-role versus misleading `.xml` binary extensions has a separate regression. Reviewer fixture ordering assumptions/failures are retained separately from product findings. No unresolved production finding is hidden as a passing placeholder.

## Attachments, recovery and remaining dependencies

The requested existing six-page increment12 `edited.pdf` and `edited.ofd` were offered to Library in order through the current required prepared-upload helper. File transfer failed at the initial connection/tool-list step with a network error, before preparation/finalization. **No library_file_id was returned or confirmed.** No direct fallback, alternate service, guessed download URL or credential was used. Validated originals remain under `artifacts/samples/increment-12`; the failure state is retained in verification.

Current small owned/OFL samples, plans, six-page OFD/PDF, native/Cairo/Splash PNGs, independent reference PDF and straight-edge controls are persisted under `artifacts/samples/increment-13`, with licenses and hashes. All314older archive entries remain unchanged. Complete source-history bundle/sample ZIP/recovery tar are refreshed after committing; the outer recovery receipt identifies the exact commit, archive hashes and fresh clone/build/real output checks. Recovery integrity is not a rich visual pass certificate.

Next dependencies remain arbitrary object/annotation edit and full Java mixing semantics, richer layout/font/color/ICC/clip support, signature/ASN.1/certificate/GM verification and remaining converter/archive APIs from the complete inventory. Windows/macOS, GUI selection/copy, PDF/UA/screenreaders, complex shaping, full visual/OFD/PDF parity and signing are unverified. The user subsequently confirmed the private repository `729827930/OFDRW.NET`; its exact repository ID1436840184/privacy/push permission and empty ref set were verified. Complete source history was uploaded through ordinary authenticated Git without force, then freshly cloned/fscked and checked against the local commit/tree/README/source/tests/MIT/OFL notices. README records the delivery repository. No deployment/NuGet, personal login/browser, credential extraction/creation or unrelated business/database access occurred.
