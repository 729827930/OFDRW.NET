# Canvas raster sources

Authored Chinese mixed raster drawing: mixed.ofd/pdf contains sequential/progressive JPEG, direct/indexed BMP, static palette GIF, PackBits/Deflate TIFF and PNG crops. Every generated paint is PNG RGBA8; original encoding and metadata are not retained. mixed-png-control.ofd uses explicit existing-decoder PNGs and paints identically within the tested backend. merged.ofd/pdf has five pages after rotation/duplication/merge; form.ofd/pdf overlays the raster drawing on a Chinese form retaining five bookmarks, its annotation and an exact hidden text attachment.

The mixed/form documents embed the owned test LayoutFont subset. The CLI color-jpeg document uses LicensedFonts, which covers the unchanged fixed caption 中文绘制测试. See both actual OFL/COPYRIGHT pairs under Licenses. color.jpg is an authored nonuniform8×6 test pattern, not an external photograph. Source GIF/TIFF fixtures are authored in the repository.

Example (from a fresh directory, explicit paths to the sample and a caller-licensed font covering the caption):

```
Ofdrw.Cli create-image-canvas new.ofd color.jpg color-plan.json caller-licensed-cjk.otf
Ofdrw.Cli convert-pdf new.ofd new.pdf
Ofdrw.Cli render new.ofd 1 200 180 new.png
```

Important retained strict failure: color.jpg direct managed decoding differs from Pillow at pixel(4,2), RGB(120,92,91) versus(119,91,90). All three channels differ by1; tolerance remains0, so the independent decoder gate and overall specialized probe exit are false/1. See jpeg-difference.json, managed-decoded.png and pillow-reference.png. The2×2 selected crop excludes that pixel, but the additional whole-image paint retains it. Canvas output is byte-identical to its explicit managed-decoder PNG control; that proves the integration, not normative JPEG correctness. The precise shared JPEG cause remains unresolved. Other selected eight decoder cases match Pillow at0; all historic failures keep their own original verdicts.

Mixed source/control Native and Cairo pairs are zero within each backend. No all-format, cross-backend, GUI, platform, OCR, redaction or signature claim is made. Static GIF/TIFF and other codec/budget restrictions remain; see docs/CANVAS-RASTERS.md. Files are local only, with no push/deployment.
