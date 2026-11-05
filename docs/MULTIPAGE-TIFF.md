# Complete multipage TIFF scan import

The image converter can explicitly expand a supported classic TIFF scan into one
OFD page per next-IFD entry, then use the existing native preview, SVG/PDF export
and unsigned page editing/merge. A corrupt or unsupported later page refuses the
whole conversion instead of silently retaining the first page.

```sh
dotnet artifacts/published/Ofdrw.Cli.dll convert-images scans.ofd input.tif \
  --expand-tiff-pages --page 210 297 --ppm 15
dotnet artifacts/published/Ofdrw.Cli.dll convert-pdf scans.ofd scans.pdf
```

```csharp
var result = ImageConverter.Build(
    [new ImagePageInput(tiffBytes)],
    new ImageConversionOptions { ExpandTiffPages = true });
result.Package.Write("new.ofd");
// Direct decoding, including optional original PageNumber labels:
var scan = TiffDecoder.DecodeDocument(tiffBytes);
```

PNG/JPEG/BMP/static GIF inputs may be mixed with TIFF documents in the same
conversion. TIFF pages become RGBA8 PNG resources with the existing centered,
downscale-only fit; an input's explicit width/height applies to each of its pages.
Per-page Orientation1..8 is normalized by the shared decoder. TIFF metadata-DPI
does not set the OFD page size. The result trace records zero-based SourceInputIndex,
one-based physical TiffPageNumber, and the original TIFF SHA256. Original TIFF
encoding and metadata are not embedded or preserved as attachments.

## Ordering and safety

The TIFF6 specification defines a linked chain of IFDs and permits PageNumber
labels to appear out of numerical order. This implementation follows next-IFD
links, including backwards file offsets. It never sorts by offsets or labels.
Direct decoding reports optional zero-based PageNumber and declared total
(zero means unknown); the label is not a document completeness assertion.
NewSubfileType0/2 and obsolete SubfileType1/3 are admitted in document mode.
Reduced-resolution images, masks, unknown flags and SubIFDs are refused.
Basis: [TIFF6 sections2,8,12](https://www.itu.int/itudoc/itu-t/com16/tiff-fx/docs/tiff6.pdf).

Every referenced structural/metadata/strip range participates in the same
overlap check across the whole chain. Cycles, repeated IFDs, dangling offsets,
truncated later pages and shared/overlapping payload ranges refuse. Shared ranges
can be legal TIFF but are deliberately outside this implementation's subset.
The existing permitted strip codecs and photometric layouts apply separately
to every page: selected raw/PackBits/LZW/Deflate/CCITT, bilevel/Gray8/RGB8 and
bounded palette forms. This adds no new compression algorithm. BigTIFF, tiles,
ICC/alpha and other currently unsupported extensions remain unsupported.

Direct DecodeDocument limits: at most64 pages,16Mi aggregate pixels and512Mi
work units, plus each page's existing limits (default4Mi pixels and64Mi work).
Conversion retains its64 expanded-page,16Mi aggregate occurrence-pixel,
32Mi input and32Mi transcode-byte bounds. Original input bytes and the expanded
PNG/non-TIFF byte set are separately bounded. TIFF decoding, PNG encoding and
the downstream PNG validation all consume the work budget; none is subtracted
or treated as free. Repeated TIFF inputs are charged repeatedly. These counters
are admission bounds, not a constant-memory or exact RSS/CPU promise: decoded
pages and the package are built in memory.

Default TiffDecoder.Decode and ImageConverter.Build without ExpandTiffPages retain
single-image behavior and refuse multipage input. PNG normalization and JPEG EXIF orientation options
are not silently enabled. CLI builds completely before writing the new OFD;
invalid input leaves an existing destination unchanged. Arbitrary stream I/O
still has no rollback guarantee. Raster pages contain no synthesized searchable
text: this is scan import, not OCR, accessibility tagging or signature verification.

## Upstream and verification

At fixed upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`,
`ofdrw-converter/src/main/java/org/ofdrw/converter/ofdconverter/ImageConverter.java`
calls Img.readImage, adds one VirtualPage per input and ignores convert's indexes.
The existing .NET image adapter ports that broad workflow with explicit failure
and fit semantics. Multipage expansion is a documented .NET extension for scan
documents, not a claim of implemented Java multipage parity. No module or source
mapping is promoted to Complete.

Tests use four owned three-page Chinese scan files: mixed raw/PackBits/LZW,
Deflate, Group4 and big-endian RGB, varied dimensions, a rotated page and deliberately
out-of-order labels. PNG controls come from the authored pixels, not product output.
Pillow/libTIFF independently verifies all12 decoded pages. pypdf checks actual
page Do instructions and decoded RGB streams; global resource declarations alone
do not identify what a page paints. Native/RSVG/Cairo same-backend comparisons
use independent PNG inputs through source, rotated/duplicated and merged documents.
These checks do not close previous cross-backend visual failures.

Reproduce with TiffDocumentTests, scripts/acceptance.py and
scripts/acceptance_tiff_documents.py using the same published/assets arguments as
the other independent probes. See [setup](handoff/SETUP.md),
[compact verification](verification/increment-218-tiff-documents.json) and
[scan samples](../samples/documents/tiff-documents/README.md).
The runtime remains pure managed BCL; Pillow/libTIFF, pypdf, RSVG and Poppler are
optional independent test tools, not product dependencies.
