# Character orientation in a real Chinese OFD

[Source OFD](source.ofd), [searchable vector PDF](source.pdf) and [native preview](preview.png) are self-generated, nonpersonal examples. Two pages exercise four clockwise glyph directions, HScale, templates, a nested vector and object shear. Glyph rotation does not move TextCode anchors. Duplicate/quarter-turn editing gives3pages, merging gives5. This is not vertical shaping or full ReadDirection support.

From repository root use .NET10 and fresh destinations. In the selected execution environment first source `/tmp/ofdrw-env42.sh`; retain `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and `DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home`. Do not create a new Home or elevate.

```sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet build OFDRW.NET.sln -c Release
dotnet publish samples/Ofdrw.Cli -c Release --no-restore -o /tmp/ofdrw-direction-published
python3 scripts/replay_direction_sample.py --sample samples/documents/character-direction --published /tmp/ofdrw-direction-published --dotnet-root /workspace/.toolchains/dotnet --work-dir /tmp/ofdrw-direction-example
```

The replay executes all12 actual CLI calls in [commands.json](commands.json), expands `{font}` to the audited repository OFL fixture and checks all12 [output hashes](expected-outputs.json). Example fixed-writer API: `page.AddOrientedText("中文", boundary, fontId, 8, 90, x:30, y:30);`. Default advances use embedded font metrics. Existing AddText remains compatible and uses direction0. Explicit widely spaced anchors in this demonstration remain widely spaced; automatic word spacing is not inferred. Independent tight-word tests separately verify ordinary extraction and whole-word search at every supported direction and three scales.

PDF visible glyphs are vector Forms; the invisible Unicode layer uses oriented Type3 programs with logical reading matrices. It is not original-font embedding or PDFUA. Unsupported directions/features and budget excess fail explicitly. Old cross-backend visual failures persist; Windows/macOS/GUI selection/full shaping/signatures are untested or unfinished. [Exact scope and evidence](../../../docs/INCREMENT-62.md).

All example plans/text are original MIT. Embedded `OfdrwLayoutCJK-Regular` is the existing licensed OFL1.1 fixture; [license](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt), [copyright](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt) and [provenance](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json) remain authoritative. No additional font/image download or system font replacement.
