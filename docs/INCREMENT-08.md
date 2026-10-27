# Increment08: actual measured paragraph flow and pagination

Historical snapshot: the failed native small-text diagnostic below is preserved unchanged. [Increment09](INCREMENT-09.md) subsequently fixes those exact inputs/references at the original gate.

Continues from `89a87977c9eacb518017d20376e2897eb43e9aee`; pinned OFDRW remains `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, Maven2.5.0. Root MIT copyright/license is unchanged. The twelve-project .NET10 solution adds original managed `Ofdrw.Layout`; no Java/native layout service or third-party runtime package is used.

The usable slice is **real Chinese/Latin prose + image + basic table → automatically wrapped/paginated OFD → original Java reader → independently parsed and rendered PDF**. Callers supply content, font, page size/margins and styles, not coordinates for every line. This is not full upstream layout, complex typography, editing or signing. Inventory: **77 Partial / 493 Pending / 0 Complete**, **7 Partial / 7 Pending modules**.

## Use the actual flow engine

```sh
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release -- create-layout-sample \
  tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf artifacts/layout.ofd
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf artifacts/layout.ofd artifacts/layout.pdf

# Bounded strict UTF8 text; optional width/height are millimetres, with8mm margins.
dotnet run --project samples/Ofdrw.Cli -c Release -- layout-text licensed.otf prose.txt artifacts/prose.ofd 120 100
```

```csharp
var flow = new FlowDocument(new FlowPage(120, 100, 8, 8, 8, 8));
var font = flow.AddFont("Licensed font", File.ReadAllBytes("licensed.otf"));
flow.AddParagraph("输入真实段落。页面宽度决定换行，剩余高度决定分页。",
    new ParagraphStyle(font, Size: 4.5, FirstLineIndent: 9));
flow.AddImage(File.ReadAllBytes("image.png"), width: 60);
flow.AddTable([new[] { "编号", "内容" }, new[] { "1", "自动换行的单元格" }],
    [1, 3], new TableTextStyle(font, Size: 4));
flow.Write("flow.ofd");
```

All font/image rights remain the caller's responsibility. The provided small font is a separately licensed, renamed OFL derivative, not MIT font data. Output files are protected; full layout/semantic checks complete before a new archive is written. IO failures retain normal stream semantics. `Build()` returns package/pages and immutable line placements/source ranges; repeated builds of one document are deterministic. This creates new documents and never edits signed inputs. Existing merger signed-input refusal remains tested.

## Implemented semantics and deliberate differences

| Area | Actual behavior and limits |
| --- | --- |
| Paragraphs | Greedy scalar advances from cmap/hmtx, with conservative cached outline control-hull ink bounds to avoid overhang clipping. hhea ascender/descender/lineGap plus actual glyph extents determine safe baseline/height. LineSpacing is a minimum font-size **factor**, not mm. Size/indent/Before/After are mm. Left/center/right alignment; first-line indent applies once, including across pages. |
| Breaks | Prefer spaces/hyphens and selected CJK boundaries, with scalar fallback for long Latin words. Selected opening punctuation cannot be left at an automatic line end, closing punctuation cannot begin an automatic continuation. Fullwidthperiod/brackets are included. NBSP forbids adjacent breaks; long-word fallback remains possible elsewhere. This is not complete Unicode UAX14/Chinese typesetting. |
| Text integrity | Validate UTF16 scalar sequences; no surrogate splitting. CRLF/CR normalize to LF. Explicit hard, blank and trailing lines are retained in placement/source ranges; empty lines consume height even without a TextObject. Spaces are retained, not trimmed. CLI double LF separates paragraphs, strips initial UTF8 BOM and uses paragraph spacing; its input cap is1MiB. |
| Text range | Deliberately unshaped horizontal Latin/Han/precomposed selected punctuation/fullwidth Latin/currency. No optional GSUB/GPOS liga/kern in flow. Marks, controls, Kana/Hangul composition, BiDi/complex scripts, variation selectors, ZWJ/emoji, missing glyphs and unsupported font appearances reject. Existing explicit shaper remains separate. |
| Pages | Single column, configurable positive body/margins. Whole lines continue on the next page; no discarded overflow text. Full-page ApplicationBox remains distinct from ContentBox worker area. Paragraph Before applies once; After spacing stops at page bottom instead of creating blank pages. No widow/orphan, keep-with-next, page furniture or float layout is claimed. |
| Images | Actually decode supported PNG/JPEG dimensions, clone encoded bytes, preserve aspect ratio and downscale to available width/fresh-body height. Place as an indivisible block; no inline images/floats/cropping/general codecs. Existing JPEG/ICC subset limits apply. |
| Tables | Original basic row-flow extension, not an upstream general Table class. Positive column weights, padding, multiline uniform-style cells; row height follows tallest cell. Whole rows move across pages; optional first row is repeated as header. Header+one row must fit fresh body. With repeatHeader=false every row is ordinary data. Filled-rectangle grid paints behind text, including zero padding. No row/column spans, rich/nested cells or split rows. |

Pinned source concepts consulted: `Paragraph`, `Span`, `TxtLineBlock`, `PageLayout`, `Img` and `StreamingLayoutAnalyzer`. Java's layout is broader (floats/relative blocks/segmentation). Its default lineSpace is2mm, span height can use AWT/fontSize and wrapping iterates Java chars. This engine instead uses hhea/ink-safe metrics and Unicode scalars. Java's oversized-glyph/integral-span and renderer overflow paths can silently drop content; this port explicitly fails. Rich spans/integral/float behavior is not reported equivalent.

## Actual acceptance and a remaining failed diagnostic

Actual runtime: **Debian13 linux-x64, SDK10.0.403 / .NET10.0.14**. Published apphost executes from fresh CWD with empty executable PATH and only DOTNET_ROOT supplied. Java/FontTools/Pillow/FreeType/Poppler/pypdf are test-only independent processes, never product dependencies.

| Gate | Result |
| --- | --- |
| Release/standalone regressions | **158/158**, zero build warnings/errors; [JUnit](verification/increment-08-tests.xml) |
| Clean publish | **23 steps**, [report](verification/increment-08-acceptance.json) |
| New automatic-layout acceptance | **17 CLI/tool checks**, [report](verification/increment-08-layout-acceptance.json) |
| Prior merge/PDF/images/drawing regressions | **35/51/98/16**, [merge](verification/increment-08-merge-regression.json), [PDF](verification/increment-08-pdf-regression.json), [images](verification/increment-08-images-regression.json), [drawing](verification/increment-08-drawing-regression.json) |

The actual content sample has **five pages**,75 emitted text lines plus one explicit blank line, an aspect-fit60×30mm image on page2, twelve data rows exactly once and table headers on pages3/4/5. It contains real Chinese prose explaining wrapping/page flow, Latin variable-width text, a real image and a flowing table. The same CLI prose at70mm vs120mm paper width produces **57lines/5pages vs29lines/3pages**, preserving every source character. These are computed layouts, not fixed line coordinates.

Independent FontTools checks every emitted DeltaX against hmtx, glyph ink against its box, and hhea line advances/page bounds. Independent pypdf operator matrices recover all75 sample text origins/baselines within **1.42e-14mm**; Unicode extraction is checked separately. pypdf visitor callbacks can give stale/identity text matrices for adjacent cells, so raw independently parsed q/cm/Tm/TJ operators are the position oracle; [initial failed oracle](verification/increment-08-resolved-visitor-oracle.json) is retained. Actual PDF operators were correct; no product coordinate adjustment or lowered tolerance was used.

Poppler renders all pages. The first-page FreeType reference uses original licensed font, optional shaping disabled and8× sampling: maskIoU **0.962213**, no pixels beyond1px, bounds within1px, unchanged≥0.95/<0.005 gates. Separate sol checks all eight independent narrow/wide PDF pages atIoU **0.96941–0.97519**, no differences beyond1px. Original Java reader recovers exact emitted Chinese/Latin/table text, five pages, embedded font and ImageIO picture pixels; no Java full-page renderer is claimed.

**Known unaccepted diagnostic:** the unchanged native4× PNG preview on some dense small-font pages has maskIoU **0.94398–0.96564** against the8× FreeType reference, including values below0.95. Differences remain within1px, but the diagnostic is **not passed or waived**. Native rendering,4×/8× reference and dehint experiments are retained; root cause is not established. This increment accepts the OFD/PDF layout path, not comprehensive native small-text raster fidelity. A representative native/reference/Poppler comparison is preserved under `artifacts/samples/increment-08/diagnostics/`. [Native diagnostic](verification/increment-08-independent-eightfold-pixels-report.json), [PDF pass](verification/increment-08-independent-pdf-pixels-report.json).

Other failures/fixes: [initial157/158 result](verification/increment-08-resolved-initial-tests.xml) was a test expecting a text budget failure atBuild when AddParagraph already rejected it; the guard was kept and test corrected. Independent review found accidental halfwidth Kana/Hangul admission and missing fullwidthperiod prohibition; both fixed with glyph-covered negative regressions and actual wrap probes. [Findings](verification/increment-08-review-findings.json) distinguishes resolved defects from the open native diagnostic. Supplementary Han, source offsets, repeated-header output limits and invalidUTF8 are independently probed.

Windows/macOS, complete schema/visual/native raster parity, full upstream tests, general Unicode shaping/UAX14, rich layout/tables, full ICC, signing/GM/ASN.1/SES/archive interoperability remain unaccepted. PDF still uses Type3 vector outlines/Unicode, not original TTF/OTF binary embedding. No signature is fabricated or retained as valid after editing. Current exact review is recorded in [REVIEW.md](REVIEW.md).

## Budgets, samples and recovery

Defaults:16 fonts/64MiB total font+image bytes,10000 blocks,100000 source scalars,1000 pages,20000 aggregate prepared and emitted lines,100000 emitted glyphs including repeated headers,10000 cells,4096 distinct glyphs,500000 outline commands and16M charged layout work. Each line is limited to16384 glyphs/32768UTF16 units. Images additionally enforce256 registered pictures (keeping generated part counts bounded),32MiB encoded bytes,4M decoded pixels per image and8M aggregate pixels. These are conservative operation limits, not exact process RAM/time. Too-wide glyph/NBSP/punctuation runs, too-tall lines/rows/header pairs and exhausted budgets fail before output; loops must consume input or fail.

The new **118608-byte** `OfdrwLayoutCJK-Regular.otf` is reproducibly subset/renamed from the same pinned official Noto file and audited OFL. SHA256 `8c207abedb56863bbaa9c4e22efde6fad5e7b6d5150568a306f19b1cd299f703`; complete copyright/OFL/source/derivative proof is in [LayoutFont](../tests/Ofdrw.Tests/Fixtures/LayoutFont/). Negative Kana/Hangul glyph coverage is intentional test data, not engine support. Prior fixture hashes/assets remain unchanged.

```sh
python3 scripts/acceptance.py --dotnet /path/to/dotnet --work-dir /tmp/ofdrw-base-new
python3 scripts/acceptance_layout.py --published /tmp/ofdrw-base-new/published \
  --dotnet-root /path/to/dotnet-root --work-dir /tmp/ofdrw-layout-new \
  [--java-classpath /path/to/audited-classpath.txt]
python3 scripts/preserve_layout_samples.py --layout-work /tmp/ofdrw-layout-new
```

Use already audited installed exact test versions; no script installs tools/downloads fonts. `artifacts/samples/increment-08/` preserves layout/narrow/wide OFD+PDF, five Poppler page PNGs, FreeType reference, authored source text, notices/manifests and the optional representative native diagnostic. Old samples remain. One current full-history bundle, sample ZIP and combined recovery tar are updated, without accumulating duplicate large wrappers. Verify clone/fsck, every old/new manifest hash and independent reopening before delivery; binary artifacts are Git-ignored and are not contained in the Git bundle alone.

Next work: native small-font raster accuracy, richer span/shaping/line-break and widow/orphan policies, cell/image/table features and broader layout parity; then general editing/ICC/font/signature dependencies under their own interoperability gates. Full pure .NET target is unchanged. GitHub has no verified new remote, so no push occurred. No NuGet publication/deployment, unrelated business repository/data/service or credential access occurred.
