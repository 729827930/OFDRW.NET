# Chinese paragraph outer margins

Self-generated Chinese form, explicit bundled OFL subset font, no external document or system-font search. Product/source is MIT; the embedded font follows [OFL.txt](OFL.txt) and [COPYRIGHT.txt](COPYRIGHT.txt). No new third-party source is included here.

`source-input.json` produces three pages with six measured boxes: left/right external margins 12/10mm, padding 2/3/2/3mm, uniform 0.5mm border and opaque light-blue padding background. Border X=20mm, width=62mm; content X=23.5mm, width=55mm. Left/center/right paragraph alignments are retained. The narrower input increases left margin to 40mm and produces six pages. `source-1.png` is the Native preview; `merged.svg` is a vector export.

Run from the repository root with the existing configured SDK environment:

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet run --project samples/Ofdrw.Cli -c Release -- layout-rich samples/documents/paragraph-margins/source-input.json /tmp/margins.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf /tmp/margins.ofd /tmp/margins.pdf
```

Use fresh output names. The independent probe `scripts/acceptance_paragraph_margins.py` exercises a published CLI from a fresh directory. It verifies raw XML geometry, actual FontTools line metrics, searchable PDF, blank external spacing, pagination, editing/rotation/merging and atomic refusal. Native and Cairo each match the shifted-body control at zero tolerance; these are same-backend comparisons. Control `ContentBox`, PDF `ArtBox` and preserved OFD area metadata intentionally differ, so the complete source/control PDF bytes are **not equal**. Their paint streams and all independently read PDF objects after only those expected area fields are normalized are equal.

Only existing unsplit paragraph boxes are covered. Negative margins, floats, nested Div, split boxes, clipping, complex shaping, OCR/redaction and full Java/API/visual parity are unsupported or unclaimed. Prior visual failures, platform/GUI/PDF-UA unverified scope and `NOT_VERIFIED` signature status remain. See [support details](../../../docs/PARAGRAPH-MARGINS.md).
