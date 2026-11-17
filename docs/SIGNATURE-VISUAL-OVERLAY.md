# Visual Signature / Stamp Appearance Overlay (`FlattenSignatures`)

Increment 310 adds opt-in visual electronic stamp appearance rendering (`StampAnnot` + `SESeal` `SES_ESPictrueInfo`) for signed OFD packages across static exporters without weakening strict default refusals or claiming cryptographic trust.

## Implemented Scope

- **Shared Loader & Compositor (`src/Ofdrw.Converter/SignatureStampOverlay.cs`)**:
  - Parses `Signature.xml` `StampAnnot` placements (`PageRef`, `Boundary`, optional `Clip`) and extracts `SESeal` picture images across `SES v1`, `SES v4`, and `SES v5` containers (decoding PNG/JPEG/BMP/GIF within explicit `8 MiB` / `16M` pixel budgets).
  - Refuses `GBT35275` digital signatures that declare `StampAnnot` without a visual seal picture; permits `GBT35275` digital signatures with zero `StampAnnot`s cleanly.
- **Exporters (`FlattenSignatures` init property, default `false`)**:
  - `CanvasPngOptions`, `CanvasJpegOptions`, `CanvasBmpOptions` / `CanvasPageRaster`: alpha-composites matching stamps onto target `PageRef` RGB pixels before quarter-turn rotation.
  - `PdfExportOptions` / `PdfExporter`: emits PDF `/StampIm*` Image XObject (with `/SMask` for alpha channels) and optional clip box.
  - `SvgPageOptions` / `SvgPageExporter` & `HtmlExportOptions` / `HtmlExporter`: embeds base64 PNG `<image>` elements with optional `<clipPath>`.
- **CLI**: Added `--flatten-signatures` to `convert-pdf`, `export-svg`, `export-html`, `export-png`, `export-jpeg`, and `export-bmp`.
