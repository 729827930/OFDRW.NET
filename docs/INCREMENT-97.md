# Increment97 — bounded archive metadata preflight

`Ofdrw.Tool.OfdArchivePreflight.Check(path|reader, rules?, limits?)` and
`Ofdrw.Cli inspect-archive input.ofd [--rules DOC_TYPE,SINGLE_DOC,...]` adapt eight of
23 default rules from upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`.
This is a read-only ingest diagnostic, **not full OFD-A/GB/T42133 conformity,
conversion, repair, self-containment, font-subset validation or authentication**.
All reports retain `FullConformanceChecked=false` and signature `NOT_VERIFIED`.

| Rule | Actual scope |
|---|---|
| DOC_TYPE | OFD.xml DocType exactly `OFD-A`; no version/schema validation |
| SINGLE_DOC | Direct DocBody count; more than one violates; malformed empty roots refuse |
| PERMISSION | Default Document Permissions presence produces WARN; no enforcement/removal |
| EXTENSION | Default Document Extensions presence produces WARN; target never followed |
| NON_GOTO_ACTION | Default Document Actions only, matching the pinned implementation, despite its wider comment; non-Goto operations violate and are never executed |
| AUDIO_VIDEO | Default CommonData PublicRes then DocumentRes declarations; Audio/Video violate, no media payload decoding |
| FONT_SUBSET | FontFile declaration and package-part existence only; no font validity, subset, CRC or use-rights verdict |
| ATTACHMENT | Default attachment index declared Format TXT/XML (case insensitive) only; no payload/content/CRC validation |

Page/template/outline/object actions and page resources are outside these rules.
The other15 default rules are listed as not implemented. Signed declarations
are rejected by this initial subset; no SignedValue/certificate/key-store reads.
Passing selected rules can include WARN; unselected implemented rules are Skipped.
CLI exit0 means selected checks completed without ERROR, exit2 means violated or
failed rules, exit1 means invalid invocation, package/root error or work-limit
refusal. JSON is buffered and bounded before stdout; no source/output file writes.

XML parts and failures are cached per invocation. Shared limits cover XML parts,
uncompressed bytes, retained nodes/depth, references and issues; an exhausted
budget aborts rather than returning partial success. Existing package ZIP limits,
CRC checks for **opened metadata**, DTD prohibition and safe package path resolution
remain in force. Opaque payload bytes may be physically present in the ZIP buffer
but are not decompressed, CRC checked or executed by these rules.

Safety differences from upstream are deliberate: canonical2016 namespaces only,
plain bounded path text, malformed/duplicate checked metadata rejected, missing
resource metadata becomes Failed rather than a swallowed empty resource manager.
Unknown media types fail evaluation. Font paths resolve through resource BaseLoc;
blank FontFile is a violation. TXT/XML and media types use .NET ordinal case
comparison; no broad Unicode/locale compatibility claim. No external paths or
network targets are opened. These differences prevent false success; they do not
establish full Java API parity.

Validation: standalone tests, a clean published CLI with empty PATH, independent
Python ZIP/XML metadata checks, deliberate corrupt opaque font CRC, malformed
metadata/path/DTD/action/signature cases, real Chinese four-page PDF/native byte
controls and ordered page-selection merge text checks. Pinned Java source is
inspected; no Java archive checker execution is claimed. Existing visual failures
and platform/interoperability gaps remain unchanged. Runtime evidence records
exact reexecuted vs inherited checks; full116 historical sidecars are inherited.

Reproduce: source `/tmp/ofdrw-env42.sh` in this configured environment, explicitly
set `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` and the existing CLI Home, then build,
run the standalone suite, publish the CLI and execute
`python3 tests/reference/archive_preflight_probe.py --published <publish-dir> --output <new-dir>`.
See `samples/documents/archive-preflight/README.md` for a small self-generated sample.
