# Increment14: bounded world-object editing and exact native tie diagnosis

Continues `f22345c1d0361561052285d9777186916fa022e1` in the same independent project. Full pure .NET migration remains the goal, pinned to MIT upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. Runtime remains12projects/BCL only. Existing Partial mappings are extended; **79 Partial / 491 Pending / 0 Complete**, seven Partial/seven Pending modules. No test count is treated as API completeness.

**Both retained visual diagnostics remain unaccepted:** extra composed TTF native90/180rotation differs in3pixels/max13, and wide-rich Splash1x is `.9430892125931396 < .95`. Original input files, reference pixels, thresholds, transparency, raster source and budgets are unchanged. This increment establishes the exact first cause and ships real bounded object editing; it does not falsely report either renderer issue fixed.

## World affine editing that preserves clipping

`OfdEditor.TransformObject(currentPage, originalHostObjectId, worldTransform)` moves one original direct host TextObject, PathObject or ImageObject in current page-world millimetres. It supports bounded nonsingular translation, scaling, reflection and shear/general affine matrices. Input raw object IDs select that page's direct objects, including objects inside supported PageBlocks. Templates and ambiguous mixed source pieces require materializing/reopening the current result and inspecting its fresh direct IDs first. There is no silent selection of every matching template/source occurrence.

Object operations compose with subsequent/preceding quarter-turn page rotation, cropping, page movement and duplication. Each edit stores an immutable total source-world→current-world matrix by original raw host ordinal. Import rebinding changes IDs, so the composition stage maps new host IDs back to raw ordinals before traversing sorted scene layers; template layers do not receive host edits. A later page turn updates page transforms, source viewports and edited object totals. Original source readers/files remain caller-owned and unchanged.

`CT_GraphicUnit.java` under pinned `ofdrw-core/.../pageDescription` defines Boundary in the current container space and clips drawing outside it; CTM transforms the contained graphics. Pinned layout `element/canvas/DrawContext.java` lines503–579 provides scale/rotate/translate/transform/setTransform for canvas state. The new managed API is a bounded **world edit**, not a claim of complete Java canvas/edit API parity. It transforms content, original Boundary and existing clips together while retaining page/source viewports and print hints.

For non-axis-aligned W, the new Boundary is only the enclosing rectangle. A separate filled quadrilateral Clip preserves the exact transformed original rectangle, preventing content from leaking into the envelope's corners. Existing clip Areas normalize with the same original CTM/TransFlag formula used by page composition; shape CTMs, stroke pens, resource scopes, Unicode, glyph mapping, alpha and layer DrawParam bindings remain. Source physical/Application clipping stays fixed during an object edit. Source template objects, unknown structures, singular/oversized transforms and unsigned-edit signature policy reject explicitly.

Matrix linear coefficients are bounded at1000, translations at1,000,000mm, determinant magnitude at least1e−12, transformed extents at1e9. Combined work/operation, component/object/layer/node/clip/part/byte limits remain. Repeated page turns charge stored object overrides as well as pieces. Generated objects, layers and pages receive fresh globally unique IDs and a new content/metadata DocID. General text replacement, annotation edit, arbitrary source-container semantics and cryptographic signature preservation remain pending. Crop/delete/transform are not redaction; clipped/invisible data can remain recoverable.

## Inspect and edit actual input IDs

```sh
Ofdrw.Cli inspect-objects source.ofd 1
Ofdrw.Cli edit-ofd object-plan.json new.ofd source.ofd
Ofdrw.Cli convert-pdf new.ofd new.pdf
```

```json
{
  "modificationDate": "2026-10-28",
  "operations": [
    { "action": "transform-object", "page": 1, "object": 9,
      "matrix": [1, 0.2, 0.35, 1, 3, -1] }
  ]
}
```

The example ID must come from that input's inspection; it is not a universal ID. The matrix maps `x′=a·x+c·y+e`, `y′=b·x+d·y+f`. CLI page/document numbers are1-based; library documentIndex is0-based. Inspection identifies its direct-host scope and excludes templates. Its output is capped at4,096objects/2MiB UTF8 JSON, emitted only after complete validation. It returns numeric IDs/bounds/CTM/resource references, not raw XML or text content. Unknown/duplicate/irrelevant JSON fields, invalid matrices/IDs, unsupported kinds and protected output paths return handled1/no partial semantic output.

The independent reviewer found a real initial inspector allocation/output weakness:64foreign elements sharing a32778-character namespace yielded2,107,443stdout bytes from a34,768byte page. Known-kind exact-QName validation now precedes expanded-name access; font/resource fields are typed numeric values and JSON bytes are capped before printing. Core text projection also filters exact XNames before accessing Kind, avoiding repeated namespace expansion without aliasing foreign nodes. The small original reproducer is retained; neither the theoretical huge case nor a service was exercised. New allocation and CLI rejection regressions verify the fix.

## Image alpha with a soft clip

A second independent production finding was an opaque PNG with Alpha128 under a non-axis reflected Boundary soft mask. The PDF retained ca=.50196 and its clip mask, but Cairo rendered its entire interior opaque (maximum channel error127), while native and Splash matched the exact translucent colors. The original failed OFD/PDF/PNGs remain unchanged. An equivalent PDF control changed only the image XObject to an isolated DeviceRGB transparency Form; Cairo and Splash then agreed. A plain pypdf reserialization control retained the failure, excluding numeric rewriting as the explanation.

The exporter now uses that isolated group for image occurrences with both an object clip and constant alpha below255, including opaque PNG/JPEG. Already isolated RGBA images keep their existing group. An additional group cache shares the same validated decoded/raw image across clipped/ordinary/alpha uses; pixels are not decoded again for each style. Declared image codec allowlists and actual PNG/JPEG matching are checked on cache hits as well as the first use, so a second descriptor cannot bypass validation by sharing the same binary path. Geometry, color, masks, reference images and gates are unchanged. The main published reflection control independently checks exact expected half-transparent red/green interiors in native/Cairo/Splash; the separate reviewer replays its original failure and shared-resource usage (18,368analytic interior pixels, all3renderers max0, plus codec-declaration failures). The new analytic interoperability case uses PNG; this report does not claim every JPEG/transparency combination has been tested. This bounded interoperability fix is distinct from both retained raster failures below.

## Exact TTF cause and rejected sampling proposal

The actual embedded Liberation `i` dot has bottom font y=1312. At size4/upm2048 its world bottom is `52−1312/512=49.4375`, landing at8×device y=777.5. Existing Scan excludes the upper interval endpoint (the shape's bottom); after90rotation the same edge is a lower x endpoint1622.5 and is included. Its2/8/5horizontal sub-samples across3pixels, composited over RGB(105,30,95) and averaged over64samples, predict **every one of the9observed channel differences**, including max13. Coordinates are binary-exact. Four algebraic Device groupings and six equivalent CTM/text/size groupings remain byte-identical to the old rotated image and do not remove the residual. A composer/position perturbation would conceal the sampling rule rather than fix it.

A proposed explicit four-phase average was investigated and **not shipped**. Even a constant binary epsilon gives a45-degree triangle counterexample: two phase points remain on the edge, and the same half-open rule yields1/4versus3/4coverage under a quarter-turn (gray254versus252; true triangle area gives253). It would move the tie instead of providing general rotational invariance. The selected actual scene's four-pass cost estimate fits only narrowly under existing work caps, but this is not correctness or an implemented feature. A proper rotation-invariant boundary/integral coverage design remains future work. No raster coordinate/color/default policy, old threshold or resource budget was changed to manufacture a pass.

The separate Splash straight-edge coverage/composition diagnosis from increment13 remains bounded to its tested families. It does not fix the original rich-wide1x gate or establish every curve/path rule. Historical failure inputs, PNGs, controls and `false` statuses remain portable.

## Actual verification

Debian13 linux-x64 / SDK10.0.403/runtime10.0.14. Release **220/220** plus23fresh published-apphost checks pass. New `acceptance_objects.py` uses a clean working directory and empty executable PATH, real CJK/vector/image input, inspection IDs, source hashes, selective transforms and a materialize→inspect→edit workflow. Its **38checks** include independent strict PDF/ToUnicode/word search, actual native pixels, Cairo/Splash and original Java reader/ImageIO. An independent PDF operator oracle wraps entire original object blocks—including original hard rectangle clips and logical text—with the requested world matrices; it does not use the product's affine/clip builder. Native analytic interior pixels prove the sheared quadrilateral has not become a filled envelope, and reflected image colors are checked exactly.

The initial standalone218/219 failure was a test selector reading all descendant XElement.Value, which also includes clip path text. It was corrected to select TextCode contents; no product geometry was changed for that failure. The inspector boundedness issue was a separate confirmed production finding and was fixed with new regression evidence. Old accepted and failed baselines are retained separately.

Existing editing/composition and merge/images/PDF/drawing/strokes gates pass against the final reviewed release:78/69/35/98/51/16/49checks. Raster28 and automatic layout17checks passed before the narrowly scoped PDF image/cache fix, with those implementations unchanged. Independent source review, additional layer-order/clip/resource tests, current plain/rich1,200case oracles and exact result counts are retained in verification/REVIEW. Overall rich acceptance remainsfalse/exit1 even when its28functional commands pass. Windows/macOS, GUIcopy/selection, tagged PDF/UA/screenreaders, arbitrary object/content/OFD/PDF parity and signing remain unverified.

## Delivery, attachments and next dependencies

No new runtime dependency/font source is introduced; existing renamed OFL fixtures and audited test tools/notices apply. New diagnostic/source/negative-input assets are authored and licensed. Small actual object-edited OFD/PDF/PNG examples, independent reference PDF, exact tie proof/counterexample and historical receipts are persisted under `artifacts/samples/increment-14`:78manifested files plus manifest; the sample ZIP has487entries with all408older hashes retained. Complete source-history bundle/sample archive/recovery receipts are refreshed after committing; recovery integrity is distinct from the two still-failed visual diagnostics.

The authorized single Library retry used freshly fetched current helpers for the existing six-page increment12 `edited.pdf`/`edited.ofd`. It again failed at the initial connection/tool-list step with a network error before preparation. **No library_file_id was returned or confirmed.** No additional retry, direct bypass, alternate upload service or guessed URL was used; originals remain local.

After validation, this independent project can fast-forward only the verified private `729827930/OFDRW.NET` repository. Exact remote commit/tree and recovery receipts are reported with delivery. No force, deployment/NuGet, credential extraction/creation, browser/personal login, unrelated project or real database access is permitted. Remaining dependencies include full object/container/annotation editing, genuine native coverage semantics, rich font/color/ICC/clip behaviors, signature/ASN.1/certificate/GM verification, conversion/archive APIs and all outstanding inventory modules. Complete pure .NET migration remains unfinished.
