# Explicit GBK ZIP entry names

A legacy OFD may store Chinese ZIP filenames in GBK while its XML payloads already
contain Unicode paths. Fixed UTF8 interpretation cannot resolve those referenced parts.
The new explicit mode covers the package-reader and canonical-repack workflow:

```csharp
using var reader = OfdReader.Open(path,
    new PackageLimits { EntryNameEncoding = PackageEntryNameEncoding.Gbk });
// Normal reader/resource/rendering APIs use the selected in-memory package view.
var unsignedDraft = reader.CreatePackageDraft();
unsignedDraft.Flush(newPath); // existing signature/protection/permissions guards apply
```

```sh
Ofdrw.Cli repack-ofd old.ofd normalized.ofd --legacy-entry-names gbk
Ofdrw.Cli convert-pdf normalized.ofd normalized.pdf --embed-attachments
```

Default mode and the old Open signatures/PackageLimits/default CLI JSON remain unchanged.
The caller explicitly selects GBK for names without EFS/general-purpose bit11. EFS names
always use strict UTF8, including in a mixed archive. There is no encoding detection,
global Encoding-provider registration, filesystem extraction, unknown resource fetch or
payload text transcoding. A wrong explicit choice may decode unflagged names differently;
this is not automatic repair or arbitrary OFD graph validation.

The GBK subset admits ASCII and structurally valid two-byte sequences81..FE followed
by40..FE excluding7F, using .NET's private CP936 mapping with exception fallbacks.
Single-byte80, invalid/unmapped sequences and GB18030 four-byte sequences refuse.
Unicode names are validated as package paths **after** complete character decoding, so a
DBCS trail byte5C is not mistaken for an ASCII backslash. Absolute/noncanonical/escaping
paths, forbidden characters and decoded-name collisions still refuse. Wider legacy
encodings and complete platform/codepage interoperability are unverified.

In explicit mode, central names/extra framing are checked before ZipArchive creates its
entry objects. Central or local Unicode Path extra7075 declarations refuse even when
they could agree: their alternate-name precedence is outside this subset. Local extra
checks occur before the relevant payload is decompressed, not for every unrequested
payload at Open. Whole-package verification/repack checks all payloads, including
unreferenced files and explicit directories. Other extras are not generally interpreted
or validated beyond framing, and comments are not preserved.

Raw local/central name bytes, method and flags must still agree. Existing archive/count,
entry/aggregate decoded bytes, XML and CRC/SHA checks remain; ZIP64, multipart, encrypted
and unsupported compression are not newly accepted. Input ZIP and detached draft remain
memory buffered. Repack checks all payloads before atomic no-overwrite file publication;
it is neither an authentication check nor a constant-memory API. Signed/protected or
restricted OFD refusal is unchanged. Signature status remains NOT_VERIFIED.

Evidence: pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3,
`ofdrw-reader/.../reader/ZipUtil.java` exposes `setDefaultCharset`, initializes the actual
field to **UTF-8**, and tries GBK only on `InvalidPathException`. Its comment saying
“default GBK” disagrees with that initialization. `OFDReader.java` delegates to that
unzip helper. This implementation is a stateless bounded adaptation of the actual
charset capability; it does not reproduce global state, fallback heuristics or extraction.
[Microsoft's ZipArchive constructor contract](https://learn.microsoft.com/en-us/dotnet/api/system.io.compression.ziparchive.-ctor?view=net-10.0)
and [.NET9 EFS behavior correction](https://learn.microsoft.com/en-us/dotnet/core/compatibility/core-libraries/9.0/ziparchiveentry-encoding)
explain the selected-encoding/EFS precedence; [PKWARE APPNOTE](https://pkware.cachefly.net/webdocs/casestudies/APPNOTE.TXT)
identifies7075's alternate Unicode Path role. Only SDK10.0.403/Linux was exercised here.

`LegacyZipNamesTests` covers direct reads/copy/directories, mixed EFS names, malformed
bytes and extras, collisions, integrity failures, budgets/ownership and a Chinese
font/template/image/attachment document. `scripts/acceptance_legacy_zip_names.py` uses
published CLI from an empty working directory/PATH and independent Python ZIP writers
(STORED/DEFLATED/mixed names), compares all12 decoded payloads and empty directories,
checks output EFS flags and default CLI JSON bytes, and exercises PDF/native/Cairo,
attachment metadata/payload, page editing and ordered merge. Independent document
attachment-ID collisions still refuse; same-source selection copies the attachment once.

Observed194: suite1478/0, target6/0, ordinary23 checks; dedicated39 CLI calls
(20success/19expected refusal),3 independent archive controls and4 Native/Cairo edited
page controls pass. Earlier two runtime test failures were XML exception classification
and a forbidden independent-document attachment-ID collision. Earlier published-probe
failures were an incorrect expected PDF attachment filename (the existing safe ordinal
prefix is retained) and a test helper name shadowed by a list. Original records remain.
No product arithmetic, visual tolerance or original failure reference was changed.
Old JPEG/EXIF/Cairo/Splash/GIF/TIFF and HTML/platform/cryptography gaps remain as recorded;
passing these metadata-only comparisons is not whole-library visual acceptance.
