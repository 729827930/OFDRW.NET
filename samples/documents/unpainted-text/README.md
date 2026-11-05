# Chinese form with a nonpainting source text layer

Self-generated two-page OFD: colored image background, Chinese template heading,
visible `AB`, and unpainted `中文A` body, `中文B` template and `中文C` nested Composite
text. `control.ofd` omits only the unpainted objects. Actual CLI edits rotate and
duplicate page1, then merge those3pages with the original2pages in `merged.ofd`.
`blank-90.ofd` contains only unpainted oriented text; its PDF is visually blank
but its `中文A` source text remains extractable.

The source, PDF, first-page SVG/native/Cairo previews and merged files are small
outputs from the recorded run, not third-party business data. Same-backend
actual/control pages are exactly equal; no broad cross-backend parity is claimed.
SVG retains metadata, not selectable text. **None of these operations is
redaction or OCR.** See [scope and verification](../../../docs/UNPAINTED-TEXT.md).

Owned code and generated content use repository MIT terms. The embedded owned
CJK test font retains its separate OFL.txt and COPYRIGHT.txt here; those terms
do not relicense the repository. Recreate using UnpaintedTextTests and
scripts/acceptance_unpainted_text.py; no permanent full recovery tree is needed.
