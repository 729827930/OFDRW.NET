# Increment12: unsigned page editing and verified PDF text order

Continues the same independent project from `a0343630b6e56a95db5347fa6fcfa90370bff9c8`; the uncommitted editor/text changes survived the environment restart and were retained. `/tmp` did not survive, so tests and diagnostics were reconstructed under `artifacts/local-increment-12`. Upstream stays fixed at `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, with the original MIT copyright/license. Twelve .NET10 projects use only the BCL at runtime. Inventory is **79 Partial / 491 Pending / 0 Complete**, seven Partial/seven Pending modules. Full pure .NET migration remains the goal.

**The original wide-rich Splash1x visual acceptance still fails:** gray<128 IoU **.9430892125931396**, required≥.95; outside1px0. Its unchanged acceptance returns1 and preserves `passed:false`. This increment gives reproducible controls and fixes a separate real copy/extraction bug; neither is a waiver of the failed visual gate.

## Actual unsigned editing

`OfdEditor` consumes caller-owned readers and stages a new single-document OFD through the existing scope-aware merger. It implements snapshot batch deletion, final-position movement, full permutations, duplication, ordered source-page insertion (including repeated pages), contained physical viewport cropping and selected metadata updates. Page numbers are1-based; library document indices are0-based. Bounds/duplicate/delete-all failures reject atomically. Readers and source files remain unchanged and must remain open until Build/Write finishes.

Fonts/images/templates, effective page areas, page resource overlays, DrawParam references and object IDs are rebound through the previously tested merge path. Contained crops retain original world coordinates and intersect all resolved Application/Content/Bleed boxes. Empty intersections explicitly reject; application-only/template-inherited page areas materialize first. Cropping cannot expand a previously reduced viewport. This is not rotation, overlay or arbitrary object editing.

Supported Title/Author/Creator/CreatorVersion/CreationDate fields are retained or explicitly replaced/cleared. ModDate is fixed when the editor is constructed, defaulting to the UTC calendar day; callers may specify a date for reproducibility. A domain-separated SHA256 digest of emitted content and supported metadata supplies a new deterministic DocID. ModDate uses the same explicit compatible/strict calendar parsing as CreationDate, retains a noncanonical lexical value on read and serializes canonically. PDF dates preserve source date-only precision (`D:yyyyMMdd`) without inventing a time/zone.

Pinned upstream `ofdrw-tool/.../merge/OFDPageDeleter.java` uses0-based deletion, collects indices before mutation, ignores invalid indices/duplicate effects, updates ModDate with local date and repacks. The managed strict1-based validation, delete-all refusal, UTC/explicit date policy, regenerated identity and richer page operations are deliberate differences/extensions. No class is declared Complete from them.

**Crop/deletion are not redaction or sanitization.** Referenced resource catalogs can retain unused image/font binaries. Cropped or alpha-zero text can remain searchable/copyable; unsupported semantic structures are refused, rather than silently claiming they are preserved. All declared signed source files are refused, including a CLI source supplied but unused by the plan. No cryptographic validity is preserved or implied.

The CLI accepts only explicit file arguments, not paths hidden in JSON:

```sh
Ofdrw.Cli edit-ofd plan.json new.ofd base.ofd insert-source.ofd
```

```json
{
  "document": 1,
  "modificationDate": "2026-10-27",
  "metadata": { "title": "Edited CJK", "author": null },
  "operations": [
    { "action": "remove", "pages": [2] },
    { "action": "move", "page": 3, "to": 1 },
    { "action": "duplicate", "page": 2, "before": 4 },
    { "action": "insert", "source": 2, "document": 1, "pages": [2, 1], "before": 3 },
    { "action": "crop", "page": 2, "box": [30, 40, 80, 50] }
  ]
}
```

This exact owned fixture has four base pages and two inserted pages, a nonzero page origin, real licensed Chinese glyphs, template headers and RGB images. The result contains six pages in order `中文D / 中文A(crop) / 测试B / 测试A / 中文C / 中文A`. `move.to` means the final position; `before` may be PageCount+1. CLI source/document/page indices are1-based; omitted insertion pages selects all original source pages. Metadata null explicitly clears a field. `reorder` requires a full permutation. Unknown/duplicate/irrelevant properties, unsupported operations and malformed numeric/date values fail with handled exit1 and no partial output. Existing files are protected.

Limits remain explicit:16 CLI sources,128MiB aggregate compressed input,1MiB UTF8 JSON/depth32,10,000operations,1,000,000charged operation work,32,768metadata characters,1,000output pages and unchanged merge/resource/part/node/byte caps. Adjacent selections share a merge group; alternating readers/documents remain subject to the unchanged128group limit. There is no unlimited fallback.

## PDF copy/search bug fixed

Increment11 interleaved each TextObject's visible glyph Forms with its invisible text. Decoded ToUnicode characters were correct, but pypdf's default extraction inserted spurious newlines between inline rich spans. Comparing only whitespace-stripped text missed this usability defect. The old claim of universally preserved extraction whitespace was too broad.

The exporter now paints all visible graphics in original z-order and then emits one page-level logical text queue. Each queued object retains its exact Boundary/clip/CTM/color/alpha and original font/Tm/TJ/Unicode operations under3Tr. It does not repeat text in the visible Forms. Combined visible/text content remains within the same16MiB page limit and work budget. Visible pixels in Cairo and Splash remain byte-identical to the historical increment11 PDF for the retained rich case; raw/layout/bbox Poppler extraction is also unchanged. Default pypdf rich extraction, including actual spaces/newlines, now exactly matches a separately reconstructed legacy d0 control.

Independent probes include source/template order, multiple DocBodies, ffi/Unicode clusters, alpha/CTM/clip objects,728rich source scalars and260codes spanning font shards. Text coordinates and no-duplicate Unicode/Form behavior are checked independently. Source order and geometry-based layout extraction can differ (for example a template versus host text); no universal geometric reading order is asserted. PDF remains untagged: PDF/UA, GUI selection, screen-reader/accessibility acceptance and original binary font embedding are unverified.

## Reproducible Splash cause, gate remains false

Forty authored generic straight-edge polygon controls, four colors including alpha191, contain no font, curve, Type3 or glyph cache code. Away from sample-grid ties, Splash observed edge levels agree within one channel unit with discrete4×4 coverage followed by the measured power1.5/composition response. Cairo agrees within one with linear exact area; Splash differs from that linear control by up to32. This demonstrates a backend coverage/composition contributor independent of glyph positioning.

This is a bounded observation, not a claim to have reverse engineered the entire rasterizer: direct tiny rectangle fastpaths behave differently and a triangle model counterexample has maxerror79. These countercontrols are preserved. No PDF darkening, shifted outlines, changed thresholds or replaced references are used to compensate one backend. The original wide-rich failure remains unresolved; native/Cairo pass in the measured subset.

## Verification and remaining work

Debian13 linux-x64, SDK10.0.403/runtime10.0.14: Release build has no warnings/errors; **202/202** standalone tests and **23** clean published-apphost checks pass. Existing raster/layout/merge/images/PDF/drawing/strokes gates pass **28/17/35/98/51/16/49**. Rich acceptance has28functional/tool checks passing and overall `passed:false`/exit1 from the same wide Splash failure. Original eight FreeType inputs/reference pixels are unchanged and all Cairo1x gates pass; original native pixels and the800×600bounded mask match persistent historical pixels exactly. Plain and rich pagination each agree with separate exhaustive oracles in1,200cases. Independent page editing also agrees with a separate200×20operation list model.

`scripts/acceptance_edit.py` exercises the actual six-page workflow, multi-document source selection, ordered resources/templates, metadata identity/dates, untouched inputs, native source-window crop and independent Cairo/Splash/PDF/Java checks. It also tests malformed JSON/ZIP/XML, resource traversal, unsupported actions/signatures, invalid page plans and protected outputs. The first driver assumed absolute resource BaseLoc was relative and later selected the wrong historical reference directory; these driver failures are preserved and corrected using the actual absolute location/original retained files. All native source windows are byte-identical, as are both PDF renderers for uncropped pages. The cropped Splash comparison has maxchannel150 in381pixels but IoU.994258, outside1px0 and meanRGBerror.069845. Its initial maxchannel≤1 expectation failed and is retained. Independent full-precision raw-PDF controls change only global translation by−1e−12point: all381differences disappear and the entire cropped window becomes byte-identical. This isolates a numerical sampling-phase/image-seam threshold, not an editor resource/geometry error. Final crop acceptance uses the established gray128/IoU≥.95/outside1px<.005 gate plus meanRGB≤.5, while recording byteIdentical:false and max150. Production geometry is not biased; this diagnosis does not change the separate failed rich-wide reference or gate.

Only previously audited test tools/public SHA-pinned Java artifacts and the original OFL Noto source were restored after `/tmp` loss. Java267source files are an isolated reference reader/ImageIO harness, not a product runtime or full Java renderer/build. No unverified upstream font was imported. Persistent samples and complete source/sample recovery are under `artifacts/`; recovery integrity is distinct from visual acceptance. See [VALIDATION](VALIDATION.md), [REVIEW](REVIEW.md), and the increment12 verification reports for exact results.

Next work: unsupported rotation/overlay/object editing and document structures; remaining rich typography, general color/ICC/font/clip behaviors; signature/ASN.1/certificate/GM dependencies and verification; then remaining converter/archive/module APIs against the complete inventory. Windows/macOS, complex shaping, arbitrary OFD/PDF visual fidelity, PDF import, tagged accessibility, signing and full upstream parity remain unverified. No verified new GitHub remote exists, so upload is pending and no push occurred. No NuGet/deployment, business repository/database, browser/login or credential access occurred.
