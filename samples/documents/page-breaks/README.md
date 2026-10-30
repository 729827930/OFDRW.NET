# Manual page breaks — Chinese sample

Own generated MIT documents; embedded renamed CJK test subset is OFL-1.1. Font source/license: [LayoutFont fixtures](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont), project [MIT](../../../LICENSE) and [NOTICE](../../../NOTICE). No personal data or standalone duplicate font is included.

`source.ofd` / `source.pdf` have six pages, including two blank body pages with ordinary header/footer text. `edited.*` duplicates page2, rotates the copy90°, and has seven pages. `merged.*` has thirteen pages. Preview PNGs show source page2, edited page3 and merged page13. Literal page labels survive editing rather than renumbering.

Build the CLI from repository root (SDK10); then replay all nine commands in an empty directory with raw SHA256 checks:

```bash
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/published
python3 scripts/replay_page_break_sample.py --published artifacts/published \
  --dotnet-root /path/to/dotnet --work-dir /tmp/new-page-break-replay
```

In this managed development environment, every SDK call must first source `/tmp/ofdrw-env42.sh`, keep `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and the existing CLI Home. No new Home or certificate action is needed.

`input.json` includes `pageBreakBefore` / `pageBreakAfter`; consecutive commands preserve a blank page. Trailing markers are lazy except after a body already exactly full. Input does not invoke external URLs or arbitrary callbacks. [Implementation boundaries and upstream evidence](../../../docs/INCREMENT-74.md). The nine exact CLI commands, output hashes and page counts are in `replay.json`.

Linux was actually tested with SDK10.0.403. Windows/macOS and interactive OFD GUI behavior were not tested. These samples demonstrate bounded page breaks, not full upstream layout or visual compatibility.
