# JPEG page export and retained precision evidence

`source-jpeg.zip` exports the existing Chinese two-page
[`t4-tiff/source.ofd`](../t4-tiff/source.ofd) in order2,1,2, rotation90°,2pixels/mm,
matteF1E3C5 and quality92. Each JPEG is160×200, JFIF51DPI. `imported.ofd/pdf`
reimports these three snapshots; `edited.ofd` rotates its first page and
`merged.ofd/pdf` adds the original two-page source for5pages. The PDF actual
image Do payloads preserve JPEG input bytes. These are image-only snapshots,
not OCR, searchable source text, authentication or redaction. Retain the source
font's OFL.txt/COPYRIGHT.txt for embedded fonts in the merged document.

`validation.json` intentionally says functionalPassed:true,
strictPixelsPassed:false and passed:false. The original zero pixel threshold
was not changed. Of40encoder-pattern decodes,16differ from Pillow12.3.0 by max1or2.
`imported.png` vs `control.png` differs906channels/max3; the control uses Pillow
decoding of the same JPEG. `pattern-6/14` JPEG/managedPNG pairs preserve small
original failures. `decoder-numerical-isolation.json` checks the16small failures
against independent60-digit IDCT, not a proof of full decoder conformance or
the source-level cause of all page differences. Original17pixel failures and
strict exit1 remain. There are59CLI calls:52successes/7expected rejections.

`precision-tie.rgb/png`, `precision-source.ofd`, `precision-before.jpg` and
`precision-after.jpg` preserve a real8×1RGB half-integer conversion bug.
`precision-regression.json` uses the same input and fixed high-precision
coefficient-bin gate:13violations before,0after the exact-rational rounding fix.
The encoder is lossy even at quality100; no original-RGB equality is asserted.

Generate codec cases from `JpegExportTests.Encoding/HalfValues`, then run
`scripts/acceptance_jpeg_export.py` against an ordinary local publish and
`tests/reference/jpeg_444_idct_probe.py` against its saved outputs. The latter is
an additional numerical control and does not replace the original Pillow gate.
All synthetic inputs and codec/oracle code are original MIT; no external codec
source is bundled. No browser or remote write is involved.
