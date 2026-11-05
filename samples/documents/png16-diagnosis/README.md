# PNG16 conversion diagnosis and merged-page evidence

This is a follow-up to the unchanged [PNG16 inputs and authored controls](../png16/README.md).
The original six Pillow12.3.0 zero-tolerance failures remain failures; no runtime pixel
fix or whole-library visual pass is claimed. `diagnosis.json` records unchanged counts,
PNG-free full-domain integer controls, the low-word transparency witness, and separately
labelled explicit raw16 gray references. `*-original-surface.png` preserves the ordinary
Pillow conversion; `*-aligned-raw.png` is a distinct full-word-key/high-byte policy control.

`merge-verification.json` records34 real published CLI calls, eight captured raw16
decoder comparisons and20 zero pixel pairs for all five merged pages. Page1/3 rotate
the edited source; page2 remains unrotated; pages4/5 are the original two pages. Every
merged page's complete Unicode text, dimensions and page mapping are checked against
the corresponding **unmerged**8-bit control, including the frozen195 merged PDF.
`page-N-actual.png` and `page-N-control.png` are Native; `*-cairo.png` and `*-svg.png`
are same-backend controls, and `*-frozen-cairo.png` comes from the frozen195 PDF.
The newly generated merged OFD/PDF is included. Its image resources preserve original
16-bit encoded PNG bytes; display output is still RGBA8 under the declared policy.

The combined strict probe exits1 because the original surface predicate remains false.
All20 new merge pairs are zero; this is not cross-backend equality, OCR, color management,
full16-bit display output or complete OFD/API/platform equivalence. No browser was used.
The official Raw source link was restricted and not retried; complete compiled Pillow
C dispatch/transparency implementation correspondence remains unverified.

All synthetic inputs, controls and scripts are repository-authored. Embedded Chinese
font subset licensing is retained in [Licenses](Licenses/); no Pillow, FFmpeg or Cairo
implementation is distributed. Reproduction instructions and evidence limits are in
[docs/PNG16.md](../../../docs/PNG16.md).
