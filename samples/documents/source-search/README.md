# Source keyword search sample

This owned three-page OFD embeds two renamed licensed OFL CJK fonts, a reusable header and vector text. `source.pdf` is real vector/Unicode output; `preview.png` is the native first-page preview. Editing duplicates and rotates a page (four pages); merging yields seven pages.

Build/publish with .NET10. In the selected environment every SDK invocation must first source `/tmp/ofdrw-env42.sh`, explicitly retain `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and the existing `DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home`. Never create another Home, elevate or read/export/trust/delete certificates.

```sh
python3 scripts/replay_source_search_sample.py --sample samples/documents/source-search --published /absolute/published --dotnet-root /absolute/dotnet --work-dir /new/empty/work
```

`commands.json` contains the twelve actual CLI invocations; the replay copies the two inputs into `work/inputs`, executes the commands and verifies twelve output hashes against `expected-outputs.json`. For a single query:

```sh
/absolute/published/Ofdrw.Cli search-source source.ofd 1 -1000 -1000 2000 2000 中文 --include-templates
```

Default scope yields three matches; expanded scope yields five, with first baselines `(3,7),(7,22),(27,22),(7,42),(61,61)` in millimetres. Region `(0,0,10,10)` selects only the template match. Document selection is zero-based, page selection one-based. Results identify original UTF16 offsets and whole-scalar baselines. Complete TextCode matches are non-overlapping before region filtering; partial matches, separate codes, annotations and cross-code joins are excluded. No-match concerns only this stated scope.

These source positions are not glyph rectangles, visible-ink/OCR results or redaction. Hidden/clipped text remains source text. Large complete source snapshots, excessive matches and invalid input explicitly fail; they do not produce partial JSON. Signature editing, arbitrary shaping, full upstream KeywordExtractor rectangles/cross-code behavior, Windows/macOS/GUI/PDFUA and full visual equivalence remain unfinished/unverified. Historical visual failures retain their original thresholds.

Root/generated assets: MIT. Embedded font programs: adjacent OFL and the separate layout/draw copyright notices. No external/private data or original upstream font payload is included. PDF outlines do not claim original font-program embedding. See docs/INCREMENT-57.md for evidence and limits.
