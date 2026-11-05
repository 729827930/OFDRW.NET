# Explicit JPEG orientation during image-page import

`ImageConverter.Build(inputs, new ImageConversionOptions { ApplyJpegExifOrientation = true })`
adds an explicit import choice. CLI:

```sh
Ofdrw.Cli convert-images upright.ofd phone.jpg --apply-jpeg-exif-orientation
```

A single JPEG APP1 `Exif\0\0` declaration may supply one IFD0 Orientation, SHORT/count1,
value1..8, in either TIFF byte order. Values2..8 permute the fully decoded RGBA8 pixel
locations without interpolation and store PNG; values5..8 exchange pixel width/height.
Natural PPM placement uses those final dimensions. Explicit width/height remain literal
caller extents. A missing field or value1 retains the original JPEG bytes and document
identity. The default continues to reject non1 orientation, and the old constructor,
deconstruction and default JSON shape remain unchanged.

The eight mappings follow [ExifTool's primary EXIF tag documentation](https://exiftool.org/TagNames/EXIF.html#Orientation).
Pillow `ImageOps.exif_transpose` supplies an independent encoded-JPEG reference; Pillow
transpose operations separately check exact permutation of managed decoded samples.
Those two checks answer different questions. Existing JPEG IDCT/color differences are
retained as strict zero failures, not repaired or relabelled by the orientation option.
The managed JPEG entropy/IDCT/color arithmetic file remains byte-for-byte unchanged.

The fixed upstream `ofdrw-converter/.../ofdconverter/ImageConverter.java` obtains encoded
width/height from `Img.readImage`; `ofdrw-layout/.../element/Img.java` uses ImageIO. Neither
implements an explicit orientation-import API. This is a bounded .NET adaptation for
oriented images that the existing .NET input contract refused, not a Java API parity claim.

Duplicate EXIF APP1 segments, duplicate Orientation fields, a discovered Orientation in
an Exif subdirectory, values outside1..8, incorrect type/count, invalid offsets and cycles in the traversed IFD0/0x8769 graph,
depth above2 and aggregate traversed entries above1024 refuse. Existing sRGB EXIF color
space and JPEG/ICC restrictions still apply. The full JPEG marker walker includes APP1
encountered after entropy scans. Next-IFD thumbnails, GPS/unknown tags and XMP orientation
are not followed or interpreted (including a next-IFD self-cycle control); this is not complete EXIF validation. No external target
is fetched. Temporary neutralization of the validated direction field occurs only in a
private copy passed to the unchanged decoder; that copy is never emitted as a JPEG.

The converter retains its16MiB per source,32MiB aggregate input,4M per decoded asset,
16M occurrence pixels and512Mi processing-work limits. Additional metadata work
(`inputBytes*8+65536`) and non1 permutation (`pixels*8`) are reserved before the respective
operations, within the existing remaining work. These are bounded processing counters,
not measured CPU/RSS limits. PNG encoding has its existing pre-reservation,16MiB part
and32MiB aggregate transcoded-byte bounds. Repeated identical source bytes decode/encode
once but count every input occurrence's bytes and pixels. Different encodings remain
separate source identities. `AppliedExifOrientation`2..8 and original/stored hashes appear
only for converted placements.

No metadata-DPI, JPEG re-encoding/lossless-DCT transform, CMYK, arithmetic JPEG, general
ICC, OCR, privacy, redaction or complex shaping support is added. Original bytes including
other EXIF/GPS may remain when no orientation change is necessary. Generic OFD JPEG
reading/rendering and other image consumers do not automatically apply this option.

Tests: `ExifOrientationTests` and `scripts/acceptance_exif_orientation.py`. The latter
uses published CLI from an empty directory/PATH, independent decoder comparisons,
Native/Cairo controls, Chinese template text, editing/rotation/merge, and absent/existing
output refusal. Its exit status preserves strict pixel failure if any decoder pair differs.
Full visual/HTML/platform/cryptographic signature acceptance remains incomplete.

Observed193 results: the ordinary suite1471/0 and23 packaged checks passed; after
adding a metadata graph/budget case, the targeted suite8/0 passed. The dedicated
published probe made31 calls (23 success/8 expected refusal), eight exact pixel-grid
permutation controls and four exact Native/Cairo edited-page comparisons. Its strict
independent decode/metadata gate remains **false / exit1**: gray directions2–7 each
have9 channels/max1, also reproduced by direct unchanged managed decoding before any
orientation; frozen188 color direction6 retains3/max1. For the deliberately post-entropy
APP1 direction8, Pillow12.3.0 does not return tag274, so original17x9 vs upright9x17
is a retained strict dimension failure. This is a tested-version observation, not proof
of general EXIF conformance or a source-level IDCT root cause. The first failed probe
and original inputs are preserved. No all-visual acceptance claim is made.
