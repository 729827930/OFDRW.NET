# Annotation/outline archive preflight sample

Self-generated licensed Chinese text/path/image annotation document with a valid
Fit outline. Existing MIT/NOTICE and OFL font provenance apply; no personal data,
keys or actual signature. `structure-source.ofd` is ordinary OFD;
`structure-source.pdf` is actual searchable PDF with explicit annotation flattening.
`structure-declared-ofd-a.ofd` changes the declaration solely for preflight examples:
not archival conversion or full conformance. Its PDF conversion explicitly refuses.

```sh
Ofdrw.Cli inspect-archive /absolute/path/structure-declared-ofd-a.ofd
Ofdrw.Cli inspect-archive /absolute/path/structure-source.ofd --rules ANNOTATION,OUTLINE_ACTION
Ofdrw.Cli convert-pdf /absolute/path/structure-source.ofd /new/path/out.pdf --flatten-annotations
```

All three commands expect0. WARN/INFO may accompany0: the21 source annotation
warnings are intentional metadata diagnoses, not repaired flags. ReadOnly defaults
true, NoZoom/NoRotate false; nonblank ` true ` is false. Direct Appearance/PageBlock
presence warns without rendering or flattening. Outline checking only covers direct
top-level nodes; nested/page/object actions and Goto targets remain unverified.
Current defaults cover13/23 rules, not fullOFD-A or signature verification.

```sh
python3 tests/reference/archive_structure_probe.py --published /absolute/publish --output /new/temp/check
```

The probe independently checks ZIP/XML getter results, malformed associations,
missing parts, sensitive paths and late budget refusals; pypdf validates Chinese
text/outline and duplicate-page merge; Poppler pixels must exactly match a current
same-content baseline. Metadata true NoZoom/NoRotate is inspectable but existing
render/edit/flatten APIs continue to reject unsupported behavior. Known-role XML
can have non.xml suffix; root/namespace/DTD/budgets and protected suffix refusals
remain mandatory. expected-files.json pins sample bytes. All signature results
remain NOT_VERIFIED. Old visual failures, Win/mac/GUI/PDF-UA and broad full-library
interoperability have not been newly accepted.
