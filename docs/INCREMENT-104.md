# Increment104: physical page archive diagnostics

The pure .NET read-only preflight adds four bounded rule IDs: `TEXT_SIZE`,
`TEXT_HSCALE`, `IMAGE_INTERPOLATE`, `PAGEBLOCK_DEPTH`. This makes21of23 default
rule IDs; it is not full OFD-A, schema validity, conversion/repair, rendering
equivalence or cryptographic verification. SIGNATURE-only admission and signed
default/mixed refusal remain unchanged. Every signature status is NOT_VERIFIED.

Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, MIT:
`ofdrw-archive/src/main/java/org/ofdrw/archive/check/rule/{TextSizeRule,TextHScaleRule,ImageInterpolateRule,PageBlockDepthRule}.java`.
No new dependency/font is introduced; original MIT and third-party notices stay.

The Java rules literally select direct Page children using `page.elements(...)`.
This misses standard Content/Layer objects. The adapter deliberately also walks
physical `Page/Content/Layer/PageBlock` containers; pinned direct Page diagnostic
inputs remain supported. Unknown containers, duplicate Content, invalid page
IDs/paths, malformed XML and exhausted aggregate budgets fail explicitly. This
is an explicit traversal adaptation, not exact Java selector/API parity.
Template references, Composite resource content, annotation appearances and leaf
internals are not expanded. Layer/object inheritance and effective transforms
are not inferred. XML/part/node/depth/reference/issue budgets remain shared.

- Size: WARN only for absent/empty local attribute. Blank, zero or NaN presence
  is not a size-validity pass; effective font size is outside scope.
- HScale: six finite ASCII CTM numbers, pinned strict1e-6 comparisons, local
  horizontal scale and absent/empty HScale WARN. HScale blank remains present.
  Java silently skips malformed CTM; this adapter fails instead. Nonfinite,
  Java hexadecimal/suffix floats and non-ASCII syntax are not admitted.
- Interpolate: case-insensitive exact `true` WARN, without trimming. This is
  neither a complete boolean parser nor an image/interpolation render verdict.
- PageBlock: depth1 immediately below Layer/direct Page; first depth4 per branch
  ERROR. Deeper descendants do not create repeated violations for that branch.
  No flattening, group opacity or arbitrary resource traversal is performed.

`EXTERNAL_RESOURCE` and `CLIP_AREA` remain pending. Copying the upstream raw
HTTP-string regex or direct ClipArea selector would not prove standards-shaped
external-reference or actual clip geometry validity.

Verification entry points:

```sh
dotnet build OFDRW.NET.sln -c Release
dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/tests.xml
python3 -B tests/reference/archive_page_probe.py --published /clean/published --output /new/probe
```

In this execution environment first source `/tmp/ofdrw-env42.sh`, retain the
existing CLI Home, explicit DOTNET_GENERATE_ASPNET_CERTIFICATE=false, and use
owned SDK temporary directories. The standalone suite and fresh publication
remain mandatory. The independent probe covers local predicates, strict failures,
four-page Chinese source/grouped PDF text, before/after Cairo and native pixels,
actual duplicate/selection merge and non-overwrite refusal. Its before/after
pixel checks do not declare all historical renderer comparisons passed.

Capacity sequencing is a separate prerequisite: a fully reconstructed historical
scratch tree may be retired only after its complete typed provider closure,
actual raw bytes/path set, original directory/file identities, local immutable
alias groups, actual current source/fsck, closed pre-SDK lifecycle and independent
exact inspection have been verified. The FD/quarantine helper has small malicious
replacement controls; real fresh recovery remains required. It never selects
providers, frozen physical assets, tracked samples or unknown directories. The
latest checkpoint records actual measured release and subsequent runtime peak;
this document alone is not proof that the next run fits or that storage is unlimited.

14 upstream modules remain0 Complete/9 Partial/5 Pending. Four Java source
predicate mappings move Pending→Partial:199 Partial/371 Pending of570 source
files. These are not feature counts or completion percentages. Full typography,
conversion/editing, cryptographic signing/verification and remaining API parity
are unfinished. Original visual failures and tolerances remain; unchanged controls
are inherited explicitly. Windows/macOS/GUI/PDF-UA/broad interoperability unverified.
