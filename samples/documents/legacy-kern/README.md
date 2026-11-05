# Chinese form with explicit legacy kerning

Two pages contain an OFL Chinese template heading and original rectangle-font
AVA text with legacy horizontal kerning, alpha, affine placement and0/90degree
glyph direction. `control.ofd` independently supplies the explicit4.8/5.2mm
gaps. The five-page merge contains a rotated/duplicated three-page form and the
original two pages. PDF text extraction and Native/RSVG/Cairo same-backend
manual-control comparisons were actually checked.

The rectangle font and sample content use repository MIT terms. The Chinese
font retains its separate [OFL.txt](OFL.txt) and [COPYRIGHT.txt](COPYRIGHT.txt).
No private documents or downloaded font files were added.

[Supported subset and retained HarfBuzz override failures](../../../docs/LEGACY-KERN.md).
`LegacyKernTests` and `scripts/acceptance_legacy_kern.py` reproduce the sample.
