# TIFF image direction normalization

The shared TIFF decoder accepts Orientation1–8 on its existing single-IFD,
strip-based formats and returns top-left display pixels. Previously any non1
value prevented document-resource display and conversion. This now covers
mirrors and quarter-turns for scanned images without a new runtime dependency.

Directions5–8 exchange output width/height. The operation permutes complete
RGBA8 pixels exactly, without interpolation or a second color conversion.
Image-page import, native rendering, PDF/SVG, Flow/Canvas and image annotations
all consume this shared result. OFD resource bytes are preserved where the
existing API preserves them; image-page import already transcodes TIFF to PNG.
JPEG EXIF handling remains opt-in and unchanged.

## Scope and safety

The Orientation field must be a single SHORT value1–8 (absent means1). Wrong
value/type/count, duplicate tags, malformed ranges and existing unsupported
format semantics refuse. This does not add tiles, multipage/BigTIFF, ICC,
TIFF alpha or new compression formats. Stored strip geometry and prediction are
decoded before the permutation, so codec row boundaries are unchanged.

Non1 directions reserve an additional8work units per pixel before allocating
the original output: one complete RGBA read and write. A second RGBA buffer is
bounded by the existing4M pixel limit (at most16MiB extra); this is not a constant
memory decoder or a process RSS guarantee. Direction1 uses the previous buffer
and work count. Work/byte/pixel limits remain unchanged. Input bytes are not
modified; returned buffers are independently owned.

## Semantics and independent evidence

Pinned OFDRW `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`,
`ofdrw-reader/src/main/java/org/ofdrw/reader/ResourceManage.java:getImage`, delegates
ordinary image resources to ImageIO; PDFBox likewise consumes decoded image
pixels. This managed adapter fills a bounded image-format gap, not complete
ImageIO or Java orientation parity.

The TIFF direction identities were checked against the primary
[LibTIFF tag definitions](https://gitlab.com/libtiff/libtiff/-/raw/master/libtiff/tiff.h)
(`TIFFTAG_ORIENTATION`, `ORIENTATION_*`). The eight output transforms are identity,
horizontal mirror, half-turn, vertical mirror, main-diagonal transpose,
clockwise quarter-turn, opposite-diagonal transpose and counterclockwise
quarter-turn. The TIFF documentation distinguishes metadata tag support from
application use; no libtiff-wide automatic orientation claim is made.

Tests use9existing owned codec fixtures across all7decoder output routes and
8directions, including non-square dimensions, both byte orders, component planes,
packed bits, palette, prediction and fax. Expected PNGs derive from the prior
independent source pixels with Pillow transpose operations, not the product
TIFF decoder. A separate six-pixel, manually enumerated permutation test checks
every direction. Fresh Pillow TIFF decoding then checks the encoded inputs
independently. No new Java decoder parity test was run.

`tests/reference/generate_oriented_tiff.py` regenerates small fixtures without
modifying the source vectors. `OrientedTiffTests` covers exact work budgets,
truncation, invalid tag forms, failed registration identity, Canvas cropping,
Flow, imported dimensions and Chinese template/annotation/edit/merge workflows.
`scripts/acceptance_oriented_tiff.py` exercises published CLI outside the SDK PATH,
checks decoded pixels/PDF image streams and Chinese text, and compares actual
and equivalent PNG documents within Native, RSVG and Cairo at zero tolerance.
See [recorded results](verification/increment-213-oriented-tiff.json).

The historical `Tiff/bad-orientation.tif` input is retained byte-for-byte. Its
old decoder and image-import refusal assertions are replaced by positive exact
3x2-to2x3 pixel checks;
new0/9/LONG/count2 fields still refuse. Frozen old results are not rewritten.
Other old strict visual/Java failures remain unchanged. Overall migration,
cryptographic signatures, Windows/macOS, browser/GUI, PDF/UA and broad
interoperability remain incomplete or unverified.
