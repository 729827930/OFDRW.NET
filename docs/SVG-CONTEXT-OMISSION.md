# Explicit document-context omission for static SVG

`SvgPageOptions.OmitNavigation` / `--omit-navigation` and `OmitAttachments` / `--omit-attachments` let a supported OFD form produce a static SVG page while explicitly discarding its document bookmarks/outlines and attachment references. Both default to false. Each needed consent is independent; annotations still require `FlattenAnnotations` / `--flatten-annotations`. Default rejection of silent context loss remains unchanged.

The exporter validates navigation against the selected document's actual pages/viewports and validates the bounded passive attachment index, paths, existence and existing count/metadata/byte bounds. It does not decompress independent attachment content for omission, validate its CRC/content, embed it, or execute/download it. If the same physical part is also a page resource, that resource still follows normal page decoding. Omission is not authentication or a content-safety check. Explicit attachment extraction still reports a corrupt payload's CRC failure.

When a declaration is actually omitted, SVG metadata gains `OmittedDocumentContext`: booleans and counts for bookmarks, outline nodes, attachment entries and payload references. This records loss without copying navigation titles, attachment names/IDs or payload content. Existing DocInfo and source Unicode metadata remain; this is not redaction or a promise to remove matching text elsewhere. No interactive links are generated.

The existing four-argument options constructor/deconstruction and default JSON remain compatible. Context-free output has no new metadata field, even when harmless omission options are selected. The same context-free control is compared byte-for-byte with the previously built checkpoint188 CLI/Converter, whose hashes are matched to its retained publish manifest; the test does not roll back source.

Signed or restricted sources, opaque CustomTags and unsupported painting still refuse. Page/template links still require separate consent: increment227 adds [OmitObjectLinks](SVG-OBJECT-LINK-OMISSION.md) for validated internal CLICK links; these document-context flags alone never discard them. Unknown actions remain unsupported. These flags do not enable unknown structures, selectable SVG text, external resources, scripting, PDF/UA or cryptographic verification. Signature status remains `NOT_VERIFIED`. Browser/HTML display remains unverified under the existing administrator restriction; headless SVG testing is a separate export check and does not satisfy that display acceptance.

Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` `SVGExporter`/`SVGMaker.makePage` renders a selected `PageInfo` to a Batik SVG canvas. This supports the page-appearance scope; the explicit loss-consent/metadata policy is a managed adaptation, not full Java or document-conversion parity.

Example, using a new destination:

```
Ofdrw.Cli export-svg input.ofd 1 2 page.svg --flatten-annotations --omit-navigation --omit-attachments
```

The targeted published probe compares all paint XML and existing metadata against a separate context-stripped control, then renders owned self-contained SVGs through the existing guarded librsvg/Cairo test helper at unchanged tolerance zero. It checks default bytes, explicit empty options, selected document index, relative attachment paths, CRC non-decompression, refusal/output protection and the independent full PDF's retained context. It does not equate those controls to all-renderer, GUI or broad-document interoperability. All JPEG and other historical strict failures remain separate and unchanged.
