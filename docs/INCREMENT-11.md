# Increment11: real rich flow, Cairo phase fix and bounded mask optimization

Continues from `1f5c1796b7ddd4991c69667fd2dcbb767a8a6aa6`. Complete pure .NET migration remains the goal. Inventory is now **78 Partial / 492 Pending / 0 Complete**, seven Partial/seven Pending modules. The new bounded mapping is upstream `layout/engine/render/ParagraphRender.java`; no class/module is declared complete. Source stays pinned to `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, root MIT copyright/license unchanged. Twelve .NET10 projects remain BCL only.

**New rich-text visual acceptance is not fully passed.** Native/Cairo, metrics, source text/styles/fonts, real PDF/Java reading and all established gates pass. The wide styled sample's Splash1x mask IoU is **.943089**, below the unchanged.95 threshold. The new acceptance script retains `passed:false` and returns1. This is a current limitation, not a waiver or a full-compatibility claim.

## Real rich paragraphs

`FlowSpan` adds explicit optional embedded-font index, size, RGBA color and nonnegative millimetre letter spacing to one paragraph. Null values inherit paragraph defaults. Wrap decisions and punctuation constraints cross span boundaries; a style change does not force a new line. Actual font advances/ink bounds/hhea determine width, shared baseline and line height. Styles emit separate TextObjects inside the same safe line boundary. Letter spacing follows the selected pinned `Span`/`TxtGlyph.getW` convention, including after the last scalar. Java uses UTF16 chars/AWT sizing; this implementation deliberately uses Unicode scalars, hhea and conservative outline extents. Full upstream typography/API equivalence is pending.

Paragraph KeepTogether/orphan/widow planning uses the same suffix-feasibility engine as plain flow. CRLF normalizes even across spans; the CR's style owns the break and trailing empty-line metrics. Caller inputs are snapshotted. Source/span/output-object/glyph/work limits prevent unbounded output. Font fallback, complex shaping, negative letter spacing, synthesized weight/italic, underline, span integrity, floats and full line-break rules are unsupported. Callers may explicitly provide another licensed font face; no font is discovered/downloaded implicitly.

The CLI consumes bounded strict JSON and explicit caller font paths:

```sh
dotnet run --project samples/Ofdrw.Cli -c Release -- layout-rich rich.json new.ofd licensed-cjk.otf licensed-latin.ttf
```

```json
{
  "page": { "width": 70, "height": 100, "left": 8, "top": 8, "right": 8, "bottom": 8 },
  "paragraphs": [{
    "style": { "font": 1, "orphanLines": 2, "widowLines": 2 },
    "spans": [
      { "text": "中文测试", "size": 6, "color": [120, 0, 0] },
      { "text": "AV office", "font": 2, "size": 5, "letterSpacing": 0.2, "color": [0, 50, 180, 191] }
    ]
  }]
}
```

Font indices are1-based; colors require3/4 integer channels0..255, omitted alpha255. Style uses the camelCase ParagraphStyle names (`orphanLines`, not `orphans`); alignment, if provided, uses the enum numbers0=Left/1=Center/2=Right. Unknown properties/duplicate keys, malformed/oversized JSON, missing fonts/glyphs, controls/complex scripts and invalid geometry fail with handled1 and no partial output. Input is capped at1MiB, JSON depth32; font paths are CLI arguments, never hidden JSON file references. No placeholder bold/italic field is accepted.

## Cairo failure diagnosed and fixed without changing references

The increment10 Cairo1x Type3 failure was separately controlled using the same glyph/program/font/coordinates. A4×4 quarter-pixel x/y phase grid produces only **four** distinct Cairo d0-Type3 glyph crops: several different origins collapse to the same bitmap and then jump by a whole pixel. Identical outline Forms preserve **all16** phases with smoothly moving centroids. FontMatrix/unit normalization and per-glyph Tm changes do not improve d0. This is observed fractional-origin loss in that backend path, not an OFD glyph-position or decoder error; no private implementation/cache cause is assumed.

Changing d0 to uncolored d1 improves Cairo but makes Splash severely worse (IoU≈.561 even with per-glyph conservative bounds); that candidate was rejected and retained. Production instead draws each(font,glyph) as one shared **visible vector Form**, then retains the original BT/TJ/font metrics/ToUnicode text under **3Tr**, restoring0Tr afterward. Forms precede hidden text, preserving original pypdf and Poppler text byte order. Visible glyphs inherit the original object transform/color/alpha/clip. Empty glyphs retain Unicode/advance but have no empty Form. Original embedding/subsetting permissions and notices still apply. This is searchable vector output, **not** full-page bitmap output or original SFNT binary embedding.

All original eight OFDs and FreeType reference pixels remain unchanged. Their Cairo1x gate now passes **IoU.97534–.98650**, zero outside1px; old native **.965427–.976086** and Splash gates remain passing. The newer plain policy pages also pass Cairo1x.97401/.97303. Thresholds stay gray<128, IoU≥.95, outside1px<.005; no darkening, reference replacement or phase offset was introduced. Type3 metrics/Unicode remain in PDFs, while visible painting uses Forms; original low-resolution failure reports/PNGs remain in historical archives.

## Native clipping optimization within the same limits

Mask construction charges each actual uint OR operation. Painting inspects mask words and visits covered runs; empty sample regions no longer perform World/inverse-image/Blend operations. Shared masks, global8x sample phase, curve tolerance and64-sample box average are unchanged. Geometry/clip compilation still validates unsupported input even off-tile. Limits remain **64Mi work / 200,000 points / 2M intersections / 1M output pixels**,48MiB reusable RGB sample storage plus at most4MiB lazy mask buffers.

All four selected640×480 scene pages are byte-identical to independent increment10 and persistent source PNGs. The exact formerly refused stroked CJK/office mask now completes800×600 within those caps. Independent known-color half-coverage comparison gives IoU.97305, outside1px0, RGB mean error.93683. Full-coverage work and tiny-dash geometry negatives still reject without output. Hairline/dotted/degenerate native strokes, ordinary TextObject stroke, nested/Boundary clip shapes, unsupported ICC/gradients/fonts remain explicit errors. This optimization does not promise every1M-pixel page can render.

Basic color handling also bounds channel tokenization to4 before allocation, preserves unknown color structures for explicit Unsupported resolution, rejects unknown ColorSpace/palette structure and caps palette entries65536. Supported RGB/alpha inheritance is tested; approximate CMYK still requires opt-in, vector ICC/gradients/general color parity are pending.

## Actual verification, including the new failure

Debian13 linux-x64, SDK10.0.403/runtime10.0.14:

| Check | Observed result |
| --- | --- |
| Release standalone / same-sol independent suite | **189/189** each, no build warnings/errors |
| Fresh published apphost, empty PATH/fresh working directory | **23** checks pass |
| Existing raster/layout/merge/images/PDF/drawing/strokes | **28/17/35/98/51/16/49** pass |
| Plain randomized pagination retained; cross-span rich equivalent | **1,200/1,200** each agree with separate exhaustive oracle |
| Rich measured flow, actual output/Java/strict CLI | **28** functional/tool commands pass; overall visual result remains **false/exit1** |

Owned real CJK/Latin prose at widths70/120 automatically becomes **6/4pages,64/32lines**,728 source scalars. FontTools checks both embedded original font hashes (Noto derivative and Liberation), every source style/advance and shared baseline/body containment. Independently parsed PDF origins differ at most1.43e-14mm. Original Java reads exact emitted source/font resources/page counts, including a real10-page merged document. No Java page-rendering/product-runtime claim is made.

Against unchanged independently drawn per-scalar FreeType8× references:

| First page | Native | Cairo1x PDF | Splash1x PDF |
| --- | ---: | ---: | ---: |
| Rich narrow | .967305 | .973544 | .954677 |
| Rich wide | .964754 | .970532 | **.943089 FAIL** |

All have zero differences beyond1px. Wide Splash8×→Lanczos is.974031; flatness0.1/0.01 controls do not improve1x. Independent per-style regions show smaller green and translucent Latin most affected; observed edge levels have a discrete/nonlinear coverage signature. This supports a resolution-dependent renderer limitation, not changing the accepted1x gate. No internal algorithm cause or all-backend fix is asserted. The failure input/PDF/PNG/FreeType reference and exact `passed:false` remain preserved. Rich text is therefore usable in the explicitly checked range, with **all-renderer low-resolution visual acceptance still pending**.

[Main rich result](verification/increment-11-rich-acceptance.json), [JUnit](verification/increment-11-tests.xml), [independent review](REVIEW.md). Early driver errors used an unknown JSON alias and assumed a fixed resource path; both were fixed in the driver using strict names and actual document resource locations. A reviewer dimension assumption was corrected to original retained dimensions; reference images were not resized/replaced. Rejected d1 and initial rich visual failures remain evidence, not hidden successes.

## Reproduce, samples and next dependencies

After `scripts/acceptance.py --dotnet /path/to/dotnet --work-dir /fresh/base`, run:

```sh
python3 scripts/acceptance_rich.py --published /fresh/base/published --dotnet-root /path/to/dotnet-directory --test-assets /fresh/base/assets --ttf /path/to/audited/LiberationSans-Regular.ttf --java-classpath /path/to/isolated-classpath.txt --retained-dir /path/to/original-eight-references --work-dir /fresh/rich
# Current expected exit is1 because wide Splash1x still fails; inspect acceptance.json.
python3 scripts/preserve_rich_samples.py --work-dir /fresh/rich
```

No test tool/font was newly installed; existing audited OFL assets and tool notices apply. Persistent examples are `artifacts/samples/increment-11/rich-narrow.json/.ofd/.pdf`, `rich-wide-*` native/FreeType/Cairo/**failed Splash** PNGs,10page `merged-rich.pdf`, optimized-mask PDF/PNG, original-eight new Cairo renders and fractional-origin/rejected-candidate diagnostics. The manifest labels actual acceptance false. All previous **200** archive entries remain unchanged;47new files plus manifest yield248entries. Complete source-history bundle/sample ZIP/combined recovery tar and post-commit clone/fsck/hash/rebuild/render/reflow receipts remain under `artifacts/`.

Next dependency work should advance general unsigned editing/page operations and further rich typography/font/color/API coverage, then signature models/algorithms/verification dependencies against the full inventory. Signing remains unavailable and signed editing inputs are refused. Avoid treating repeated demo adjustments as completion of other modules. Windows/macOS, complex shaping, full visuals/schema/ICC/PDF import, generalized editing/merge and signing/crypto/archive interoperability remain unverified. No verified new GitHub remote was supplied, so no push; no NuGet publication/deployment/browser/login/secret/business-service access occurred.
