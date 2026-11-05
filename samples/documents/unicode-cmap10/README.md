# Embedded Unicode format 10 sample

`cmap10.ofd` has two Chinese pages and a shared template. Its three embedded fonts use only Unicode platform 0/encoding 4 format 10; `cmap12-control.ofd` has identical outlines/metrics with equivalent format 12 maps. The Chinese CFF header is an OFL derivative of the existing renamed Ofdrw Layout CJK font: see `OFL.txt` and `COPYRIGHT.txt`. The original MIT `SyntheticFont` supplies rectangle glyphs for the BMP/supplementary rows. Supplementary Han **code points are deliberate block glyphs**, not claims of authentic Han outline coverage.

`source.pdf`, `merged-actual.ofd/pdf`, `layout-10.ofd/pdf` and the PNG/SVG controls demonstrate native rendering, conversion, rotated duplicate/merge and nine-page layout. The layout text is checked on every page, with a pixel comparison on page 1. `validation.json` records actual command results, independent FreeType/FontTools/raw checks and the 24 zero-tolerance pairs. Original input/output files are retained; no reference pixels are patched. `bad.ttf` / `bad.ofd` are intentional malformed-header fixtures; `refused-*.bin` contain sentinel bytes for output preservation checks.

Reproduce using a fresh work directory and a local published CLI:

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
python3 scripts/acceptance_cmap10.py --published /path/to/published --dotnet-root /workspace/.toolchains/dotnet --assets samples/documents/unicode-cmap10 --work-dir /tmp/ofdrw-cmap10-fresh
```

The harness needs the existing FreeType, FontTools, Pillow, pypdf, Cairo and librsvg test tools. It never uses a browser or downloads fonts. Format 10 is a compatibility fallback, with no promise for Windows, arbitrary fonts, new shaping, cross-backend equivalence or full-library visual acceptance. See [scope](../../../docs/UNICODE-CMAP10.md).
