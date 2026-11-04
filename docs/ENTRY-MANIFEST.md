# OFDEntries declarations and file-set inspection

`OfdEntryManifest` and `OfdEntryFile` read/write the pinned upstream's
`ofd:DocEntries` structure, stored at **OFDEntries.xml**. Ordered file IDs and
locations, ID, CreatorName, Version and lexical CreationDate are retained in
detached immutable models. Duplicate declarations remain visible. This is a
bounded model adaptation, not the full mutable Java API.

```csharp
var declaration = new OfdEntryManifest("manifest-id", "/signedvalue.dat",
    [new OfdEntryFile("1", "/OFD.xml")], creatorName: "My producer");
XDocument xml = declaration.ToXml(); // unsigned declaration only
using var package = OfdPackage.Open("input.ofd");
var report = package.InspectEntryManifest();
```

`inspect-entries input.ofd` writes JSON and exits **0** for a matching declared
file set, **2** for an absent manifest or reported mismatch, **1** for malformed,
unsupported or over-budget input. It compares exact case-sensitive package names,
reports missing/unexpected files and duplicate IDs/locations, and distinguishes
signature-part presence from validity. No extraction or external target access
occurs. Canonical relative and single-rooted paths are accepted; dot segments,
repeated slashes, URI/drive syntax and directory targets refuse. ZIP directory
records are excluded from the file set but count toward the metadata budget.

**Every result is `NOT_VERIFIED`.** The manifest is untrusted and has no per-file
digests. An attacker can replace the list and payloads together. Matching names
do not prove payload integrity, signature authenticity, absence of malicious
content, OFD validity or complete GMT0099 compliance. Only the manifest's own
XML payload is decompressed and CRC checked. Other payloads, including SignedValue,
are not opened by this operation; their presence is ZIP metadata only. The
package opener still copies/caches the original ZIP bytes in memory. The counters
are bounded processing/output reservations, not total process CPU/RSS guarantees.

Defaults/hard caps: 10,000 archive entries, 512 KiB manifest XML, 1 MiB total name
characters, 4,096 File declarations, depth8/16,384 XML nodes/1 MiB model characters,
1,024 reported issues, 4 MiB work and 4 MiB output reservation. Callers may lower
the inspection limits. Metadata preflight occurs before name snapshots, and
manifest admission before payload parsing. Results are detached from package
lifetime. The model itself preserves location text; canonical interpretation is
an inspection requirement.

Semantic page/object/annotation/navigation/resource/metadata/attachment editors,
merger and `OfdReader.CreatePackageDraft` refuse any root OFDEntries.xml part,
including a malformed or CRC-corrupt one, before reading that part or its signature
target. They cannot regenerate its protection. Read-only inspection/native/PDF
export remain available for otherwise supported OFD. Export does not carry an
OFD signature guarantee into the PDF. Low-level `OfdPackageBuilder.FromPackage`
and raw package drafts remain explicitly unvalidated byte/container tools.

Pinned source: commit `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`,
`ofdrw-core/.../integrity/{OFDEntries,FileList,File}.java`,
`ofdrw-pkg/.../container/OFDDir.java`, and
`ofdrw-crypto/.../integrity/OFDIntegrityVerifier.java`.
The original verifier first authenticates a signature and then checks only for
unexpected files. This port does **not** implement that verifier; missing-file and
duplicate diagnostics are managed extensions. The original CreationDate setter
emits a date while its getter parses a datetime; the original Java failure is
retained, and the managed model keeps lexical text instead of pretending parity.

Evidence: `EntryManifestTests`, `tests/reference/EntryManifestOracle.java`,
`scripts/acceptance_entry_manifest.py`, and local task155 reports. MIT/Apache/OFL
provenance remains separately recorded in the root [NOTICE](../NOTICE).
No signing key, certificate or cryptographic provider is used. Full signing,
verification, encryption, GUI enforcement and cross-platform interoperability
remain unfinished or unverified; all previous visual failures retain their gates.
