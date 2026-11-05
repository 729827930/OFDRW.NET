# Three-page Chinese scan import

`scan.tif` contains three authored scan pages using raw/PackBits/LZW, varied dimensions and per-page Orientation6. Declared PageNumber labels2,0,1 intentionally differ from the linked page order. `source.ofd` follows that chain and contains normalized PNG resources; `source.pdf` is a raster scan PDF with no invented OCR text. `merged.ofd` adds an edited copy with page2 rotated and page1 duplicated.

Reproduce using TiffDocumentTests and scripts/acceptance_tiff_documents.py. Independent Pillow verifies original pixels, pypdf verifies the actually painted RGB image stream and42 same-backend native/RSVG/Cairo page controls stay at zero tolerance. This is not all-format TIFF or global visual equivalence.

Images contain no private data. Chinese glyphs were rendered from the test-only layout font, retaining [OFL.txt](OFL.txt) and [COPYRIGHT.txt](COPYRIGHT.txt). Original form generation/relocation code is MIT; see [fixtures](../../../tests/Ofdrw.Tests/Fixtures/TiffDocuments/README.md).
