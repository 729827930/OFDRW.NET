# CCITT Group 4 scans in Chinese OFD documents

Owned MIT synthetic patterns, not a downloaded scan. The actual resource is a
17×5 Group4 TIFF with three independently coded strips in reverse physical order.
Additional inputs exercise BlackIsZero, a first black pixel, vertical -3 and a
long 2624-pixel black run. Expected PNG pixels are independent controls.

source.ofd: two-page Chinese table with repeated headings and original TIFF bytes.
edited.ofd: duplicated first page with the copy rotated90°. merged.ofd combines
edited and source documents (5pages). images.ofd converts five TIFF inputs into
five raster pages with RGBA8 PNG resources. Matching -control files start from
expected PNG pixels. The font license is OFL.txt with COPYRIGHT.txt.

validation.json records335 product CLI calls:313 success and22 expected refusals,
plus249 exact Java ImageIO/independent packed math/Pillow controls and36 saved
Native/RSVG/Cairo same-backend comparisons at tolerance0. Native/Cairo use200×160;
SVG uses2pixels/mm. PDF imageObjects counts resource visits, not actual Do draws
or unique image count. It does not assert cross-backend or whole-library parity.

The adapter requires ordinary MSB T.6 with complete rows, explicit EOFB and only
minimum zero-padding. T.4, RLE, FillOrder2, uncompressed extensions, tiles and
multi-IFD documents remain unsupported. This is not OCR or TIFF certification.
Regenerate with tests/reference/make_group4_tiff_fixtures.py and run
scripts/acceptance_group4_tiff.py against an ordinary local CLI publish.
