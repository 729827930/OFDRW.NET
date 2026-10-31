# Inline reserved space — Chinese forms

Own generated MIT documents, no personal data. Embedded renamed CJK font subset is OFL-1.1: [source/license](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont), project [LICENSE](../../../LICENSE) and [NOTICE](../../../NOTICE). No standalone duplicate font or unknown asset.

`source.*` is a six-page rich form with explicit inline placeholders, page bands and manual breaks. `table.*` is a six-page table with rich/ordered-content cells and repeated headers. `edited.*` duplicates source page2 and rotates the copy, giving seven pages. `merged.*` combines edited+table to thirteen pages. Preview PNGs show source2/table1/edited3/merged13. Generated page labels remain literal after editing.

From repository root, build the CLI and replay twelve actual commands with twelve raw file SHA256 checks:

```bash
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/published
python3 scripts/replay_placeholder_sample.py --published artifacts/published \
  --dotnet-root /path/to/dotnet --work-dir /tmp/new-placeholder-replay
```

In this managed environment every SDK call first sources `/tmp/ofdrw-env42.sh`, retains `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and the existing CLI Home. Do not create another Home or operate certificate stores.

Use `{"text":"","placeholderWidth":6}` in a span. Width is finite0.001..5000mm, atomic, and must fit a line. The placeholder emits no text or underlining; LetterSpacing and Underline are refused. Real text follows the gap at its actual coordinate. No fake spaces/U+FFFC appear in product source/PDF text mappings. PDF extractors may infer whitespace geometrically, and source search does not join separate TextCodes. This is not OCR, redaction, full shaping or full Java layout parity. [Precise upstream differences and scope](../../../docs/INCREMENT-75.md).

Actual acceptance was Linux/SDK10.0.403; Windows/macOS and interactive OFD GUI were not tested. Original TIFF/GIF/Splash and other visual failures remain recorded at their old thresholds.
