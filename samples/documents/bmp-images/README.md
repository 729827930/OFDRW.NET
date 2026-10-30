# BMP images in an actual Chinese OFD form

Self-generated24-bit bottom-up and32-bit top-down BGRX images flow through a Chinese table with repeated headers. The original BMP payloads are in [source.ofd](source.ofd); [source.pdf](source.pdf) contains searchable Unicode, vector glyph appearances and decoded RGB image streams. [preview.png](preview.png) is the managed native preview. Width120→60mm reflows3→4pages, editing gives4pages and merging7.

From repository root use fresh destinations, .NET10 and an existing CLI Home. In the selected execution environment first source `/tmp/ofdrw-env42.sh`; retain `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and `DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home`. Do not create an alternate Home or elevate. Build then publish into a new directory:

```sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet build OFDRW.NET.sln -c Release
dotnet publish samples/Ofdrw.Cli -c Release --no-restore -o /tmp/ofdrw-bmp-published
python3 scripts/replay_bmp_sample.py --sample samples/documents/bmp-images --published /tmp/ofdrw-bmp-published --dotnet-root /workspace/.toolchains/dotnet --work-dir /tmp/ofdrw-bmp-example
```

The replay reads [commands.json](commands.json), copies the five explicit inputs into its new work directory, expands `{font}` to the repository's audited OFL CJK fixture and executes all eleven real CLI commands. [expected-outputs.json](expected-outputs.json) records every output SHA256; replay fails on any difference. No external services or installed font scan. An individual command is `Ofdrw.Cli decode-bmp logo.bmp new.png` or `Ofdrw.Cli convert-pdf source.ofd new.pdf` with `DOTNET_ROOT` pointing to your runtime. Ordinary users should adapt the runtime path to their installation.

Supported here:40-byte Windows info header, uncompressed BI_RGB24BGR/32BGRX, DWORD rows in either order; BGRX is opaque. No palettes/masks/RLE/CORE/V4/V5/profiles/alpha extension. No general BMP annotation or BMP encoder. Invalid inputs explicitly fail and preserve existing destinations. Old cross-backend visual failures persist; equivalent BMP versus PNG controls passing does not mean full OFD compatibility. Windows/macOS/GUI/PDFUA untested. See [scope/evidence](../../../docs/INCREMENT-61.md).

BMP patterns, plans and text are original, nonpersonal MIT examples. Embedded `OfdrwLayoutCJK-Regular` comes from the already-audited OFL1.1 fixture; see [font license](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt). Font outlines in PDF are vector Forms with a hidden Unicode text layer, not original-font embedding or a PDFUA claim. [LICENSES.txt](LICENSES.txt) records provenance.
