# RLE / Group3 / LSB fax TIFF in Chinese documents

Owned MIT synthetic patterns, not downloaded scans. main.tif is a17×5 Group3
mixed1D/2D TIFF with EOL byte filling, LSB order and three independent strips.
source.ofd is a two-page Chinese table; edited.ofd duplicates/rotates a page;
merged.ofd combines edited and source (5pages). images.ofd converts five RLE,
Group3 and LSB Group4 inputs into5raster pages. Matching -control files use
independent expectedPNG pixels. Keep embedded font OFL.txt and COPYRIGHT.txt.

validation.json is deliberately passed:false / strictJavaPassed:false.
Functionality passed225pixel inputs,225Magick controls and36same-backend Native/
RSVG/Cairo comparisons at tolerance0. Java21.0.12.1 decoded84exactly and threw
141internal array-bounds exceptions; java-compatibility.json retains them. No
failure became a pass. Magick and Pillow may share libTIFF, so their agreement
is not claimed as two independentcodec implementations.

The completed record has316validCLIchecks (289success/27expectedrefusal), plus
one preserved missing-fixture setup diagnostic. Only3affectednegative guards
were rerun after correcting that probe filename. No repeatedSDK/Java/positive
raster runs were used for that completion; its negativeguards include a render
refusal. Native/Cairo use200×160; SVG2pixels/mm. PDF imageObjects counts resource
visits, not actualDo or unique images. This is not whole-library visual parity.

Compression2RLE,3T4Options0/1/4/5 andCCITT FillOrder1/2 are bounded. NoRTC,
transport error recovery, arbitraryEOLfill, uncompressed extensions or OCR.
Generate with tests/reference/make_t4_tiff_fixtures.py; run
scripts/acceptance_t4_tiff.py against a localCLI publish. StrictJava failures
keep the full probe exit1 on the tested runtime.
