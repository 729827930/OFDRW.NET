# Source keyword arrays

Owned two-page/two-OFL-font Chinese document with template and reusable vector text. `source.pdf` is actual vector/Unicode output; `preview.png` is native. Duplicate/quarter-turn editing yields three pages and merge yields five. No private data or newly downloaded fonts.

```sh
python3 scripts/replay_keyword_batch_sample.py --sample samples/documents/keyword-batches --published /absolute/published --dotnet-root /absolute/dotnet --work-dir /new/empty/work
```

The eleven documented CLI commands in commands.json copy seven inputs under work/inputs and check eleven output hashes. Example:

```sh
/absolute/published/Ofdrw.Cli search-source-many source.ofd expanded.json
```

Input keywords are 中文, 测试, 中文. Expanded source scope returns ten hits, including duplicated keyword indices0/2; direct scope seven; region0,0,10,10 returns the two template hits. Source/code order precedes input keyword order, then non-overlapping original UTF16 offsets. Source identity and whole-scalar baselines survive rotation/merge; these are not glyph boxes/visible ink/OCR/redaction. Different TextCodes never join.

Plan is strict UTF8 JSON object: page(one-based), document(zero-based,optional), region(four finite mm values), keywords(1..16,each1..256 UTF16,total<=1024), includeTemplatesAndComposites(optional bool). Duplicates are intentional. All input semantics validate before source opening. Each keyword delegates to the existing source search and consumes its query/region/work budget; batch coordination/output caps are additional, not a total CPU measure or a one-pass optimization. Errors emit no partial successful JSON.

In the selected environment every SDK caller must source /tmp/ofdrw-env42.sh, explicitly retain DOTNET_GENERATE_ASPNET_CERTIFICATE=false and existing DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home. Never create another Home, elevate or perform certificate actions. Runtime is pure.NET; recovery/testing scripts use Python/Git. Root/generated data MIT; embedded renamed CJK font programs OFL and adjacent copyright notices. PDF outlines do not claim original font-program embedding. Windows/macOS/GUI/PDFUA/full visual and full upstream class parity remain unverified/unfinished; historical visual failures keep original thresholds. See docs/INCREMENT-58.md.
