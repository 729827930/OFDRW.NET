# Explicit font-width compatibility for missing DeltaX

`TextAdvanceMode.FontMetrics` renders missing/empty `DeltaX` using the preceding
output glyph's embedded SFNT horizontal advance. It helps documents authored
for the pinned Java AWT renderer, whose implicit spacing otherwise appears
overlapped under this project's model-zero policy. **It is explicitly opt-in.**
Existing Native/PDF APIs still use `DeclaredOffsets`: missing X gaps are zero.
SVG retains its existing default refusal for multi-scalar TextCode with neither
delta attribute. No source XML, font, object boundary or extraction coordinates
are rewritten. No new OFD private property is emitted.

The upstream behaviors conflict. Pinned
[TextCode.java](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/text/TextCode.java)
documents absent X gaps as no displacement, whereas
[AWTMaker.java](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-converter/src/main/java/org/ofdrw/converter/AWTMaker.java)
actually estimates absent gaps with the previous output glyph's width and its
font matrix. This option selects that bounded renderer compatibility behavior;
it is not advertised as the single normative interpretation of all OFD text.
Independent review rejected an initial candidate that changed the default.
That uncommitted candidate, its passing tests and the correction are retained
as investigation evidence, not the delivered default.

## Using the option

All output paths must be new. The shared CLI flag applies to one render/export:

```sh
Ofdrw.Cli render source.ofd 1 400 320 font.png --missing-deltax font
Ofdrw.Cli convert-pdf source.ofd font.pdf --missing-deltax font
Ofdrw.Cli export-svg source.ofd 1 4 font.svg --missing-deltax font
```

Omitting the flag or selecting `--missing-deltax declared` keeps existing
behavior. Unknown values, duplicate flags and incomplete options refuse.
Existing background/stroke-boundary and PDF page-selection options remain
independent. PNG batch export and HTML do not gain this policy in this change.

```csharp
var rgb = PageRasterizer.RenderWithOptions(reader, 1, 400, 320,
    new PageRasterOptions { TextAdvances = TextAdvanceMode.FontMetrics });
var physical = PageRasterizer.RenderAtPixelsPerMillimeterWithOptions(reader, 1, 4,
    new PageRasterOptions { TextAdvances = TextAdvanceMode.FontMetrics });
var pdf = PdfExporter.BuildWithOptions(reader,
    new PdfExportOptions { TextAdvances = TextAdvanceMode.FontMetrics });
var svg = SvgPageExporter.Build(reader, 1,
    new SvgPageOptions { TextAdvances = TextAdvanceMode.FontMetrics });
```

Native options also carry document index, opaque background and the existing
stroke boundary policy. Each operation fixes its text policy in its own state;
there is no global mode or cross-export placement cache. Existing method and
record constructors remain compatible. Unknown enum values refuse before any
caller stream bytes are written.

## Precise subset and limits

For missing or whitespace-empty DeltaX, each TextCode starts at its own effective
explicit/inherited X origin. From the second output glyph onward, the previous
glyph's `hmtx.AdvanceWidth / UnitsPerEm * Size` is added to X. A zero width uses
one em, following the pinned AWT heuristic. Empty outlines still supply their
width and consume a position. A count-changing single-output CGTransform uses
the previous actual output glyph, rather than a consumed source scalar.

Explicit DX, including zero, negative values and repeated deltas, retains its
existing meaning. DY remains explicit/zero; HScale and CharDirection affect
glyph ink without scaling or rotating these X steps. This is not vertical
layout, kerning, ligatures, mark placement, BiDi or general shaping. Existing
multi-glyph batches still require explicit DX; the option does not silently
admit them. Missing embedded fonts/glyphs still reject without system fallback.

The same policy reaches supported stroked text and Text clip layout, templates,
PageBlocks and Composite resources. SVG's other clip restrictions are unchanged.
Glyph/UTF16/font/outline and caller work limits do not increase. Each additional
metric step is charged. Nonfinite, out-of-range (>1e9mm magnitude) or rounded-
away/nonadvancing positions refuse. Supported SFNT units/metrics are used;
arbitrary/nonstandard CFF font matrices remain outside this implementation.

Literal source-baseline extraction remains a separate model-based API. This
change does not make it rendered-glyph selection, OCR or redaction. The probe
does not claim a newly executed source-extraction-coordinate comparison.

## Actual verification and retained false results

On Linux, SDK10.0.403/.NET10.0.14, env42, disabled certificate generation:

- Initial valid targeted cases reproduced0/7; final explicit-policy cases10/0.
  Final full suite is1272/0, plus23 published CLI acceptance checks. The old SVG
  missing-deltas refusal remains tested; malformed `g 0 1` also refuses.
- FontTools independently checks all four real Chinese TextCodes against the
  embedded font's hmtx. pypdf verifies24 visible glyph-local matrices (17/7 on
  the two pages). These matrix checks do not include parent Boundary/Composite
  or page transforms; actual rendered comparisons cover the complete scenes.
- Two whole native source/control pairs and four same-PDF-backend pairs
  (Cairo25.03.0 and Splash25.03.0, two pages) are zero-difference. Base PDF and
  SVG source/control bytes are identical. Native edit/merge pairs also match;
  actual CLI outputs have3/5 pages and retain Unicode.
- New declared/default native PNG and PDF are byte-identical to old161 outputs.
  Declared versus font-width native comparison remains **false:6246 channels,
  max255**. That demonstrates the intentionally different modes, not a default
  regression or a failure silently reclassified as a pixel pass.
- The exact original Java `estimateAdvanceWidth` body is separately compiled
  with a minimal width carrier fed by actual independent metrics. It is not a
  complete original AWT/FontBox renderer. Eight of nine numerical cases are
  binary64-equal; width700/1000×10 remains **false**: Java reciprocal multiplication
  gives7.000000000000001, managed division first gives7. No pixel tolerance was
  changed, nor is arbitrary font-matrix/Java floating-point parity claimed.
- Edited/merged raw PDF byte equality is also retained **false** because each
  independently generated document receives its own DocID. A separate byte
  relation proves the32-character IDs are the only differing bytes, including
  all other streams/xref/metadata. Neither PDF was rewritten or normalized on
  disk. This structural relation does not replace a failed visual threshold.

The first CLI probe exposed the old SVG admission guard. The final probe then
finished37 calls before its incorrect raw-PDF identity assertion after editing.
Its failed report/log remains untouched. A small completion supplement verifies
the existing outputs and performs only the four remaining refusal calls; no
render or full test run is repeated for that harness correction. Combined final
work is41 calls, including5 expected refusal exits; final visual relation checks
are zero. Early test-source compilation mistakes are also retained.

Replay: `scripts/acceptance_natural_advances.py`. Current evidence is
`artifacts/natural-advance-162-final`,
`artifacts/natural-advance-162-final-probe/completion-report.json` and
`artifacts/local-increment-162`. Small licensed source/control/preview files are
in [natural-advances](../samples/documents/natural-advances/README.md).

All [round-dot PDF failures](ROUND-DOTS.md), other frozen visual failures and
original thresholds remain. No new full recovery tree, source bundle, binary
reproduction claim, upload or deployment is made. Local Git source and the154
baseline remain. Signatures are NOT_VERIFIED; Windows/macOS, GUI/HTML, PDF-UA
and broad OFD interoperability remain unverified.14 modules stay0 Complete,
9 Partial,5 Pending;570 source mappings stay212 Partial,358 Pending,0 Complete.
