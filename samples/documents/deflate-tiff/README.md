# Bounded Deflate TIFF sample

Self-generated Chinese/English multi-page table with a two-row RGB component-plane TIFF (Compression8, Predictor2). Source has 4 pages, duplicate/rotated edit 5 pages, merge 9 pages. The image and document data are synthetic and MIT. Embedded CJK font material retains its separate SIL OFL 1.1 license; provenance and OFL are under `tests/Ofdrw.Tests/Fixtures/LayoutFont/`.

```sh
python3 scripts/replay_deflate_sample.py --published /absolute/publish --dotnet-root /absolute/dotnet --work-dir /fresh/output
```

Nine actual commands and raw output SHA256 values are in `replay.json`. Use the source font fixture already in this repository; no system font search or replacement is performed. Test helpers use Python/pypdf; the product executable requires only the supported .NET runtime.

This is a one-IFD, top-left, unsigned Gray8/RGB8 strip subset for zlib Deflate8/32946, including selected Predictor2 and planar images. Preset dictionaries, raw/gzip/concatenated streams, trailing full bytes, invalid Adler32 and unsupported TIFF interpretations refuse. Existing byte/pixel/strip/work limits apply. It is not complete ImageIO/TIFF compatibility, OCR, signing or PDF/UA. Old GIF/TIFF/PackBits/LZW-JDK/visual false observations remain unchanged; Windows/macOS/GUI acceptance is unverified.
