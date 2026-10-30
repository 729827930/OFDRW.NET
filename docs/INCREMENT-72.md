# Increment72 — selected classic TIFF images and a Gray color fix

Classic TIFF6 single-image resources now decode in managed .NET: both byte orders,
unsigned8-bit Gray0/1 or chunky RGB2, one or multiple uncompressed strips. Logical
strip order is independent of physical order/gaps; the IFD may follow pixels.
`TIF` normalizes to `TIFF`. Fixed registration validates before consuming an ID;
standalone flow/shared cell assets, reader resources, native/PDF and edit/merge use
the actual decoded payload. `decode-tiff input.tif new.png` runs without Java.

This is not complete Baseline TIFF. BigTIFF, additional IFDs, compression including
CCITT/LZW/PackBits/Deflate, tiles, other depths, planar data, alpha, non-top-left
orientation and ICC/transfer/colorimetry extensions explicitly refuse. Overlapping
metadata/structural/strip storage is a rejected subset even where shared storage
might be meaningful. Descriptive metadata and resolution fields are range-checked;
physical layout uses explicit caller dimensions, not automatic DPI sizing. Byte,
pixel, tag, strip and work budgets precede materialization; all offsets/counts use
wide checks before slicing or allocation. This is no general TIFF validator.

Fixed upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` evidence includes
`layout/engine/ResManager.java` ordinary image registration and `pictureFormat`
(TIF→TIFF), `layout/element/Img.java` and converter `PdfboxMaker.java` image reads.
The .NET adapter uses caller bytes/explicit resources. Upstream filesystem copying,
path caches, mutable shared resources and DrawParam APIs are not reproduced.
Original codec and synthetic fixtures are MIT project work; no third-party codec,
TIFF specification text or outside test picture is copied. Existing font/OFL and
actual Apache-source notices remain separate.

The first implementation copied linear Gray samples directly to displayed RGB.
Independent Java showed16Gray failures while9RGB cases matched; these were a real
product defect. TIFF6 printed73–74 defines default Gray0/1 as linear. The fix first
inverts WhiteIsZero then applies the complete256-value standard linear→sRGB curve,
quantized nearest8-bit. Raw PNG/sample controls, initial source/DLLs and original
Java failures remain preserved as diagnostics; they were not changed into display
references. Separately named `.srgb.png` references come from independent math,
and actual Java ImageIO checks all256 values for both photometrics. This corrects
the16original Gray displays; it is not general ICC or colorimetric support.
Format and color references: [TIFF6](https://www.itu.int/itudoc/itu-t/com16/tiff-fx/docs/tiff6.pdf),
[LOC tags](https://www.loc.gov/preservation/digital/formats/content/tiff_tags.shtml),
[W3C sRGB curve](https://www.w3.org/TR/2026/CRD-css-color-4-20261029/#color-conversion-code).

Real acceptance uses26declared fixtures, raw Pillow sample checks, independent
standard display references and actual Java display pixels. A Chinese4/5/9-page
source/duplicate+rotation/merge chain and an additional4-page Gray document verify
complete PDF image RGB streams, ordered Unicode and resource identity.22native
and8Cairo/Splash control pairs match at RGB0. The RGB and Gray source PDFs are
byte-exact to independently encoded PNG controls; edited/merged root graphs and
per-input metadata match without claiming identical package-derived DocIDs.

Magick's explicit linear→sRGB display path still fails14/26cases at the original
zero threshold, maximum channel difference1. Original output pixels and false
results are retained; the full quantization cause is not yet proven. No threshold
is loosened and no reference output corrected to make it pass. Functional tests
and the mathematical/Java displays passing do not imply all visual gates pass.

The old fifth-round blanket TIFF Unsupported assertion is superseded by this
capability: WEBP remains Unsupported, malformed TIFF now has an explicit malformed
input refusal, and valid TIFF registration is positively tested. Original logs
are retained. Original62 remains83pass+4superseded Unsupported assertions false;
GIF20Java failures/80causal controls and old50exit1/3Splash misses remain unchanged.
Windows/macOS, GUI and PDF-UA are untested; complete migration remains false.

Coverage:14modules0Complete/7Partial/7Pending. Main Java source-file mappings
570total,0Complete/139Partial/431Pending. Only ordinary ResManager image-format
registration moves Pending→Partial, bounded as above; file/test counts are not a
completion rate. [Small owned samples and nine-command replay](../samples/documents/tiff-images/README.md).
