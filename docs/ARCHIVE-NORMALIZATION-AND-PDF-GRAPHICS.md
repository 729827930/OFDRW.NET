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
  - Translates PDF content-stream graphics state (`q`, `Q`, `cm`, `rg`, `RG`, `g`, `G`, `w`) and path ops (`m`, `l`, `c`, `re`, `h`, `n`, `S`, `s`, `f`, `F`, `B`, `b`) into OFD `PathObject` shapes with millimeter boxes and stroke/fill RGB colors.
  - Translates `Do` XObject `/Subtype /Image` (`FlateDecode`/uncompressed 8-bit `DeviceRGB` and `DeviceGray`, plus `DCTDecode` JPEG) with axis-aligned positive CTM placement into OFD embedded resources and `ImageObject` placements.
  - Refuses `SMask`, `Mask`, `ImageMask`, unsupported color spaces/filters/rotations, and nested/unmatched state stacks atomically.
