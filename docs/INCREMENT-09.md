# Increment09: resolve native small-text undersampling and draw filled arcs

Continues from `c423c32855fa0e4b5eed581b408e77581bc67b37`. The complete pure .NET port remains the goal; this is a bounded increment, **77 Partial / 493 Pending / 0 Complete**,7 Partial/7 Pending modules. Upstream stays pinned to `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` (Maven2.5.0), with its exact MIT copyright/license preserved. Twelve .NET10 projects use BCL only. No new runtime dependency or font asset is introduced.

## The original failure is fixed at the original gate

The increment08 dense Chinese/Latin native PNG diagnostic failed at **IoU0.94398–0.96564** against its8× FreeType reference. Its original `passed:false` reports, OFD and representative PNGs remain unchanged in [historical evidence](verification/increment-08-independent-eightfold-pixels-report.json) and `artifacts/samples/increment-08/diagnostics/`. The threshold remains **maskIoU≥0.95** and differences beyond1px **<0.005**. Thresholds, gray<128 masks, input content, font, line placements and old reference pixels were not adjusted.

Cause isolation separates geometry, position, flattening, sampling and filtering:

- Independent FontTools matches40 used glyphs/984 outline commands with **zero font-unit error**. Existing hmtx/baselines and separately parsed PDF origins match; best integer registration is(0,0) on all eight pages. There is no evidence of a glyph-decoder/global-placement error in these cases.
- Old mask errors are predominantly missing ink: narrow page1 has35 extra/1314 missing pixels. Most missing pixels have exactly native gray128, despite similar total grayscale ink mass.
- The all-straight glyph **中** isolates coverage from Bézier flattening. Independent polygon/pixel area clipping finds all71 missing pixels in one placement have actual coverage **0.55–0.64**, but old4× point samples quantize them to0.5. This is actual undersampling, not merely a decision about rounding exact half coverage.
- Controlled scratch experiments on all eight unchanged pages:4×/.15-internal-pixel flattening+BOX minimumIoU **0.943981**;4×/.015+BOX **0.944019**;4×/.15+Lanczos **0.949748**;4×/.015+Lanczos **0.950481**;8×/.15+BOX **0.965548**;8×/.15+Lanczos **0.973724**. [Experiment parameters/results/hashes](verification/increment-09-sampling-experiments.json). Pillow's separable BOX rounding differs slightly from the final direct64-sample sum; final apphost results below are authoritative.

Product rendering now uses **8× point coverage with the same unbiased box average**. It does not adjust gray128, add a threshold-dependent darkening rule or apply Lanczos ringing. Curve flatness remains0.15 internal pixels (now0.01875 output pixels). On the exact original eight reference images, the actual tiled native apphost gives **IoU0.965427–0.976086**, **zero differences beyond1px**. Both regenerated OFD archives are byte-identical to the original failure inputs; all eight regenerated FreeType images are pixel-identical to the retained oracle, with hashes in the [28-check raster acceptance](verification/increment-09-raster-acceptance.json). Independent sol repeats the gate directly against the old PNGs.

## Bounded rendering and the next real feature

One reusable high-resolution RGB tile holds at most262144 output pixels: **48MiB sample storage**, plus at most3MiB returned RGB. Recursive splitting of the longest side handles odd and extreme aspect ratios. All tiles use the **original full-page transform and sample phase**, subtracting integer tile origins afterward. Fonts, outlines, decoded images, font/image bytes, work, flattened segments and scan intersections are shared across the entire page. Logical4096-layer/object limits are checked once; repeated tile geometry and all actual sample work still consume the common budget. Off-tile objects are validated rather than silently skipped. Glyph scan rows are allocated/charged only within their clamped vertical bounds; non-finite or magnitude>1e12 device coordinates reject before arithmetic/flattening.

The existing **1M output-pixel /64Mi charged-work /200000 flattened-segment /2M-intersection** limits remain. Higher sampling and repeated tile geometry can exhaust work on a page that formerly fit4×. A dense1M-page full fill can reject; 1M is a dimensions ceiling, not a guarantee for every content. This tradeoff is explicit, tested with a513×513 four-fill page that only exceeds the budget in aggregate across tiles, and produces no PNG. Fixed-size output averaging is additionally bounded by1M×64 RGB samples;48MiB is a sample-buffer bound, not a whole-process RAM claim.

Native previews also now draw **filled OFD endpoint arcs**, using the existing original bounded endpoint→cubic conversion (≤45° per segment), then the normal affine/clip/winding/alpha pipeline. Native arcs were previously rejected; PDF already supported this bounded geometry. Zero radius becomes a line, equal endpoints are degenerate, even-odd holes and rotated ellipses work. Stroke and complex clip support remain explicitly unsupported in native previews. The pinned deprecated Java `ImageMaker` delegates to `AWTMaker`; its `buildPath` caseA does nothing. This implementation renders arcs deliberately and is not claimed bitwise equivalent to that Java renderer or its newer Canvas backend.

An independent analytic oracle samples ellipse equations directly, including a35° rotated ellipse and an even-odd hole, without calling our cubic conversion. Native vs analytic maskIoU **0.999902**, mean absolute gray error **0.005867/255**, maximum11/255; these are finite approximations, not identical pixels. Poppler-rendered PDF vs analytic IoU **0.999373**, zero differences beyond1px in both cases. The source still rejects strokes, unknown semantic properties and missing fonts rather than silently dropping them.

## What actually ran

Platform: **Debian13 linux-x64, SDK10.0.403 / runtime10.0.14**. Published apphost executes from fresh CWD with empty executable PATH and only DOTNET_ROOT supplied. No Java/native service is required by the product.

| Gate | Result |
| --- | --- |
| Twelve-project Release build / standalone suite | **164/164**, zero build warnings/errors; [JUnit](verification/increment-09-tests.xml) |
| Fresh published output | **23 steps**, [report](verification/increment-09-acceptance.json) |
| New raster/arc/CLI acceptance | **28 checks**, [report](verification/increment-09-raster-acceptance.json) |
| Actual auto-layout regression | **17 checks**, [report](verification/increment-09-layout-regression.json) |
| Prior merge / JPEG+area / PDF / drawing regression | **35/98/51/16**, [merge](verification/increment-09-merge-regression.json), [images](verification/increment-09-images-regression.json), [PDF](verification/increment-09-pdf-regression.json), [drawing](verification/increment-09-drawing-regression.json) |

Automatic layout remains real: five-page Chinese/Latin prose+image+table, all12 rows once, repeated headers on pages3/4/5; paper width70vs120 reflows57lines/5pages vs29lines/3pages without losing source text. FontTools independently checks hmtx/ink/hhea; independent PDF operators locate sample baselines. Merge resource/path/ID/font/template collisions, signed-input refusal, ICC/image decoding and PDF searchable Type3/Unicode regressions pass.

The new raster gate covers the eight original dense pages plus CFF and actual Liberation glyf text at fractional pixel positions. Native CFF phase IoU **0.970485**, glyf **0.983513**; independently rendered PDFs **0.971328/0.967161**. All ten text pages retain the unchanged≥0.95/<0.005 gate. FontTools checks every advance; pypdf verifies text and raw graphic/text matrices (maximum origin error **7.11e-15mm**). Java's original reader recovers exact literal text and page counts5/3/1 for the two retained documents and arc sample; it is not a Java page-rendering oracle.

New regressions also compare a tiled1023×513 page with a nonzero-origin crop **byte-for-byte** across text/image/alpha/clip boundaries, exercise1×1M and1M×1 blank pages and odd sizes, detect shared-budget overflow, and reject tiny physical extents causing unstable device coordinates. CLI failures protect existing output, reject malformed ZIP and oversized previews without process crashes or partial PNGs. No remaining failure in the executed supported gates is waived. Original failed evidence remains historical, not rewritten as a pass.

Independent review results and exact evidence are recorded in [REVIEW.md](REVIEW.md). Font data remains separately OFL: unchanged renamed Noto subset and audited unmodified Liberation Sans; the sample archive includes the applicable copyright/license/provenance. Original font embedding flags/rights checks remain. PDF is searchable **Type3 outline programs with Unicode**, not original SFNT binary embedding or a whole-page bitmap.

## Reproduce and recover

```sh
python3 scripts/acceptance.py --dotnet /path/to/dotnet --work-dir /tmp/base-new
python3 scripts/acceptance_raster.py --published /tmp/base-new/published \
  --dotnet-root /path/to/dotnet-root --test-assets /tmp/base-new/assets \
  --work-dir /tmp/raster-new \
  [--retained-dir /path/to/original-increment08-eight-page-diagnostic] \
  [--ttf /path/to/audited-LiberationSans-Regular.ttf] \
  [--java-classpath /path/to/audited-classpath.txt]
python3 scripts/preserve_raster_samples.py --raster-work /tmp/raster-new
```

No script installs tools or downloads fonts. Use the already audited exact test-tool versions. Optional retained-dir freezes both input bytes and the original oracle pixels; independent review used it. The default fixture generation is part of the standalone suite and needs no original temp directory. `artifacts/samples/increment-09/` contains actual OFD/PDF/native-PNG/reference/analytic samples and notices/manifests. Earlier sample archive entries, especially the failed increment08 diagnostic, remain intact. One current full-history bundle/sample ZIP/combined recovery tar is refreshed and independently reopened; the bundle alone does not contain ignored sample binaries. See `artifacts/recovery-manifest.json` and `artifacts/recovery-verification.json` for actual post-commit results.

Still unimplemented/unaccepted: complete layout/rich spans/UAX14/widow-orphan and full tables, general editing/merging, full native strokes/clips/ICC/codecs, arbitrary OpenType/complex shaping, PDF import/general conformance, signing/verification/GM/crypto/archive; complete upstream tests and Windows/macOS execution. Next dependency work should target richer real layout/editing and native strokes/complex clips with their own end-to-end gates, followed by cryptographic interoperability. No Partial mapping is promoted to Complete. GitHub still has no verified new remote; no push, NuGet publication or deployment occurred. No unrelated business files, credentials or services were accessed.
