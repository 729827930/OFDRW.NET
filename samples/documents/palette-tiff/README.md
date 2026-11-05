# Chinese palette TIFF form

Self-generated two-page OFD: an embedded1/2/4/8-bit-capable palette decoder is
exercised here with a4-bit Deflate TIFF, Chinese template text, an affine clipped
image with alpha and an image annotation. `control.ofd` uses independently
authored equivalent PNG pixels. `merged.ofd` contains the actual CLI rotated/
duplicated3-page document followed by the original2-page source.

The source TIFF and all44small inputs/oracle PNGs are in
`tests/Ofdrw.Tests/Fixtures/PaletteTiff`; generator is
`tests/reference/generate_palette_tiff.py`. `source.pdf`, `source.svg`, native/
Cairo previews and merged outputs record this run. These are same-backend
controls, not cross-backend pixel equality. The nonintegral16-bit ColorMap
Java comparison remains a strict139-channel/max1 failure; see
[scope and evidence](../../../docs/TIFF-PALETTE.md).

Owned source and generated test content use the repository MIT license. The
small embedded CJK fixture retains its separate OFL.txt and COPYRIGHT.txt here;
those font terms do not relicense the repository.
