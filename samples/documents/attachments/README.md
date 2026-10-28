# Opaque document attachments

Self-generated Chinese/English text, a real three-page reference PDF, and a zero-byte file are attached to the existing mixed Path/PNG/plain-text annotated document. No personal data. Code/content MIT; embedded font is the existing OFL asset (FONT-LICENSE.txt). The preview shows the body only; attachments do not draw on pages. This is a bounded attachment slice, not full OFDRW or PDF attachment parity.

From the repository root, publish once with `.NET10`:

```sh
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o artifacts/cli
artifacts/cli/Ofdrw.Cli edit-attachments samples/documents/attachments/add-plan.json artifacts/attached.ofd samples/documents/text-annotations/edited.ofd samples/documents/attachments/report.txt samples/documents/attachments/reference.pdf samples/documents/attachments/empty.bin
artifacts/cli/Ofdrw.Cli inspect-attachments artifacts/attached.ofd
artifacts/cli/Ofdrw.Cli extract-attachment artifacts/attached.ofd '报告/中文' artifacts/extracted.txt
artifacts/cli/Ofdrw.Cli edit-attachments samples/documents/attachments/edit-plan.json artifacts/edited-attachments.ofd artifacts/attached.ofd samples/documents/attachments/replacement.txt
artifacts/cli/Ofdrw.Cli edit-attachments samples/documents/attachments/remove-plan.json artifacts/removed-attachments.ofd artifacts/edited-attachments.ofd
artifacts/cli/Ofdrw.Cli convert-pdf artifacts/removed-attachments.ofd artifacts/attachment-body.pdf --flatten-annotations
```

Targets must be new files. Explicit payload arguments are selected by zero-based `Payload` in the plan; a plan cannot open an arbitrary file path. `Id` is an exact opaque string, distinct from `Name`. Duplicate names are allowed; updates target ID and preserve order. `replace` supplies complete metadata and new bytes; `metadata` supplies complete metadata and retains bytes. The deliberately path-like display name `../正文.txt` is never used as an output path. Extraction creates only the explicitly supplied new target.

`attached.ofd` contains all three files; `edited.ofd` replaces the text, renames the hidden PDF and unlinks the zero-byte file. `manifest.json` hashes every sample payload. Both OFDs retain original page/font/image/annotation bytes and draw the same preview. Extract the PDF explicitly before opening it in a PDF viewer.

At increment24 PDF conversion and page merge/rebuild rejected attachment pointers. Current increment25 supports bounded merge/page preservation and explicit `--embed-attachments`; see ../attachment-pipeline/README.md. Default PDF export still rejects any pointer without consent, including an empty index; leaf annotation editing still refuses attachments. The remove-all recipe above remains valid for exporting only the body. Removal/replacement leaves original payload/index parts unlinked in the OFD: **this is not redaction or secure deletion**, and hidden attachments remain readable. Source document identity/date are retained by this dedicated part-copy editor. Signed input, document permissions/unknown structural semantics and multiple document bodies are refused for editing. Reader can explicitly select a body by index.

Limits:128entries per reader,16MiB per physical payload,32MiB aggregate distinct payloads,128MiB repeated read work;512KiB index/256KiB serialized metadata. Editor defaults1024operations,64MiB final package bytes/10000parts/128MiB input work; conservative4KiB document-pointer reserve. Unknown XML/date forms, missing references and excessive resources fail. Payloads are opaque bytes and are not validated as a PDF/image/application file, scanned, executed or extracted automatically.

Only Debian13/linux-x64/.NET10.0.14 was exercised. Windows/macOS/GUI/full visual compatibility/PDFUA/signature behavior are not accepted. Existing rendering differences remain documented in docs/INCREMENT-24.md.
