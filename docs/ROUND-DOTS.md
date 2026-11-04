# Round-cap dotted strokes in native rendering

Native preview now accepts the bounded dotted-pen form `Cap="Round"` with
`DashPattern="0 gap"`, where gap is finite and positive and LineWidth is positive.
Previously the existing reader/writer accepted this form and PDF/SVG emitted it,
but native rendering rejected every zero dash entry. This repairs that native
compatibility gap, including the shared pen expansion used by stroked text and
stroked Path/Text clips. It does not change the PDF or SVG exporter.

```csharp
var style = new GraphicStyle(LineWidth: 2) {
    Cap = "Round", DashPattern = [0, 8], DashOffset = 0
};
page.AddPath(PathData.Parse("M 10 20 L 90 20"),
    new(0, 0, 100, 80), stroke: true, fill: false,
    strokeColor: new(0, 0, 0), style: style);
```

For TextObject, pass the pen through `AddDrawingParameters` and the existing
`GraphicStyle.DrawParameter` reference. Inline TextObject Cap/Dash attributes
are still outside the reader's supported subset. `Canvas.SetLineDash` retains
its existing positive-entry admission; this addition does not extend that API.

## Geometry and refusal boundary

Distances follow the existing flattened source path. Each moveto resets phase;
successive line segments carry the unused spacing rather than restarting it.
The existing managed modulo normalizes signed offsets. A dot at a segment
vertex is emitted at the next segment's start, and the terminal path endpoint
is excluded: the interval is `[0, pathLength)`. A closed subpath does not double
its initial dot. Dots are source-space pen circles transformed by the full CTM,
so a shear or unequal scaling transforms their shape too. Their union is
composited once, preserving object opacity at overlaps and existing clipping.

This is based on pinned
[DrawStyle.java](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-converter/src/main/java/org/ofdrw/converter/renderer/DrawStyle.java)
at `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, whose `toStroke` delegates to
JDK BasicStroke, and the original Graphics2DRenderer stroke call. The directly
compiled DrawStyle/public JDK shape was queried independently for the tested
centers and endpoint behavior. The [SVG2 dashing specification](https://www.w3.org/TR/SVG2/painting.html#StrokeDasharrayProperty)
also describes round zero-length dashes, per-subpath reset and the half-open
walk. It is supporting cross-format evidence, not a claim of complete OFD
normative conformance. Java comparison uses normalized nonnegative phases;
raw negative-phase Java constructor behavior is not matched.

Existing curve flattening and the polygonal circle approximation remain.
There is no exact analytic curve-length or complete antialiasing-edge guarantee.
Other zero-entry arrays, Butt/Square zero dashes, zero-length source subpaths
and hairlines remain explicitly unsupported in native preview. Positive-entry
dash and solid algorithms are unchanged.

At most16,384 candidate dots are allowed in one pen expansion across all its
subpaths, charged before building circles. Existing page point/work/scan/exact
geometry budgets are retained. Non-distinct phase, nonadvancing subdivisions,
identical successive centers within a segment and loss of positive spacing
debits across short segments refuse explicitly. Independent review identified
the last defect in the first implementation; a50-fold tiny-segment regression
now rejects it instead of silently losing a dot. No epsilon, enlarged click
area, hard clip or resource-limit increase is used.

## Actual verification and remaining PDF differences

Linux, SDK10.0.403/.NET10.0.14, env42 with certificate generation disabled:

- Before the implementation the targeted suite had1 pass/5 failures at native
  zero-entry rejection. Final targeted suite is8/0; final full suite is1262/0.
  The ordinary published CLI acceptance ran23 checks successfully.
- The real two-page Chinese sample exercises template/Composite/PageBlock,
  shear/clip and dotted stroked text. Actual duplicate/rotate and merge produce
  three/five pages. Independent pypdf extraction retains the declared Unicode.
- Fraction geometry and the directly compiled original DrawStyle agree at
  34,376 selected core/exterior pixel locations. Native RGB matches those
  locations at tolerance0. Deliberately excluded antialiasing edges are not
  claimed as passes. The pre-existing positive-dash sample's entire native PNG
  is byte-identical to the old159 publication.
- On the identical new OFD, old159 native rendering refuses; final native
  succeeds. PDF and SVG raw bytes are identical between old159 and final161
  export, including the original dash arrays/phases. No existing vector
  behavior was silently replaced by this native feature.
- Other zero modes, dense-budget input and existing output paths refuse with
  no new partial output; existing sentinel bytes survive. Draft test errors
  (inline text pen placement and omitted fill color) are retained separately.

The **strict new visual probe still exits1**. Its functional checks pass, but
its PDF core/exterior subset does not:

| Row / normalized phase | Native different channels/max | Cairo | Splash |
|---|---:|---:|---:|
| 20 / 0 | 0/0 | **180/255** | **111/4** |
| 35 / 2 | 0/0 | 0/0 | **93/4** |
| 50 / 6 | 0/0 | 0/0 | **102/3** |
| 65 / 0, overlapping alpha | 0/0 | 0/0 | **141/2** |

Cairo25.03.0's first row includes an extra terminal circle at X=90 while the
native/direct-Java half-open geometry excludes it. Splash25.03.0 has the four
separate differences above; their remaining coverage/quantization causes are
not fully located and are not all attributed to that endpoint. Original inputs,
expectations and zero tolerance are unchanged. This documents an outstanding
PDF interoperability problem, not full cross-backend visual acceptance or a
claim that every PDF reader is defective. PDF output remains available with
this limitation; users needing exact native/PDF endpoint equality must account
for it. No PDF endpoint workaround was added in161. The later explicit
[SourceCircles option](PDF-SOURCE-DOTS.md) avoids the tested Cairo endpoint
difference for bounded unfilled polyline paths; it preserves default output
and does not resolve the remaining Splash gates.163 did not cover zero-dashed
glyph/clip pens;164 separately adds [glyph strokes and explicit Q/B flattening](PDF-CURVE-DOTS.md),
while zero-dashed clip pens remain unsupported.

Replay: `scripts/acceptance_round_dots.py`; the directly compiled reference
harness is `tests/reference/RoundDotOracle.java`. Evidence is under
`artifacts/local-increment-161`, `artifacts/round-dots-161-final` and
`artifacts/round-dots-161-final-probe`. The initial first-mismatch failure and
pre-review-guard source are retained. The final probe only collects all failed
gates before exiting; it did not alter the inputs, sample predicate or tolerance.
The small [Chinese sample](../samples/documents/round-dots/README.md) includes
the native preview and its explicitly limited PDF.

Old unrelated visual gates remain at their original thresholds; the
[original105 case closed in160](VISUAL-STATUS.md) is not relabeled unresolved.
Signatures remain NOT_VERIFIED. Windows/macOS, GUI/HTML, PDF-UA and broad OFD
interoperability remain unverified. Inventory remains14 modules:0 Complete,
9 Partial,5 Pending;570 source mappings:212 Partial,358 Pending,0 Complete.
These counts do not measure feature completion. No full recovery copy, source
bundle, push or deployment is added for this change. Source is retained in
local Git with changed-blob readback and the existing154 recovery baseline.

Explicit **solid** Round zero-L point markers are a later, separate native subset;
see[POINT-MARKERS](POINT-MARKERS.md). The dotted zero-length-source refusal and
this document's historical results remain unchanged.
