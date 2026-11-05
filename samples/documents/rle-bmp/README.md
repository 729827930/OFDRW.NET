# Chinese RLE BMP form

Two-page owned Chinese form with RLE4/RLE8 palette images, affine placement and
alpha. `control.ofd` uses independent authored PNGs. The five-page merge contains
a rotated/duplicated form and the original two pages. Native/RSVG/Cairo controls
and original PDF RGB streams were checked; this is not cross-backend equality.

The source and image formulas use repository MIT terms. The embedded Chinese
subset retains [OFL.txt](OFL.txt) and [COPYRIGHT.txt](COPYRIGHT.txt).
Reproduce with `RleBmpTests` and `scripts/acceptance_rle_bmp.py`.
[Supported subset and retained Pillow failures](../../../docs/BMP-RLE.md).
