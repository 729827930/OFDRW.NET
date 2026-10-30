# Increment 71 — bounded non-splitting rich spans

`FlowSpan.Integrity = true` keeps each explicit hard-line fragment in one line.
It works in rich paragraphs, `FlowTableCell.Spans` and ordered cell-content spans;
CLI JSON uses `"integrity": true`. Default false retains the five-argument
constructor/deconstruction and old JSON/package bytes. Fragment identity belongs
to its original span, even when adjacent spans have identical styles. Font,
color, final-scalar letter spacing and underline remain attached to that span.

The fixed upstream is `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, particularly
`ofdrw-layout/.../element/Span.java` (`isIntegrity`, `setIntegrity`,
`splitLineBreak`) and `Paragraph.java` (`doPrepare`). The implementation treats
true as **not splittable**; the upstream getter's return comment says the opposite.
An intact fragment that cannot fit the remaining line moves to a following line
when an existing legal break precedes it. Existing punctuation/NBSP constraints
remain, so not every span boundary is a legal break.

Deliberate bounded differences: upstream silently skips an intact span wider
than the available line; this port refuses it without creating a partial output.
An initial indent leaving insufficient room for an initial indivisible fragment
also refuses, rather than inventing a blank line or discarding the indent. Existing
cross-span CRLF normalization and trailing empty-line preservation stay in force;
Java LF-only splitting/trailing-empty removal is not reproduced. Explicit newlines
split an intact span into independently fitted hard-line fragments. No shaping,
BiDi, font fallback, arbitrary inline object flow or complete Java layout parity
is implied. Existing budgets bound source, prepared/emitted lines, scalar and
outline work, objects and decorations; failed builds never omit text to fit.

The real acceptance script uses independent FontTools hmtx/control bounds to
prove three prefixes plus intact fragments overflow while each fragment fits.
Only then it creates explicit-LF control documents, without reading product
coordinates. The 4-page rich document and 8/9/17-page Chinese table/edit/merge
chain have equal complete page trees (ignoring object IDs only), complete Unicode,
8 native RGB-zero pairs and 16 Cairo/Splash RGB-zero pairs. Both paragraph and
ordered-content cell modes, repeated table headings, measured header/footer text,
rotation/duplication and static page numbers are exercised. Published CLI runs
from a clean directory with an empty PATH; bad JSON, overwide/missing/complex
text and existing targets refuse explicitly. The small representative sample
and exact replay commands are in [samples](../samples/documents/integrity/README.md).

All previous tests and original visual thresholds remain. Original GIF Java
20 failures and 80 causal controls retain their Debian Java 21.0.12.1 scope;
old increment50 Splash underline 3 failures still exit1. The original62 probe
is 83 passing plus 4 obsolete Unsupported assertions false, not 87 original
passes. Whole-library visual acceptance and complete migration remain false.
Windows, macOS, OFD GUI clicking and PDF/UA have not been tested.

Coverage remains **14 modules: 0 Complete / 7 Partial / 7 Pending**;
**570 main Java source-file mappings: 0 Complete / 138 Partial / 432 Pending**.
Span and Paragraph were already Partial; one useful behavior does not complete
those classes or the layout module. Tests/mapping counts are not completion rates.
