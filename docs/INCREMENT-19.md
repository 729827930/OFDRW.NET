# Increment19: annotated page editing, merge and aggregate resource budgets

Continues4cd45b9 in the same independent pure .NET/MIT project at upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3. This closes the actual multi-source merge → reopen → basic page edit → OFD/PDF chain for the existing filled rectangle Path annotation subset. No generic appearance, interactive PDF or signature support is added.

## Page copying and upstream semantics

Pinned `ofdrw-tool/.../merge/PageEntry.java`37 defaults copyAnnotations=true. `OFDMerger.pageAnnotationMigrate`430–490 clones PageAnnot, assigns the copied page ID, and calls domMigrate for resources/all ID attributes. It preserves ReadOnly/date/visibility metadata during page copying. Java's missing-resource→0 and swallowed annotation file/parse failures are deliberately not copied. Pinned deletion is `OFDPageDeleter`, not a separate EditOFD class: its zero-based deletion changes the page tree and can leave orphan annotations/resources. The managed validated rebuild is stricter and remains1-based.

`OfdMerger` now validates supported annotations on **all pages of each participating selected source document**, including pages not selected for output. It does not inspect the annotation graph of an entirely unselected DocBody; declared signatures anywhere in a participating reader still reject. Unknown annotation types/shapes/flags, malformed/missing/aliased files and colliding IDs continue to fail before an output is written.

Every selected/repeated/duplicated page receives fresh output page, annotation and child graphic IDs. Annotation index PageID points to that new page, per-page order is retained, and annotations remain in separate index/PageAnnot files. They are displayed after body/template content and are never silently flattened into body XML. Metadata, effective color/alpha, world Boundary, Visible/ReadOnly and original annotation LastModDate are copied. ReadOnly is an annotation-content edit policy; copying or deleting the whole page preserves or removes its annotation with the page, consistently with upstream. Source reader snapshots/bytes remain untouched.

Annotation resource references always use the source **document** catalog and source DefaultCS. Missing explicit CS is bound before rebinding, independently of same-ID page overrides; output has explicit globally rebound color references and no single source DefaultCS. Body/page/template resources retain their own scopes, globally unique output IDs and original binary bytes; identical binaries deduplicate by SHA256. Fonts/Unicode, images, templates and body drawing order retain the earlier strict merge contract. This is not font fallback, shaping or a new codec.

`OfdEditor` now carries supported rectangle annotations through remove/move/reorder/duplicate/insert/contained crop and selected metadata edits. Cropping changes Physical/Application/content/bleed viewports; it does **not** edit/clamp the appearance Boundary or delete fully outside annotations. Annotation dates/remarks/flags remain original; document ModDate follows the fixed editor date. Deleting/hiding/cropping is not redaction and unused resources can remain. At most1000outputpages with annotations are supported, even if a caller raises MaxPages beyond that reader graph limit. Aggregate copied annotation count/per-page/UTF16 metadata/XML/part/byte budgets apply to instances, not just unique source records.

Rotation, overlay, object affine/appearance and text composition on **any declared annotated document**, including empty annotation indexes, remain explicit Unsupported. A mixed editor plan with an unannotated composed page plus an inserted annotated page also rejects at Build. A second guard prevents any IsAnnotation scene from entering the body flattening path. Arbitrary Path/Stroke, annotation text/image appearances, extra flags/Parameters and full Java mixing/annotation APIs remain pending. Copying already positioned supported text XML adds no complex shaping; content replacement and rendering keep their existing supported-script/glyph restrictions.

## Aggregate resource accounting

`OfdReader.Open(..., resourceLimits: new ResourceLimits(...))` shares one budget over all documents, page/template scopes and strict definition queries owned by that reader. `ResourceUsage` exposes the charged snapshot. Defaults:

| Counter | Limit |
| --- | --- |
| materialized catalogs |2048|
| resource path normalization visits / total UTF16 work |10000 /1Mi|
| unique parsed resource XML parts / raw row candidates |10000 /100000|
| actual definition traversals |1000000|
| materialized effective index entries |200000|
| resource parse / strict definition XML nodes |1000000|

Finite upper bounds also apply to custom limits. Definition visits include raw ID capture, strict numeric decoding/unions/copies, descriptor indexing, raw alias traversal and effective-scope enumeration; they are work counters, not a unique resource count. Reference costs are charged **before** BaseLoc/DataFile normalization, and count repeated path occurrences even when parsed parts are cached. Failed attempts can consume work budget or warm bounded caches; they do not mutate source document semantics or write partial output. Reopen a reader for an independent work lifetime.

Each physical resource part parses once. Identical ordered canonical page-resource sequences share a catalog only within the same document basis. Order/duplicates are significant for last-wins shadowing. The NUL-delimited key is unambiguous because PackagePath rejects all controls before the key is constructed. Resources returns one stable immutable cached effective collection and charges its full materialized entry count. Unique parsed definitions alone cannot hide thousands of expanded scopes.

Annotation alias checks traverse raw resource roles once rather than constructing every page/template catalog. Shadowed/overridden binary references are included. Known XML roles, not filename suffixes, determine parsing; an image named.xml remains binary. Definition parts/lexical IDs are cached physically, with shared parse/node/traversal accounting before arrays/sets expand. General resource snapshots keep opaque extension IDs lexical; only an explicitly requested strict OFD ID graph interprets them numerically. Source namespace/default/color rules are unchanged.

The independent small5ColorSpace/MaxDefinitionVisits1 fixture initially succeeded with DefinitionVisits0. That actual P2 proof remains; the fixed reader rejects and charges raw graph work. It does not rely on an OOM test. Shared48page scopes, repeated paths, reversed precedence, parsed/effective/catalog/node/path caps, shadowed binary aliases and opaque basic compatibility have separate controls.

## Actual usability evidence and remaining failures

Debian13 linux-x64 / SDK10.0.403/runtime10.0.14:261/261 main and independent suites,23fresh published checks and62actual annotated-page commands pass. Two real owned CJK/OTF/template/image sources deliberately share IDs/filenames but differ in pixels, with document RGB versus same-ID page GRAY16 shadows. Two independent reader inputs and one relocated two-DocBody input produce byte-identical merged OFD. A real four-page merged package is reopened, then duplicate/insert/move/remove/reorder/crop operations produce a new four-page package and PDF. Repeating the flow is deterministic.

Independent ZIP/XML validates globally unique IDs, MaxUnitID, new page association, exact metadata/world boundaries and document RGB references. Original font/image hashes and searchable Unicode sequence are retained. All24native/Cairo/Splash copied-page or cropped-source viewport pixel buffers match the original source controls **byte-for-byte**. This includes a partly clipped ReadOnly rectangle and image, rather than replacing the appearance with a cropped shape. Original Java AnnotationRead opens both actual four-page results and verifies6records with original dates. Invalid unselected-page annotations, signed inputs, composition attempts and protected files fail without partial output.

The unmodified pinned Java CanvasImageMaker actually renders all12source/merged/edited pages using the audited embedded CJK font with no fallback. Its4merged and3non-cropped edited page buffers exactly match its own source controls. Its cropped/nonzero-origin viewport comparison remains **passed:false**, the same original AWT PhysicalBox-origin behavior diagnosed in increment18. A source-control equality that shares this original bug is not absolute visual conformance. The original wide-rich Splash1×.943089<.95 and nativeTTF3pixels/max13 failures remain false; coordinates, references and thresholds were not changed. Old multi-code32/single33/edit78/composition69/objects38/appearance33 regressions pass; rich functional checks pass while its visual report staysfalse.

Independent source/runtime review additionally passes23API assertions,11typed refusals,18publishedCLI commands and1200analytic source-over pixels within1channel across native/Cairo/Splash. Full platform/GUI/PDFUA, complex shaping/full fonts/ICC/other annotations/signing and all-module parity remain unverified. Runtime stays BCL-only; Java and independent tools remain test-only, with no new test dependency downloaded. [Small reproducible samples](../samples/documents/annotated-pages/README.md) and previous fixed sample links remain separate.
