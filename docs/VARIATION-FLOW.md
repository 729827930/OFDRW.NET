# Opt-in variation-sequence paragraph flow

`FlowDocument.AddVariationParagraph(text, style)` connects the existing cmap14
lookup to automatic plain Latin/Han wrapping, alignment and pagination. A base
plus a declared selector is measured as one selected glyph and cannot be split
between lines or pages. The original normalized UTF16 source survives OFD and
searchable PDF export; this is source text, not OCR or visible-text extraction.

```csharp
var flow = new FlowDocument(new(120, 100, 8, 8, 8, 8));
var font = flow.AddFont("Caller licensed UVS font", fontBytes);
flow.AddVariationParagraph("一\U000E0101", new(font, Size: 5,
    FirstLineIndent: 10, OrphanLines: 2, WidowLines: 2));
flow.Write("new.ofd");
```

The existing CLI exposes this explicitly:

```sh
dotnet artifacts/published/Ofdrw.Cli.dll layout-text caller-font.ttf input.txt new.ofd \
  120 100 --unicode-variations --orphans 2 --widows 2
```

The normal `AddParagraph` / `layout-text` path keeps its original behavior.
Without selectors the opt-in path produces identical package bytes for the tested
ordinary Latin/Han text and three alignments. CRLF/CR normalize to LF, and trace
offsets refer to that normalized text. Empty content and trailing hard breaks
retain existing flow semantics. The CLI still splits paragraphs on blank lines.

## Implementation and bounded scope

Selected hmtx advances and selected outline bounds feed the existing wrapping
algorithm. CGTransform mappings preserve base+selector source spans. DeltaX uses
the **output glyph sequence** after mapping; surplus source-scalar slots are zero.
Mixing ordinary glyphs and UVS must not insert spurious advances for selectors.
Keep-together, indent, alignment, line spacing, orphan/widow controls and margin
headers retain the existing paragraph behavior.

Undeclared sequences, lone/repeated selectors, invalid UTF16, unsupported base
scripts/marks, excessive line width or resource budgets fail before output.
There are at most1024 variation mappings per line, alongside the existing16384
source-scalar/output-glyph and32768 UTF16 line admission. Font parsing is charged
conservatively before lazy cmap14 lookup (1,056,768 work units once per font plus
128 per query) against FlowLimits.MaxWork; all raw source scalars count even when
two scalars become one glyph. A failed write/build does not replace an existing
file. This does not add a transactional guarantee to arbitrary output streams.

This is an opt-in **plain paragraph** capability. It does not enable GSUB/GPOS,
legacy kern, BiDi, complex-script shaping, full IVD registry selection, font
fallback, rich/table/boxed/positioned variation flow or UVS margin headers.
The caller supplies a licensed embeddable font declaring the exact sequence.

## Fixed upstream and verification

Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`:
`ofdrw-layout/src/main/java/org/ofdrw/layout/element/Paragraph.java` splits text
spans into flow lines; `TxtGlyph.java` stores one Java `char` and derives its
width from that character. The existing .NET flow is already a bounded adapter.
This sequence-aware extension is explicitly additional .NET behavior; it does
not claim complete Java layout equivalence or promote a module/file to Complete.
The underlying normative mapping is documented in [Unicode variations](UNICODE-VARIATIONS.md).

On Linux SDK10.0.403/runtime10.0.14, the product passed1611/1611 standalone tests
and23 publish checks. Final4 targeted cases also cover mixed ordinary/UVS spacing
and exact1024/1025 mapping admission. FontTools independently derives8 line
breaks, UTF16 offsets, widths, alignment and two-page placement. The published
CLI ran49 calls from an empty PATH/fresh working directory;16 PDF pages retained
original source and24 Native/RSVG/Cairo same-backend controls had zero differing
channels. They compare the automatic flow to separately positioned glyphs,
not one backend to another. Older visual failures remain unchanged.

Run `VariationFlowTests` or the whole standalone suite, then
`scripts/acceptance_variation_flow.py` using the published/assets directories
from `scripts/acceptance.py`. See [setup](handoff/SETUP.md),
[compact results](verification/increment-217-variation-flow.json) and the
[tracked Chinese sample](../samples/documents/variation-flow/README.md).
The independent tools are test-only; runtime remains pure managed BCL.
No cold-clone SDK retry, browser retry, CI API access or repeated recovery clone
was performed. Existing blocked/unverified boundaries remain recorded.
