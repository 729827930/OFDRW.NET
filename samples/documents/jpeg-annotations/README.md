# Authored JPEG Watermark annotations

The two-page Chinese source embeds the project's test OFL CJK font (see OFL.txt and COPYRIGHT.txt). Both nonuniform color JPEGs are authored by scripts/acceptance_jpeg_annotations.py using audited test-only Pillow; no external photograph or certified seal is used.

From a fresh directory with the published CLI/runtime configured:

```
Ofdrw.Cli edit-annots add.json new.ofd source.ofd color-sequential.jpg color-progressive.jpg
Ofdrw.Cli edit-annots groups.json grouped.ofd new.ofd
Ofdrw.Cli convert-pdf grouped.ofd new.pdf --flatten-annotations
Ofdrw.Cli render grouped.ofd 1 200 160 new.png
Ofdrw.Cli edit-ofd edit.json rotated.ofd grouped.ofd
```

jpeg-annotations.ofd/pdf retain original sequential/progressive JPEG bytes with alpha165, quarter-turn image orientations, rectangle viewports and structural groups. merged.ofd/pdf contain five pages. mixed-data.ofd/pdf exercise PNG plus minimal grayscale/RGB JPEGs, Chinese body text, page rotation/duplication, a bookmark and an embedded text attachment; PDF export additionally needs --embed-attachments.

The independent probe confirms original encoded OFD and PDF DCT bytes, Unicode/navigation/attachment values, and four zero-error annotation-versus-body paint comparisons within the same backend. The body control reuses wire geometry; it is not proof of all matrices or cross-backend pixel identity. Old JPEG/native, pypdf convenience re-encoding, Cairo/Splash and other visual failures remain recorded with their original thresholds. No browser/GUI, Windows/macOS or broad-reader compatibility acceptance is claimed. Pictures are not cryptographic signatures.

See docs/JPEG-ANNOTATIONS.md for codec, work/coefficient, reader/editor and appearance limits. Outputs are local only.
