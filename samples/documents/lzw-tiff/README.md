# LZW TIFF in Chinese forms

Self-generated MIT image/documents, no personal data. Existing renamed OFL CJK subset is embedded; [OFL/source](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont), root [MIT](../../../LICENSE) and [NOTICE](../../../NOTICE) retain their own scope. No new font copy or runtime dependency.

`image.tif`:3×2 RGB8, modern MSB/early-change LZW5, component planes, horizontal Predictor2, per-strip dictionary reset. `source.ofd/pdf`:4 automatic table pages with repeated Chinese headers; duplicate/quarter-turn produces5 pages, merge9. Original encoded TIFF remains in OFD; PDF has searchable Unicode/vector glyphs and actual decoded RGB image streams.

From repository root, with an absent output directory:

```sh
python3 scripts/replay_lzw_sample.py --published /absolute/publish --dotnet-root /absolute/dotnet --work-dir /new/replay-directory
```

Nine real commands/nine original output hashes in `replay.json`. For SDK work in the selected managed environment, first source `/tmp/ofdrw-env42.sh`, retain the existing CLI Home and explicitly set DOTNET_GENERATE_ASPNET_CERTIFICATE=false.

Bounded single-IFD8bit unsigned Gray/RGB, top-left strips, both byte orders/chunky or RGB planes, Predictor1/2. Initial Clear/explicit EOI, only zero pad bits in final byte, full4096 dictionary requires Clear/EOI. Old bit-reversed/late-change fallback, other depths, ICC, alpha, tiles and multipage remain unsupported. The25-case original JDK reference retains one consecutive-Clear NPE; successful product/Pillow/oracle controls do not turn that Java failure into a pass or establish general Java compatibility.

[Implementation and limits](../../../docs/INCREMENT-88.md). Full library/visual/Windows/macOS/GUI/PDFUA/complex shaping/signature acceptance is incomplete. NOT_VERIFIED is not signature verification; page crop/delete is not redaction. Old visual failures and exact thresholds remain unchanged.
