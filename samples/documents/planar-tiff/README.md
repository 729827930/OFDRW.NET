# Component-plane TIFF in Chinese forms

Own MIT image/documents with the existing renamed OFL-1.1 CJK font subset: [font source/license](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont), [LICENSE](../../../LICENSE), [NOTICE](../../../NOTICE). No personal data or duplicate font.

`image.tif` is a new 3×2 RGB8, PlanarConfiguration2, PackBits32773 image, with component-major R/G/B strip arrays, reverse physical storage and legal paired NOPs. It is **not** a re-encoding or replacement of the original17 reference cases. Those original Java13 and Magick9 failures stay false at zero; their per-case causes are recorded separately. Raw1 and PackBits32773 planarRGB8 are supported; gray-planar, other depths/predictors/ICC/multipage/compression remain refused.

`source.ofd/pdf` have4 pages of automatic table flow with repeated headers. Duplication/rotation gives5 edited pages; merging produces9 pages. Encoded planar TIFF bytes remain unmodified in OFD. Searchable/vector PDF keeps Unicode/text geometry and embeds independently decoded RGB; it is not a full-page bitmap PDF.

From repository root (choose an absent output directory):

```bash
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/published
python3 scripts/replay_planar_sample.py --published artifacts/published \
  --dotnet-root /path/to/dotnet --work-dir /tmp/new-planar-replay
```

`replay.json` contains9 actual commands and9 raw output hashes. In the managed development environment every SDK call must first source `/tmp/ofdrw-env42.sh`, explicitly retain DOTNET_GENERATE_ASPNET_CERTIFICATE=false and the existing CLI Home.

[Implementation, original failures, exact scopes](../../../docs/INCREMENT-77.md). Actual platform is Linux/SDK10.0.403; Windows/macOS/OFD GUI/PDFUA/full shaping/signatures are not verified. Existing TIFF14/GIF20/Splash/TTF/Cairo/AWT failures remain. Crop/delete is not redaction.
