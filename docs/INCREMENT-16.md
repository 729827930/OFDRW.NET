# Increment16: measured text replacement and tracked public samples

Continues18c199a in the same pure .NET project, with unchanged MIT upstream pin cfff87a210109080fbdf2bdf4025da5c3a70d3a3. This adds a real bounded content-editing chain. Complete library migration, paragraph/annotation editing, complex shaping and signing remain unfinished.

## Supported replacement contract

`OfdEditor.ReplaceText(currentPage, originalHostObjectId, text)` and CLI `replace-text` select an original direct host TextObject, including supported nested blocks. Selection shares the immutable ordinal model of affine/appearance edits. Templates and mixed pieces require Build/reopen/inspect; signed input rejects. One original TextCode must have explicit X/Y, no DeltaY, CGTransform, explicit Clips, stroked text or disabled Fill. Unknown text properties reject. Font/size/HScale/baseline/style/source CTM and other objects stay unchanged.

The operation deliberately replaces old spacing with scalar cmap/hmtx advances. Pinned `ofdrw-core/.../text/TextCode.java`41–44 changes content only;69–149 documents inherited optional positions;152–209 says absent DeltaX means zero displacement, not automatic metrics. The managed editing facade is an adaptation: old DeltaX is replaced, and empty/one-scalar text removes DeltaX. It does not preserve manual tracking, shape ligatures or reflow a paragraph. Color/visibility edits remain separate.

An embedded standalone SFNT font with allowed outline-embedding flags is required. Actual font cmap must map every new scalar; name-only/system fallback, missing glyphs, unsupported font appearance formats, controls, marks, BiDi and other complex scripts reject. Supported characters use the existing Flow Latin/Han/punctuation subset; no normalization, GSUB/kern, shaping/fallback or script-composition promise is made. Invalid UTF16 rejects rather than becoming a replacement character. Supplementary Han counts as one scalar for advances. Empty text keeps one empty TextCode; clearing is not redaction.

Unhinted hmtx-origin outlines use size/UPM, y flip and HScale exactly once, then the original source CTM. Every conservative curve control point plus both baseline advance endpoints must fit the original hard Boundary. Their source-world hull must fit current physical/Application and source viewports. Conservative hulls can reject an otherwise fitting curve. There is no automatic wrap/shrink or silent clipping. Pending replacement hulls are revalidated before subsequent crop, rotation, affine/overlay edits and again at Build, including bounded total validation work. Other object layout/occlusion and paragraph reflow are not reconstructed.

Replacement snapshots and hulls are immutable; copies diverge without altering their source. Font caches key by reader plus canonical package part, not resource ID or filename alone. New font entries/semantic patches commit only after validation and work charging; an existing SfntFont's internal lazy decoder can warm on a failed call without changing document semantics. Defaults are4096UTF16 units,32fonts/64MiB raw font data; configured character/font limits are capped at16384/128/256MiB. The normal cumulative operation/work and a200,000control-point cap remain. Output parts/nodes/bytes/resources follow existing merge limits.

```json
{"operations":[{"action":"replace-text","page":1,"object":8,"text":"测试中文"}]}
```

ID8 is specific to the owned sample; inspect other inputs first. See [runnable sample and commands](../samples/documents/text-edit/README.md).

## Boundary defect found and fixed

The first replacement allowlist inherited an overly broad FF00–FFEF range. With actual audited LayoutFont glyphs, four halfwidth Kana/Hangul inputs were accepted even though this API promises a narrower script subset. Independent original plans/accepted OFDs are retained. The range now matches Flow's FF01–FF60/FFE0–FFE6 selection and excludes controls. The same defect was actually reproduced through the pre-existing `font-probe --shape` entry point and fixed there too. Final replacement and shaping negatives reject with handled errors. No glyph, metric, shaping math, reference image, coordinate or raster budget was adjusted.

## Actual validation

Debian13 linux-x64, SDK10.0.403/runtime10.0.14:234/234 and23clean published-apphost checks pass. The33-step text flow independently checks literal ToUnicode, both pages' baseline origins, scalar hmtx/HScale spacing, unchanged original font/image bytes, unique IDs, real Java reader/font/ImageIO and actual native/Cairo/Splash rendering. The new CJK FreeType reference passes unchanged gray128/IoU≥.95/outside1px<.005 gates: native.99298, Cairo.98831, Splash.96041, outside0. This is a new fixture, not a fix or replacement of the old wide-rich reference.

Independent source-CTM/HScale/negative-determinant/page-turn geometry matches96FontTools points within1.42e−14mm. A separately generated rawXML/FontTools reference has byte-identical native/Cairo/Splash pixels. Two readers sharing a font-part filename with genuinely different licensed hmtx programs use distinct cache entries. Empty text, exact Unicode/spacing,14API/cache/work/byte/character/viewport refusals and final script negatives are checked. Test harness selector setup mistakes are retained separately from product defects.

The extra native TTF rotation remains3pixels/max13different; original wide-rich Splash1x IoU.9430892125931396<.95 remainsfalse. No reference/threshold/alpha policy is relaxed. Windows/macOS, GUI copy/selection, tagged accessibility/PDFUA, full font/color/content/OFD/PDF/signature parity remain unverified. Existing edit/composition/object/appearance regressions and current richfalse are recorded separately.

## Concrete project delivery

The tracked group under `samples/documents/text-edit` contains owned source/edited OFD, actual two-page PDF, one independently rendered preview, edit plan, full font notice, manifest and runnable README. At preparation it totals249,847bytes; no extra raw font, cache or large recovery archive is committed. Necessary OFD font programs are unchanged renamed OFL assets; PDF uses visible glyphForms plus hidden Unicode, not original SFNT embedding or PDFUA.

README commands were executed literally against these source/plan files and produced byte-identical OFD/PDF. The first driver omitted the container's writable XDG SDK environment and failed in NuGet-Migrations before application execution; using the already configured SDK environment resolved it without changing command text. The setup failure is recorded. Actual Git tracking and post-push SHA/tree/file hashes are verified after committing; no upload is preclaimed by the independent review.

No Library retry, external service, Release/NuGet publication, deployment, credentials or unrelated project access occurs. Only the verified private729827930/OFDRW.NET remote is allowed, without force. Local sample/recovery manifests retain all historical assets and failed diagnostics. Next dependencies include multi-run/paragraph/annotation edits, full font/script/color/graphics behavior, cryptography/signature verification and remaining modules; specific Partial coverage is not whole-library completion.
