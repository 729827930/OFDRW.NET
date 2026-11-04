# Explicit source-circle PDF export

`PdfRoundDotMode.SourceCircles` is a bounded PDF export option for unfilled
polyline paths with `Cap="Round"` and `DashPattern="0 positiveGap"`. It writes
the source dot placements as compound circle outlines rather than relying on
the PDF reader's zero-length dash stroker. **Default `PdfDashes` is unchanged.**

On the exact original161 first-page input and selected zero-tolerance pixels,
this avoids the observed Cairo25.03.0 terminal-circle mismatch. It does not
solve the remaining Splash25.03.0 pixel differences or establish complete
cross-backend visual equivalence. No tolerance, input, radius or clipping box
was adjusted to make the comparison pass.

```csharp
var pdf = PdfExporter.BuildWithOptions(reader, new PdfExportOptions {
    RoundDots = PdfRoundDotMode.SourceCircles,
    PageIndexes = new[] { 0 }
});
```

```sh
Ofdrw.Cli convert-pdf samples/documents/round-dots/dots.ofd new.pdf \
  --pages 1 --round-dots source
```

Output must not exist. Omitting the flag or selecting `--round-dots pdf` retains
literal PDF dashes. The original two-page sample contains a zero-dashed glyph
pen on page2; **whole-document SourceCircles conversion refuses**. The command
above deliberately selects page1. This is not a successful conversion of the
complete original document, nor an implicit omission of unsupported content.

The later [explicit curve-flatness extension](PDF-CURVE-DOTS.md) converts that
complete two-page sample when additionally requested with
`--round-dot-flatness .001`. Without this extra approximation choice, the curved
glyph still refuses; the strict-linear command above retains its original scope.

## Geometry, alpha and rejection boundary

Only M/S moveto, L and C close paths are admitted. Phase is normalized with the
existing managed modulo, reset for each subpath, and carried across segments.
Placements use `[0, pathLength)`, so the terminal dot is omitted and a closed
start is not emitted twice. The tested floor comes from the pinned
[DrawStyle/JDK reference](ROUND-DOTS.md), not a claim of unique normative OFD/PDF
endpoint semantics for every renderer.

Each circle is represented by four cubic segments in source pen coordinates.
This is a circle approximation, not an analytic-circle or full-AA guarantee.
The existing object, template/Composite, page and clip transforms apply to it.
All circle contours have the same winding and are filled once with nonzero
winding, using Stroke RGB and Stroke×object opacity. Overlapping dots therefore
union before alpha compositing. Existing Boundary/SMask clipping remains;
no new hard clip or background-colored covering shape is inserted.

In the original163 floor, filled-and-stroked paths, curves/arcs, hairlines,
zero-length subpaths, other zero-entry arrays and zero-dashed text/clip pens
refuse in SourceCircles mode.164 separately admits linear glyph strokes and
explicitly flattened Q/B curves; arcs/clip pens still refuse.
The current clip validator also refuses a clip Area's zero-entry pen even if
that pen would be unused by a fill-only Area. Other positive-dash/solid pens
still use the previous exporter. Unsupported cases do not silently fall back
to literal dashes. A fresh moveto is required after a closed subpath.

Limits are16,384 candidate dots and32,768 source points per expansion, plus
existing PDF work/content/stream/output caps. Candidates and source traversal
are charged; nonfinite/unrepresentable phase, radius underflow, nonadvancing
subdivisions or lost positive distance debits reject. All geometry is built
before any caller stream/file output; unsupported inputs leave outputs intact.

## Measured results, including failures

The original161 OFD, PDF, query files and expectations are retained. Each row
uses the same8,280 or9,536 selected native8×8 core/exterior locations at
tolerance0; full antialiasing edges are not claimed. Current actual output:

| Row | Default Cairo | SourceCircles Cairo | Default Splash | SourceCircles Splash |
|---|---:|---:|---:|---:|
| 20 | **180/max255** | 0 | **111/max4** | **93/max4** |
| 35 | 0 | 0 | **93/max4** | **99/max4** |
| 50 | 0 | 0 | **102/max3** | **81/max3** |
| 65 | 0 | 0 | **141/max2** | **150/max2** |

Some Splash counts increase in the optional representation. Those comparisons
remain false; this option is not promoted as a universal visual improvement.
The completed strict probe still exits1 (`functionalPassed=true`,
`strictVisualPassed=false`). Default current PDF bytes match both162 and the
original161 PDF exactly, and native output bytes remain unchanged.

An independent minimal raw PDF using literal `[0 gap]` strokes exactly reproduces
the original Cairo180/max255 and all four original Splash counts. A separate
minimal raw PDF with explicit circles makes all four Cairo rows zero, while
Splash still differs (93/90/81/159 channels, max4/4/3/2). These raw controls omit
the title and isolate the four line scenes; they are not whole-document passes.

For one concrete raw-circle control pixel `(67,79)`, exact rational arithmetic
on the actual declared page/CTM decimals bounds the combined intersection of
all circle control-point boxes with the pixel cell to zero area. Cubic curves
lie inside their control-point hulls. Cairo returns255; Splash returns251.
This proves that this tested Splash pixel is not equivalent to exact-decimal
geometry with pixel-cell area coverage. Internal coordinate quantization,
filtering or coverage approximation remain possible; no full Splash-source
cause or requirement that PDF use that area filter is asserted. Native's8×8
sampling is not thereby proven correct for every edge. Hard clipping would
conceal this difference rather than establish equivalent rasterization.

Other executed verification:

- Targeted7/0, full standalone1279/0 and23 published CLI checks on
  Linux/SDK10.0.403/.NET10.0.14, env42 and disabled certificate generation.
- pypdf reads exactly57 local circle starts,228 cubic segments and4 union fills
  on the selected page. Original title Unicode survives. Tests cover phases,
  endpoint neighbors, vertices/closed paths, transparency, CTM/clipping,
  templates/Composite, editing/merge, refusal/enum/budget and atomic output.
- Real CLI explicitly removes the unsupported original page2, then duplicates
  and rotates the remaining page: a two-page edited output and four-page merge
  export in source mode. This does not claim preservation of the removed page.
- The initial probe's draft `delete` command was invalid; the actual API is
  `remove` with a pages array. Original bad plan/log/report remain. Only the
  five pending edit/merge calls were then run; existing renders were reused.
  Total actual calls18 include that one draft error,3 expected refusal exits
  and14 successful calls. Four separate independent raw-control renders are
  counted separately. Expected refusals and the draft error are not passes.

Replay: `scripts/acceptance_pdf_source_dots.py`. Current evidence is
`artifacts/local-increment-163`, `artifacts/pdf-source-dots-163-acceptance`, and
`artifacts/pdf-source-dots-163-probe/completion-report.json`. Small output PDFs
and previews are in [pdf-source-dots](../samples/documents/pdf-source-dots/README.md).
The raw-control report's original `passed` flag denotes completed execution;
`raw-control-status.json` explicitly records that its visual gates remain false.

No new recovery tree, source bundle or binary-reproduction claim. All prior
visual false gates, [font-width mode limits](TEXT-ADVANCE-MODES.md) and signature
NOT_VERIFIED remain. Windows/macOS, GUI/HTML, PDF-UA and broad interoperability
are unverified.14 modules remain0 Complete/9 Partial/5 Pending;570 source
mappings remain212 Partial/358 Pending/0 Complete. No push or deployment.
