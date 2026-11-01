# Increment102 — isolated signature declaration diagnostics

SIGNATURE is the17th supported bounded rule ID out of the pinned23 defaults;
6 remain deferred. This is not full OFD-A, a signature verdict or archival repair.
The report always retains FullConformanceChecked=false and NOT_VERIFIED.

Only an explicit, unique `--rules SIGNATURE` selection admits an input containing
Signatures pointers. Default/all-rule and mixed selections keep the previous
whole-operation signed-input refusal. The default first DocBody's plain-text
pointer is resolved inside the package and only its Signatures index XML is read.
Each Sign/Seal entry gives ERROR/Violated. Missing/ASCII-blank Type defaults to
Seal and the existing bounded parser follows Java's trim/type fold, including
its tested Unicode case equivalents. The issue location is the actual index
part, rather than the Java rule's hardcoded Signs/Signatures.xml string.

No entry BaseLoc target is resolved/read: descriptions, SignedInfo, SignedValue,
references/digests, seal appearance, certificate/key data and stores are untouched.
The existing parser still requires a BaseLoc attribute and validates exact index
shape, unique NCName IDs≤64chars, optional Relative/MaxSignId metadata, depth8,
1024 structural nodes/128KiB text and at most128 entries. These stricter safety
limits are not claims of full Java API equivalence. Shared archive XML parts/
bytes/nodes/depth/reference/issue budgets apply; limit overflow refuses the whole
operation. Unsafe package paths and the seven protected certificate/key filename
suffixes refuse before opening the metadata target. DTDs/entities and foreign
namespaces refuse during bounded XML parsing/validation.

No pointer and an empty index both produce no presence issues, but they differ
in XML usage and neither authenticates the document. A declared empty index still
causes default/mixed archive, PDF/native and merge/edit admission to refuse.
An empty pointer, missing/malformed index, duplicate fields/IDs or unknown type
becomes Failed. The pinned Java reader silently treats a missing index as absent;
this adapter deliberately refuses that ambiguity. Only the first/default body is
examined by SIGNATURE-only: a pointer solely in another body does not imply that
the whole multi-document package is unsigned or authenticated.

The remaining5 page rules call Page.elements(name), delegated by
DefaultElementProxy directly to dom4j's direct-child elements. Standard nested
Content/Layer objects therefore are outside those actual predicates. The seventh
rule evaluated at entry, ExternalResourceRule, scans double-quoted HTTP strings
in raw XML and also matches namespace declarations. These limits are recorded
rather than inventing broader validation or calling those rules implemented.
The6 still deferred IDs are EXTERNAL_RESOURCE, TEXT_HSCALE, PAGEBLOCK_DEPTH,
CLIP_AREA, IMAGE_INTERPOLATE and TEXT_SIZE.

Source comparison uses MIT upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3:
SignatureRule.java, OFDReader.getDefaultSignatures/getDefaultDocSignaturesPath,
Signature.java/SigType.java and the evaluated remaining rules. SHA evidence is
retained in this checkpoint. Java's checker was not executed this increment.
No new runtime dependency, font or third-party asset was introduced.

The archive-signature-declarations samples are synthetic declaration-only lists,
not real signatures or certificates. They reuse the already licensed Chinese
reference-digests source and retain all original document parts. Independent
Python ZIP/XML predicates check IDs/types/order/default-body scope; a corrupt
opaque DAT payload remains independently CRC-invalid while index diagnosis
succeeds without reading it. Explicit PDF/native/merge refusals produce no output;
the unsigned control still yields the same searchable four-page Chinese PDF.
CLI usage now derives the supported count instead of the stale hardcoded13.

The added multi-body draft exposed a Python oracle mistake: an ElementTree path
DocBody/Signatures selects any matching DocBody, not necessarily the first. The
product already returned the correct first-body result. The oracle now selects
the first body explicitly; original input/Passed expectation and failed records
remain. Old97 unknown-SIGNATURE assertions were superseded by this new capability;
unknown/deferred rejection now tests EXTERNAL_RESOURCE instead. Frozen old report
bytes keep their original8/11/13/14/16 row counts; affected probes check current
17-row shape separately. No visual reference or tolerance changed.

Formal acceptance rebuilds the final committed source and all32893 historical
paths in a new owned directory; runs the standalone suite,23 clean-directory
publication checks, new signature and affected legacy archive probes; independently
reviews code/evidence; restores every new native row in disjoint≤64MiB cohorts;
and compares27 raw publication files across3 clean same-commit builds with
SDK10.0.403/Linux. Unchanged historical independent controls are inherited with
hash evidence, not advertised as rerun. All SDK/review callers retain env42,
existing CLI Home and disabled development-certificate generation. SDK temporary
files stay in the owned persistent workspace.128MiB reserve, original caps and
serial staged recovery remain; only proven closed reconstructible own trees retire.

Old visual failures/thresholds and83-passed/4-superseded historical assertions
remain. Full migration, general conversion/editing/layout and complex shaping,
cryptographic signatures/GM/encryption remain unfinished; Windows/macOS/GUI,
PDFUA and broad interoperability are unverified.14 modules remain0 Complete/
9 Partial/5 Pending;570 Java main-source mappings are195 Partial/375 Pending/
0 Complete. These are not feature counts or a completion percentage.
