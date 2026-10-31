# Business document metadata sample

A real owned three-page CJK OFD carries Subject, Abstract, exact ordered Keyword entries and custom Name/value entries. It includes CR/CRLF, XML-special characters, supplementary Unicode, repeated keywords/names, name case differences and empty values. No personal data or signature/key material is included. Adjacent MIT/OFL and original font copyright apply.

```sh
dotnet publish samples/Ofdrw.Cli -c Release -o /absolute/path/to/published
python3 scripts/replay_metadata_sample.py --sample samples/documents/document-metadata --published /absolute/path/to/published --dotnet-root /absolute/path/to/dotnet --work-dir /new/empty/metadata-run
```

The verifier runs all ten actual commands in `commands.json` from its fresh directory and checks ten output hashes in `expected-outputs.json`. It reads metadata, writes a searchable vector PDF, renders the body, duplicates/rotates a page while changing selected metadata, then merges with an explicit metadata source. Source/edit/merge outputs have3/4/7 pages. Product execution needs .NET only; Python is a test driver.

Plain `merge-ofd` refuses these extended-metadata inputs because there is no implicit policy for choosing or combining their values. `--metadata-source 2` explicitly chooses source2/document1; `--metadata-source 1:2` chooses source1/document2. Other source metadata is not unioned. The output DocID is newly derived. Library callers may use `OfdMerger.BuildWithMetadata` for a complete chosen output snapshot. Existing explicit `Build(info:...)` retains its historical caller-supplied identity policy.

`inspect-metadata` reports supported plain DocInfo only; output Info/custom-entry properties use PascalCase, while edit plan property names use camelCase. Exact values are preserved. Absent/null collections differ from present-empty arrays. `GetCustomDataValue` returns the first exact, case-sensitive name match; duplicate entries remain ordered. Null clears a field/container, while empty arrays retain empty containers. Removing metadata is not redaction and leaves the original input unchanged.

PDF standard Subject/Keywords display the first selected document's values; Keywords is comma-joined for display. The full ordered keywords, Abstract and custom values remain in the existing per-document `/OfdDocumentInfoN` XML metadata entries, including CR character references. This is not XMP, PDF/A, PDF/UA, certificate/signature validation or complete DocInfo parity. Cover/DocUsage/unported markup remain refused by editing/new inspection; signed inputs remain refused by native/PDF/edit/merge. Existing visual failures keep their gates. Windows/macOS/GUI are unverified.

Body font details and intentional supplementary glyph aliases are described in `LICENSES.txt` and the prior compatibility-cmaps sample. The metadata supplement does not alter body geometry. See `docs/INCREMENT-60.md` and `scripts/acceptance_document_metadata.py` for independent XML/PDF/CR and malformed-input evidence.

Increment89 adds the bounded optional `DocUsage` chain; see adjacent `document-usage/README.md`. Older frozen metadata reports describe their original capability; `Cover` and full metadata parity remain pending.
