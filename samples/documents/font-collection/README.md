# Use an explicitly selected collection face for real Chinese OFD/PDF

[OFD](source.ofd), [PDF](source.pdf), [preview](preview.png) are actual generated files. The small owned-cjk.otc contains two renamed OFL derivatives of the repository's licensed CJK fixture, with shared tables and the same outlines but distinct names. Zero-based index1 is deliberately selected. Independent synthetic TTF controls separately prove different advances and ink for different indices; this sample does not claim the two CJK derivatives have different ink.

These fourteen CLI commands reproduce the fourteen file hashes in expected-outputs.json from repository root, with fresh destinations and .NET10. Disable SDK certificate generation and retain an existing CLI home. In the selected execution environment every SDK caller first sources /tmp/ofdrw-env42.sh, explicitly sets DOTNET_GENERATE_ASPNET_CERTIFICATE=false and verifies DOTNET_CLI_HOME=/tmp/ofdrw-dotnet-home; no alternate home or escalation.

```sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
mkdir -p artifacts/font-collection-example
dotnet build OFDRW.NET.sln -c Release
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- font-collection-info samples/documents/font-collection/owned-cjk.otc > artifacts/font-collection-example/info.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- font-extract-face samples/documents/font-collection/owned-cjk.otc artifacts/font-collection-example/face.otf 1
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/font-collection/input.json artifacts/font-collection-example/source.ofd artifacts/font-collection-example/face.otf artifacts/font-collection-example/face.otf --image samples/documents/font-collection/logo.png --image samples/documents/font-collection/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/font-collection-example/source.ofd artifacts/font-collection-example/source.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- render artifacts/font-collection-example/source.ofd 1 240 260 artifacts/font-collection-example/preview.png
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- layout-table samples/documents/font-collection/narrow-input.json artifacts/font-collection-example/narrow.ofd artifacts/font-collection-example/face.otf artifacts/font-collection-example/face.otf --image samples/documents/font-collection/logo.png --image samples/documents/font-collection/gray.jpg
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/font-collection-example/narrow.ofd artifacts/font-collection-example/narrow.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- extract-region artifacts/font-collection-example/source.ofd 1 0 0 120 130 > artifacts/font-collection-example/regions.json
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/font-collection/edit.json artifacts/font-collection-example/edited.ofd artifacts/font-collection-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/font-collection-example/edited.ofd artifacts/font-collection-example/edited.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- edit-ofd samples/documents/font-collection/replace.json artifacts/font-collection-example/replaced.ofd artifacts/font-collection-example/source.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/font-collection-example/replaced.ofd artifacts/font-collection-example/replaced.pdf
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- merge-ofd artifacts/font-collection-example/merged.ofd artifacts/font-collection-example/source.ofd artifacts/font-collection-example/narrow.ofd
dotnet run --project samples/Ofdrw.Cli -c Release --no-build -- convert-pdf artifacts/font-collection-example/merged.ofd artifacts/font-collection-example/merged.pdf
```

The selected standalone OTF feeds the existing layout: Chinese repeated-header forms reflow4→8pages at120→60mm widths, duplicate/quarter-turn edit5pages, merge12pages. Ordered PDF text, shared images, original CJK outline/layout pixels and native quarter-turn/merge buffers are checked independently.

API: SfntFontCollection.Load(bytes), Count, GetFont(zeroBasedIndex), ExtractFace(zeroBasedIndex), and FixedDocumentBuilder.AddEmbeddedFontFace(name,bytes,index). Extraction creates a standalone SFNT, preserving table payloads except head.checksumAdjustment, with canonical offsets, zero padding and rebuilt checksums. The default bounds are32MiB input,64faces,256tables/face,4096records,64MiB aggregate expansion and cumulative extraction/copy reservations, and512MiB work. Work/reservations charge before allocation, including failures; loaded faces cache by explicit index. This is not a complete font validator.

Only unsigned static TTC/OTC1.0 and2.0 with supported TrueType/CFF1 faces are admitted. Signed/nonzero DSIG, variable/CFF2/color/SVG/bitmap extraction, automatic embedded-collection name/family matching, system font discovery and fallback remain unsupported. Raw embedded TTC decoding fails explicitly in native/PDF paths. FontLoader is still Pending. Font extraction does not establish asset ownership; the included assets retain OFL/copyright and were renamed as derivatives. CLI extraction requires permitted OS/2 outline flags; later PDF subsetting has its own existing restrictions.

The collection C# adaptation retains the original file's Apache-2.0/ASF/John Hewson attribution; root MIT and OFL font licensing are separate. Published output includes Licenses/Collection-APACHE-LICENSE.txt and Collection-NOTICE.txt. Java is a test reference only. Original Java CFF-in-collection empty-path and v2 DSIG-width defects remain documented; no raster or full compatibility parity claim.

**Full visual acceptance remains false.** Existing Splash/TTF/Cairo/Java failed gates and original thresholds remain; increment50 still exits1 for the same three underlines. Windows/macOS/GUI/PDFUA remain unverified. See [increment54](../../../docs/INCREMENT-54.md).

![Actual first-page output](preview.png)
