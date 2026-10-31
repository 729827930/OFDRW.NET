# PackBits TIFF in Chinese forms

Own MIT documents and image, no personal data. Embedded renamed CJK font subset is OFL-1.1: [font source/license](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont), project [LICENSE](../../../LICENSE) and [NOTICE](../../../NOTICE). No standalone duplicate font or unknown library asset.

`image.tif` is a3×2 RGB8 PackBits image. It is an additional no-nop encoding of the same known pixels; this avoids the separately measured bare JDK21.0.12.1 no-op defect. Original17 inputs and13 Java failures are retained in tests/evidence, not replaced. The .NET decoder supports legal nops with strict row, strip and work bounds. Other compression, depth, ICC and multipage interpretations remain unsupported.

`source.ofd/pdf` have4 pages with real automatic table flow/repeated headers/images. `edited.*` duplicate/rotate page1 to5 pages. `merged.*` have9 pages. PNG previews show source1/edited2/merged9. Encoded TIFF bytes remain in the OFD, while the vector/searchable PDF contains independently verified decoded RGB and Unicode; this is not a full-page bitmap PDF.

From repository root:

```bash
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/published
python3 scripts/replay_packbits_sample.py --published artifacts/published \
  --dotnet-root /path/to/dotnet --work-dir /tmp/new-packbits-replay
```

`replay.json` lists9 actual commands and9 output rawSHA256 values. In the managed development environment every SDK call must first source `/tmp/ofdrw-env42.sh`, retain DOTNET_GENERATE_ASPNET_CERTIFICATE=false and the existing CLI Home. No new Home/certificate action is needed.

[Implementation, original reference failures and exact limits](../../../docs/INCREMENT-76.md). Actual test platform was Linux/SDK10.0.403; Windows/macOS and interactive OFD GUI were not tested. New Java13/new Magick9 and old TIFF14/GIF20/Splash failures remain failures at the original zero/visual gates.
