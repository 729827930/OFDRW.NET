# Increment101 — bounded resource-placement recommendations

The current archive preflight implements16 of the pinned23 default rule IDs,
with7 deferred. It remains read-only, partial and NOT_VERIFIED: no full OFD-A
certification/conversion, cryptographic signature verdict or repair.

RESOURCE_PLACEMENT follows the actual fixed `PublicRes.xml` filename beside the
default DocRoot, even when CommonData declares another PublicRes. Direct
MultiMedias, CompositeGraphicUnits and DrawParams container presence each gives
one WARN, including empty containers. Nested containers and other resource
kinds do not count. The pinned Java PageRes branch is TODO; this adapter does
not invent that check. An absent fixed file is ignored; a present malformed file
fails explicitly instead of reproducing Java's swallowed loading exception.

IMAGE_RESOURCE_REG gathers raw lexical ImageObject ResourceID values anywhere
inside each physical default-page XML, counting distinct logical page entries.
Repeated references on one page count once; two logical aliases of one physical
part count twice. Common resource declarations normalize positive uint IDs;
page references deliberately do not. Thus declared01/ref1 matches, ref01 does
not. Public resources load before document resources and later declarations
win, including Audio/Video overrides. The pinned heuristic warns whenever a
known common Image is used on two pages: it also warns for a resource already
in DocumentRes. The report explicitly describes a recommendation, not proof
of wrong placement. No image payload is opened by either new selected rule.
PageRes, templates and Composite resource contents are not expanded; this is
not visibility, complete image usage, appearance, XSD or resource validity.

Safety differences remain explicit: canonical2016 XML only; no DTD/entities,
URI/path traversal or certificate/key-named metadata access. Duplicate logical
page IDs, missing page paths, invalid resource IDs, same-file duplicate IDs and
unknown referenced media types fail. ResourceID strings longer than64 characters
refuse. Physical XML is cached and charged once for parts/bytes/nodes/depth;
each logical page's distinct references is separately charged so aliases cannot
bypass aggregate budgets. Source ZIP bytes remain unchanged.

Pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3 is MIT. The exact Java
rule paths are `ofdrw-archive/src/main/java/org/ofdrw/archive/check/rule/` plus
ResourcePlacementRule.java and ImageResourceRegRule.java. Source comparison
also includes ResourceManage and DocDir; SHA evidence is retained in this
checkpoint. The new predicates were independently implemented in Python from
those sources; this increment does not claim execution of Java's checker.
No new runtime dependency, font or third-party asset was introduced.

The small archive-shared-images sample reuses the licensed Chinese four-page
reference-digests source and adds a self-generated2x2 PNG. Independent pypdf
checks actual Do/Form operations and composed matrices, rather than assuming
that every XObject in a shared Resources dictionary is painted on every page.
Decoded image bytes, paint count/positions, complete Chinese text, native
quadrant colors and page reorder/repetition survive. Both shared resources in
the input already use DocumentRes, illustrating the pinned heuristic's limit.
Declared OFD-A export still refuses. Metadata failures and nonzero CLI refusals
remain required outcomes, not crashes or silently successful output.

Old97–100 reports retain their original8/11/13/14 rule-row bytes. Their probes
select the legacy14-rule scope explicitly and separately check current16-row
shape; current full-default behavior belongs to the new probe. The initial
101 probe failure (resource enumeration versus actual painting), and a second
failure (package-root absolute path in independent XML resolution), are retained
as failed draft evidence; neither changed production output or old tolerances.
The corrected probe also supplies the explicit image CTM required for its
intended16x10mm fixture instead of treating Boundary as implicit scaling.

Formal acceptance uses a new verified source/evidence restore, standalone and
clean-directory publication checks, all affected archive probes, independent
review, resource/exception regressions, and original27 publication bytes across
three clean builds of the same commit with SDK10.0.403/Linux. Unchanged historical
independent controls are inherited with source/hash evidence, not claimed rerun.
All SDK callers use env42, the existing Home and disabled certificate generation;
SDK scratch stays on the persistent owned workspace to retain the unchanged
conservative temporary-volume reproducibility admission gate. Recovery stays
serial with128MiB reserved, shared immutable history and bounded native cohorts;
only proven closed reconstructible workspaces are retired.

Old TIFF/GIF/Splash and other visual failures keep original thresholds. Full
migration, general editing/conversion, complex shaping and cryptographic signing
remain unfinished; Windows/macOS/GUI/PDFUA/broad interoperability are unverified.
14 modules remain0 Complete/9 Partial/5 Pending;570 Java main-source mappings
are194 Partial/376 Pending/0 Complete. These are not feature counts or a
completion percentage.
