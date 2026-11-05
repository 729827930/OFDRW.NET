# Packed black and white TIFF images

The managed TIFF decoder accepts opaque 1-bit Gray images in addition to its
existing Gray8/RGB8 subset. Existing `decode-tiff`, writer image resources,
flow images, native/PDF/SVG display and `convert-images` consume this support;
there is no Java dependency in the product.

The selected subset is classic TIFF, one IFD, top-left, one unsigned component,
PhotometricInterpretation 0 (white-zero) or 1 (black-zero), FillOrder 1 (MSB),
PlanarConfiguration 1 and Predictor 1. Both file byte orders work. BitsPerSample
may be omitted with its defined default of 1. Each row occupies ceil(width/8)
bytes; the unused tail bits are ignored separately for every row, including
rows within a compressed strip. Physical strip order may differ from logical
order; the final strip may be shorter. Raw, row-separated PackBits, modern
MSB/early-change TIFF LZW and zlib Deflate 8/32946 use the existing strict codecs.
The resulting RGBA channels are exact 0 or 255, alpha 255; no Gray8 transfer
quantization is needed at these endpoints.

The decoder reserves six work units per bilevel pixel before output allocation,
plus input, metadata, strip and codec work. The packed row workspace is bounded.
Exact input/pixel/strip/IFD/work limits, truncations and surplus decoded output
refuse. Existing 8-bit output and work accounting stay unchanged. Full-range
Min/MaxSampleValue (0/1) statistics are accepted; non-full-range declarations
remain a deliberately rejected subset even though these tags are statistical.

CCITT fax compression, FillOrder 2, Predictor 2 on packed bits, palettes, other
component depths, tiles, BigTIFF, multiple IFDs, non-top-left orientation, alpha,
ICC and general TIFF extensions remain unsupported. This is not complete Baseline
TIFF, ImageIO API parity, OCR, color management or an archiving certification.

The primary format evidence is [TIFF 6.0, June 3 1992](https://www.itu.int/itudoc/itu-t/com16/tiff-fx/docs/tiff6.pdf),
printed pages 17, 29–32, 35, 37 and 58–61: packed scanline boundaries, default
bit depth, bit order, polarity and byte-oriented LZW. Pinned OFDRW commit
`cfff87a210109080fbdf2bdf4025da5c3a70d3a3` uses ImageIO in `Img.java` and
`PdfboxMaker.java`; the managed adapter uses explicit caller bytes and limits.
The decoder/fixtures are original MIT project code. No specification prose or
third-party codec source is copied. Existing actual Apache-source notices and
embedded font OFL/COPYRIGHT files retain their separate scopes.

Verification for this change:

- 105 exact decoded inputs: widths 1/7/8/9/17, both polarities and byte orders,
  five compression IDs, omitted defaults, nonzero row padding, reverse strip
  storage, final short strips, and four independent Pillow/libTIFF encoder inputs.
  Expected pixels are also expanded separately from per-row bit strings.
- 17 malformed/unsupported inputs, all prefixes of four valid inputs, exact
  budgets and packed-to-pixel amplification checks.
- Six targeted tests and 1,531 full function tests pass; ordinary packaged CLI
  acceptance passes all 23 checks. Real CLI probe records 169 successful calls
  and 21 expected refusals; these refusals are not visual passes.
- Chinese table (2 pages), edited/merged table (5 pages), and image conversion
  (5 pages), with independent PDF raw RGB and ordered source text checks.
  All 36 TIFF/PNG same-backend comparisons in Native/librsvg/Cairo are zero
  at the original tolerance 0. Native/Cairo are explicitly 200×160 per page;
  SVG uses 2 pixels/mm. A rotated page can have nonuniform native/PDF scaling;
  no cross-backend equivalence is inferred. The probe imageObjects field counts
  visited resource entries, not unique images or actual drawing operations.

[View the small generated documents and controls](../samples/documents/bilevel-tiff/README.md).
First probe launch was premature while ordinary publish was still running;
next probe correctly rejected a mutually exclusive cell Text/Content fixture.
Both original logs/results remain. The fixture was corrected, no runtime,
expected pixels or threshold changed to hide either failure.

Historical TIFF Magick 12 pass/14 fail, PackBits Java/Magick, GIF, PNG16, Splash, Cairo
170/max187 and other recorded visual failures are unchanged. Cryptographic
signature status remains NOT_VERIFIED; Windows/macOS/GUI/PDF/UA and broad
interoperability are untested. No new full-workspace recovery or binary
reproducibility claim is made: current source and required payloads are checked
against local Git objects, with prior unchanged evidence inherited. No push or
deployment is part of this delivery. The full 14-module port remains unfinished;
570 Java main-source mappings are an inventory, not a feature completion rate.

Follow-up: [Group4 TIFF decoding](GROUP4-TIFF.md) now adds a separately verified
CCITT T.6 subset. The results and remaining limitations above describe increment203.
