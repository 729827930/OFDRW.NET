# Offline Chinese HTML preview

Use the repository's self-generated three-page [paragraph form](../paragraph-boxes/source.ofd), with its retained licensed OFL font and the existing source/NOTICE attribution. No personal data or newly downloaded font is required.

From the repository root after building/publishing the CLI:

```sh
Ofdrw.Cli export-html samples/documents/paragraph-boxes/source.ofd preview.html --width 240 --pages 3,1,2,3
```

Open `preview.html` locally. All four displayed pages, including the repeated last page, are self-contained SVG images; no server, Java service, network connection or installed source font is needed. This static subset has no selectable HTML text or clickable document links. Unsupported document features fail explicitly. See [the exact scope](../../../docs/INCREMENT-109.md).

Validation writes the generated HTML, per-page SVG, browser PNGs and report into the run's persistent `artifacts` recovery evidence, rather than adding another copy of the same embedded font to Git. Existing historical fixed sample links remain.
