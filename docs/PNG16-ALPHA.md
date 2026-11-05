# Static 16-bit PNG alpha input

Current update210 accepts explicit sRGB with canonical gAMA/cHRM companions;
the historical207 metadata-refusal scope below is superseded only by that bounded
addition. See [PNG-SRGB.md](PNG-SRGB.md). Existing pixel and failure evidence stays.

The shared managed decoder now accepts PNG color types4(gray plus alpha) and6
(RGBA) at16bits/sample, in ordinary and Adam7 images with all five byte filters.
This fills the remaining static PNG pixel-type gap for existing image resources,
image-page import, annotations, Canvas/flow, native display and PDF/SVG output.
It adds no runtime dependency or system-image fallback.

`PngImage.Rgba` remains straight RGBA8. Each original network-order16-bit color
and alpha sample is reduced by retaining its high byte. Gray replicates intoRGB;
alpha does not premultiply or erase hidden RGB. Thus alpha1becomes0, alpha256
becomes1 and alpha65534becomes255. This is an explicitly lower-precision display
policy, not exact16-bit compositing, rounded scaling, HDR or gamma correction.
Default OFD import retains the encoded PNG bytes. Explicit `--normalize-png`
re-encodes the reduced RGBA8 pixels and loses the low sample bytes.

The [PNG3 recommendation](https://www.w3.org/TR/png-3/), clauses4.5,4.6.5,13.12,
defines the alpha-bearing16-bit types, straight samples and optional high-byte
display reduction. Alpha remains a linear opacity fraction; no profile/gamma
processing is added. tRNS on alpha-bearing types remains invalid and refuses.
ICC, gamma/HDR metadata, APNG and other existing refusals remain. Old Gray/RGB16
tRNS still compares the full original words before color reduction.

Before inflate, filtered scanlines must fit20MiB and decoded scanlines16MiB,
including actual nonempty Adam7 rows. The existing32MiB input/4Mpixel limits
remain. GrayAlpha16uses4bytes/pixel and may reach4Mpixels; RGBA16uses8bytes/pixel
and therefore admits at most2,097,152pixels under the16MiB decoded cap. These
are array envelopes and abstract consumer counters, not whole-process RSS or
exact CPU time. Budgets are not enlarged. Old8-bit and no-alpha16-bit paths and
their frozen visual results are retained.

Pinned OFDRW `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`
`ofdrw-layout/src/main/java/org/ofdrw/layout/element/Img.java` delegates image
loading through ImageIO. This is an original bounded managed dependency adapter,
not full ImageIO/API/module parity. No outside codec source was copied; existing
MIT, actual Apache-source NOTICE and embedded-font OFL/COPYRIGHT remain separate.

Validation on SDK10.0.403/Linux:

- All1561functional cases pass, including7new cases. The earlier dedicated
  run6/7and its diagnostic6/7are retained: the new test incorrectly demanded
  whole-PDF identity between documents with different content-derived DocIDs.
  Independent object comparison found only the Info/DocInfo object different.
  The corrected test retains same-input PDF byte determinism; actual source/
  control image and page equality is checked separately, not inferred from it.
- Both pixel types cover every65536alpha code, all filters, tiny/empty Adam7
  passes, hidden RGB, exact input and normalization budgets, illegal depths,
  tRNS/metadata, truncation/extra data and pre-inflate allocation rejection.
- Four FFmpeg7.1.5 RGBA64BE outputs match the complete original sample words;
  decoded high bytes and Pillow12.3.0 RGBA surfaces also match exactly. Eight
  frozen Gray/RGB16 controls retain their original RGBA8 bytes.
- Chinese two-page templates, clipped object alpha and image annotations,
  three-page rotate/duplicate and five-page merge produce30whole-page exact
  Native/RSVG/Cairo source/control pairs at tolerance0. Every compared PDF page
  retains the Chinese text; actual image Do RGB and soft-mask alpha bytes are
  checked independently. These are same-backend controls, not cross-backend
  equivalence or full visual acceptance.
- The fresh published CLI makes94calls, including22expected rejections. The
  prior `scripts/acceptance_png16.py` CLI fixtures `alpha16`(type6/raw9) and
  `grayAlpha16`(type4/raw5) now have exact `[0,0,0,0]` checks. Separately, the old
  C# PngWideTests had type6/raw9, whose negative assertion is now an exact
  positive, and type4/raw9, which still refuses excess scanline bytes. Type4/raw5
  is a new positive in that C# suite, not a second migrated C# assertion.
  Historical probe files and failure records are not rewritten.

Old PNG/Pillow/Java, JPEG, TIFF, GIF and other visual failures retain their gates
and measured version scopes. In particular, the previous JPEG export's17strict
pixel failures are not resolved here. Signatures remain `NOT_VERIFIED`;
Windows/macOS, GUI/admin-restricted HTML, PDF/UA and broad interoperability remain
unverified. No complete module or source-count completion percentage is claimed.

See [small reproducible documents and retained initial failures](../samples/documents/png-alpha16/README.md).
