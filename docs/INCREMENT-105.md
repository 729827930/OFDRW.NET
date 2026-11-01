# Increment105: bounded reference and rectangular clip diagnostics

Two remaining archive rule IDs now have explicit bounded implementations. All23
IDs are available; this is **not** full OFD-A, Java API/selector parity, schema
validation, self-containment certification, rendering acceptance or repair.
Signed default/mixed input still refuses; SIGNATURE-only and all reported
signature statuses remain NOT_VERIFIED, never cryptographic verification.

Pinned MIT upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`:
`ofdrw-archive/src/main/java/org/ofdrw/archive/check/rule/ExternalResourceRule.java`
and `ClipAreaRule.java`; Core `Res`, `CT_ColorSpace`, `CT_TemplatePage` and
`pageDescription/clips/Area` define the selected resource/geometry structure.
No new dependency, font asset or runtime service is introduced. MIT, actual
Apache source NOTICE and existing OFL font notices remain distinct and retained.

EXTERNAL_RESOURCE inspects recognized default DocRoot, document metadata pointer,
common/page resource, physical page and template BaseLoc declarations. URI
schemes, drive/UNC syntax and package escapes are diagnosed before resolution.
Leading single `/` is package-absolute; `//host` never becomes local. Resource
BaseLoc is a directory; FontFile, MediaFile and Profile **attribute** references
are relative to it. Only local declared Document/Page/Res XML is opened, with
shared XML, reference, issue and structural limits and duplicate-part reuse.
Binary targets, annotation/attachment/custom/extension indexes and templates are
not followed. Orphan XML, human text, namespace URLs and action strings are not
treated as resource locations. Missing/corrupt local metadata fails explicitly.
Protected key/certificate-named metadata parts remain refused before reading.
There is no download, execution, local host-file access, percent decoding or
binary/CRC validity conclusion. Unlike the pinned raw quoted-HTTP regex, this
adapter checks specific ST_Loc declarations; full reference graph coverage is
still absent, including Composite and annotation expansion.

CLIP_AREA inspects direct Clips on physical graphic objects/PageBlocks, using the
existing bounded Content/Layer traversal. One filled, explicitly unstroked,
axis-aligned rectangular Path per Area is admitted, with optional local
translation matrices. Winding direction and explicit returning edge are retained.
One local rectangle with zero width or height emits WARN. Multiple Areas may
union; therefore a zero Area does **not** imply invisible content, redundant
clipping, deletion, redaction or any effective intersection result. Text, curves,
DrawParam, nontranslation local matrices, malformed/nonfinite data, unknown shape
attributes and nonrectangles fail explicitly. Parent transforms, template,
Composite and annotation expansion and general clip equivalence remain outside
scope. This intentionally differs from Java's direct synthetic Page/ClipArea
Boundary selector and does not copy its unsafe Visible=false recommendation.

The original independent covering-plus-degenerate clip control found a retained
**Cairo240x200 zero-difference failure:170 channels, maximum187** at small text.
Native pixels and extracted PDF text match the unclipped source; the renderer
was not changed in this increment. This does not yet establish whether the
Cairo discrepancy is a product or backend issue. Original inputs, pixel outputs
and the first failed probe are preserved. The expanded probe has separate
`functionalPassed` and `visualPassed` results; `passed` remains false when that
zero-tolerance gate fails. Expected CLI exits or workflow exit0 are not overall
visual acceptance. All older visual failures and thresholds are retained.

Validation entry points:

```sh
dotnet build OFDRW.NET.sln -c Release
dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/tests.xml
python3 -B tests/reference/archive_reference_clip_probe.py --published /clean/published --output /new/probe
```

This environment requires `/tmp/ofdrw-env42.sh`, explicit
DOTNET_GENERATE_ASPNET_CERTIFICATE=false, the existing CLI Home and owned SDK
scratch. Fresh publication, affected legacy archive probes, Chinese4-page
read/PDF/native/selection-merge, malformed inputs/budgets, actual fresh recovery
and same-commit/SDK10.0.403/Linux raw publication reproducibility remain required.
Unchanged historical independent evidence is inherited, not claimed rerun.

14 modules remain0 Complete/9 Partial/5 Pending. The two explicit Java rule
adaptations move source mappings to201 Partial/369 Pending/0 Complete out of570;
these are source-file mappings, not functions or a completion percentage.
Complex shaping, broad conversion/editing parity, cryptographic signing and
verification and complete archival compliance remain unfinished. Windows,
macOS, GUI clicks, PDF/UA and broad independent interoperability remain untested.
