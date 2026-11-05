# Compressed palette BMP resources

The shared managed `BmpDecoder` now reads bounded Windows RLE8 (8-bit) and RLE4
(4-bit) images. Previously these prevented BMP import and rendering/conversion
of documents containing such resources. Existing Writer, Reader, native/PDF/SVG,
Canvas/Flow image and image-page import consumers use the same decoder.
No runtime codec package, Java process or system-font lookup was added.

## Exact admitted subset

BITMAPINFOHEADER40, positive width and height, ordinary RGBQUAD palette and
bottom-up rows are required. Encoded runs and absolute index runs may mix in
each row. RLE4 alternates the high/low nibble in encoded mode and consumes one
nibble per literal pixel; an unused final nibble is ignored. RLE8 uses one
palette index per pixel. Absolute payloads must have complete word alignment
with zero pad bytes. Every row must be completely covered, with end-of-line
between rows. The last complete row may end directly with end-of-bitmap or
with one end-of-line followed by end-of-bitmap. The explicit final marker must
consume the exact payload; `biSizeImage` must equal that payload length.

Delta moves, omitted/short rows, early bitmap end, top-down compression,
nonzero absolute padding, extra rows/trailing data and unsupported headers
refuse. No background is guessed for missing pixels. This deliberately bounded
subset is not every legal Windows RLE encoding. Palette alpha, profiles,
CORE/V4/V5, arbitrary bitfields and general BMP/ImageIO parity remain outside
scope. Ordinary uncompressed/bitfield decode results and work formulas are
unchanged. Direct resource registration preserves original BMP bytes; the
existing image-page import normalizes to PNG as before.

Before RGBA allocation the entire command stream and all used indices are
validated. A second checked pass writes pixels without a duplicate index image.
RLE work reserves `2 * inputBytes + 8 * pixels` before either pass, under the
existing input/pixel/work bounds. This is an accounting limit, not a measured
CPU/RSS guarantee. Returned RGBA is caller-owned. Failed registration consumes
no resource ID; unsupported/corrupt resources refuse before PDF/SVG stream
output. Final stream I/O still has the existing partial-output limitation.

## Evidence and scope

The primary [Windows bitmap compression description](https://learn.microsoft.com/en-us/windows/win32/gdi/bitmap-compression)
provides the RLE8/RLE4 command and nibble semantics. Implementation and fixture
encoder are original; no platform codec source was copied. Pinned upstream
OFDRW `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`,
`ofdrw-reader/src/main/java/org/ofdrw/reader/ResourceManage.java#getImage`, delegates
ordinary resources to ImageIO. This fills a managed image dependency gap, not
complete Java module/API parity.

`tests/reference/generate_rle_bmp.py` independently constructs44small BMPs and
expected PNGs from authored palette-index rows. Cases cover4/8bits, encoded,
literal and mixed runs, odd/even widths,1/2pixel runs,255-boundary splitting,
full/short palettes, unused nibbles, both final-marker layouts and both padding
parities. `RleBmpTests` additionally checks truncated payloads, invalid headers,
indices, deltas, exact resource budgets, ownership and atomic semantic failure.
The Chinese sample exercises template text, affine image placement, alpha,
rotation/duplication and a five-page merge; it is not OCR or redaction.

`scripts/acceptance_rle_bmp.py` checks the actual published CLI with an empty PATH,
Pillow and JDK ImageIO against the authored controls, PDF original RGB image
streams and Chinese text, and same-backend Native/RSVG/Cairo document pairs.
Same-backend controls do not prove cross-backend visual equality. See the
committed verification JSON for actual counts and failures.

Previous strict visual failures and the four HarfBuzz10.2.0 override-kerning
failures are inherited unchanged; this round does not rerun the identical
kerning experiment or declare those failures resolved. Their inspected version
source and numerical attribution remain in [LEGACY-KERN.md](LEGACY-KERN.md).
Windows/macOS, GUI/admin-blocked HTML, PDF/UA, broad interoperability and
cryptographic signature verification remain unverified or incomplete.
Signature metadata checks remain NOT_VERIFIED; all14modules remain incomplete.

Actual215 result:1602/0 full suite,5/5 focused cases,23 ordinary publish checks,
154 CLI calls (95success/59expected refusal),44authored/JDK21.0.12.1 pixel
controls exact,30same-backend pairs zero and20PDF pages/images exact. Pillow
12.3.0 passes39 and throws on5odd-length RLE4 literal cases; strict probe exit1
is preserved. Its installed BMP Python decoder computes literal bytes using
integer floor instead of the required ceiling, matching these exceptions. This
is version/path-specific evidence, not a claim about all Pillow builds.
