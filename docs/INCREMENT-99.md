# Increment99 — annotation and top-level outline archive checks

Adds ANNOTATION and OUTLINE_ACTION:13/23 pinned default rules,10 deferred. No full
OFD-A conformance, archival conversion, annotation appearance validation/repair,
DRM, external action execution or cryptographic signature verification is claimed.
FullConformanceChecked remains false; signed input still refuses; NOT_VERIFIED.

OUTLINE_ACTION follows the actual pinned getter's direct top-level OutlineElem
list. Exactly one operation per declared Action is required by this safe subset.
Non-Goto operations produce ERROR without execution. Nested outlines, page/object
actions and Goto target validity remain outside this rule. Do not infer complete
navigation/action conformance from a Passed result.

ANNOTATION resolves the default Document Annotations pointer, its index Page
FileLoc values relative to the index directory, then PageAnnot files. It checks
ReadOnly/NoZoom/NoRotate getter values. Missing/ASCII-blank ReadOnly defaults true;
NoZoom/NoRotate default false. Nonblank strings are compared untrimmed against
true ignoring case: ` true ` and `1` are false. False produces WARN. Appearance
with direct PageBlock children produces one additional WARN, not recursive block
counting, flattening or shape/content/font/image validity. Unknown annotation types
and appearance content are not interpreted by this metadata rule.

Safety differences are explicit: invalid/duplicate positive-uint page associations,
unknown document page IDs, reused annotation file aliases and malformed/missing
metadata fail instead of upstream Reader silently dropping unreadable files.
Canonical2016 namespaces, DTD prohibition, XML parts/bytes/nodes/depth, references
and issues remain globally bounded/cache-accounted. An exhausted global budget
aborts without partial JSON; ordinary rule loading/parsing errors can produce
Failed JSON/exit2. No page-content part or referenced font/media payload is opened by ANNOTATION;
bounded PageAnnot XML does include appearance metadata.

A real existing CJK annotation file exposed the earlier `.xml` suffix restriction:
valid copied resource XML has another suffix. The checker now parses only
**explicitly declared known metadata roles**, validating actual root/namespace
and all existing budgets regardless suffix. Seven protected certificate/key
suffixes (.pfx/.p12/.pem/.key/.cer/.crt/.der) refuse before reading. There is no
arbitrary package scan, namespace normalization, external URL or host path access.
This fixes an actual supported-file gap, not a test expectation workaround.

Default JSON grows to13 rows/10 deferred IDs; old97/98 reports remain frozen
historical outputs. Existing primary constructors, enum numbers and limits remain
unchanged. Standalone older-eight scenarios still explicitly select their scope;
older published probes assert the expanded inventory without weakening their
previous CRC/path/action/refusal requirements.

Acceptance uses a real Chinese document containing text/path/image annotations,
a valid top-level outline, clean published CLI with empty PATH, independent ZIP/XML
flag oracle, independent PDF outline/text and Poppler pixel controls against a
current same-content baseline. Ordered duplicate-page merge preserves annotation
text/page associations; malformed/foreign/DTD/missing and late issue budgets are
checked. True NoZoom/NoRotate may be diagnosed by metadata while existing display/
flattening APIs explicitly reject those unsupported flags; no display support is
added or implied. OFD-A declarations still refuse PDF conversion.

Full standalone suite/publish, all three affected archive probes, fresh functional
and native recovery, boundary tests and same-commit/SDK10.0.403/Linux27-file raw
reproducibility are reexecuted. Unmodified97 SM3/80/43/44/95/94 and95 full116
independent evidence is inherited with source-equality proof. Old visual failures
and thresholds remain; Windows/macOS/GUI/PDFUA/broad interoperability are unverified.
See samples/documents/archive-structure/README.md and local checkpoint evidence.
