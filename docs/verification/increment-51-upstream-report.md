# Increment 51 ordered cell block composition: upstream evidence

Pinned MIT upstream: `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. This evidence supports a bounded .NET table-cell composition adapter; it does not establish an upstream mixed-cell or table API. Exact source SHA256 values are recorded in `increment-51-upstream-source-manifest.json`.

## Correct source contract

`element/DivContainer.java` is an empty marker interface. Its comment says implementing Div elements do not draw Div properties and are logical elements. It exposes no child collection, add operation, nesting or layout contract. `Div.java` likewise has no child composition API. Neither supports attributing a new ordered cell list to “DivContainer children.” No upstream Table or merged-cell API has been identified.

The real ordered sequence is `StreamCollect.java`: a `LinkedList<Div>` at line 29; `add` at 56–60 appends nonnull elements; `analyze` at 93–109 passes that list through `SegmentationEngine` and `StreamingLayoutAnalyzer`. `OFDDoc` and `VirtualPage` also have ordered element collections. `SegmentationEngine.java` copies the input into a LinkedList and pops from the front; it preserves order through segment creation while skipping absolute elements and handling BR. These are page-stream semantics, not cell children.

`Div.java` defaults to zero margin/padding/border, Clear.both and AFloat.left. `setDisplay(block)` maps to Clear.both; `inlineBlock` maps to Clear.none (831–854). `isBlockElement` (205–218) treats Clear.both and opposing float/clear as exclusive except absolute positioning. `Segment.tryAdd` measures at segment width, rejects overflow, and makes a block exclusive. `StreamingLayoutAnalyzer.elementPositioning` (159–204) assigns center or left/right float coordinates, then assigns y and appends to the page. Consequently default static elements stack vertically, but arbitrary floats/display cannot be treated as unconditional vertical stacking.

`Div.doPrepare` includes margin, border and padding in its returned dimensions; it can shrink an oversized declared width without aspect-ratio preservation. `Img` declares integrity true and accepts explicit width/height/path without parsing intrinsic dimensions. `ImgRender` emits one ImageObject with dimensions/CTM and offsets by margin+border+padding. `Paragraph` holds ordered Span values, not images; its prepare routine measures runs at the bounded line width, sums line heights and adds 0.0001mm to its measured height. Paragraph margins/padding/borders and text decorations are separate existing contracts.

`CellContentDrawer.draw` explicitly chooses `if (img != null) drawImg(ctx); else drawText(ctx)`. Setting text after an image does not clear that image. Text/image coexistence is therefore not mixed rendering. Existing cell selection, image priority and refusal of ambiguous legacy adapter inputs must remain unchanged.

## Executed original Java controls

`artifacts/local-increment-51/research/BlockStreamOriginalReference.java` runs actual original classes from the retained increment 47 research classpath and existing audited dependencies. No downloads, new dependencies, stubs or source edits. `increment-51-upstream-block-stream-evidence.json` records command, adapter hash, complete stdout/stderr and exit 0.

Twenty-three assertions pass: default block/both/left; ordered append with ignored null; three default segments; one page; page object order; y positions 0,4,10 for heights 4,6,8; inline elements sharing a segment and y=0 with next x=20; right-floated block x=88 in width 100; margin+padding dimensions width40/height20; marker method count zero. Actual Paragraph→Img→Paragraph objects preserve order, with first paragraph measured height 5.0001mm, image y=5.0001mm and following paragraph y=12.0001mm for the explicit 12×7mm image. The paragraph uses the retained owned CJK font with a controlled original Font ASCII widthmap, so this is a layout calculation control rather than font-metric parity. Existing SLF4J no-binding warning is retained. These controls establish original object/geometry behavior, not renderer or glyph-ink parity.

## Bounded adaptation boundary

An exclusive ordered cell Content sequence can adapt the default static block subset: text/rich paragraphs and explicit PNG/JPEG images measured at the cell inner width and stacked in declared order. Its row height is the complete contained stack plus cell padding; image/text resource and emission order should remain observable. Reuse existing rich-span, underline, style, resource and strict-fit behavior. Treat whole-row pagination and repeated headers as existing table adapter behavior.

This is a new .NET cell adapter over upstream page-stream block concepts. It is not StreamCollect API parity, DivContainer composition, CellContentDrawer mixed support, inline images, arbitrary floats, nested containers/tables, rowspan/colspan, row splitting, or automatic intrinsic/aspect-ratio image behavior. Any paragraph spacing, image alignment, fit refusal and stroke-aware height rules must be stated as adapter decisions and tested against the actual implementation.

No mapping is promoted merely because a class was inspected or executed. Baseline remains 14 modules (7 Partial, 7 Pending, 0 Complete) and 570 Java main mappings (129 Partial, 441 Pending, 0 Complete). StreamCollect/DivContainer/Segment/SegmentationEngine mappings remain Pending unless separately justified by implemented reviewed parity. Existing Partial paragraph/image/layout bindings can document this bounded adapter without claiming full upstream behavior. Increment 43/44 pixel references and increment 50 Splash missing-blank-underline visual gate remain separate and unchanged.

## Final implemented API and delivered-form verification

The implemented `CellContent.cs` exposes `FlowCellBlock(Text, Spans, Image, Style, After)`. Exactly one content kind is required. `FlowTableCell.Content` is exclusive with legacy Text/Image/Spans and accepts 1..64 blocks. `Style` replaces the entire resolved cell text style; nullable span fields inherit the resolved block style. Images require explicit positive dimensions and reject inner-width overflow without scaling. `After` is finite 0..100mm, including the final block. Cell vertical alignment applies to the complete measured stack. The init-only aggregate `FlowLimits.MaxCellContentBlocks` defaults to 20000; shared text/span/image/resource and repeated-emission budgets remain enforced through staged snapshots. `FlowLine.ContentIndex` is nullable/nonpositional and omitted from legacy JSON; SourceStart is normalized UTF16 local to the content block.

`FiftyFirstTests.cs` provides named Order, Styles, Sources, Atomic, Reject, Budgets and Fixtures evidence. No new upstream API equivalence is claimed by those tests. Six existing Partial mappings (Paragraph, Span, Img, StreamingLayoutAnalyzer, ParagraphRender and CellContentDrawer) now document these adapter boundaries and reference current evidence. StreamCollect, Div, DivContainer, layout Segment, SegmentationEngine and ImgRender remain Pending. Generated inventory confirms 570 mappings: 129 Partial, 441 Pending, 0 Complete; 14 modules: 7 Partial, 7 Pending, 0 Complete.

Actual original OFDReader opened all four current workflow-attempt01 forms with exit 0. Independent Python ZIP/XML parsing matched every complete TextObject, PathObject and ImageObject in serialized order, including coordinates, path data, colors/alpha, fonts and TextCode content. All embedded font names/lengths/SHA256 and image format/payload/decoded dimensions matched. See `increment-51-original-java-current-form-read.json`.

| Form | Pages | Fonts | TextObjects | PathObjects | ImageObjects | Image resources |
|---|---:|---:|---:|---:|---:|---:|
| source.ofd | 3 | 2 | 63 | 69 | 22 | 2 |
| narrow.ofd | 4 | 2 | 84 | 76 | 24 | 2 |
| edited.ofd | 4 | 2 | 86 | 94 | 30 | 2 |
| merged.ofd | 7 | 4 | 147 | 145 | 46 | 4 |

These reads prove original package/model/resource interoperability. They do not establish Java raster, text ink, fontmetric or PDF visual parity. Original reader commands reuse retained audited dependencies without downloads. The only original Java stderr is the existing optional SLF4J no-binding warning. Old precision/visual failures and increment50 blank-underline Splash failure remain unchanged.
