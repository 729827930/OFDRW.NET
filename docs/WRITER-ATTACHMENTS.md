# Attachments in newly generated documents

`FixedDocumentBuilder.AddAttachment` adds caller-supplied opaque bytes while
building a new document. Existing attachment readers, editors and explicit PDF
embedding can consume the generated catalog without a second editing pass.

```csharp
var doc = new FixedDocumentBuilder(new DocumentInfo("owned-id"));
doc.AddPage(); // add actual page content as usual
string id = doc.AddAttachment(new WriterAttachmentInfo("明细.csv",
    Format: "text/csv", CreationDate: "2026-11-04T01:02:03"), csvBytes);
doc.Write("new.ofd");
```

The returned ID is allocated from the writer's global ID sequence and included in
MaxUnitID. The display name is never a filesystem or package path. The index is
`Doc_0/Attachments.xml`; payloads use generated per-ID paths. Size is calculated
as actual byte length/1024. Empty payloads are real empty files. Separate records
retain separate payload parts even if their bytes match; no deduplication is promised.

Default behavior removes the **first** existing exact ordinal same-name record
and appends the new record with a fresh ID. Other duplicates remain in order.
`allowDuplicateName: true` appends without replacing. This follows the pinned
`OFDDoc.cleanOldAttachment` implementation's `break`, which is narrower than its
general “same-name replacement” prose. Names differing only by case are distinct.
Replaced entries' newly staged payloads are omitted from subsequent builds;
previous returned package snapshots remain independent. This is not redaction or
erasure of earlier snapshots, source buffers, process memory or previously saved files.

`WriterAttachmentInfo` exposes optional Format, CreationDate, ModificationDate,
Visible and Usage. Existing `OfdAttachment` lexical validation applies. Dates are
caller-controlled, with no inferred clock; omission remains omission. Visibility
and Usage are declarations, not access control, DRM or content validation.
Payloads are not interpreted, executed, scanned or authenticated. No signature is
generated or verified.

`AttachmentWriteLimits` can only lower these hard/default limits:

| Budget | Limit |
| --- | ---: |
| Active attachment records | 128 |
| Each payload | 16 MiB |
| Active payload bytes, each stored copy charged | 32 MiB |
| Cumulative admitted input bytes, including later failed/replaced calls | 128 MiB |
| Add attempts | 1,024 |
| Active serialized entry XML characters, including generated ID/path/escaping | 32,768 |

The new three-argument constructor accepts limits; the original two-argument
constructor and its optional arguments remain. Operations are charged first and
input admission before validation/copying. Normal failures do not change live
catalog entries, payloads or global IDs. Replacement credits only the first removed
record. Quotas are not a process memory guarantee: a replacement briefly retains
old and new buffers, and `BuildPackage` creates independent output snapshots.
General writer resources and repeated caller-retained builds have their own costs.
No-attachment output retains the old XML/ZIP behavior.

The usable CLI accepts a strict, bounded JSON plan and explicitly listed files:

```sh
Ofdrw.Cli create-attached-document font.otf plan.json new.ofd first.bin second.bin
Ofdrw.Cli convert-pdf new.ofd new.pdf --embed-attachments
```

```json
{
  "Attachments": [
    {"Metadata": {"Name": "明细.csv", "Format": "text/csv"}, "Payload": 0},
    {"Metadata": {"Name": "明细.csv"}, "Payload": 1, "AllowDuplicateName": true}
  ]
}
```

Payload indexes are zero-based into explicitly provided local files. The command
generates two sample pages with fixed Chinese/English labels; the caller's licensed
font must cover those labels and permit embedding. Missing glyphs refuse before
output, without fallback. Unknown/duplicate JSON members, missing fields, invalid
indexes, growing/oversized inputs and late invalid operations fail before the new
output is committed. Existing output files are not overwritten. This command is a
sample generator; arbitrary page design remains the normal writer API's job.

Source: immutable `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`,
`ofdrw-layout/src/main/java/org/ofdrw/layout/OFDDoc.java` and
`ofdrw-layout/src/main/java/org/ofdrw/layout/edit/Attachment.java`, with existing
core `CT_Attachment`/`Attachments` structures. Managed differences are deliberate:
byte spans instead of ambient file lookup, safe generated paths instead of source
basenames/user directories, explicit optional dates instead of the original
creation-time overwrite, precise informational KiB and strict budgets/errors.
Null/no-file silent behavior and the entire mutable Java API are not ported.
The original modification-date getter incorrectly returns creation date, and its
Size formatter truncates the tested one-byte KiB value; original results are retained,
while managed metadata preserves the actual field/size. No whole-class parity claim.

Evidence: `WriterAttachmentTests`, `WriterAttachmentOracle.java`, and
`scripts/acceptance_writer_attachments.py` cover original first-only replacement,
independent ZIP/XML and pypdf payload retrieval, Chinese native/PDF content, edit,
merge, strict input and atomic failures. Previous visual failure gates remain
unchanged; same-backend noninterference is not complete visual interoperability.
No cryptographic verification, Windows/macOS, browser GUI or PDF/UA claim.
Provenance/third-party font rights remain separately recorded in [NOTICE](../NOTICE).
