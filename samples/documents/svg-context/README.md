# Static SVG with explicit context omission

Authored two-page Chinese form with an OFL CJK background template, a rectangle annotation, two bookmarks/an outline tree, and one hidden attachment. source.ofd/pdf retain the full supported context. Exported SVG pages explicitly omit navigation and attachments and flatten the supported annotation. The loss is recorded in OmittedDocumentContext metadata; attachment content/names/IDs and bookmark titles are not embedded there. Existing DocInfo and source Unicode metadata remain; this is not redaction.

```
Ofdrw.Cli export-svg source.ofd 1 2 new.svg --flatten-annotations --omit-navigation --omit-attachments
```

page-1.svg and page-2.svg are static outlined page appearances, not selectable SVG text or a full document conversion. control.ofd/page-1-control.svg are test controls with context pointers removed. Unlinked source parts may remain in control.ofd: it is not a sanitized file. edited.ofd and edited-page-* exercise rotation/duplication; selected-document-2.svg demonstrates a nonzero selected document index and relative attachment locations. page-1-preview.png is a guarded headless librsvg/Cairo rendering, not browser/HTML display acceptance.

Old checkpoint188 default SVG bytes match exactly for the unchanged context-free control. Four source/edited structural and pixel controls pass at tolerance0. Missing separate consent, duplicate options and explicit extraction of a corrupt standalone payload still refuse. Omission does not decompress or authenticate that standalone payload and is not proof that its bytes are safe. Body aliases still follow normal page-resource decoding.

The embedded font is the owned test LayoutFont subset; OFL.txt and COPYRIGHT.txt retain actual licensing. These are self-generated documents, no business data or external payload execution. See docs/SVG-CONTEXT-OMISSION.md. Old JPEG and other strict failures remain unresolved/separate; platforms, GUI, PDF/UA and full interoperability remain unverified. Nothing was pushed or deployed.
