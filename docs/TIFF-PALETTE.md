# Bounded palette TIFF resources

Later extension: [Orientation1–8 normalization](TIFF-ORIENTATION.md) supersedes
the top-left-only admission below; the original palette acceptance is retained.

The shared managed TIFF decoder now accepts PhotometricInterpretation=3,
SamplesPerPixel=1 and 1/2/4/8-bit palette indices. This closes an input gap for
indexed TIFF illustrations and scanned forms across image-page import, document
resources, Canvas/flow, annotations, native rendering, PDF and SVG conversion.
No runtime library or system codec was added.

The supported slice is one classic TIFF IFD, top-left orientation, MSB packed
indices, strip storage and either byte order. Raw, row-separated PackBits,
modern early-change LZW and zlib Deflate (8/32946) reuse the existing bounded
codecs. Horizontal prediction is supported for 8-bit indices with LZW/Deflate;
packed prediction, component-plane palettes and CCITT palettes refuse. Each row
starts at a byte boundary; unused final bits are ignored.

ColorMap must contain exactly three SHORT planes of 2^BitsPerSample entries.
Missing, wrong-type/length, overlapping/truncated and non-palette ColorMap
combinations refuse. The decoder reserves palette-array and pixel-expansion
work before output and preserves the existing 32 MiB input, 4M pixel, strip,
entry and work limits. ColorMap components are unsigned 16-bit RGB values;
this RGBA8 adapter takes their high byte and sets alpha to255. It does not run
the existing linear-gray transfer function on palette indices or components.
It neither preserves16-bit output nor adds ICC/colorimetric display mapping.
Tiles, multipage, palette alpha and unsupported interpretation tags still refuse.

The pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`
`ofdrw-reader/.../reader/ResourceManage.java:getImage` delegates ordinary resource
loading to ImageIO. This is a bounded adaptation, not complete ImageIO parity.
The [LibTIFF TIFF6 coverage](https://libtiff.gitlab.io/libtiff/specification/coverage.html)
describes palette RGB with one index sample and ColorMap;
[its RGBA interface](https://libtiff.gitlab.io/libtiff/functions/TIFFReadRGBAImage.html)
describes palette-to-RGB display conversion. No external implementation was copied.

## Actual verification

- Five targeted cases pass, including44 independently authored small TIFFs:
  four bit depths, five codec declarations, both byte orders, multi-strip odd
  widths, nonzero unused row bits, 8-bit predictors and non-byte-aligned palette
  component values. Generated expected PNGs come from authored index/ColorMap
  arithmetic, not this decoder. Thirteen negative inputs, all-prefix truncation,
  exact work/size/pixel/strip/entry caps and ownership are checked.
- Full functional suite1584/0 and23ordinary packaged checks pass on Linux,
  SDK10.0.403. The final targeted rerun includes the added missing/overlapping-map
  adversarial vectors. Initial test compilation failed on an ambiguous PngImage
  type; the explicit alias corrected that. Those logs are retained, not described
  as a baseline functional failure or product regression.
- A fresh published apphost under empty PATH performs121CLI calls:
  95successes and26expected refusals, including unchanged existing output targets.
  Chinese2-page source,3-page rotate/duplicate and5-page merge produce20PDF pages
  across actual/control versions. Independent pypdf checks Chinese text and32
  actual image Do uses with exact RGB data. All30same-backend Native/RSVG/Cairo
  full-page comparisons are zero at the original tolerance0.
- Pillow12.3.0 matches all44authored pixel arrays exactly. Debian OpenJDK
  21.0.12.1 ImageIO matches43; the original `precision16.tif` differs in139
  channels, maximum1. The independent probe therefore **exits1**, not full pass.
  On that original95pixel input, both floor and nearest scaling of16-bit values
  by255/65535 match Java, whereas the high-byte policy matches Pillow and the
  product. This input cannot distinguish those two scaling rules; it is not
  source-level attribution or a universal claim about Java versions. The input,
  raw Java result and original strict failure remain preserved. No tolerance or
  reference was changed to turn it green.

Independent verification uses Python/Pillow/JDK/pypdf/librsvg plus source review;
no separate model reviewer was used. All SDK calls use env42, existing CLI Home
and DOTNET_GENERATE_ASPNET_CERTIFICATE=false. Source/sample Git byte readback is
the recovery check; no redundant full restore tree or new binary-reproducibility
claim is made. Unchanged historical visual controls are inherited, not rerun as
new evidence. Existing SVG/JPEG and other strict failures remain; signatures
stay NOT_VERIFIED, and Windows/macOS, GUI/HTML, PDF/UA and broad interoperability
remain unverified. Actions access remains denied/unknown and was not retried.

See [small Chinese sample](../samples/documents/palette-tiff/README.md),
[verification record](verification/increment-211-palette-tiff.json) and
`tests/reference/generate_palette_tiff.py` for the deterministic owned inputs.
