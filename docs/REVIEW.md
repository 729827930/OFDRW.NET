# Independent review history

Review date: 2026-10-27 UTC. Reviewer: a separate `gpt-6.1-sol` agent, as requested. It read the new project and public pinned upstream reference, and did not edit project sources or Git. Its isolated build outputs and probes were placed under `/tmp`.

| Finding | Resolution and regression evidence |
| --- | --- |
| P2: omitted `TextCode.X/Y` projected as zero | Preserve nullable coordinates; `NestedPageText` asserts omitted coordinates stay null. Inheritance/position metrics remain out of scope. |
| P2: fixed decimal formatting rounded tiny valid values to zero | Format finite values with roundtrip precision and expand exponents to decimal notation; `NumberPrecision` includes epsilon, tiny boxes, maximum finite values and negatives. |
| P2: default structs could emit zero IDs/boxes in low-level generation | Validate at page/document/font generation boundaries; `DefaultValueTypes` rejects default IDs/boxes. |
| Allocation caveat: ZIP entry count was checked after BCL metadata allocation | Add classic central-directory preflight before constructing `ZipArchive`, with count/extent/record checks and explicit unsupported ZIP64/multidisk behavior. |
| P2 found during guard review: ambiguous EOCD caused guard/BCL parser disagreement | Select the same last EOCD signature and reject invalid comment extent without falling back to a different directory. `AmbiguousEndRecord` directly tests guard rejection before BCL entry allocation. |
| CLI unsupported ZIP diagnostics | Catch `NotSupportedException`; independent ZIP64 probe returned exit 1 with a concise diagnostic and no stack trace. |

At the initial foundation milestone, independent Release build succeeded with **0 warnings, 0 errors** and the initial suite passed **36/36**. The reviewer reported no remaining actionable code findings from this review and confirmed the document cache retained index/disposal validation and immutable results. Its final JUnit report is preserved in [verification/independent-tests.xml](verification/independent-tests.xml).

The reviewer also checked README/migration claims remained bounded to actual structure and literal text behavior. This review does not establish visual fidelity, exhaustive security verification, formal OFD conformance, cryptographic certification or full upstream parity. The final validation document was added after the review's documentation housekeeping note identified its missing README target.

## Increment 02 independent review

A separate `gpt-6.1-sol` review compared resource, template, area, ordering, matrix, path and image semantics against the same pinned source. It identified and rechecked the following fixes:

- Full QName checks prevent foreign path objects and foreign/unknown resource collections from aliasing OFD projections. Raw unknown XML is still retained. `NamespaceIsolation` covers both cases.
- Omitted OFD DeltaX means no horizontal movement; generated multi-character text now uses explicit uniform one-em advances unless caller advances are supplied. `WriterParameters` tests the output; this spacing is not font measurement.
- Page resource overlays now share immutable document entries; parsed resource documents are cached by canonical path. The reviewer verified lookup overrides and page-to-document DrawParam inheritance remain correct. `SharedResources` covers identity sharing and scoped inheritance.

Final fresh independent Release build had **0 warnings/errors**, with **56/56 tests passed**. [JUnit evidence](verification/increment-02-independent-tests.xml). No blocking findings or unresolved previous P2 remained. Independent Python CRC/scanline checks and Pillow pixel decoding confirmed the generated two-pixel PNG. The final scope documentation was reviewed and distinguished the current increment from historical results.

The review still does not establish an OFD viewer render, Java output interoperability, complete schema conformance, full font support, or complete upstream migration. The reviewer made no source or Git edits.

## Increment 03 independent review and usability gate

The separate `gpt-6.1-sol` reviewer inspected SFNT/cmap/hmtx bounds, owned byte data, font cache/scopes, compatibility options, color/style metadata, clip evaluation and preview resource limits. Findings were fixed and regression-tested:

- Format4 final startCode/reservedPad validation was tightened.
- Typed style parsing now retains local basic colors and raw unported gradient XML.
- Clip Path Boundary, nested/unported children and unsupported geometry are rejected by the evaluator; unknown Rule and duplicate/missing data cannot silently become an unrestricted region.
- CLI font imports use a preflight and actual bounded read before allocation. Seekable and nonseekable cases are tested.
- Actual packaged acceptance found malformed ZIP caused an unhandled exception; explicit InvalidDataException/overflow/missing-resource handling now gives concise errors.
- XML nesting is capped before LINQ graphs are built/copied; the secure inner reader retains DTD/character protections and caller stream ownership.

Final fresh independent Release build had **0 warnings/errors** and **81/81 tests passed**: [JUnit](verification/increment-03-independent-tests.xml). The reviewer independently published and exercised11 apphost commands with empty PATH/clean CWD, then checked the final deep XML rejection after depth hardening. [Independent CLI](verification/increment-03-independent-cli.json), [targeted depth check](verification/increment-03-independent-depth-cli.json). No unresolved P2 or other blocking finding remained. Sources and Git were not edited by the reviewer.

The reviewer checked that native acceptance, original Java reader/image decode, FontTools metrics and PDF-reference evidence supported their limited claims; they do not establish full OFD raster rendering, full font/shaping behavior or PDF conversion. Current native packaged acceptance records **23 passing steps**. Updated scope/count documentation is in [INCREMENT-03.md](INCREMENT-03.md) and [VALIDATION.md](VALIDATION.md).


## Increment04 independent review and real-CJK usability

The same separate `gpt-6.1-sol` reviewer inspected original managed glyf/CFF/Type2 outlines, selected GSUB/GPOS shaping, UTF-16 cluster output, PNG decoding, page rasterization, licensed asset provenance and final evidence/claims. No source or Git edits were made by the reviewer. Findings fixed and regression-tested include:

- PNG uint dimension multiplication cannot overflow before its pixel bound.
- Valid header-only zero-contour glyf is accepted; composite instructions are checked even when their flag occurs before the final component. Composite expansion has shared limits and raw component coordinates; top-level hmtx LSB−xMin is applied once.
- GPOS nonempty second ValueRecord consumes both participating glyphs. Both glyph and class pair formats have regression and independent HarfBuzz comparison.
- Coverage/class/feature/lookup/ligature scans charge shared work, including aliased arrays and rejected too-long candidates.
- CFF metadata caches canonical INDEX ranges, caps cumulative entries/DICT work, and bounds Type2 subroutine execution/cycles. Drawing/font-probe cache outlines and charge decoding work; PNGs are cached and budgeted.
- Unsupported empty Content/foreign Layer/Page Actions/Layer properties are rejected before scene enumeration; a blank purported success cannot hide unimplemented content.
- Scene source/layer/object totals count every template reference before expanded arrays are materialized. Immediate reference caps and cached template indexes prevent the reported amplification; duplicate IDs reject cleanly.

Final independent suite: **99/99 passed**, [JUnit](verification/increment-04-independent-tests.xml). Own published apphost passed [six clean-directory commands](verification/increment-04-independent-cli.json), [four unsupported-empty-content probes](verification/increment-04-independent-empty-content-cli.json), and [four final scene-expansion probes](verification/increment-04-independent-scene-cli.json), covering supported output, protected targets, malformed input, unsupported conversion and pre-allocation scene limits.

Independent FontTools matched all commands/coordinates for26 real glyph occurrences in both the [renamed CJK fixture](verification/increment-04-independent-fixture-outlines.json) and [full original](verification/increment-04-independent-original-outlines.json); [13 real TrueType bounds](verification/increment-04-independent-ttf-bounds.json) matched. The reviewer verified the OFL provenance/hashes/renaming/copyright and final native99, packaged23, drawing16 evidence. No remaining blocking finding was reported after the scene-preflight fix.

The initial2x pixel gate failure was preserved and fixed with4x sampling without lowering the threshold. Source review and independent tools support the stated drawing slice; they do not establish complete CJK language shaping, arbitrary-font safety/conformance, exact raster parity, full Java rendering, PDF conversion, Windows/macOS acceptance or complete OFDRW compatibility. Current claims and limits are in [INCREMENT-04.md](INCREMENT-04.md).


## Increment05 independent review: searchable vector PDF

The separate `gpt-6.1-sol` reviewer examined the original BCL PDF object/xref writer, Type3/ToUnicode glyph programs, text cursor/font-group changes, path/stroke/arc conversion, PNG/JPEG handling, compound clip masks, notice preservation, unsupported features and final source/evidence/docs. The reviewer made no source or Git edits. Findings addressed include:

- Lossy fixed-decimal PDF numbers: lossless formatting plus explicit lower/upper bounds and physical-page bounds prevent silent zero coordinates.
- Repeated large CharProcs: cached by font/glyph and shared across Unicode encodings; content/decoding work is charged.
- Missing JPEG quant/Huffman tables and empty scan acceptance: table structure/reference and scan checks added. Full entropy/IDCT decoding remains explicitly outside scope.
- PNG intrinsic SMask replacing outer clip SMask: isolated transparency image Forms preserve both, and apply object opacity once.
- A spurious extraction space at the255-code boundary: one BT/cursor persists across Tf changes. Both pypdf and Poppler recover the independent300-code case exactly.
- Unsupported variable/color/SVG/bitmap font appearances now reject rather than use incomplete base outlines.
- The d1→d0 improvement is documented as an observed Poppler rendering/cache-mode difference, not a proven PDF-spec/root-cause diagnosis. Reused d0 programs preserve caller color/opacity independently. The separate blue-text-clip oracle correction is identified as a test issue.
- ApplicationBox display clipping is applied; entirely outside clips yield blank physical pages. ContentBox/BleedBox and unported active/parent DrawParam fields reject without output.

Final independent **117/117 passed**: [JUnit](verification/increment-05-independent-tests.xml). Own fresh publish passed [12 empty-PATH apphost commands](verification/increment-05-independent-cli.json) with exact CJK/ffi/TrueType text, OFL/copyright metadata, JPEG, opacity/clip pixels, font-code grouping and protected/malformed/Unsupported behavior. [Five mask probes](verification/increment-05-independent-mask-pixels.json), [colored reused-glyph pixels](verification/increment-05-independent-colored-text.json), [arc accuracy](verification/increment-05-independent-arcs.json), [font-group extraction](verification/increment-05-independent-font-shards.json), and [six final area/DrawParam probes](verification/increment-05-independent-area-parameters.json) passed.

The reviewer verified copied native117/0failures, packaged23, PDF51 and prior drawing16 results and final documentation. No blocking finding remained. Final inventory68Partial/502Pending/0Complete and5Partial/9Pending modules was confirmed. The review preserves explicit limits: Type3 outlines are not binarySFNT embedding, JPEG validation is structural, and Windows/other viewers/full conformance remain unaccepted. [Current scope](INCREMENT-05.md).


## Increment06 independent review: actual JPEG, HScale and page hints

The same separate `gpt-6.1-sol` reviewer read the new original managed JPEG decoder, shared budget integration, HScale model/writer/PDF/native/text-clip changes, page-area mapping, current docs/inventory and explicit sample-preservation allowlists. No source or Git edits were made by the reviewer. It reported no remaining blocking finding after the following fixes:

- Progressive DC refinement now enforces the coefficient magnitude cap.
- Narrow chroma rows use the independently observed decoder replication policy; the first1x17 pixel failure is retained, and thresholds were not loosened.
- DC-only/partial spectral progressive previews are explicit Unsupported instead of universally malformed; the interleaved10-block sampling rule is not misapplied to valid noninterleaved frames.
- Content/Bleed hints reject empty clipped double-precision intersections before tolerance; all outside edges and rounding-to-zero width/height regressions were added.
- The review's4M PNG output-limit note was withdrawn after distinguishing16M encoder output from4M native PNG decoder input; no product fix was needed.

Independent **129/129 passed**, [JUnit](verification/increment-06-independent-tests.xml). Own [72-JPEG corpus](verification/increment-06-independent-corpus-current-report.json) passed with maximum channel difference3 and worst mean.389435; [27 baseline/progressive/restart pair comparisons](verification/increment-06-independent-scan-equivalence-report.json) were exact. [Malformed entropy](verification/increment-06-independent-malformed-report.json), [resource budgets](verification/increment-06-independent-budget-report.json), [actual native/PDF JPEG](verification/increment-06-independent-integration-report.json), [HScale glyph extents](verification/increment-06-independent-hscale-report.json) and [final nonzero-origin/empty-hint CLI probes](verification/increment-06-independent-final-page-hints-report.json) passed. The final page probes supplement the independent129run after the last intersection guard refinement.

The reviewer verified copied final129/0failures, packaged23, image98, PDF51, drawing16 and inventory68Partial/502Pending/0Complete evidence. Docs distinguish Type3 vectors from binarySFNT embedding, bounded decoding from full JPEG validity, opaque writer registration from image validation, selected print hints from full printing semantics, and Linux from unrun Windows/macOS. No unsupported functionality is reported complete. The final artifact scripts were reviewed, while actual post-commit sample/archive generation and restore verification are performed by the main agent before delivery. See [INCREMENT-06.md](INCREMENT-06.md).


## Increment07 independent review: merge, RGB ICC and stroke clips

The separate `gpt-6.1-sol` reviewer read the pinned Java merger/model semantics and new original Tool/ICC/clip code. It reviewed source identity/catalog binding, template areas, default color spaces/Relative chains, typed references and protected outputs; ICC extents/aliases/TRCs/matrices/work; and pen geometry under affine transforms and font scaling. No source/Git edits were made by the reviewer. Findings fixed include missing template default Area, generated64hex DocID→32hexUUIDv8 and hash disposal on argument failure. Canonical-prefix/absolute-resource generation was also reviewed as safe for the supported non-QName-valued subset.

Independent **144/144 passed**, [JUnit](verification/increment-07-independent-tests.xml). Own published apphost in a fresh empty-PATH directory passed merge/PDF/render with byte-identical scoped source/merged preview pixels and confirmed UUID/default/absolute locations: [report](verification/increment-07-independent-final-apphost-report.json). A [separate scope stress](verification/increment-07-independent-scoped-resources-report.json) varies page-parent DrawParam/default colors and template catalogs. [Sixteen ICC profiles](verification/increment-07-independent-icc-oracle-report.json) match LCMS within1/255; [14 malformed/unsupported profiles](verification/increment-07-independent-icc-malformed-report.json) fail without output. Independent directPDF geometry gives [path pen](verification/increment-07-independent-stroked-clip-oracle-report.json) IoU≥.99784 and [Text pen](verification/increment-07-independent-stroked-text-oracle-report.json) IoU≥.99537, zero differences beyond1px. FontTools constructs the separate raw-glyph oracle, with Size/HScale affecting outlines and1.5mm width remaining in area coordinates.

Main final gates are144/23/35/51/98/16. The new five-page licensed fixture has genuinely different CJK contours/metrics and all source-vs-merged Poppler page pixels identical. Earlier reading-order/AA oracle issues and insufficient Java assertions are explicitly retained, with product interoperability fixes and stronger checks distinguished from test fixes: [resolved findings](verification/increment-07-resolved-findings.json). The latest required-attribute checks and final documentation/sample-preservation script receive the follow-up review recorded below before delivery. Detailed current scope and unrun Windows/macOS/full-conformance/signature limits are in [INCREMENT-07.md](INCREMENT-07.md).


Final follow-up reviewed the required graphic-field validation, length-framed hash identity, explicit sample/legacy archive allowlists and current documentation/evidence. All144/23/35/51/98/16 gates and71Partial/499Pending/0Complete,6Partial/8Pending claims were confirmed. Historical architecture wording and the converter table were clarified after review. No outstanding P1/P2/P3 code finding remained. Actual sample/archive generation and restore verification are the main agent's post-commit delivery checks recorded in local `artifacts/recovery-manifest.json`; the reviewer did not preclaim those files existed.

The [final follow-up report](verification/increment-07-independent-final-followup-review.json) also records seven invalid-input/one-positive probes and an isolated preservation-script sandbox: all prior entries retained,30new files/notices/hashes verified. This sandbox is distinct from the main project post-commit artifact verification.


## Increment08 independent review: measured automatic layout

The separate `gpt-6.1-sol` reviewer read pinned Paragraph/Span/TxtLineBlock/PageLayout/Img/StreamingLayoutAnalyzer semantics and the actual managed FlowDocument implementation. It checked source and output bounds, scalar/source-index integrity, hhea/ink baselines, punctuation/word wrapping, image snapshots, whole-row/header progress and API scope. It identified halfwidthKana/Hangul admission and missing fullwidthperiod constraints; both fixed with glyph-covered regressions. It verified the new118608-byte renamed OFL font's copyright/license/source/hash/CFFnames and negative coverage. No source or Git edits were made by the reviewer.

Independent **158/158 passed**, [JUnit](verification/increment-08-independent-tests.xml). Own fresh published apphost passed six empty-PATH commands including actual5-page/76logical-line generation/PDF, native tablepage,12data rows and repeatedheaders: [report](verification/increment-08-independent-final-apphost-report.json). [Metrics/source-preservation](verification/increment-08-independent-metrics-flow-report.json), [CLI limits](verification/increment-08-independent-limits-cli-report.json), [baselines](verification/increment-08-independent-baselines-report.json) and [supplementaryHan](verification/increment-08-independent-supplementary-report.json) checks passed. Its own narrower/wider flow made5pages/30lines vs3pages/18lines; raw FontTools hmtx deltas and hhea metrics matched.

Independent [PDF pixels](verification/increment-08-independent-pdf-pixels-report.json) pass all8pages atIoU.96941–.97519, zero differences beyond1px. The reviewer separately retains [initial pixel failure](verification/increment-08-independent-pixel-oracle-initial-failure.json), [dehint experiment](verification/increment-08-independent-unhinted-pixels-report.json) and [8x native comparison](verification/increment-08-independent-eightfold-pixels-report.json). **Native4x smallfont accuracy remains unaccepted** (.94398–.96564, some below.95); no rootcause or generalraster success is claimed. This is distinct from the passing OFD/PDF layout path. [Consolidated source review](verification/increment-08-independent-review-report.json).

Main final gates158/23/17 and unchanged-component regressions35/51/98/16 pass. New TableTextStyle exposes only supported fields; the factor/mm wording,100k emittedglyphcap and gridbehindtext/zero-padding validation were reviewed. Final documentation/sample-preservation follow-up is recorded before delivery below. Postcommit artifact generation/restoration remains a separate main-agent step; no uncreated asset is counted as already delivered. [Current exact scope](INCREMENT-08.md).

Final [documentation follow-up](verification/increment-08-independent-final-followup-review.json) confirmed counts/scope/links and the unresolved native diagnostic. An isolated [preservation-script sandbox](verification/increment-08-independent-preserve-script-report.json) retained all four seeded prior entries and verified27new files/notices/hashes. This sandbox is distinct from actual post-commit production artifact verification.

The final [image-count delta](verification/increment-08-independent-final-image-cap-delta-review.json) was reviewed:256default cap runs before decode, successful additions alone increment it, and a one-image budget regression rejects the second addition. Latest158/23 gates pass; native diagnostic status is unchanged.


## Increment09 independent review: coverage root cause, bounded tiles and filled arcs

The same separate `gpt-6.1-sol` reviewer made no source/Git edits. It isolated the old failure before assessing the candidate: [signed mask/registration](verification/increment-09-independent-signed-mask-analysis.json), [coverage quantization](verification/increment-09-independent-coverage-quantization-analysis.json), [40-glyph geometry](verification/increment-09-independent-used-glyph-geometry-analysis.json), [straight-glyph placements](verification/increment-09-independent-straight-glyph-analysis.json) and [independent analytic pixel areas](verification/increment-09-independent-analytic-straight-edge-coverage.json). The exact all-straight中 outline excludes curve flattening as the sole cause: all71 missing pixels at one placement actually cover>.5 (0.55–0.64), while4× samples produce0.5. Font outline coordinates match FontTools exactly; no global translation correction is supported by the evidence.

The independent immutable candidate apphost passes [all eight unchanged old references](verification/increment-09-independent-candidate-retained-eight-pages.json), native maskIoU **.965427–.976086**, zero beyond1px. The reviewer checked global sample phase followed by integer tile offsets, shared page work/segments/intersections/cache/decode counts, bounded reusable buffer and clamped scan-row arrays, preflight and explicit off-tile failures. It favored8×BOX with actual margin over the marginal4×/finer-curves/Lanczos experiment; no threshold-dependent darkening or newfilter is used. Existing64Mi work limits are preserved, including the documented denser-page rejection tradeoff.

Final independent standalone **164/164** passes [JUnit](verification/increment-09-independent-tests.xml). A fresh independent apphost executes the full [raster gate](verification/increment-09-independent-raster-acceptance.json): **27 checks** including audited Liberation TTF, unchanged old oracle pixels, CFF/glyf fractional phases, independent analytic rotated ellipses/holes, Poppler PDF/text matrices and failure/protected outputs. That independent rerun omitted Java; the main **28-check** gate separately runs original Java reader and verifies exact literal text and5/3/1 page counts. One initial reviewer run used a nonexistent `liberation2` path; the [setup failure](verification/increment-09-resolved-reviewer-setup-failure.json) is preserved, resolved using the exact already-audited Liberation path/hash, and is not a product finding.

Native endpoint→cubic arc integration and its logical/geometry/error limits were reviewed; strokes/complex clips remain unsupported. The reviewer requested stronger Java assertions and a pixel-identical-old-oracle assertion in the main script; both are implemented. Documentation review found stale README08/current-failure wording; corrected to historical failure and09fixed evidence/sample paths. Main **164/23/28/17/35/98/51/16** gates and77Partial/493Pending/0Complete claims are confirmed. A final test display name was corrected to stop claiming arcs are refused; behavior/product binaries are unchanged and the main164 suite was rerun.

The isolated [preservation-script sandbox](verification/increment-09-independent-preserve-script-report.json) retains seven seeded historical archive entries, including original false diagnostic and both old PNGs byte-for-byte, and verifies49new file hashes/notices. This is separate from the main post-commit bundle/sample/tar generation and actual clone/build/reopening checks in `artifacts/recovery-manifest.json`. Neither the sandbox nor the source review preclaims those post-commit files. Current precise supported/unsupported/platform scope is [INCREMENT-09.md](INCREMENT-09.md); no whole Java renderer/Windows/macOS/complex shaping/signature parity is implied.

Final [review JSON](verification/increment-09-independent-review-report.json) reports no outstanding product/source/documentation finding and records exact source hashes. [Evidence manifest](verification/increment-09-independent-review-copy-manifest.json) pins copied independent reports. Separate [numeric/budget apphost probes](verification/increment-09-independent-numeric-budget-report.json) confirm tiny-extent rejection and dense1M image budget failure with no PNG.

## Increment10 independent sol review: real pagination, native pens and sample-bit clips

The same independent `gpt-6.1-sol` reviewer made no repository/Git edits. It checked pinned Paragraph/Div/style/clip semantics, source-pen-before-CTM geometry, Area union/group intersection and TransFlag composition, global8x phase/budgets/cache identity, finite bounds and scalar validation. Orphan/widow are explicitly managed extensions absent from the pinned Paragraph API. It found a zero-length dashed source could produce an empty success; source preflight now rejects before Dash. It also proved foreign nested Glyphs content was silently accepted by PDF; the native/PDF scalar leaf checks now reject it. Initial failures remain [scalar probes](verification/increment-10-independent-initial-scalars.json) and [failed177/178 JUnit](verification/increment-10-initial-failed-tests.xml); final standalone178/178 passes [independent JUnit](verification/increment-10-independent-tests.xml).

[1,200 randomized actual layouts](verification/increment-10-independent-pagination-probe.json) agree with a separate exhaustive feasibility search, including variable heights, partial-page occupancy, spacing and asymmetric minima/KeepTogether. [23 fresh apphost commands](verification/increment-10-independent-apphost.json) retain the original eight .95 gray128 mask gates and concise failure/no-output behavior. [Five pen probes](verification/increment-10-independent-strokes.json) verify acute miters, reflected curves, closed dashes and alpha self-crossings. [Four real complex-clip pages](verification/increment-10-independent-complex-clips.json) agree with independent Cairo: IoU.992891–.997380, outside1px=0, MAE≤.93705. A separate known-alpha/blue-channel half-coverage glyph-mask check givesIoU.967720,0outside1px.

The initial odd-array/negative-phase Splash failure is resolved by equivalent explicit full-cycle PDF operators; original compact PDF also renders correctly in Cairo, so it is not labeled invalid PDF. [Closed dash seam resolution](verification/increment-10-independent-closed-dash-resolution.json): analytic merged-on-run, Java BasicStroke and Cairo match native; Splash's corner differs. [Java shape reference](verification/increment-10-independent-java-stroke.json) has identical closed-dashed and explicit-run pixels. The authored test harness is retained at scripts/reference/StrokeRef.java and replayed byte-identically; it is no product dependency.

The reviewer separately reads the embedded font/DeltaX and draws Unicode scalars with BASIC8x (rather than the main line-level RAQM code). [Independent policy pixels](verification/increment-10-independent-policy-pixels.json) reproduce native.959271/Splash.963802/Cairo8x.975545 versusFreeType, plus **Cairo1x.904264 below.95**, all outside1px=0. No cache/hint-specific root cause is asserted. Cairo1x low-resolution visual fidelity and the dense800×600 glyph-mask budget rejection remain explicit current limits. The accepted640×480 complex scene is not a waiver for unlimited rendering.

[Sample preservation sandbox](verification/increment-10-independent-preserve-script-report.json) checks the exact latest preservation script on a copy of all146 existing ZIP entries, including the original false diagnostics. Production post-commit bundle/ZIP/tar verification is separately recorded in artifacts/recovery-manifest.json, including actual clone/fsck/rebuild/render/export. Documentation retains Partial/Pending inventory and Windows/macOS/full shape/font/graphics/signing limits. No signing validity/preservation claim or remote push is authorized by this review.

The [final independent report](verification/increment-10-independent-review-report.json) records no outstanding findings in the stated subset, exact final source/published binary hashes, preserved below-gate diagnostics and unverified platforms/features. [Independent evidence manifest](verification/increment-10-independent-evidence-manifest.json). It does not preclaim the main post-commit recovery archive.
