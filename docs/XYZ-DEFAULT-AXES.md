# OFD XYZ destinations with default coordinates

Internal XYZ navigation now accepts an omitted Left, Top, or both. Each missing
axis evaluates to **world coordinate0**, before the target page's transform and
physical-origin/PDF-coordinate conversion. Such OFD files previously refused.
This does not introduce PDF null-axis position retention or automatic actions.

The public record constructor/deconstruction and enum values are unchanged.
Nullable fields retain declaration absence and ToXml omits undeclared axes;
explicit or ASCII-empty axes become numeric0. Reading metadata can therefore
still show Left/Top null for an omitted declaration. Viewport validation, PDF
export and page editing/merging evaluate these fields with default0.

| Input declaration | Effective OFD point | PDF axes |
|---|---|---|
| Neither axis |(0,0)|Both numeric, after origin/Y conversion|
| Top=12, missing Left |(0,12)|Both numeric|
| Left=15, missing Top |(15,0)|Both numeric|
| Empty or ASCII-trim-empty axis |That axis0|Numeric|

Zoom behavior is unchanged: omitted or0 uses the existing PDF null zoom; finite
nonzero zoom remains0.1..64. Right/Bottom are still exclusive to FitR. This work
does not broaden Fit, FitH/V/R fields, numeric notation, external actions, event
types, clipping regions or general navigation API equivalence.

Pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3:
`ofdrw-core/src/main/java/org/ofdrw/core/action/actionType/actionGoto/CT_Dest.java`
marks Left/Top optional with default0. Its original getLeft/getTop bodies return0
for missing or Java ASCII-trim-empty leaf text. `DestType.java` describes XYZ
as Left/Top/Zoom. `tests/reference/xyz_getter_oracle.py` extracts those unchanged
method bodies and executes them using the installed JDK compiler module with a
minimal raw-leaf lookup shim. It does not use a Java XML reader, OFD reader,
external jar, Maven cache or network, and cannot prove full Java interoperability.
The upstream MIT license remains in this repository.

XYZ axes now use the same ASCII-empty policy already used for FitH/V/R:
non-ASCII whitespace such as NBSP refuses; nonfinite or out-of-bound values,
duplicate/foreign/attributed/nested axis children still refuse. Java accepts
some numeric spellings and nonfinite values outside this bounded decimal,
finite coordinate subset; the oracle reports them without widening the product.
Zoom parsing is unchanged, including its unsupported empty-text case.

Effective zero must lie inside both target PhysicalBox and ApplicationBox when
present. It is never clamped to the page's upper-left. Target removal/omission
still refuses. Editing and merging first resolve zero in the original target's
world coordinates, apply the target page mapping, then materialize both output
axes. A linked object's own CTM or source template placement does not transform
the destination. Repeated page/PDF selections bind to the first selected target
occurrence, preserving existing identity rules.

The new Chinese two-page fixture uses nonzero negative physical origins,
partial/all omitted axes, null/zero/nonzero zoom, named/direct outline targets,
body CLICK links and a reused background template. Targeted tests add quarter
turns, viewport/crop refusals, linked template reuse, repeated-page/colliding-ID
merge, default-vs-explicit0 PDF equality and unchanged caller streams on failure.
Existing per-definition/reader/merge/page-link budgets are retained; accepting a
missing scalar does not add an unbounded model or bypass page lookup validation.

The original26/65 model-only partial-XYZ refusal inputs now succeed on the same
values; their other negative checks remain. Historical frozen receipts are not
rewritten. The old standalone navigation probe's partial-XYZ input still refuses:
its target PhysicalBox starts at(20,30), so effective Left0 is outside, rather
than the declaration being inherently invalid.

See [the sample](../samples/documents/xyz-defaults/README.md) and current176
receipts for measured outcomes. Navigation metadata does not alter body drawing;
same-backend controls do not claim cross-backend visual acceptance. All earlier
strict visual/Java/image failures retain their inputs and thresholds. Signatures
remain NOT_VERIFIED; GUI/HTML clicks, Windows/macOS, PDF/UA and broad OFD/viewer
interoperability remain unverified. No push, deployment, full restoration or
binary reproduction is performed by this increment.

Final measured evidence:1362/0 logical tests,23 ordinary fresh-publish checks,
31 real CLI calls (19 successes and12 expected refusals). Pypdf independently
checks75 numeric XYZ targets across8 PDFs, including the first target in
selection2,1,2; both axes are numeric and null/zero zoom retains the old contract.
The source and explicit0 PDFs are byte-identical. Native and PDF Cairo body
controls compare each of two pages at tolerance0, all4 pairs zero. This is not
full-library or cross-backend visual acceptance.54 selected earlier fixture
payloads remain byte-identical.

First harness errors remain recorded: a test-only missing property compile
error;6/7 targeted after the empty-axis mutation accidentally selected an outline
instead of a bookmark; the independent Python scalar reader initially attempted
to parse ASCII-empty text as float; and a negative raw-OFD mutation changed
CommonData while the effective page area still came from the template. The
final negative input explicitly sets the target page's own positive-origin
PhysicalBox and asserts the constructed condition. Original failed inputs,
outputs and receipts remain separate. No product expectation, valid bad-input
assertion or visual tolerance was weakened.
