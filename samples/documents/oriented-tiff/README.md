# Chinese form with oriented TIFF resources

Owned two-page form: Chinese template heading, an affine clipped transparent
image object, and an image annotation. The source TIFF is a4-bit palette,
row-separated PackBits image whose Orientation7 normalizes19x5stored samples to
5x19display pixels. `control.ofd` uses the independently transformed PNG.

The merged document contains the actual CLI rotated/duplicated3-page form
followed by the original2pages. PDF original image streams and same-backend
native/RSVG/Cairo output were checked at zero tolerance. This does not imply
all backends, TIFF formats or Java versions are pixel-identical.

Fixtures and generator are `tests/Ofdrw.Tests/Fixtures/OrientedTiff` and
`tests/reference/generate_oriented_tiff.py`. Run `OrientedTiffTests` and
`scripts/acceptance_oriented_tiff.py` for reproduction; no full recovery copy is
required. [Scope and evidence](../../../docs/TIFF-ORIENTATION.md).

Owned generated source/content use repository MIT terms. The small embedded CJK
font retains separate OFL.txt/COPYRIGHT.txt here; those font terms do not
relicense the repository. No private business documents or downloaded fonts.
