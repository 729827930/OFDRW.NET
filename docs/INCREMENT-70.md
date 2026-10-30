# Increment70: measured page headers, footers and current page numbers

Automatic flow can now repeat bounded single-line text in the existing top and
bottom margins. `FlowDocument.SetHeaderFooter` accepts immutable `FlowPageText`
options after fonts are registered. `layout-table` accepts optional `header` and
`footer` JSON objects. This implements the common header/footer use of upstream
`onPage`; arbitrary `VirtualPage` callbacks and the whole Java layout API remain
unported. There is no total-page macro, image band, wrapping, automatic shrinking,
or automatic renumbering after edit/merge.

## Fixed upstream and contract

The fixed upstream is cfff87a210109080fbdf2bdf4025da5c3a70d3a3. `OFDDoc.onPage`
registers `VPageHandler`; `VPageParseEngine.process` assigns the number to an
ordinary newly generated page before invoking that handler and serializing page
content. Its `AdditionVPage` edit branch is different and is not claimed to
renumber every existing page. `VPageHandlerTest` explicitly adds a background
footer using the assigned number. Exact Git-object hashes/paths are retained in
the local source-evidence receipt; no mutable upstream worktree or dependency was
changed. Existing MIT copyright and separate source/font notices remain intact.

Each band uses its explicitly registered font and size in millimetres, the
existing left/right body margins, left/center/right alignment and vertical
centering within the corresponding top/bottom margin. `Padding` reserves equal
clearance on both sides vertically; it does not enlarge or move the body. Actual
glyph control bounds, advances, overhang, font ascent/descent and line gap are
measured through the existing unshaped text engine. A band that cannot fit one
line or its margin refuses instead of truncating, clipping, shrinking or silently
changing body pagination. Explicit color/alpha follows existing solid text style.

Text accepts only `{page}`, `{{` and `}}`, using invariant ASCII decimal numbers
starting at1. Unknown tokens such as `{pages}`, formatting expressions, unmatched
braces, controls/newlines and excessive input refuse. Missing glyphs and complex
scripts refuse without viewer/system-font substitution. Fonts remain caller
supplied, embedded and subject to their actual embedding rights. The licensed
test subset includes the sample's `中文表单` and `页` characters; it deliberately
does not contain every Chinese character.

Configuration replacement validates both options before changing either. Body
`FlowResult.Lines`, its original three-argument constructor/deconstruction and
JSON when bands are absent remain unchanged. Optional read-only `PageTexts`
provides a separate trace. Bands paint in header, footer, body order within the
existing page layer. This is equivalent for the nonoverlapping margin subset,
not a general layer/ZOrder callback API. Raw source/PDF text follows that drawing
order; independent ordinary PDF search and physical positions are also checked.

Repeated bands share emitted-line, text-object, glyph, scalar, outline, work and
decoration budgets with body content. Every current page is measured afresh,
including digit-width transitions. All generation completes before opening the
new output package. CLI JSON schema/type errors are checked during parsing;
semantic band validation follows explicitly supplied font loading, and actual
fit/missing-glyph validation occurs during layout. It is not claimed that every
bad semantic input is refused before opening the caller's font file.

Generated bands become ordinary fixed OFD text. Editing, rotation, copying,
cropping and merging preserve/transform those objects and literal numbers. A
duplicate of page1 still says `页 1`; no live field is falsely renumbered. Cropping
or deleting objects/pages is not redaction. Signed input remains refused.

## Real validation and limits

Seven meaningful regression groups were added to the unchanged685tests:692total.
They cover old ABI/JSON/package identity when disabled or cleared, unchanged body
traces, actual100-page numbering including9/10/99/100under `fa-IR`, braces,
atomic rejection, real metric overflow, missing glyphs/scripts, shared budgets,
repeatability and read-only traces. Initial missing namespace/test projection
compile errors were corrected; the successful build has zero warnings/errors.

Independent consumer checks passed45/45.24trace/XML/advance controls matched a
separate FontTools oracle with maximum difference0mm. That oracle reads licensed
font `hhea`/`hmtx` and uses independent ControlBoundsPen/BoundsPen, not emitted
.NET positions.60pure geometry controls were separately exercised.

The actual published CLI generated an11-page Chinese table containing41rows and
repeated table headers; a narrower page automatically produced21pages. Body XML
and area match generation without bands, ignoring only newly allocated IDs.
Independent FontTools-positioned bands inserted into a body-only control OFD
give zero-difference48native page pairs and22Cairo/Splash page pairs across
source, narrower, duplicated/rotated12-page and merged23-page documents. All
page text/Unicode, PDF document metadata and ordinary footer searches are checked
independently.176calls include17expected refusals. This is same-renderer control
agreement, not a claim that all renderers or every historical visual gate agree.

The small [public sample](../samples/documents/page-text/README.md) provides actual
3/4/7-page OFD/PDF files, a PNG and nine reproducible commands/raw hashes without
personal data or a duplicate standalone font. Font OFL/provenance is linked.

Fresh source/evidence recovery, independent review, historical runtime replay and
27raw publication files matching two clean same-commit/SDK10.0.403/Linux builds
remain separate final delivery requirements; draft success does not establish
them. Original43/44precision,2400pagination and prior samples remain required.
The20original Java GIF failures and80causal controls remain unchanged and scoped
to the measured Debian21.0.12.1reader. Old50still exits1for3Splash misses; old62
remains83passing controls plus4superseded Unsupported assertions false.

Windows/macOS/GUI/PDF-UA, arbitrary callbacks, general shaping, complete layout,
editing, action/annotation and signature parity remain unverified or unsupported.
The14modules remain0Complete/7Partial/7Pending. One source behavior mapping,
`VPageHandler`, moves Pending→Partial for this bounded use case:570main Java
source-file mappings become0Complete/138Partial/432Pending. No module or class
is declared Complete, and those counts are not a completion percentage.
