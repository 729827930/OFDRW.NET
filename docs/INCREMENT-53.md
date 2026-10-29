# Increment 53: bounded vertical cell span geometry

Pinned MIT Java upstream: `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. `FlowTableCell.RowSpan` is a .NET table adapter over explicit rectangular geometry. The pinned `ofdrw-layout` source has no Table, rowSpan or colSpan implementation; this work does not claim Java table parity.

The adapter accepts RowSpan1..16 (default1) alongside ColumnSpan. Origins occupy the first unoccupied logical column. Rectangles cover the logical grid exactly, without placeholders or holes; an empty physical row is valid only when previous rectangles cover every slot. Repeated row0 headers require unit RowSpan. `FlowLine.Row`/`Column` identify each origin. Padding is deducted once from the full rectangle, and plain, rich, image and ordered Content use whole-cell vertical alignment.

Single-row minimum heights are resolved first, with row floors max(0.2mm, twice padding). A spanning cell's content/minimum-height deficit is added to its final covered row. Connected row groups stay on one page; header plus the first group must fit on a fresh page. There is no row-group splitting. Internal borders are omitted only where the same rectangle covers both sides; all existing source/emission budgets remain applicable. Final test and delivered-form receipts are recorded separately when available.

## Original source and executed controls

`Cell` extends `Canvas`, accepts explicit width/height and delegates alignment to `CellContentDrawer`. `VerticalAlign` has top, center and bottom. `Canvas.doPrepare` retains explicit width and height, adding box spacing once. `CellContentDrawer.drawImg` uses y=0, (height-imageHeight)/2 or height-imageHeight, and preserves positive explicit image dimensions. Its text branch first wraps at the canvas width, then aligns the entire multiline content: with font size4mm, line spacing1mm and two lines, first baseline y is4, height/2-1 or height-6; the second baseline adds5mm. Image/text branching, natural image fallback and upstream font metrics are not broadened by the adapter.

`TallCellOriginalReference.java` executes actual retained pinned original classes through the audited prior classpath, with the owned font and image. All54 assertions pass, exit0: explicit Canvas20×40 survives width limit10; padding adds6mm horizontally and4mm vertically once; Cell and drawer share the same rectangle; image8×6 positions at height20 are0/7/14 and height40 are0/17/34; two-line text baselines are4,9 /9,14 /14,19 and4,9 /19,24 /34,39. Original XML is retained base64 in `verification/increment-53-upstream-tall-cell-evidence.json`; reproducible Java source is in `verification/increment-53-java-reference/`.

The first compile attempt omitted the original ResManager import and is retained in ignored research. The corrected original-type import passes. Final stderr contains the optional SLF4J no-binding warning and Fontconfig no-writable-cache warnings. This executor invoked no .NET SDK, made no network call, changed no CLI home and performed no certificate action.

## Coverage boundary

Only the six existing Partial layout bindings may gain bounded adapter notes: Paragraph, Span, Img, StreamingLayoutAnalyzer, ParagraphRender and CellContentDrawer. No source or module is promoted. Counts remain570 mappings (129Partial,441Pending,0Complete) and14 modules (7Partial,7Pending,0Complete). Explicit rectangle/model evidence does not establish Java raster, glyph ink, fontmetric, PDF visual or complete API parity. Increment43/44 references and the increment50 failed blank-underline Splash gate remain preserved.

## Delivered verification

The final published suite passes584 tests and23 publish checks. The successful `workflow-attempt04` executes39 steps (37 CLI expected exits and2 independent PDF backend renders); source/narrow/edited/merged have4/8/5/12 pages. Quarter-turn and merged native buffers match strictly (maximum difference0). Ordered PDF Unicode/TJ/font/image/grid checks and the16×16 physical-one-cell/four-border grid check pass. Earlier failed workflow attempts remain retained: absent licensed-font glyph rejection and harness expectations are not erased.

Original Java OFDReader opens all four actual successful forms with exit0. Every serialized TextObject/PathObject/ImageObject matches independently read ZIP XML in document page order, as do all embedded font names/lengths/SHA256 and image formats/payloads/decoded dimensions. See `verification/increment-53-original-java-current-form-read.json`.

| Form | Pages | Fonts | TextObjects | PathObjects | ImageObjects | Images |
|---|---:|---:|---:|---:|---:|---:|
|source.ofd|4|2|56|148|20|2|
|narrow.ofd|8|2|96|168|24|2|
|edited.ofd|5|2|70|185|25|2|
|merged.ofd|12|4|152|316|44|4|

The first comparison harness used ZIP entry order; with12 pages, lexicographic Page_10 precedes Page_2 and failed the merged equality assertion. The corrected comparator follows OFD.xml DocRoot and Document.xml Pages order, matching the original reader. Initial failure remains in ignored research; no package/runtime changed for this correction. This is package/model/resource evidence, not Java raster or glyph-ink parity.

Legacy increments52/51/50/49/48/47/46 replay68/56/44/38/32/24/33 steps; increment50 retains its same three blank-underline failures and expected exit1. Prior products remain byte exact. Increment43 fixed70/9480 and increment44 original8192 oracle/eight matrices/three PDFs remain exact. Existing43/44 evidence and all prior failures remain historical acceptance limits.
