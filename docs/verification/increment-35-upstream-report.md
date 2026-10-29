# Increment35: style/resource evidence and separate diagnoses of225/109

Baseline is product `f79a925b8ce787a1fa055a73c194839b242be257` and the clean pinned
upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. This investigation changes no
product, Git state, original reference, tolerance or acceptance outcome. It uses
existing audited Java/JDK/jars and the already published increment34 CLI, no new
dependency/download/service. Six targeted Native page renders and one small Java
render batch replace a long historical rerun. CJK/shaping/whole-library visual
acceptance is not claimed.

## Old failures have different demonstrated causes

### Increment33 AWT/native max109: image sampling, not inheritance

The original two-pixel PNG contains RGB(240,30,20) and(20,80,220). Its page-world
image Boundary is(10,30,20,10), rendered at8pixels/mm. The original discrepancy is
6400pixels within device rectangle x120..199,y240..319; solid source-colour
centres are identical. No DrawParam is present in this corpus.

`BilinearReplay.java` independently draws those two pixels with JDK Graphics2D
into the same device image rectangle(80,240,160,80), using the original image ROI
(80,240)–(240,320). **Bilinear replay matches original AWT ROI bytes exactly**;
nearest-neighbour replay matches original Native ROI bytes exactly. Their
original maximum remains109 and tolerance remains1, so the comparison stays
false. No comparison crop/reference was substituted for the original full-buffer
gate; the unchanged ROI is an additional causal control.

This agrees with direct source: AWTMaker's image draw calls the renderer with
smoothing=true; Graphics2DRenderer:682–703 chooses BILINEAR for that flag.
Native PageRasterizer indexes `(int)(u*image.Width),(int)(v*image.Height)`.
This establishes sampling in this corpus, not an RGB conversion, Layer inheritance
or colour-alpha discrepancy. Replay files and receipts are retained locally.

### Increment34 max225: split image placement, path opacity and annotation

Three independently edited copies of the original no-font corpus remove entire
content categories while retaining each remaining coordinate, colour and alpha.
All three have **zero DrawParam definitions/references**. Original two-page
max225 buffers remain untouched; these controls do not replace those gates.

| Minimal retained content | AWT pages1/2 max vs Native | PDFBox pages1/2 max vs Native |
|---|---|---|
| Vector Path only | 202 /147 | 88 /88 |
| Vector Image only | 225 /225 | 225 /225 |
| Annotation only | 0 /0 | 0 /0 |

The vector Path has inline RGB(220,40,20), colour Alpha255 and object Alpha160.
On white, the independent integer blend is
`(channel*160 + 255*95 +127)//255 = (233,120,108)`.
Every Native Path buffer has that colour; AWT page2 has it too. PDFBox has the
**correct Path bounds but opaque RGB(220,40,20)** on both pages. Its generated
PDF actually contains non-stroking `ca=1.0`. Pinned PdfboxMaker:523–526 installs
the wrapper's Alpha255 whenever compositeObjectAlpha is present, rather than the
child's160. The maximum colour error from this ignored child opacity is88.
This is an actual Java reference opacity defect, not evidence of a .NET Layer
DrawParam or RGB-domain defect. The .NET result matches the independent formula.

AWT's Path placement differs separately. Page1 has two vector placements at
different wrapper origins. Its examined writeComposite branch omits those
origins, so both Path draws land in one device box[16,24,271,135], instead of the
two Native boxes[136,144,391,255] and[536,224,791,335]. It therefore draws the same
Alpha160 primitive twice in the same region; observed white-composited RGB is
(225,69,53). A simple integer double blend predicts(225,70,53), with one-channel
rounding residual1 explicitly retained. Page2 has one placement: colour matches
Native, while the AWT box is shifted(-160,-120)pixels, exactly the missing
wrapper origin(-20,-15)mm. Thus page1's stronger colour also follows overlapping
placements, not an inherited colour setting. `alpha-and-placement-analysis.json`
retains raw RGBA, bounds and all formulas without pretending rounding is exact.

Vector-image-only major solid colours are identical to the source PNG colours
in all engines, but their positions differ. PDFBox paints both pages at the same
untransformed child image location; its ImageObject branch receives no composite
Boundary/CTM arguments. AWT keeps its wrapper matrix but omits wrapper origin,
and also smooths the colour transition. Source lines and actual per-colour boxes
are retained in `source-evidence.json` and `minimal-render-diagnosis.json`.
The four image max225 comparisons remain false and are not labelled a single
colour-space cause. Original34 same-backend grouped/flat equality remains valid;
none of these findings establishes a new PageBlock geometry difference.

## Normative rules versus actual Java models and helpers

The existing scanned standard was inspected in memory, with no page images
redistributed: PDF34–35 /printed27–28 (§8.2, DrawParam), PDF38–40 /printed31–33
(§8.3, ColorSpace/CT_Color). The selected rules are:

- A DrawParam may reference a base through Relative. Nearer defined properties
  override inherited ones; object inline fields override referenced drawing
  parameters. Existing .NET per-field object-DP/Layer fallback should retain field
  presence, rather than pre-filling missing properties into a cached descriptor.
- A colour element is a whole value. Its own Value/Index/ColorSpace/Alpha belong
  to that selected colour; do not channel-merge an explicit child colour with a
  parent colour. If the child colour element is absent, use the existing own-DP
  then Layer-colour fallback. Absent ColorSpace uses document DefaultCS, then the
  existing default device RGB when no document default is declared.
- Value has priority: only when Value is absent does Index select a palette CV;
  when both are absent, all channels are zero. Colour alpha defaults255 and is
  distinct from object alpha. The current product uses rounded byte multiplication
  for the two alphas; e.g.37×160 becomes23, not160.
- BPC supports1,2,4,8,16 and defaults8. Each channel is bounded by2^BPC−1;
  decimal and `#` hexadecimal forms are supported. The standard describes fallback
  to default colour for invalid ranges; .NET's explicit invalid-input rejection
  is a strict-subset policy, not complete invalid-input parity.

Current Colors.cs already parses/scales all five BPC values for RGB/GRAY, supports
palette indexing, Value precedence and document default colour-space selection.
These are regression targets, **not new feature range**. CMYK remains explicitly
approximate only and profile/ICC/pattern/gradient handling remains separate.

Baseline line-style defaults are width.353, Butt cap, Miter join, empty dash,
offset0 and miter limit3.528 in Java/.NET. The inspected standard DrawParam
table/AnnexA.5 instead lists miter default4.234; that existing default discrepancy
is a separate policy/test issue, not a cause of these filled unstroked controls.
Core Path defaults are stroke enabled/black, fill disabled/transparent; core Text
defaults are fill enabled/black and stroke disabled/transparent. Object Alpha
defaults255. Paint flags, line defaults, colour alpha and object alpha must not
be collapsed into one inherited value.

### Executed original style/model/helper controls

`StyleReference.java` calls original StyleResolver/DrawParamResolver with an owned
lookup using original ColorConvert for validRGB8 samples. It is a helper-level
control, not a replacement AWT document-render test. Eleven actual styles show:

- Layer width2/blue reaches a primitive inside OBJECT→COMPOSITE→PAGEBLOCK scopes.
- Relative base width.7/red plus nearer Round join resolves as.7/Round/red.
- Inline colour(30,40,50) and object alpha.5 override the selected inherited style.
- Annotation starts a fresh document→ANNOTATION scope, not the body's Layer scope.
- A child DP containing only green fill resets Java width2 to.353 because its
  resolver materializes missing fields as defaults. Do not copy this into the
  .NET presence-aware typed cache or silently change existing Layer fallback.
- Java truncates cycle/missing-parent chains and returns partial styles; .NET's
  explicit failure plus bounded failure cache is an intentional safer difference.
- Raw Alpha on DrawParam is accepted by this permissive helper, then not inherited
  by StyleResolver. It is not a new permitted DrawParam or group-opacity feature.

`ColorReference.java` separately uses actual CanvasImageMaker.getColor,
ResourceManage and ColorConvert against a real small resource package:

| Valid input / rule | Actual AWT colour observation | Important distinction |
|---|---|---|
| Document DefaultCS=GRAY8, Value128, no explicit CS | ArrayIndexOutOfBoundsException | ResourceManage.getColorSpace(null) correctly returns DefaultCS30, but this AWT path bypasses that call when the colour has no explicit reference. |
| Explicit GRAY4, Value15 | RGB(15,15,15) | Normative normalized maximum is255; Java renderer ignores BPC scaling here. |
| Explicit RGB16, Value65535,0,32768 | IllegalArgumentException | Normative byte result is255,0,128; RGB helper returns raw65535,0,32768. |
| Value green plus Index0 pointing to blue | Green | AWT respects Value priority; ColorConvert.rgb instead returns palette blue. Do not use that helper as a universal colour oracle. |
| Index0 only | Blue | This selected palette lookup agrees. |
| RGB20,100,200 with colour Alpha37 | Java Color alpha255; model getter37 | The AWT conversion/style route loses colour alpha. RGB-only helper output is not itself an alpha contract. |
| Colour exists with neither Value nor Index | null | RGB helper returns zero channels; AWT null can later fall back rather than represent explicit zero colour. |

The model `CT_ColorSpace.getBitsPerComponent()` also returns1 when BPC is absent,
despite the normative/default comment8. Java StyleResolver falls back to black
for a text stroke even though the core CT_Text default comment is transparent.
These differences must remain explicit; original Java is not a blanket normative
oracle. None of these special colour cases occurs in the old no-DP225/109 inputs.

## Suggested bounded implementation and cache requirements

The useful next capability is **document-level Layer DrawParam inheritance into
an otherwise supported composite's leaves**. Existing SceneLayer retains the
host layer; ResolveStyle already has primitive inline→own DP Relative→Layer
resolution. The present composite guard rejects LayerDP before that chain runs.
Permit only resolved document/public resources with unambiguous identity; keep
wrapper own DP, inline colour/line state, Alpha<255, PageRes-only host DP and
scope-dependent shadowing refused. Plain groups remain identity. Annotation
document scope stays independent of host Layer DP.

Bounded caching must preserve semantics already correct in the product:

1. Cache immutable/raw-presence-aware drawing parameters and typed ColorSpaces,
   not a prematurely default-filled style or RGB colour detached from context.
   Explicit child colour replaces the entire colour; default its own absent Alpha
   to255 rather than inheriting the parent's Alpha/ColorSpace fields.
2. Distinguish raw descriptor identity from effective(scope,id). A missing parent
   in one effective catalogue cannot poison the same numeric ID in another.
   Scope aliases may share work only when their actual descriptors/context agree.
   Include DefaultCS when caching converted colours, or defer conversion until
   the context is known. Existing Relative max128 is a bounded policy, not Java's
   helper limit16 or a normative bound.
3. Cache cycle/depth/missing failures with finite admission, traversal/node/character
   work and identity keys. Repeated failures/hits must not evade return-clone and
   retained-index limits; clone results must not permit caller mutation of cached
   raw state. Count comments/PI/text as the existing snapshot model requires.
4. Preserve existing public constructor/Open signatures used by prior P2 probes.
   New reader-shared budgets need tests for successful alias reuse, missing/cycle
   cache keys, scope shadows, bounded clone-return loops and atomic failure.

Regression evidence should cover Layer fallback with no child DP; a child DP
that defines only colour; Relative overrides; inline fields; whole-colour
replacement and absence; explicit/default ColorSpace; every existing RGB/GRAY
BPC and palettes; Value+Index priority; separate colour/object alpha; two placements
with different Layer parameters; isolated annotations and every existing refusal.
These changes should not adjust alpha, placement or sampling to match the Java
reference bugs diagnosed above.

Original225 and109 buffers/hashes/thresholds and all prior visual failures stay
unchanged. `findings.json` is the high-level structured result;
`diagnostic-manifest.json` records actual calls and minimal OFD/PDF/PNG hashes.
The initially missing ColorConvert class was compiled unmodified from the pinned
source with the existing audited JDK/jars into a local reference-only directory;
the failed initial receipt and successful compile/source hash are both retained.
