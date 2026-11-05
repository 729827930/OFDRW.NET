# CCITT Group 4 TIFF scan images

The managed TIFF decoder now accepts the basic T.6 two-dimensional compression
used for black and white document scans. This feeds existing `decode-tiff`,
writer/flow image registration, native/PDF/SVG display and `convert-images`.
The product does not load Java or libTIFF.

The selected subset is classic TIFF, one IFD, one unsigned 1-bit component,
PhotometricInterpretation0/1, FillOrder1, top-left orientation, chunky data and
Predictor1. Compression4 selects T.6; T6Options may be omitted or LONG zero.
Both TIFF byte orders work independently of the compressed MSB bit order.
Multiple strips reset their own imaginary white reference row. The decoder
supports horizontal runs, pass mode, all seven signed vertical offsets, all
white/black terminating and makeup run codes, and repeated long makeup runs.
A black first pixel is represented by the initial zero white run. Photometric1
reverses the encoded white/black display convention; output is opaque0/255 RGBA.

This is a deliberately strict subset. It requires every declared row followed by
EOFB and only the minimum zero padding to the byte boundary. Early EOFB does not
invent missing white rows; missing EOFB, trailing bytes and nonzero padding
refuse. TIFF6 describes more permissive reader behavior, which this adapter does
not implement. T.4 Group3, CCITT RLE2, FillOrder2, uncompressed/extension modes,
tiles, multiple IFDs, BigTIFF and the existing unsupported color/alpha extensions
remain unsupported. The decoder is not a general TIFF validator or transport fax
stack, OCR engine or complete ImageIO equivalent.

The existing byte/pixel/IFD/strip limits apply. Six work units per output pixel
are reserved before output allocation; two bounded width+2 transition arrays
reserve eight units per column plus fixed table overhead before allocation.
Bits, reference traversal and changing elements are charged. Pass/horizontal
must advance; repeated/nonincreasing transitions and out-of-row runs refuse.
No malformed stream can silently terminate a row or reuse a prior strip's state.

Primary evidence is [TIFF6](https://www.itu.int/itudoc/itu-t/com16/tiff-fx/docs/tiff6.pdf),
printed43–54, and [ITU-T T.6 (11/1988)](https://www.itu.int/rec/T-REC-T.6-198811-I/en),
clauses2.2 and2.4. Standard mode/run numeric mappings are functional format data;
the decoder and synthetic patterns are original project MIT code. No external
codec implementation or specification prose/table layout is copied. Pinned
OFDRW `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` uses ImageIO in `Img.java`
and `PdfboxMaker.java`; this is a bounded managed byte adapter. Existing actual
Apache-source notices and embedded font OFL/COPYRIGHT remain separate.

Verification:

- 249 positive images: independent libTIFF terminating/makeup run cases,
  signed-vertical/pass/horizontal controls, black-at-origin, zero terminal,
  omitted defaults, both polarities/byte orders and reversed physical strips.
  Product pixels exactly match per-row packed-bit math, Pillow12.3.0/libTIFF4.7.1
  and Debian OpenJDK21.0.12.1 ImageIO. This is limited to those tested versions.
- 18 refusal images, every truncation prefix of four representative inputs,
  exact work/input/pixel/entry/strip budgets and parallel decoding checks.
- Seven targeted tests passed before adding the omitted-default positive case;
  final full suite1538/0 and packaged CLI acceptance23 passed with all249 inputs.
- Real Chinese table2pages, edited/merged5pages and image conversion5pages.
  Independent PDF raw RGB/source Unicode checks and36 same-backend PNG-control
  pairs are exact at tolerance0. Native/Cairo use200×160; SVG uses2pixels/mm.
  PDF probe imageObjects counts resource visits, not actual Do/unique assets.
  The final CLI probe records313 successful calls and22 expected refusals.

[Generated documents, original inputs and controls](../samples/documents/group4-tiff/README.md)
are small owned test samples. Historical TIFF Magick12pass/14fail, PackBits/GIF/
PNG16/Splash/Cairo170-max187 and other visual failures retain their thresholds.
There is no whole-library or cross-backend visual pass claim. Signatures remain
NOT_VERIFIED; Windows/macOS/GUI/PDF/UA, broad interoperability and full module
parity remain unverified. Local Git source/payload readbacks replace another
full restore copy; no new full-workspace or binary reproducibility claim is made.
No push or deployment is included.14modules remain9Partial/5Pending;570Java
source mappings are not a feature completion rate.

Follow-up: [RLE/Group3 and LSB support](T4-TIFF.md) adds separately verified
CCITT compatibility; the remaining limitations and results above describe204.
