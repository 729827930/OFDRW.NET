# Increment73 — original TIFF/Magick display differences isolated

No product decoder, format support, LUT, expected pixel, or tolerance changes in
this increment. Original26cases retain12passes and14zero-tolerance failures.
`Fixtures/TiffMagickOriginal` freezes the14original encoded PNG files (6130bytes)
read from the sealed72evidence archive using original CRC/size/SHA references;
input and expected PNG hashes are bound too. These are original project-generated
images, MIT, with no personal data. Original reference files are never rewritten.

The measured executable is ImageMagick7.1.1-43, non-HDRI Q16, with explicit
post-transfer `-depth 8`. Every original input is replayed, including both Gray
photometrics, endians, strip variants and the complete0..255ramps. The diagnostic
records actual raw16stages, original PNG/RGBA, independent80-digit Decimal math,
product output and actual Java pixels. Independent review separately ran131
Magick observations and used100-digit math rather than trusting our report.

Causal result for the tested pipeline:

1. TIFF photometric decoding yields the original linear sample expanded by257.
2. The actual16-bit sRGB result equals nearest(65535 × standard transfer), for
   every measured value, including all256values of both Gray ramps. The isolated
   raw16depth control additionally checks all65536possible Q16values; this is an
   external control, not new16-bit TIFF support in the product.
3. Applying the original explicit depth8 operation then exporting16bits yields
   exactly257 × floor(previousQ16 /257). Original displayed bytes equal that floor.
4. Moving depth8 before the transfer leaves the subsequent16-bit gamma result
   unchanged, independently isolating the precision loss to the post-transfer
   depth operation. This counterfactual is a control, not a replacement reference.
5. Product output is nearest8-bit standard sRGB and equals actual Java.121input
   values differ from the two-stage floor; these predict every differing channel
   in all14original failures exactly, with the original maximum difference1.

Using direct double-precision floor is an insufficient model: intermediate Q16
rounding changes three values (144/192/235) versus exact direct floor. A naive
floating-point calculation also gives an artificial255endpoint discrepancy;
the mathematical endpoint is explicitly exact. Neither effect is a new decoder
bug. The product's existing nearest8-bit behavior should not be changed to mimic
this explicit depth-floor pipeline.

Tagged7.1.1-43 source supports the observation: non-HDRI `SetImageDepth` maps
pixels through `ScaleQuantumToAny`; the integer conversion there truncates without
nearest rounding. The HDRI branch differs. We inspected source, not copied or
linked it into the product. Scope is this exact observed version/build/pipeline,
not every ImageMagick version, mode, default or output writer.

Primary source references:
[SetImageDepth](https://raw.githubusercontent.com/ImageMagick/ImageMagick/7.1.1-43/MagickCore/attribute.c),
[quantum conversion](https://raw.githubusercontent.com/ImageMagick/ImageMagick/7.1.1-43/MagickCore/quantum-private.h),
[TIFF6](https://www.itu.int/itudoc/itu-t/com16/tiff-fx/docs/tiff6.pdf),
[sRGB formula](https://www.w3.org/TR/2026/CRD-css-color-4-20261029/#color-conversion-code).

Newly written PNG containers contain current tIME/date text, so their complete
container bytes can differ from the frozen original. All original encoded PNG
hashes remain unchanged; the diagnostic checks CRC and every non-time chunk and
compares complete RGBA bytes at tolerance0. Original and rerun chunk hashes are
recorded separately, rather than stripping/reencoding either PNG. The original
72gate was already a pixel comparison, not a timestamp-sensitive container gate.

Run the actual diagnostic after publishing the CLI, from the safe SDK environment:

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
python3 -B scripts/diagnose_tiff_quantization.py --published artifacts/published \
  --dotnet-root /workspace/.toolchains/dotnet --work-dir /tmp/new-tiff-diagnostic
```

The directory must not exist.161actual child calls exercise the original command,
raw decode/gamma/post-depth/reordered controls, product and Java. Diagnostic
success means the discrepancy is explained, not that the original14failures pass.
The original TIFF sample's nine commands/hashes remain unchanged. No new product
or font dependency and no new external format is introduced. Full migration/full
visual acceptance remain false: oldGIF20failures/80controls, Splash failures and
83pass+4superseded Unsupported assertions retain their own scope and thresholds.
Windows/macOS/OFDGUI/PDF-UA remain untested.14modules0Complete/7Partial/7Pending;
570mainJava source-file mappings0Complete/139Partial/431Pending, not percentages.
