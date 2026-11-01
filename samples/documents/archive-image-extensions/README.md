# Image extension archive diagnostics

Self-generated inert vendor metadata and PNG added to the existing licensed
four-page Chinese reference-digests source. Existing embedded font provenance
remains under that sample: [font OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)
and [source/third-party NOTICE](../../../NOTICE), separately from the root MIT.
No new
third-party code or font asset is introduced. Namespace URLs/text are never
accessed. Files contain no personal data, signing credentials or certificates.

`source.ofd` is an ordinary OFD with one unused Image resource carrying an opaque
direct vendor child. `source.pdf` contains the known searchable page content;
`source-preview.png` is its first-page native preview. Vendor data has no defined
visual meaning here. `declared-ofd-a.ofd` and partial-report.json demonstrate
14/23 bounded checks, not full OFD-A compliance. selected-report.json selects only
IMAGE_EXTENSION and shows its WARN; a warning does not certify the document.
The expected-files manifest binds the actual bytes.

From a repository checkout, using a supported installed .NET10 SDK:

```sh
dotnet publish samples/Ofdrw.Cli -c Release -o artifacts/sample-published
artifacts/sample-published/Ofdrw.Cli inspect-archive samples/documents/archive-image-extensions/source.ofd --rules IMAGE_EXTENSION
artifacts/sample-published/Ofdrw.Cli convert-pdf samples/documents/archive-image-extensions/source.ofd artifacts/image-extension.pdf
artifacts/sample-published/Ofdrw.Cli render samples/documents/archive-image-extensions/source.ofd 1 200 180 artifacts/image-extension.png
python3 -B tests/reference/archive_image_extension_probe.py --published artifacts/sample-published --output artifacts/image-extension-probe
```

The Python probe additionally needs the existing Pillow and pypdf test tools and
must use a new output directory. It independently checks namespaces, malformed
XML/protected paths/budgets, four-page CJK text/native pixels, supported canonical
resource merge order and explicit refusal of merging unknown resource children.
PDF export of the declared OFD-A variant also still refuses. No silent extension
removal, extension execution, archival repair or signature verification is offered.
Linux was tested; Windows/macOS/GUI and broad interoperability are unverified.

In the managed development environment all SDK calls must first source
`/tmp/ofdrw-env42.sh`, preserve the existing CLI Home and explicitly keep
`DOTNET_GENERATE_ASPNET_CERTIFICATE=false`; no certificate operation is required.
