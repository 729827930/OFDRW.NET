# Increment100 — staged recovery admission and Image extension diagnostics

`IMAGE_EXTENSION` adds a bounded read-only check of direct non-OFD child elements
of Image MultiMedia declarations in the default document's common resources.
Missing Type follows the adapter's existing Image default; comparison ignores
case. Each direct foreign child, including an empty namespace, produces WARN.
Its descendants remain opaque. Extension attributes and foreign data below a
canonical OFD wrapper are not covered by this rule; the latter is refused by the
strict metadata namespace gate. PageRes, extension interpretation/rendering,
repair and the full upstream ResourceManage API remain unfinished.

Only an exact canonical Res/MultiMedias/Image MultiMedia position admits an opaque
extension subtree for metadata inspection. Other roots/containers, Audio/Video
foreign subtrees, unknown media types and ambiguous resource IDs fail. DTDs and
external entities remain forbidden; namespace URLs and extension text/attributes
are never resolved. Aggregate XML parts/bytes/nodes/depth/reference/issue budgets
include extension metadata. The seven certificate/key filename suffixes still
refuse before metadata reads. IMAGE_EXTENSION never opens image targets.

The pinned MIT source is
`ofdrw-archive/src/main/java/org/ofdrw/archive/check/rule/ImageExtensionRule.java`
at cfff87a210109080fbdf2bdf4025da5c3a70d3a3, SHA256
443cc1cee5b94f11796922be1d8aad2f09f416bf99c5cb21e15935c7bc9a0aa3.
Independent Python ZIP/XML predicates check the actual direct-child behavior;
this increment does not claim to have executed the Java rule.

The current default report has14 rule rows and9 deferred IDs. Old97/98/99 sample
reports keep their original8/11/13 row bytes. Current probes adapt only expected
report shape/skip counts; no visual tolerance or historical failure is changed.
14/23 checks is not full OFD-A, archival conversion, DRM or a signature verdict.
FullConformanceChecked remains false and signature status remains NOT_VERIFIED.

The small archive-image-extensions sample uses existing licensed Chinese source
assets plus a self-generated PNG and inert vendor metadata. Known page content
can still be exported/read as four-page searchable PDF and rendered. This is not
interpretation of vendor extensions. The general merge path explicitly refuses
unknown resource children rather than silently discarding them; a canonical
resource control still supports page reorder/merge. Declared OFD-A export remains
unsupported. See the sample README and independent probe for exact commands.

Recovery capacity was addressed before new product builds. The opt-in
`capsule_recovery.py restore --source-first --share-immutable-audits` stages a
verified source clone, validates the complete source tree and cached checkout
attributes before checkout, then charges evidence allocation against actual
remaining free space. Each stage keeps128MiB plus16MiB metadata allowance. Source
and output directories are FD-bound; the source moves on the same filesystem.
Source count/type/path/size caps, raw Git blob checks, fsck, all evidence hashes
and per-file reserve checks remain. Unsafe checkout transforms refuse. Failed
source stages retain diagnostics and are not successful recovery points.

The historical default simultaneous656MiB source precharge is unchanged. The
new path currently requires4096-byte filesystem fragments; its allocation
estimates are not advertised as universal measured peaks. A real same99 source
and32893-path replay demonstrated the new admission before this product work.
Its closed experiment was rehashed independently, then retired by a separately
reviewed run-bound guard; required providers and unique reports remain.
This improves the current peak budget, not unlimited long-term capacity.

Acceptance includes the standalone suite, clean publication, independent Chinese
PDF/text/native and merge/refusal probes, recovery boundaries, a new canonical
source/evidence restore and same-commit SDK10.0.403/Linux27-file raw publication
reproducibility. Unchanged independent historical controls are inherited with
source equality, not described as newly rerun. Old TIFF/GIF/Splash and other
visual false gates remain. Windows/macOS/GUI/PDFUA/broad interoperability,
complex shaping, general conversion/editing and cryptographic signatures remain
unaccepted/unfinished.14 modules are0 Complete/9 Partial/5 Pending;570 Java source
file mappings are192 Partial/378 Pending/0 Complete, not a feature percentage.
