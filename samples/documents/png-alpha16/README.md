# Static16-bit alpha PNG in Chinese OFD documents

Owned synthetic GrayAlpha16/RGBA16 PNGs cover ordinary/Adam7 pass ordering,
byte filters and opacity boundaries. `.words` files hold original BE samples;
`-expected.png` holds their explicit high-byte RGBA8 display control, including
straight hidden RGB under zero alpha. This is lossy sample-depth reduction,
not full16-bit output. Original PNG bytes remain in `source.ofd` by default.

`source.ofd` and `control.ofd` are two-page Chinese forms with a template header,
body image Alpha179, polygon clipping and an image annotation Alpha203. The
control supplies the explicit RGBA8 image. `edited-actual.ofd` rotates/duplicates
to3pages; `merged-actual.ofd/pdf` has5pages. All source/edited/merged page
occurrences have30zero-difference Native/RSVG/Cairo pairs at the original0gate.
Actual PDF image Do RGB/SMask bytes and20PDF page text occurrences were checked;
resource-table visits alone were not counted as image draws. These controls
compare equivalent input within each backend, not different backends to one another.
Keep the embedded font's OFL.txt/COPYRIGHT.txt.

`validation.json` records4FFmpeg7.1.5 complete raw16 references,4Pillow12.3.0
exact surfaces,8frozen no-alpha16 regression controls and94CLI calls
(72success/22expected refusals). Seven new functional cases run inside the
1561/0full suite, including all65536alpha values and pre-inflate byte admission.
This does not resolve older PNG/Java, JPEG/TIFF/GIF or other visual failures;
wholeLibraryVisualPassed remains false and signature status remains NOT_VERIFIED.

`initial-source-first.pdf` / `initial-control-first.pdf` and
`initial-pdf-comparison.json` retain the initial6/7test failure. Only PDF Info's
DocInfo differs: annotation editing derives different DocIDs from the two source
encodings. All non-Info PDF objects are identical. The inappropriate cross-source
whole-file equality assertion was corrected to same-input determinism, while
full content/pixel comparisons remain separate. No pixel tolerance was relaxed.
`formerly-unsupported-4/6.png` reproduces the prior published CLI probe's
`grayAlpha16`(type4/raw5) and `alpha16`(type6/raw9) fixtures, now decoded to exact
RGBA `[0,0,0,0]`. The old C# suite had type6/raw9 (now positive) and type4/raw9
(still excess-data rejection); type4/raw5 is a new C# positive. Old frozen
reports are unchanged.

Run the ordinary acceptance entry using env42, then
`scripts/acceptance_png_alpha16.py` with its publish/assets and a fresh private
temporary directory. No browser or Java runtime is required. Original MIT test
and decoder code; no external codec source is included.
