# JPEG EXIF orientation import samples

Original deterministic17x9 gray JPEG + authored single IFD0 orientation1..8; odd numbers
little-endian, even big-endian. Direction8 intentionally places APP1 after entropy.
`--apply-jpeg-exif-orientation` turns2..8 into oriented PNG resources; direction1 keeps
original JPEG bytes. Default non1 rejection remains. [Support limits](../../../docs/JPEG-EXIF-ORIENTATION.md).

`edit-actual.ofd/pdf`: direction6, duplicate page then rotate page2 by90 degrees.
`chinese-form.ofd` has the normalized image and owned OFL Chinese template text.
`merged.ofd/pdf`: the two edited pages followed by that form. Embedded layout font
license files are in `Licenses/OFL.txt` and `Licenses/COPYRIGHT.txt`.

Strict decoder comparisons are **not all passed**. `strict-differences.json` retains
gray9channels/max1 (also direct unchanged decoder), frozen188color3/max1 and the tested
Pillow12.3.0 late-APP1 tag/dimension failure. Exact managed-grid Pillow permutations and
four same-backend Native/Cairo controls pass separately. `color-managed.png` and
`color-pillow.png` retain actual differing pixels. OriginalJPEG inputs remain intact.
These are project-owned test rasters (MIT); no external photo, private document, OCR,
privacy/redaction or broad visual/metadata compatibility guarantee. No browser test.
