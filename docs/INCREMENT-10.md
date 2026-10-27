# Increment10: measured pagination policies and native pens/clip masks

Continues from `355d6008b4ce0e19fc5e9133ac6685333a77352d`. The full pure .NET port remains the goal. This increment leaves **77 Partial / 493 Pending / 0 Complete**, seven Partial/seven Pending modules. Upstream remains `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`; its MIT copyright/license and separately licensed fonts are unchanged. Twelve .NET10 projects remain BCL only. No Java/native library is a product dependency.

## Actual new behavior

`FlowDocument` measures every wrapped line before choosing paragraph fragments. `ParagraphStyle.KeepTogether` moves an entire paragraph to a fresh page when needed and rejects an over-tall paragraph before writing output. `OrphanLines` sets the minimum size of every nonfinal fragment; `WidowLines` sets the final continuation minimum. Both default to1, accept1..1000, and do not prohibit a short paragraph that fits whole. Spacing/indent apply once, not on continuations. A suffix-feasibility planner uses measured prefix heights and binary search, O(n log n), to find legal splits. Nine lines with four-line capacity and minima3/3 split **3/3/3**, avoiding a greedy4+5 dead end. Variable glyph ink heights, partial-page occupancy, impossible policies and atomic failures have tests.

The pinned `ofdrw-layout/.../element/Paragraph.java` has no orphan/widow API. These are explicit managed extensions; inherited `Div` integrity informed whole-paragraph placement. Mixed spans, floats, multi-column, full UAX14, keep-with-next, Java layout API and complete typography remain pending. Existing image/basic-table/repeated-header behavior is retained and revalidated, not newly claimed complete.

```sh
dotnet run --project samples/Ofdrw.Cli -c Release -- layout-text licensed.otf prose.txt new.ofd 70 100 --orphans 3 --widows 3
dotnet run --project samples/Ofdrw.Cli -c Release -- layout-text licensed.otf paragraphs.txt together.ofd 70 100 --keep-together
```

`PageRasterizer` now expands positive-width path pens into one coverage union before alpha compositing. Butt/Round/Square caps, Miter/Round/Bevel joins and miter fallback, positive even/odd dash arrays, normalized negative phase, closed-subpath seam joins, quadratic/cubic/endpoint-arc geometry and affine pen transforms work in the tested subset. Expansion occurs in source coordinates before CTM, so shear/nonuniform scale transform pen geometry, not just a centerline. Closed joins differ from coincident open endpoints. No copied Java/AWT stroker source is used. Dash/cap/join semantics were checked against the pinned style/model sources, isolated Java BasicStroke and the primary [Adobe PostScript Language Reference, setdash/stroke/closepath](https://pdfa.org/norm-refs/PLRM.pdf).

The native renderer also evaluates boundaryless filled/stroked Path and embedded-font Text clipping Areas, including CJK, selected CGTransform clusters, HScale, Area DrawParam inheritance, curves/arcs and even-odd rules. Child CTM → Area CTM → object CTM only when TransFlag=true → Boundary translation. Areas union at individual8× sample bits; Clip groups intersect before downsampling. Glyph size/HScale scale outlines before applying the millimetre pen. Stroke/clip geometry and two reusable uint masks are shared across page tiles. The old narrower `PolygonClip`/`render-polygons` API is unchanged.

PDF export spells odd dash arrays as their complete even alternating cycle and normalizes phase into the cycle. It rejects nonfinite/overflow periods. This preserves PDF semantics and improves cross-backend rendering; the prior compact PDF syntax was not proven invalid. Scalar AbbreviatedData/Glyphs content is validated so unknown properties/children cannot silently vanish.

## Explicit limits

Native hairline width0, zero dash entries/dotted pens, zero-length source subpaths, commands following close without a fresh moveto, ordinary TextObject strokes, Boundary-bearing/nested clip shapes, unsupported font/color/graphic properties remain explicit errors. This is not full Java graphics parity. Width/source-coordinate limits, curve depth16, circular-piece limit16384, at most128 Clip groups with1..128 Areas in each group, text/glyph limits and existing global limits remain enforced. Empty Clips is a no-op. No unsupported content is replaced with an empty success.

The unchanged output cap is1M pixels; the reused RGB sample buffer is at most48MiB and two lazy clip bit arrays add at most4MiB, plus output and other bounded structures. Page-wide **64Mi work / 200,000 geometry points / 2M intersections** limits are unchanged. A real multi-glyph stroked CJK/office clip works at640×480, but800×600 hits the work limit and returns handled1 with **no PNG**. A tiny positive-dash fixture hits the geometry limit. This is an actual preview-density restriction, not a promise that every1M-pixel page succeeds.

## Actual validation and retained differences

Debian13 linux-x64, SDK10.0.403/runtime10.0.14:

| Check | Observed result |
| --- | --- |
| Twelve-project Release / standalone suite | Zero build warnings/errors, **178/178** passed |
| Fresh published apphost, fresh CWD, empty PATH | **23** established publish checks passed; no Java/source tools on product PATH |
| New stroke/clip/policy/merge CLI and independent tools | **49** checks passed, seven page comparisons, negative/budget/protected-output cases |
| Historical raster / layout / merge / images / PDF / drawing | **28 / 17 / 35 / 98 / 51 / 16** passed |
| Independent sol suite / randomized pagination | **178/178**; **1,200** actual builds agree with exhaustive feasibility/reference checks |
| Original Java reader | Exact emitted pages/text/font resources/ImageIO for all new selected inputs; no Java full-page renderer claim |

The seven new pen/clip/source-versus-merge page comparisons against independently parsed Cairo PDF have visible-ink mask IoU **0.99215–0.99734**, zero differences beyond1px, RGB mean error≤0.9371. These translucent colored interiors can be lighter than gray128, so this new colored-fixture check explicitly uses **gray<245**, IoU≥.95, outside1px<.005, RGB mean error<2. This does **not** replace the retained black-text gray<128 gate. The three merged pages are pixel-identical to their source native and Cairo renders.

The same real prose at widths70/120 with minima3/3 produces5pages/57lines versus3pages/29lines; every source character and measured advance survives. Independently parsed PDF origins differ by at most2.14e-14mm. Independent FreeType8× references give native IoU **.95927/.96200**, Splash PDF **.96380/.95996**, Cairo8× PDF **.97555/.97552** at the unchanged gray128/.95/.005 text gate. The original eight small-text OFDs and all old FreeType reference pixels remain byte/pixel-identical; the historical raster gate again passes native **.965427–.976086**, zero outside1px. Table pagination/repeated headers/all12rows also pass the existing actual-layout acceptance.

Two renderer diagnostics remain visible:

- **Cairo1× Type3 text** gives .90426/.87735 against those same independent FreeType pages, below.95. The unchanged PDF at8× then downsampled passes. Independent sol separately draws each scalar with BASIC/DeltaX and reproduces the result. This isolates a resolution-dependent backend effect; no specific hint/cache root cause is asserted and low-resolution all-backend fidelity is unaccepted.
- **Splash closed dashed square/bevel seam** differs at one corner; analytic on-run geometry, isolated Java BasicStroke and Cairo agree with native. The Java closed dashed and explicit merged on-run results are byte-identical. The correct closed join was retained. Odd-array/negative-phase portability improves with explicit PDF full-cycle output; the original false diagnostic is retained.

[Main evidence](verification/increment-10-strokes-acceptance.json), [JUnit](verification/increment-10-tests.xml), [retained failures and fixes](verification/increment-10-resolved-findings.json), [independent review](REVIEW.md). An early177/178 failure exposed PDF scalar validation and was fixed in source; failed fixtures/results stay in verification. A missing-glyph fixture and wrong budget-message/argument expectations were driver errors, separately recorded. No threshold, original reference or budget was relaxed.

## Reproduce, samples and remaining work

Run `scripts/acceptance.py --dotnet /path/to/dotnet --work-dir /fresh/base`, then:

```sh
python3 scripts/acceptance_strokes.py --published /fresh/base/published --dotnet-root /path/to/dotnet-directory --test-assets /fresh/base/assets --java-classpath /path/to/isolated-reference-classpath.txt --work-dir /fresh/strokes
python3 scripts/preserve_stroke_samples.py --work-dir /fresh/strokes
```

Test-only Cairo1.18.4/Pixman0.44.0 notices were read and [retained](verification/increment-10-test-tools.json); existing Poppler/FreeType/Pillow/FontTools/pypdf/JDK audits remain applicable. No test tool or new font was installed. Code is original MIT C#; owned geometry/text plus the unchanged renamed Noto OFL subset are the only new sample contents.

Durable examples are `artifacts/samples/increment-10/native-stroke-clips.ofd`, its two-page PDF/native PNGs, `native-text-clips.pdf`, three-page `merged.pdf`, and policy narrow/wide OFD/PDF/PNG/reference files. Both low-resolution Cairo diagnostic PNGs remain. `artifacts/OFDRW.NET.samples.zip` preserves every earlier146 archive entry (including the historical96 and increment09 additions). The local complete Git bundle plus samples, receipts and instructions are combined in `artifacts/OFDRW.NET.recovery.tar.gz`; post-commit clone/fsck, every manifest hash, rebuild and real published render/export/reflow results are in `artifacts/recovery-manifest.json`.

Next dependencies include rich mixed-style layout/keep relationships, full stroke/clip degeneracies and codecs/color/font handling, general editing/merging, PDF import and signing/verification/crypto/archive. Signing remains unavailable; signed editing inputs are rejected rather than presented as valid. Windows/macOS, complex shaping, full visual/schema/API and all upstream tests remain unverified. No verified new GitHub remote was supplied, so no push; no NuGet publication/deployment/browser/login/secrets access occurred.
