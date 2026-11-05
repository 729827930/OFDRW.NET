# Automatically paginated variation-sequence form

Two pages of original UVS fixture text with an OFL Chinese heading. The owned MIT rectangle font deliberately makes variant glyph choice observable; these are not real Han forms or an IVD registration claim. The body wraps by selected glyph width without separating a base and selector. `merged.ofd` contains the original plus a version with page1 rotated90 degrees.

Reproduce with `VariationFlowTests` and `scripts/acceptance_variation_flow.py`. The latter checks FontTools-derived wrapping and widths, extracted PDF source text, and native/RSVG/Cairo against manually positioned glyph controls within each backend at tolerance0. It does not establish cross-backend or full-library visual equivalence.

The embedded title font retains [OFL.txt](OFL.txt) and [COPYRIGHT.txt](COPYRIGHT.txt). The original rectangle font and generator are under the repository MIT license; see [fixture source](../../../tests/Ofdrw.Tests/Fixtures/VariationCmap/README.md). Product font bytes are embedded; no external font download is needed.
