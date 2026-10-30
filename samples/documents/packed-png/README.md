# Packed PNG Chinese form

`source.ofd` / `source.pdf` contain two real automatically laid out pages, six original PNG resources (1/2/4-bit gray/indexed), embedded licensed Chinese text and repeated table headers. `preview.png` is the native first page. All pixels/documents are self-generated; see LICENSES.txt. P2/P4 intentionally encode equal pixels differently, exercising resource identity and dedup.

Use the existing licensed font fixture and a local published CLI. `commands.json` gives all12 exact argument arrays, with `{sample}`, `{out}`, `{font}` placeholders; expected-outputs.json pins12 outputs on the recorded Linux/.NET10 environment. The output directory must be new. No output is written into this sample folder.

```sh
# SDK commands in the selected environment always need the approved guard.
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /new/parent/published
python3 scripts/replay_packed_png_sample.py --published /new/parent/published --dotnet-root /workspace/.toolchains/dotnet --work-dir /new/parent/sample-run
```

The twelve operations create/convert/preview the source, generate the six-page narrow form, duplicate/rotate to three pages, add a PNG annotation, explicitly flatten it to PDF, merge into five pages, and decode P2 to RGBA8. The source-image payloads remain original packed PNG bytes in OFD. PDF uses decoded RGB8 plus alpha masks. Unsupported color management/16-bit/Adam7/APNG and broader compatibility remain unfinished; [scope and retained failures](../../../docs/INCREMENT-64.md) apply. Editing/cropping/deleting content does not establish redaction or preserve signature validity. No GUI/cross-platform acceptance claim.
