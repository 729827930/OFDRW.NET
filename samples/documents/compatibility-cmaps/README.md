# cmap6/13 real CJK collection sample

This owned three-page Chinese table uses one embedded unsigned OTC with two renamed OFL CFF faces: Unicode cmap6 for explicit BMP entries and cmap13 for constant-GID groups. The latter intentionally maps U+20000/U+20001 to the existing 中 glyph to test distinct Unicode extraction from a shared glyph. Those aliases are test author choices, not linguistic glyph or variation-sequence support.

The actual PDF contains searchable Unicode text and vector outlines. It is not original-font embedding or full PDF/UA/visual interoperability acceptance. Existing project visual failures remain. Windows/macOS and GUI clicking are unverified. See adjacent licenses and copyright.

From the repository root, publish the CLI to an absolute output directory:

```sh
dotnet publish samples/Ofdrw.Cli -c Release -o /absolute/path/to/published
python3 scripts/replay_cmap_sample.py --sample samples/documents/compatibility-cmaps --published /absolute/path/to/published --dotnet-root /absolute/path/to/dotnet --work-dir /new/empty/sample-run
```

The verifier creates its new directory and runs the nine actual commands in `commands.json`, checking all nine hashes in `expected-outputs.json`. It opens the source, resolves both collection faces, exports/renders, duplicates and rotates page1, then merges. Inspect the source PDF and preview directly; build source/runtime requirements are in the root README. Product execution uses .NET only.

To regenerate the derivative fonts and the independent format4/12 controls, run `scripts/acceptance_compatibility_cmaps.py` with the same publish output and a new work directory. It requires the existing Python acceptance dependencies, performs independent FontTools/Unicode/pixel checks, and exercises explicit malformed-font failures. `input.json` is the corresponding original table plan; derivative fonts are generated from the existing licensed LayoutFont fixture, not downloaded or discovered from the system.
