# Archive metadata preflight sample (bounded, not archival certification)

Self-generated four-page Chinese/English OFD and its original searchable vector PDF.
The existing project's MIT code and licensed OFL test font provenance apply; no
personal files or credentials. `source.ofd`/`source.pdf` reproduce the earlier
reference-digests sample exactly. `declared-ofd-a.ofd` changes the root declaration
and removes the sample's permission declaration for the eight-rule demonstration;
**this is not archival conversion and no full OFD-A compliance is claimed**.
`partial-report.json` is the deterministic limited-check result, not a certificate.
Payload validity/subsetting, self-containment and15 other default rules remain unchecked.

From a published CLI directory (the executable requires the supported .NET runtime):

```sh
Ofdrw.Cli inspect-archive /absolute/path/declared-ofd-a.ofd
Ofdrw.Cli inspect-archive /absolute/path/source.ofd
Ofdrw.Cli inspect-archive /absolute/path/source.ofd --rules SINGLE_DOC
```

Expected exits:0,2,0. The ordinary source reports DOC_TYPE violation and PERMISSION
warning. Exit0 can include WARN and only means selected supported metadata rules
completed without errors. Failed or violated rules exit2; invocation, package/root
or work-limit errors exit1 without partial JSON. Signed input is rejected.
No referenced URL, attachment or media program is executed. FontFile presence
checks do not decode/check font payload CRC or grant font use rights.
See `expected-files.json` for bytes/hashes and `docs/INCREMENT-97.md` for all scopes.

Reproduce actual published-file acceptance:

```sh
python3 tests/reference/archive_preflight_probe.py --published /absolute/publish --output /new/temporary/directory
```

It independently checks ZIP/XML declarations and corrupt opaque payload handling,
unchanged four-page PDF/native pixels, and three-page ordered merge PDF text.
No Java runtime, network, keys or certificate-store operation is used. GUI clicking,
Windows/macOS, full archive interoperability and PDF/UA remain unverified; old
visual failures elsewhere remain failures at their original thresholds.

The stored8-rule report is historical output of commit1f621ad. Current releases add11-rule rows/accounting/Information; do not expect current default JSON to equal the frozen97 report. Input OFD/PDF bytes remain unchanged. See docs/INCREMENT-98.md.
