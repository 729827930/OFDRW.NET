# Authored Chinese raster Watermark annotations

source.ofd is a two-page form with an owned OFL CJK template. annotations.ofd/PDF contain grouped BMP RGB565/indexed, transparent static GIF and RGB TIFF image Watermark appearances with quarter turns, alpha and viewport clipping. Original encoded bytes are preserved; the four *-reference.png files are decoded-pixel controls independently checked with Pillow. These images are owned synthetic test patterns, not business documents or digital seals. Actual font OFL/COPYRIGHT notices are retained here.

png-control.ofd has the same appearance using PNG resources. Its content-derived DocID differs: raw SVG/PDF byte identity is not claimed. Native/Cairo/guarded headless SVG page1/2 each match their same-backend control at unchanged tolerance0; the SVG paint tree and every other metadata field match while each own DocID is validated. Native and Cairo images here are not claimed to equal each other. Original whole-SVG byte comparison remains documented in artifacts/local-increment-191/svg-byte-control-diagnosis.json.

context.ofd retains navigation and an independent UTF8 attachment. edited.ofd rotates/duplicates that context source; merged.ofd/PDF merge it with a clean source to five pages while preserving navigation and exact attachment data. updated.ofd replaces the first grouped image with original TIFF data; old unreferenced resources may remain. Deleting/replacing annotations is not redaction.

Example from this folder, with new destinations:
```
Ofdrw.Cli edit-annots add.json new.ofd source.ofd rgb565.bmp palette.bmp transparent.gif deflate.tif
Ofdrw.Cli convert-pdf annotations.ofd new.pdf --flatten-annotations
```

See docs/RASTER-ANNOTATIONS.md for the shared128Mi nonPNG work reservation and format/pixel/byte limits. Unsupported codec modes still refuse; this is not full BMP/GIF/TIFF/ImageIO or generic annotation support. NOT_VERIFIED, previous JPEG/GIF/TIFF/visual failures, HTML administrator restriction and all untested platforms remain. Nothing was pushed or deployed.
