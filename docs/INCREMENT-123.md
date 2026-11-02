# Navigation editing with passive business XML

`OfdNavigationEditor.Set` and `.Clear`, and the existing `edit-navigation`
CLI, now accept the reader's bounded CustomTags catalog in a canonical,
unsigned, unrestricted single-body document. Bookmarks/outlines are replaced
together. Other document children retain their XML values/order; every package
part except the active Document.xml retains its exact bytes, including custom
data/schema, attachments, fonts, images, pages and link actions. Navigation is
inserted before Annotations, Attachments or CustomTags. Existing link targets
must remain valid; removing a referenced bookmark fails before a package is
returned. Existing link editing can now remove/update supported links on the
same tagged document, but refuses rewriting page/template parts aliased as
business data/schema. Explicitly unlinking a bookmark before clearing navigation
is supported. This does not interpret or rewrite application references embedded in
business XML. Page-ID-changing operations with CustomTags remain unsupported.

Data/schema/attachment aliases of the rewritten Document.xml are refused.
Unknown or duplicate supported document children, unsafe catalog locations,
unsupported actions, permissions and declared signatures remain explicit errors.
Existing 64MiB package, 128MiB cumulative work and 1024-operation limits remain.
Payloads/schema are never executed or compiled; clearing declarations is not
redaction. This is a composition adapter, not full Java navigation-editor parity.

Pinned upstream: cfff87a210109080fbdf2bdf4025da5c3a70d3a3,
`ofdrw-core/src/main/java/org/ofdrw/core/basicStructure/doc/Document.java`
(SHA256 7f7d5b598bca01966bea76cf403e1aa39dc1bf12ce77a554c4495fbbec4dfad3):
independent Outlines, Bookmarks, Attachments and CustomTags members. Upstream
does not supply this exact surgical editor API; the bounded preservation policy
is explicit. MIT provenance and existing Apache notices/OFL assets are unchanged;
no dependency or font was added.

Verification entries: `HundredTwentyThirdTests` and
`tests/reference/navigation_custom_tags_probe.py`. The latter consumes the
actual Chinese output of `attachment_structure_probe.py` and exercises the
published CLI from a clean directory with an empty PATH. Independent zipfile/XML
and pypdf inspect raw parts, Chinese text, unchanged page content streams, links,
embedded bytes, named destination coordinates and outlines; native pixels compare
the same body. Repeat edits, invalid targets, no-overwrite and unsupported page
rebinding are exercised. Actual run results and recovery references are recorded
under the run-bound volume-workflow-123 evidence; scripts alone are not proof.

Old Cairo/Splash/TTF/GIF/TIFF failures retain their original inputs and gates.
HTML display remains blocked by administrator policy; this local chain is not
pushed. Windows/macOS, GUI navigation, PDF/UA and broad interoperability remain
unverified; signature results remain NOT_VERIFIED. Full migration is incomplete.
