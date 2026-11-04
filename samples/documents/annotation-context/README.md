# Annotation edits preserving document context

Authored Chinese form with two pages, a background template, five bookmarks/a closed outline, one hidden text attachment, and an existing rectangle annotation. The original annotation is updated/grouped/moved, then new Chinese text and a JPEG Watermark are added without removing the navigation or attachment declaration.

The embedded test CJK font is OFL licensed (see OFL.txt and COPYRIGHT.txt). watermark.jpg is the project's minimal authored progressive JPEG; no external photograph or certified seal is used.

From a fresh directory with the published CLI/runtime configured:

```
Ofdrw.Cli edit-annots edits.json new.ofd source.ofd watermark.jpg
Ofdrw.Cli convert-pdf new.ofd new.pdf --flatten-annotations --embed-attachments
Ofdrw.Cli extract-attachment new.ofd payload new-payload.txt
Ofdrw.Cli render new.ofd 1 200 160 new.png
Ofdrw.Cli edit-ofd transform.json transformed.ofd new.ofd
```

annotated.ofd/pdf are the two-page result. merged.ofd/pdf exercise page rotation, duplication and a later navigation-free source merge (five pages). The retained hidden attachment contains exactly `owned payload`. Annotation editing keeps its original index, metadata and payload bytes; later page composition/merge can rebind its location and navigation page IDs.

Independent raw ZIP/XML checks cover unchanged parts and navigation declarations; pypdf checks original attachment bytes, Chinese text and physical bookmark coordinates. Four Native/Cairo context-retained versus context-removed paint pairs are exactly equal within their own backend at tolerance zero. This does not assert cross-backend pixel equality, real GUI behavior or complete upstream parity. Old visual failures remain recorded. Signed/restricted/multiple-document bases, object links, opaque custom tags and arbitrary annotation appearance remain unsupported. Pictures are not digital signatures; removing annotations is not redaction.

See docs/ANNOTATION-CONTEXT.md. All outputs are local; no push or deployment occurred.
