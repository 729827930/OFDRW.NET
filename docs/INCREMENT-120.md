# Attachment editing with existing navigation and passive business XML

The bounded `OfdAttachmentEditor` now accepts the already supported inline
Outlines/Bookmarks and CustomTags declarations while adding/replacing/updating/
removing attachment entries. It validates original navigation and internal links,
retains all unrelated parts byte-for-byte, and inserts the active Attachments
pointer before CustomTags. Duplicate known document children are explicitly refused.

Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` OFDDoc.addAttachment changes
the attachment list/pointer without discarding other document structure. This
increment closes our previously explicit combination refusal; it does not copy
Java's default name replacement or graphical-ID allocator into the existing opaque
string-ID API. Original128-entry,16MiB-per/32MiB-total payload and cumulative work/
package limits remain. Reader navigation/XML index budgets are independently enforced;
new source validation is not advertised as part of the editor byte-work counter. Duplicate display names and empty payloads remain legal.

CustomTags are passive detached index references. Payload/schema XML is neither
executed nor compiled during attachment editing, and unknown schemas are not
certified. Data or schema aliasing the active Document.xml is refused because
that part is rewritten. All other retained payloads remain exact opaque bytes;
explicit custom XML extraction/PDF embedding applies its own secure XML validation.
Unknown document children/actions, signatures, restrictions and unsafe paths remain
refused. Removing a declaration does not redact retained payload bytes.

The old26 navigation-only unsupported assertion is replaced with an explicit
positive preservation assertion. Its original source and119 passing evidence
remain in the retained119 bundle/recovery point; no historical record is rewritten
and no unexecuted old assertion is reported as an observed failure.

The new usability chain creates a real Chinese grouped/link document, adds an
outline and passive XML, exercises attachment lifecycle, then independently checks
XML, raw unrelated parts, PDF Unicode/navigation and recovered embedded bytes.
Generic page/merge rebinding with CustomTags is still refused; explicit clearing
of those declarations permits the existing bounded page/merge chain and is not
redaction. No dependency/font/project graph or license change. Existing MIT,
Apache-source notices and OFL apply separately.

Historical strict visual failures and signature NOT_VERIFIED remain. No browser,
GUI click, Windows/macOS, PDFUA or broad interoperability acceptance is claimed;
the administrator-blocked HTML chain remains local and unpushed.
