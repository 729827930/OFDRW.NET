# Unicode variation sequence form

The two-page source uses an OFL CJK template title and the original MIT rectangle UVS fixture for U+4E00/E0101, U+4E8C/E0100, U+20000/E0101 and A/FE00. Rectangle shapes intentionally make variant selection observable; they are not authentic Han glyphs or an IVD registration claim. The control manually specifies glyph IDs and positions with the same Unicode source. The merged sample includes rotated/duplicated pages.

Generated and checked by `VariationCmapTests` and `scripts/acceptance_variation_cmap.py`: source Unicode including selectors survives PDF extraction; same-backend Native/RSVG/Cairo controls match at zero tolerance. This does not close older cross-backend visual failures. The embedded title font retains [OFL.txt](OFL.txt) and [COPYRIGHT.txt](COPYRIGHT.txt); the original rectangle font is covered by the repository MIT license.
