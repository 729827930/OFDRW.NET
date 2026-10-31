# Upstream provenance

OFDRW.NET is an incremental C# adaptation of [OFD Reader and Writer](https://github.com/ofdrw/ofdrw). It is not yet a complete port.

| Item | Audited value |
| --- | --- |
| Public repository | `https://github.com/ofdrw/ofdrw.git` |
| Baseline branch | `master` as observed for this migration |
| Immutable baseline commit | [`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`](https://github.com/ofdrw/ofdrw/tree/cfff87a210109080fbdf2bdf4025da5c3a70d3a3) |
| Commit author timestamp | `2026-10-24T22:34:25+08:00` |
| Root Maven version | `2.5.0` |
| Java source/target | Java 8 (`1.8`; some children spell it `8`) |
| Audit date | 2026-10-27 UTC |

The baseline is the commit above, not a moving branch or a claimed release tag. Upstream `ofdrw-gv/src/main/java/org/ofdrw/gv/GlobalVar.java` still reports `Version = "2.4.0"`; the `2.5.0` label here comes from the root POM. This upstream inconsistency is retained as an audit finding, not silently resolved.

## License and attribution

The upstream [root LICENSE at the pinned commit](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/LICENSE) is MIT and contains:

> Copyright (c) 2020 Quan guanyu

The complete upstream MIT text and attribution must be preserved in [the repository LICENSE](../LICENSE), including when adapted code is redistributed. New contributions do not replace upstream copyright. That root license does not override file-specific Apache headers, iText-derived code, dependency licenses, or font/data licenses; see [DEPENDENCIES.md](DEPENDENCIES.md).

## Inventory boundary

The inventory reads the public pinned checkout and writes metadata in this repository. It includes every Java file below each declared module's `src/main/java` and `src/test/java`, and every non-Java file below module `src`. It records paths and SHA-256 hashes; font, PDF, OFD and other fixture binaries are not copied by the generator. Non-`src` documentation and build outputs are outside the source-asset inventory. Source declarations are indexed by package and filename; nested declaration hints are informational and are not a Java parser or an API compatibility report.

The exact counts are 14 declared modules, 570 main Java files, 258 test Java files, 137 non-Java `src` files and 15 POMs. The POM audit captures 86 direct dependency declarations, six managed declarations and six build plugins. All POM XML structures are retained in machine-readable form, including properties, parent relationships, dependency exclusions, optionality, configuration and execution metadata. There are zero profile declarations and zero plugin dependency declarations in this baseline.

| File | Purpose |
| --- | --- |
| [inventory/summary.json](inventory/summary.json) | Baseline identity, counts and all 19 exact external direct coordinates |
| [inventory/modules.json](inventory/modules.json) | All 14 modules, counts, dependency edges and migration status |
| [inventory/java-main-files.json](inventory/java-main-files.json) / [CSV](inventory/java-main-files.csv) | All 570 main Java files with hash, type identity and per-file status |
| [inventory/java-test-files.json](inventory/java-test-files.json) | All 258 upstream test source files; their execution is not claimed |
| [inventory/source-assets.json](inventory/source-assets.json) | All 137 non-Java source-tree assets; rights remain unverified |
| [inventory/source-provenance.json](inventory/source-provenance.json) | Source license headers and explicit copied-code hints requiring review |
| [inventory/poms.json](inventory/poms.json) | Every POM, its raw XML structure and property inheritance |
| [inventory/pom-dependencies.json](inventory/pom-dependencies.json) | Every direct/managed dependency declaration, effective version/scope, exclusions and optionality |
| [inventory/build-plugins.json](inventory/build-plugins.json) | Build plugins, versions and full XML configuration |
| [inventory/dependency-licenses.json](inventory/dependency-licenses.json) | Exact published third-party POMs, source notice/header evidence and audit limitations |
| [inventory/license-review.json](inventory/license-review.json) | Human-readable classification recorded as structured review findings |
| [inventory/license-evidence/](inventory/license-evidence/) | Public published POMs and extracted license/notice/header text; no Java dependency binaries |

## Reproduce and update

Run from the OFDRW.NET repository root, using a separate public upstream checkout already at the pinned commit:

```sh
python3 docs/inventory/generate.py --upstream /path/to/public/ofdrw
```

The generator refuses a different `HEAD`, does not build Java, does not make network requests, and does not modify upstream. It produces deterministic source/POM metadata. Status changes must be reviewed in [inventory/migration-status.json](inventory/migration-status.json), then regenerated; do not edit the generated CSV/JSON as the primary status record. `Partial` means bounded adapted behavior. `Complete` is reserved for reviewed API and behavior parity with evidence and is unused initially. The current generated inventory has166 `Partial` per-file mappings and404 `Pending` files (0Complete). Each partial mapping names its exact C# target, supported subset, remaining work and concrete test/workflow evidence in `migration-status.json`; partial module status does not imply that its other files are implemented.

The optional dependency evidence refresh uses only public Maven Central URLs:

```sh
python3 docs/inventory/audit-pom-licenses.py --fetch
```

This network audit fetches 25 direct-dependency/plugin coordinates and their published parent POMs, extracts available source-JAR notices or sample license headers, and retains only notices when examining a binary JAR fallback. It is not Maven dependency resolution. Review its results before updating `license-review.json`; network availability and publisher metadata can change. The initial successful audit retained 47 published POMs. It found no source JAR at the exact `font-asian:7.2.6` and `batik-all:1.19` source-JAR URLs (HTTP 404); binary notice inspection is recorded separately, and this does not prove the packages have no sources elsewhere.

For a future upstream update: explicitly choose and review the new commit, change the generator pin, rerun the inventory, compare removed/added/changed paths and dependency versions, recheck license evidence, and rerun the relevant .NET behavior tests. Do not infer migration progress from filenames or a newer upstream version alone.


Increment27 continues the same pin with actual default-Boundary internal objectCLICK/Goto read/edit/merge/page/PDF behavior. Two Partial bindings Actions/CT_Action added; general EventType/Region remain Pending. Local primary-source hashes/evidence document the defaultBoundary vs internal CTM distinction and Page.Actions PO semantics. Counts103Partial/467Pending/0Complete; no module complete. See INCREMENT-27.md.


Increment28 keeps the exact same upstream pin. Eleven executed Java assertions over6owned tiny fixtures confirm reference ZOrder defaultBody, definitionZOrder Area fallback/ties/host/CommonData/A4 and ineffective nested reads. Template.java has no placement transform; defaultBoundary stays host-world coordinates. CT_Region remains Pending until complete coordinate semantics can be supported with evidence. Existing Partial action/template/reader/tool/PDF mappings expand; counts103Partial/467Pending/0Complete remain unchanged. See INCREMENT-28.md and verification/increment-28-upstream-report.md.


Increment29 retains the same pin. Four newly Partial Region/Area/Line/Close bindings give107Partial/463Pending/0Complete.28executed isolated Java wire/getter assertions+4XML controls validate exact Start/Point1/Close and absent RegionCTM API. The standard scanned appendix proves Region-before-action sequence; original getAction Region-first failure remains expectedknownfalse. No viewer hit or fullschema claim. Source evidence/URLs/hashes/MIT notice are retained in verification/increment-29-upstream-report.md and recovery assets. See INCREMENT-29.md.

Increment30: [bounded nonzero owner-local Region/identityCTM and pure world translation evidence, validation and remaining ambiguity](INCREMENT-30.md). No new dependencies/fonts or Complete mappings;107Partial/463Pending/0Complete. Action-specific/OFDGUI hit semantics and all historical visual failures remain unverified/failed. Next recommended core chain: bounded reusable composite vector resource expansion, not implemented in30.

Increment31: [document-scoped single-level composite vector read/write/render/PDF/merge/page chain, budgets, P2 fix and explicit renderer limits](INCREMENT-31.md). Existing MIT/OFL assets only, no new dependency.112Partial/458Pending/0Complete; five new bounded core mappings. Raw scene identity remains separate from placed renderable snapshots; actual clipping/style/resource restrictions and new Splash29>1 false gates remain explicit. Rejected hard-clip candidate is preserved, not shipped. Region/GUI/full API parity is not expanded.

## Increment33 PageBlock evidence

Pinned cfff87a210109080fbdf2bdf4025da5c3a70d3a3: core/basicStructure/pageObj/layer/block/CT_PageBlock.java and layer/PageBlockType.java define ordered recursion; CT_Layer supplies Type/DrawParam. Standard Page.xsd PDF124–125 requiresID on the PageBlock element, unlike its base container type or vectorContent. Java constructor/getter anonymous/unknown permissiveness is separately observed; .NET typedwriter uses standardIDs, raw anonymous compatibility remains explicit. Actual15referencechecks14pass/1AWT rasterdifference, existing20jar/class audit hashes unchanged. No source download or newdep. See INCREMENT-33.md and verification receipts.
