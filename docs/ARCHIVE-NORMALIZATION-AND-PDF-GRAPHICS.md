# Bounded Archive Normalization & PDF Vector Graphics / Image Conversion

- Upstream references:
  - `ofdrw-archive`: archive preflight repair/normalization subset (`OfdArchiveNormalizer` / CLI `normalize-archive`)
  - `ofdrw-converter`: PDF→OFD graphics/image conversion (`PdfGraphicsExtractor`, `PdfOfdConverter`, `pdf-to-ofd`)
- Supported normalization scope (`OfdArchiveNormalizer` / `normalize-archive`):
  - Enforces `OFD/@DocType="OFD-A"` while preserving existing `DocBody`/`DocInfo` and page/resource payloads.
  - Optional `--remove-permissions` strips declared `Document/Permissions`.
  - Optional `--prune-orphans` removes unreferenced XML/resource parts reported by `OfdArchivePreflight` `REFERENCE_CLOSURE` while retaining all referenced parts and `OFD.xml`.
  - Rewrites packages deterministically via `OfdPackageBuilder` (`PortableZip.Normalize`) and re-verifies with `OfdArchivePreflight`.
  - Refuses signed OFDs (modifying package parts invalidates signatures) and refuses overwriting existing targets by default.
- Supported PDF→OFD graphics/image expansion (`PdfOfdConversionOptions` / `--include-graphics`, `--include-images`):
  - Preserves strict default refusal when `IncludeGraphics` / `IncludeImages` are `false`.
  - Translates PDF content-stream graphics state (`q`, `Q`, `cm`, `rg`, `RG`, `g`, `G`, `w`), path ops (`m`, `l`, `c`, `v`, `y`, `re`, `h`, `n`, `S`, `s`, `f`, `F`, `f*`, `B`, `b`, `B*`, `b*`) including `EvenOdd` rule into OFD `PathObject` shapes with millimeter boxes and stroke/fill RGB colors.
  - Translates bounded Form XObjects (`/Subtype /Form` with `/Matrix` & scoped `/Resources`, depth <= 8) and `Do` Image XObjects (`FlateDecode`/uncompressed 8-bit `DeviceRGB` and `DeviceGray` with optional 8-bit `DeviceGray` `/SMask` soft alpha compositing into RGBA PNG, plus `DCTDecode` JPEG) with axis-aligned positive CTM placement into OFD embedded resources and `ImageObject` placements.
  - Refuses `Mask`, `ImageMask`, `Decode`, `DCTDecode`+`SMask`, unsupported color spaces/filters/rotations, and nested/unmatched state stacks atomically.
