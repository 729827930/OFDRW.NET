# Region extraction source comparison

Pinned upstream: cfff87a210109080fbdf2bdf4025da5c3a70d3a3. Source hashes: upstream-source-sha256.txt. Original source remains MIT; the local owned Java adapter invokes retained audited original classes and does not copy implementation. No packages downloaded or dependencies introduced.

The existing audited classpath was reused from increment-42/java-package-read/attempt-01.json. `java-region-attempt-01.json` records command, classpath, adapter hash, exit code and stdout/stderr. Seven original filter controls passed on the first attempt: half-open edges, g repetition plus last-value padding, absent delta zero, CTM before Boundary translation, negative DeltaX, DeltaY, and omitted origin default zero. FILTER_LOCATION confirms original RegionTextExtractorFilter loaded from retained increment-12 classes. These are filter/model checks, not an original full-package extractor or render comparison.

## Adopted .NET contract

`GetPageTextInRegion(pageNumber, Box, documentIndex=0, includeTemplatesAndComposites=false, TextRegionLimits?)` returns immutable TextRegionHit per selected TextCode with source path, object ID, code index, template/source-instance metadata, selected text, whole Unicode scalar baseline positions and original UTF-16 offsets. Default traversal includes direct page and transparent PageBlock text, matching ContentExtractor's scope; optional traversal uses existing GetRenderableSequence with annotations excluded and retains occurrence metadata.

This queries source baselines, including hidden/clipped text; it does not promise visible ink, glyph bounds, OCR or reconstructed visual reading order. Local CTM applies before Boundary translation; ancestor occurrence frames must apply in their existing native order. Region edges are left/top inclusive, right/bottom exclusive. DeltaX/DeltaY support g, last-value padding and absent zero. Per-query and reader-aggregate limits reserve visited snapshots/objects/codes/scalars/work/output. Invalid or over-budget data fails explicitly.

## Deliberate differences / parity limits

- Both X and Y must be explicit for every TextCode initially. Upstream RegionTextExtractorFilter defaults omitted values to zero; OFD TextCode and the native renderer can instead inherit anchors. The port must reject unsupported omitted anchors rather than claim agreement.
- Upstream DeltaTool parses deltas as Float, then accumulates into double; .NET uses bounded finite doubles. Near rectangle edges results may differ from upstream float rounding. No decimal lexical precision or strict floating-point parity claim is made.
- Java loops UTF-16 char units and indexes deltas by content.length(); .NET uses Unicode Rune/scalar positions while reporting UTF-16 offsets. Supplementary characters remain whole; positions after them can deliberately differ from upstream's split-surrogate iteration. BMP explicit-anchor controls are the comparison floor.
- Upstream filtering drops whitespace-only selected strings through ContentExtractor's trim check. Literal source extraction should preserve selected whitespace and document this adaptation.
- Upstream Rectangle has integer rectangle coordinates; .NET Box supports bounded finite doubles. Only integer rectangle fixtures are directly comparable to that Java API.
- CGTransform and unsupported ReadDirection/CharDirection must fail explicitly. Filter origin selection must not imply glyph-transform/shaping correctness. Optional templates/composites are an existing .NET traversal extension, not ContentExtractor parity.

Full class, module, text layout, renderer and API parity remain pending. The accompanying independent-gap-dependency-review.md covers all 14 actual modules and declared dependency families; no Complete status is warranted.

## Fresh pinned source binding and real package check

The four original pinned files (ContentExtractor, ExtractorFilter, RegionTextExtractorFilter, DeltaTool) were compiled without edits into `artifacts/local-increment-45/java-reference/classes` using the existing audited classpath. Compilation and all seven controls passed. FILTER_LOCATION and EXTRACTOR_LOCATION both identify this new increment-45 directory, taking precedence over the preserved earlier cached-class control. The published `publish-final/assets/region-form.ofd` was read by fresh original ContentExtractor: region Rectangle(5,20,70,10) returns [ABC123] on each of two pages; unfiltered body returns [中文测试, ABC123] on each page, excluding template/vector text. No rendering claim follows. SLF4J reported its existing missing optional logger binding and continued with its documented no-op logger. Commands, source/adapter/asset hashes and outputs are recorded in increment-45-upstream-region-evidence.json.

Actual .NET names are TextRegionLimits/TextRegionUsage/TextRegionHit/TextRegionCharacter. No PageNumber field is returned: page/document scope belongs to the query; each hit retains source path, source instance, object ID, zero-based code index and template/composite provenance. Hidden/clipped source text remains selectable. Supported optional instance expansion uses existing renderable sequence and excludes annotations. The source-shape allowlist rejects CGTransform/ReadDirection/CharDirection. Explicit X/Y is required for nonempty codes. Query/reader counters charge work and selected scalars on failed calls; callers do not receive partial results. Output reservation is query-local with reader selected-scalar limits.
