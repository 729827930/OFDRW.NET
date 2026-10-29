# Increment 52: bounded horizontal cell span geometry

Baseline `69b2199090e6efb6bc4cb658364b1430d2944589`; pinned MIT Java upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. The proposed horizontal span is an explicit .NET table adapter. The pinned source supplies no Table, colspan, merged-cell grid or rowspan contract. Geometrically wider content rectangles can be supported without claiming any such Java API.

## Source contract

`CellContentDrawer` constructs a Canvas from explicit x/y/width/height. `drawText` obtains canvas width for measured wrapping and per-line left/center/right alignment. Its image path computes x as 0, (canvasWidth-imageWidth)/2, or canvasWidth-imageWidth, preserving explicit image width/height. If either image dimension is nonpositive, Java instead obtains both natural dimensions; the bounded .NET adapter continues to require positive explicit dimensions. Its draw branch still chooses image instead of text. A wider geometry must not imply mixed legacy cell rendering.

`Canvas.doPrepare` deliberately does not reset width: it returns its own width/height plus box spacing, regardless of supplied width limit. `CanvasRender` computes one DrawContext Boundary using explicit canvas width/height, offset by margin+border+padding once. There is no table column interpretation or grid-border algorithm in those classes.

`Paragraph.doPrepare` computes the available inner width by subtracting widthPlus from the supplied limit, measures ordered spans and wraps, sums measured line heights, and adds 0.0001mm. `Div.doPrepare`, inherited by Img, preserves fitting explicit dimensions but can shrink an oversized width without proportional height adjustment. `ImgRender` emits explicit image geometry/CTM with margin+border+padding origin offsets. The adapter's explicit image fit rejection is intentionally stricter.

Accordingly, calculate the spanned rectangle by summing covered column widths first, deduct table padding once, then reuse the existing plain, rich, image or ordered Content inner layout. The new column-span validation, omitted interior vertical borders, continuous row boundaries, logical-grid slot budgets and starting-column indexes are table adapter rules, not upstream parity claims.

## Executed original Java controls

`WiderCellOriginalReference.java` uses actual retained pinned original Canvas, CellContentDrawer, Paragraph, Img, OFDReader, DrawContext and ResManager classes with existing audited dependencies. It runs in source-file mode using the increment 47 classpath; no SDK, download, new dependency, stub or upstream source edit. The retained owned CJK font plus controlled original ASCII widthmap provides deterministic paragraph geometry without claiming fontmetric or ink parity.

48 original assertions pass, exit 0. Canvas width40 survives prepare limit10; horizontal padding6 is counted once. Paragraph width10 gives three lines/15.0001mm, width30 one line/5.0001mm for the same twelve ASCII glyphs. Paragraph outer limit30 with padding6 resolves inner width24 and total30. Img explicit8×6 remains8×6 under a wider30mm limit. For cell canvases20 and40, left/center/right local image x is0/6/12 and0/16/32 respectively; explicit image8×6 and vertical offset7 remain unchanged. Emitted ImageObject Boundary width matches the wider DrawContext20/40 and original XML is retained base64.

The first attempt failed compilation because wildcard imports made TextAlign ambiguous. The adapter was corrected to import the actual canvas TextAlign explicitly; both attempts remain in ignored research. Final evidence is `increment-52-upstream-wider-cell-evidence.json`. The final stderr contains only the retained optional SLF4J no-binding warning. No certificate or SDK action occurred.

## Coverage boundary

No class or module is promoted from source inspection/control execution. Baseline inventory remains 570 Java mappings (129 Partial, 441 Pending, 0 Complete), 14 modules (7 Partial, 7 Pending, 0 Complete). Existing Partial cell/paragraph/image/layout bindings can record actual bounded behavior once implemented. No vertical merges, rowspan, nested tables, row splitting or full upstream API parity is implied. Existing increment43/44 references and increment50 failed blank-underline Splash gate remain unchanged.

## Implemented API and final binding audit

`FlowTableCell.ColumnSpan` is nonpositional/init-only, defaults to1 and accepts1..16. Each physical input cell advances a logical-column cursor; a row must cover all logical columns exactly once. No placeholders or holes are accepted. The adapter sums existing base-column widths, then subtracts cell padding once for plain, rich, image and ordered Content layout. Vertical borders are emitted only at physical cell boundaries for each row; horizontal row boundaries remain continuous. `FlowLine.Column` denotes the starting logical column. Source `MaxCells` preserves the previous logical-grid reservation of rows×column-count, while actual text/span/image/content source and emitted budgets remain shared. Unsplittable rows, repeated headers, vertical alignment and existing image-fit refusal remain in force.

`FiftySecondTests` supplies named Geometry, Borders, Modes, Atomic, GridBudget, Repeats, Fixtures and Legacy evidence. Six existing Partial mappings now record this bounded behavior: Paragraph, Span, Img, StreamingLayoutAnalyzer, ParagraphRender and CellContentDrawer. No Pending mapping is promoted; Canvas/CanvasRender, Div/DivContainer, StreamCollect, Segment/SegmentationEngine and ImgRender remain Pending. Final inventory still contains570 mappings:129 Partial,441 Pending,0 Complete;14 modules:7 Partial,7 Pending,0 Complete. Exact adapter/API/source hashes and final count checks are recorded in the increment52 source manifest and final-binding audit.

## Actual delivered-form original-reader comparison

Original OFDReader opened all four actual `workflow-attempt01` forms with exit0. The independent ZIP/XML comparison matches every full TextObject, PathObject and ImageObject in serialized order, including coordinates, text, path data, references, colors/alpha and font properties. Every embedded font name/length/SHA256 and image format/payload/decoded size matches. See `increment-52-original-java-current-form-read.json`.

| Form | Pages | Fonts | TextObjects | PathObjects | ImageObjects | Image resources |
|---|---:|---:|---:|---:|---:|---:|
| source.ofd |3|2|52|59|19|2|
| narrow.ofd |4|2|80|64|20|2|
| edited.ofd |4|2|72|81|26|2|
| merged.ofd |7|4|132|123|39|4|

This establishes original package/model/resource reading, not Java raster, glyph-ink, fontmetric or PDF visual parity. All readers reuse the retained audited original Java classpath without downloads. The research executor ran no .NET SDK, changed no CLI home and performed no certificate action. Initial ambiguous TextAlign compile failure and its explicit original-type import correction remain retained; final48 controls and all four delivered reads pass. Existing increment43/44 pixel references, all history and increment50 failed blank-underline Splash gate remain unchanged.
