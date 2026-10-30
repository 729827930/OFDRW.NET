# FitH/FitV internal navigation sample

Self-generated Chinese two-page OFD has page1 physical origin(10,20), bookmarks H(Top35)/V(Left25), default-axis0 bookmarks on page2, a nested outline and two object CLICK links. `source.pdf` has real numeric FitH/FitV targets, searchable Unicode and a retrievable owned attachment. `preview.png` is the native page1 render.

`edited.ofd` duplicates page1 and rotates the first and last output pages90/270degrees:3pages. Targets bind to the first surviving page occurrence. `merged.ofd` adds a second two-page plain source:5pages. The explicit attachment-removal step prevents a known cross-source ID collision; its retained original package remains in base.ofd. Removing a reference/cropping/deleting pages is not redaction.

Build/publish from repository root using the configured SDK environment:

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release -o /tmp/ofdrw-axis-published
python3 -B scripts/replay_axis_sample.py --published /tmp/ofdrw-axis-published --dotnet-root /workspace/.toolchains/dotnet --work-dir /tmp/ofdrw-axis-replay
```

The script executes all nine real commands in replay.json from a clean directory and verifies nine original SHA256 values. Inputs/outputs and plans are provided here. Outside this container use your existing SDK10.0.403/runtime10 configuration and licensed assets; do not create an unconfigured CLI Home. No Java service or system-font scanning is required.

Supported: FitH Top / FitV Left, omitted or ASCII-empty axis0; in-bounds physical/application viewport; axis-preserving/exchanging nondegenerate page transforms, including quarter-turn edits; scoped merge/bookmark/link rebinding; true PDF destinations. Unsupported: FitR, partial XYZ, irrelevant axis/Zoom, nonfinite/outside targets, sheared/degenerate axis transforms, removed targets without explicit navigation removal, external/automatic actions or signed editing. No clamping or silent target dropping. OFD GUI actual click and Windows/macOS are untested. Prior visual failures remain; this sample does not prove full-library compatibility.

See [range and evidence](../../../docs/INCREMENT-65.md) and [licenses](LICENSES.md).
