# Image/color archive resource sample — limited checks, not OFD-A certification

Self-generated four-page Chinese/English OFD and searchable PDF, retaining the
existing MIT/OFL source/font provenance. The added3×2 PNG is newly self-generated.
No personal data, signature, key or certificate. `resource-source.ofd` is an
ordinary usable OFD with unchanged visible pages; `resource-source.pdf` is its
actual export. `resource-declared-ofd-a.ofd` only changes the declaration/removes
this sample's permission declaration to demonstrate the checks: **not archival
conversion or complete OFD-A compliance**. Its PDF conversion explicitly refuses.

Published CLI commands:

```sh
Ofdrw.Cli inspect-archive /absolute/path/resource-declared-ofd-a.ofd
Ofdrw.Cli inspect-archive /absolute/path/resource-source.ofd
Ofdrw.Cli inspect-archive /absolute/path/resource-source.ofd --rules IMAGE_FORMAT,COLOR_SPACE,COLOR_PROFILE
Ofdrw.Cli convert-pdf /absolute/path/resource-source.ofd /new/path/output.pdf
```

Expected exits0,2,0,0. `partial-report.json` is the first command's limited report,
including Information for missing ICC declaration. INFO/WARN can accompany0;
this is not a certificate. Eleven default rules are implemented, twelve deferred.
New image observations only identify prefix candidates: a four-byte PNG prefix
can pass sniffing while a full decoder rejects it. Genuine GIF/JPEG2000 remain
UNKNOWN/WARN under the pinned upstream detector. Color Type is only ASCII
Gray/RGB/CMYK; Profile is an attribute-presence hint, never followed/validated.
Existing CRC, decompression, reference and JSON budgets enforce explicit failure.

Reproduce from the project and a clean published directory:

```sh
python3 tests/reference/archive_resource_probe.py --published /absolute/publish --output /new/temp/resource-check
python3 tests/reference/archive_preflight_probe.py --published /absolute/publish --output /new/temp/legacy-check
```

Independent Python ZIP/XML, Pillow and pypdf checks include real image decoding,
corrupt ZIPs, aliases, protected references, late resource-limit failures without
partial stdout, unchanged Chinese PDF/native content and ordered page merge.
`expected-files.json` pins sample bytes. SDK calls in this environment require
existing env42/Home and DOTNET_GENERATE_ASPNET_CERTIFICATE=false. Runtime is pure
.NET; independent tools are test references. Windows/macOS/GUI/PDF-UA/full visual
and full archive interoperability remain unverified; old visual failures stay false.

The stored11-rule JSON is historical98 output; current13-rule defaults add annotation/outline rows. Original sample OFD/PDF bytes remain frozen; use the matching commit for byte-identical old JSON.
