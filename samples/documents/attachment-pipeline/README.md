# Merge/edit OFD attachments and explicitly embed them in a PDF

Owned Chinese/English mixed Path/PNG/text-annotation documents and text/PDF/empty attachment payloads; MIT content/code plus the existing audited OFL font (FONT-LICENSE.txt). No personal data or new font asset. `edited.ofd` and `edited.pdf` have six pages and five logical attachments, including duplicate names, duplicate payloads and one zero-byte file. The five PDF records share three EmbeddedFile streams. This is a bounded document-attachment feature, not full OFDRW/PDF/A/GUI compatibility.

From the repository root, publish `.NET10` and use new output paths:

```sh
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/cli
artifacts/cli/Ofdrw.Cli edit-attachments samples/documents/attachment-pipeline/source-b-plan.json artifacts/pipeline-source-b.ofd samples/documents/text-annotations/edited.ofd samples/documents/attachments/replacement.txt samples/documents/attachments/reference.pdf samples/documents/attachments/empty.bin
artifacts/cli/Ofdrw.Cli merge-ofd artifacts/pipeline-merged.ofd samples/documents/attachments/edited.ofd artifacts/pipeline-source-b.ofd
artifacts/cli/Ofdrw.Cli edit-ofd samples/documents/attachment-pipeline/page-plan.json artifacts/pipeline-edited.ofd artifacts/pipeline-merged.ofd
artifacts/cli/Ofdrw.Cli convert-pdf artifacts/pipeline-edited.ofd artifacts/pipeline.pdf --flatten-annotations --embed-attachments
artifacts/cli/Ofdrw.Cli inspect-attachments artifacts/pipeline-edited.ofd
artifacts/cli/Ofdrw.Cli extract-attachment artifacts/pipeline-edited.ofd '报告/中文' artifacts/pipeline-report.txt
mkdir -p artifacts/pdf-attachments
pdfdetach -saveall -o artifacts/pdf-attachments artifacts/pipeline.pdf
```

The final command uses an independent Poppler test tool, not a product runtime dependency. The product does not execute attachments or depend on Java/Python/Poppler. `manifest.json` records sample hashes. `preview.png` is the actual first page from the published native renderer. The attachment text/PDF/empty files are reused from the previous attachment sample instead of copied again here.

Policies are explicit:

- OFD merge retains each participating reader/document's whole ordered attachment list once; page repeats do not duplicate attachments. Same names are legal. Cross-document duplicate string IDs are refused without overwriting or renaming; change source IDs explicitly before merging. Opaque attachment IDs are independent of graphical MaxUnitID.
- Page editing keeps the base document's attachments, then each successfully inserted/overlaid document's list in registration order. Deleting all pages from a registered document still retains its attachments. Failed insert/overlay operations do not register a source. Removing/cropping pages is not redaction.
- OFD metadata is preserved except rebased FileLoc; payload bytes are exact. Identical payloads share an output part. Metadata-only records remain metadata-only in OFD; PDF embedding refuses them rather than inventing empty bytes. A genuine zero-byte payload is supported.
- PDF requires `--embed-attachments` even for a declared empty index. `--flatten-annotations` is independently required for these sample page annotations. Both flags are explicit; there is no silent omission.
- PDF1.7 names use unique ordinal-prefixed safe filenames, not source paths. Raw original Name/ID/Format/dates/advisory Size/Visible/Usage/FileLoc are retained in each Filespec's custom `/OfdAttachment /XML`, with source document index/order. The standard Params/Size is actual bytes. Arbitrary Format labels are not guessed MIME types; optional Subtype/dates are omitted from shared streams. Visibility is retained as source metadata, not promised as a PDF viewer hiding rule. All attachments, including hidden ones, are embedded with consent.
- There are no actions, Launch/OpenAction, page attachment icons, external-file fallbacks, AF/PDF/A association or signature validity claims. Reader IDs/names never become extraction paths. Ordinary viewers may expose the generated safe names; the original name remains Desc/custom metadata.

Reader limits remain128records/16MiB per part/32MiB aggregate/128MiB read work; merge also bounds128MiB attachment input work, output metadata256KiB and existing total/binary/part/node budgets. Reopening validates the completed package before success. PDF shares identical payload streams and validates CRC before deduplication. A real zero-byte Flate encoding defect was found by Poppler/strict zlib and repaired by emitting a zero-length uncompressed stream; original failed files remain in recovery evidence.

Only Debian13/linux-x64/.NET10.0.14 was run. Windows/macOS, full visual/schema/API/GUI/PDFUA/signature acceptance are not claimed. Known Splash/TTF/Cairo/Java differences remain documented in docs/INCREMENT-25.md. Attachment reference deletion is not secure deletion; do not infer sanitization from this pipeline.
