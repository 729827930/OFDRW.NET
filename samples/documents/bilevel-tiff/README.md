# Bilevel TIFF scans in Chinese forms

Owned MIT synthetic bilevel images, not a downloaded scan. Main image: 9×3,
WhiteIsZero, nonzero row padding, two strips stored in reverse physical order.
Five other images exercise both polarities and raw/PackBits/LZW/Deflate variants.

`source.ofd` is a two-page Chinese table with repeated headings and retained TIFF
resource bytes. `edited.ofd` duplicates page 1 and rotates the copy 90°;
`merged.ofd` combines edited and original documents (5 pages).
`images.ofd` is five standalone image pages with normalized RGBA8 PNG resources.
The `-control` files use independent expected PNG pixels with identical layouts.
Render files are Native, librsvg and Cairo same-backend comparisons, tolerance 0.
`validation.json` retains every CLI exit and all 36 comparisons; expected refusal
exits are separate from successful calls. It does not assert whole-library visual
parity. Native/Cairo use 200×160; SVG uses 2 pixels/mm, including rotated pages.
The PDF imageObjects field counts resource visits; actual use is by Do operators.
Chinese test font is embedded; retain OFL.txt and COPYRIGHT.txt.

Regenerate fixtures with tests/reference/make_bilevel_tiff_fixtures.py.
Run scripts/acceptance_bilevel_tiff.py against an ordinary local publish.
This is not OCR, CCITT fax decoding, TIFF compliance certification or color management.
