# Reference and clip diagnostics sample

Self-generated four-page Chinese/English OFD and searchable vector PDF derived
from the existing licensed archive-preflight sample; existing OFL font notices
remain in the repository. No personal data, new font download or runtime service.

The first text object has a covering rectangular Area union a zero-width Area.
The CLIP_AREA warning describes only that one degenerate rectangle; content must
not be declared invisible, deleted or redacted. This is a limited read-only
diagnostic, not full OFD-A or effective clipping validation.

```sh
dotnet run --project samples/Ofdrw.Cli -c Release -- inspect-archive samples/documents/archive-reference-clips/source.ofd --rules EXTERNAL_RESOURCE,CLIP_AREA
dotnet run --project samples/Ofdrw.Cli -c Release -- convert-pdf samples/documents/archive-reference-clips/source.ofd /new/output.pdf
dotnet run --project samples/Ofdrw.Cli -c Release -- render samples/documents/archive-reference-clips/source.ofd 1 240 200 /new/output.png
```

Use fresh output paths. In the managed execution environment first apply env42,
explicitly disable certificate generation and retain the existing CLI Home.
`expected-files.json` records original bytes. The pure .NET native pixels and
independent PDF extracted text match the unclipped source. **Cairo240x200 does
not match:** source-cairo versus baseline-cairo differ in170 color channels,
maximum187, original tolerance0. Root cause is unresolved; this sample is not a
full visual acceptance pass. Windows/macOS/GUI and PDF/UA have not been tested.
See [scope and original failure](../../../docs/INCREMENT-105.md).
