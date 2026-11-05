# Managed JPEG page snapshots

`CanvasJpegExporter.Build` and `WriteArchive` now export selected OFD pages to
opaque, lossy JPEG snapshots. This fills the existing converter's missing JPEG
output path without a Java, ImageIO, native codec or system-font dependency.

```sh
Ofdrw.Cli export-jpeg input.ofd new.zip --pages 2,1,2 --index-base sequence --ppm 2 --rotation 90 --background F1E3C5 --quality 92
```

CLI document/page indexes are one-based; library indexes are zero-based. The
ZIP has `manifest.json` and safe `page-N.jpg` names, selected order and repeated
occurrences. PAGE names reject collisions; SEQUENCE permits repeated pages.
The shared native raster planner retains physical clipping, ceil page extents,
quarter-turn pixel permutation and matte-before-drawing semantics. DPI is
pixels/mm ×25.4, rounded away from zero, and must fit1..65535; the manifest keeps
both the requested physical density and stored DPI. This rounding changes no
pixel extents. Existing PNG/BMP APIs, defaults and old bytes are unchanged.

The original managed encoder writes JFIF1.02, baseline8-bit Huffman YCbCr4:4:4,
one interleaved scan and two8-bit quantization tables. Quality1..100 scales the
usual example tables; even100 is lossy. It uses edge replication, separable
binary64 DCT, exact rational RGB-to-YCbCr sample rounding, signed amplitude/run
coding, byte stuffing and one-bit entropy padding. Its simple canonical Huffman
trees deliberately leave all-one codes unused. No optimized Huffman tables,
subsampling, progressive/CMYK/alpha/ICC/Exif encoding or encoder byte parity is
claimed. Input and output are RGB8 code values; this is not color management.

The existing planner bounds32page occurrences,1M native pixels/page and4Mtotal.
The encoder also bounds dimensions to16-bit, input pixels to4M, encoded output
to32MiB and conservative processing reservations to1Gi work units. An archive
has a32MiB output bound. The encoding counter is a processing proxy, not measured
CPU time or RSS; padded blocks, headers and all selected pages are reserved
before rendering. A conservative archive admission reserve may reject a very
small output budget even when a tiny JPEG could fit. Output is built in memory.
Validation failures leave the target untouched; file output stages an owned
temporary and does not overwrite. Final caller-stream I/O may leave partial
bytes, and the caller retains the stream and reader. Supported content and
permissions are checked by the existing planner; signed/business-tagged or
unsupported content is refused. Snapshots do not preserve searchable text,
navigation, attachments or authentication and are not redaction.

Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`,
`ofdrw-converter/src/main/java/org/ofdrw/converter/export/CanvasImageExporter.java`,
selects JPG and a JPEG quality(default.92). Our bounded stateless ZIP adapter
uses the existing PPM2/selection/budget contract rather than its mutable
filesystem/PPM15 surface. This is a partial behavior port. Primary format
evidence is [JFIF1.02](https://www.w3.org/Graphics/JPEG/jfif3.pdf) and
[libjpeg-turbo3.1.2 quality documentation](https://github.com/libjpeg-turbo/libjpeg-turbo/blob/3.1.2/doc/libjpeg.txt).
No external codec source or specification prose is copied. Actual Apache-source
notices and embedded-font OFL/COPYRIGHT remain separate from original MIT code.

Verification on SDK10.0.403/Linux:

- Nine targeted cases and1554full functional tests pass. Ordinary publish
  acceptance has23expected-exit checks, including10intentional rejections.
- The independent bitstream reader/high-precision FDCT checks44inputs and
  306624coefficients, markers, quantization tables, stuffing/padding, dimensions
  and DPI. Quantization bins allow the defined half-step loss plus fixed2^-28
  coefficient units for binary64 arithmetic; this is not a pixel tolerance.
- This check caught a real RGB half-integer rounding defect. On the same8×1
  input, old floating color conversion had13out-of-bin coefficients; integer
  rational conversion has0. Original input and before/after JPEGs are retained.
- Chinese two-page output selects2,1,2 with rotation/matte, is byte-deterministic,
  survives JPEG→OFD→PDF with actual image Do streams preserving the original
  JPEG bytes, and edits/merges to5pages. Multi-document selection and late-page
  failure, output refusal and caller ownership are tested. The probe has59CLI
  calls:52successes and7expected rejections.
- Strict managed-decoder/Pillow12.3.0 pixels remain false:16of40pattern cases
  differ by max1or2; the reimported Chinese JPEG vs Pillow-decoded PNG native
  control differs906channels/max3. All gates stay tolerance0, and the probe
  exits1. An independent60-digit mathematical IDCT matches the managed result
  on the16small failed patterns. This narrows numerical behavior only; it does
  not prove all JPEG decoder conformance, source-level Pillow causality or the
  cause of every Chinese-page difference.

The function passes its format/semantic checks; strict visual and overall
acceptance do not pass. Old failures and their original version scopes remain.
Signatures remain `NOT_VERIFIED`. Windows/macOS, GUI/HTML, PDF/UA and broad
interoperability are unverified. Full14-module migration remains unfinished;
570source mappings are not functional completion percentages. No push,
deployment, new full restore tree or new binary reproducibility claim is part
of this checkpoint. See [small samples](../samples/documents/jpeg-export/README.md).
