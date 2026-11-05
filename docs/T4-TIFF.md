# RLE, Group 3 and LSB fax TIFF images

Existing TIFF byte input now accepts compression2 CCITT RLE and compression3
Group3/T.4, plus FillOrder2 for CCITT2/3/4. This is a managed decoder, shared with
the existing Group4 codebook/two-dimensional engine. Writer/flow image resources,
native/PDF/SVG and `convert-images` consume it; no Java/libTIFF runtime dependency
is added to the product.

The selected images remain classic single-IFD, opaque unsigned1-bit Gray0/1,
chunky and top-left. Both file byte orders work. Only CCITT may select MSB or LSB
bit order; other TIFF codecs retain their old FillOrder1 restriction. T4Options
must be absent(default0) or one LONG0/1/4/5: one-dimensional or mixed1D/2D coding,
with optional minimal zero fill so EOL ends at a byte boundary. Mixed strips must
start with a1D line; every decoded line supplies the next reference. RLE resets
white at each line and ignores unused bits up to its byte boundary.

This adapter requires exact declared rows. T.4 accepts EOL before each row and
only minimal final zero padding after the last data row. RTC, arbitrary transport
fill, resynchronization/error repair, uncompressed/other extensions and broader
fax protocols remain unsupported. Group4 retains its exact-row/EOFB/minimal-zero
subset. These choices deliberately cover a TIFF-strip subset, not all conforming
transport streams, all TIFF files, OCR or complete ImageIO parity.

The pixel/workspace/input limits remain. Pure1D uses no transition arrays; mixed
and Group4 reserve bounded width+2 arrays. Output, table/workspace, bits and
transitions are charged; extra or noninitial zero runs cannot spin without
progress. Original249Group4/MSB inputs produced identical dimensions, pixel hashes
and exact WorkUnits when run against the retained204 and new205 Linux builds.
That is an observed API regression comparison, not binary reproducibility or a
cross-platform guarantee. Oracle inputs, source and raw rows remain in the local
acceptance evidence.

Primary evidence: [TIFF6, printed43–54](https://www.itu.int/itudoc/itu-t/com16/tiff-fx/docs/tiff6.pdf)
and [ITU-T T.4 (07/2003), clauses4.1–4.2](https://www.itu.int/rec/T-REC-T.4-200307-I/en).
Pinned OFDRW `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` uses ImageIO in
`Img.java` and `PdfboxMaker.java`; this is a bounded byte adapter. Decoder and
synthetic patterns are original MIT code; no outside codec source/specification
prose is copied. Actual Apache-source and font OFL/COPYRIGHT notices stay separate.

Verification and retained failures:

- Seven targeted tests, full functional suite1545/0 and ordinary packagedCLI23
  pass.225positive inputs cover both fill orders, fourT4Options, RLE, LSB Group4,
  polarity/byte order, reversed independent strips, long runs and explicit EOL/
  mixed-mode/nonzeroRLEpadding controls.23refusal inputs, truncations and exact
  budgets are tested.
- Product pixels match packed-bit expectations, Pillow12.3.0/libTIFF4.7.1 and
  ImageMagick7.1.1-43Q16 on all225inputs. Pillow/Magick may share libTIFF; their
  agreement is not asserted as two independent codec implementations.
- Debian OpenJDK21.0.12.1 ImageIO:84exact decodes,141internal array-bounds
  exceptions, zero mismatches among decoded images. Error index and array length
  correlate with width+1 on maximum-transition RLE/T4 rows. This is observational
  isolation; JDK source causality and all-platform attribution are unproved.
  Original inputs, exceptions, threshold0 and strict probe exit1 remain.
- Chinese2-page table,5-page edited/merged document and5image pages: independent
  PDF RGB/text checks and36same-backend control pairs are exact. Native/Cairo use
  fixed200×160, SVG2pixels/mm. No cross-backend equivalence is inferred.
- The full probe first stopped on a Java exception. Its per-input diagnostic then
  preserved all141failures but hit a copied bad-fixture filename. That filename
  was corrected; only the3remaining negative output guards were rerun. Saved225
  decodedPNGs and36pairs were independently read back, not regenerated. There
  are316validCLIchecks(289success/27expectedrefusal), plus one preserved excluded
  missing-fixture diagnostic. Original reports are not rewritten; a scope note
  clarifies that the guard completion includes one negative render refusal.

[Small documents and Java failure records](../samples/documents/t4-tiff/README.md).
FunctionalPassed is true; strictJavaPassed and the strict probe's passed field
are false. Do not call this complete acceptance. Historical visual failures,
NOT_VERIFIED signatures and untested Windows/macOS/GUI/PDF/UA/broad interoperability
remain. Full14-module migration is unfinished;570Java source mappings are not a
feature completion percentage. No push/deployment, new full restore copy or new
binary reproducibility claim is part of this checkpoint.
