# Increment47 original Cell source controls

Pinned cfff87a210109080fbdf2bdf4025da5c3a70d3a3, baseline5dc1a51. This report describes the selected bounded .NET adaptation and original-source evidence.

## Actual original Java, no stubs

The existing increment45 audited Java classpath was reused without any jar/font download. Initial compile-layout-original-attempt01.json failed because original org.ofdrw.font classes were absent from retained compiled classes. compile-layout-font-original-attempt02.json adds the original pinned font sources to the original pinned layout sources, compiles all successfully; one existing DrawContext varargs warning and Div unchecked note remain. No source edits, substitutes or dependency additions.

CellOriginalReference.java uses original OFDReader on retained licensed anchor-form.ofd, original ResManager, original DrawContext and original CellContentDrawer. It provides the owned LayoutFont/OfdrwLayoutCJK-Regular.otf via original setFont; generated resources live in the reader's temporary extraction, not a source-package write. DRAWER_LOCATION and CONTEXT_LOCATION identify fresh increment47 research/classes. No canvas rasterization or backend troubleshooting.

increment-47-upstream-cell-evidence.json (originalCellControls) passes11 original behavior controls:

|Case|Original emitted local origins (fontSize4,lineSpace1)|
|---|---|
|top,2CJKlines,height30|Y4,9|
|center,2CJKlines,height30|Y14,19|
|bottom,2CJKlines,height30|Y24,29|
|null vertical alignment|Y24,29 (falls through to bottom)|
|empty value|null/no text objects|
|null value|null/no text objects|
|width8.01,CJK中文测试|2lines中文 and测试,Y4,9|
|height4,overflow,bottom|Y-2,3; does not reject overflow|
|horizontal center,width20|X6 for bothCJK2-character lines|
|horizontal right,width20|X12 for bothCJK2-character lines|
|trailing newline,中文\\n|1line,Y16.5; trailing blank line omitted|

The first successful original-cell-controls-attempt01.json used overflow height6 yieldingY0,5; final strengthens this to negative-origin overflow. All outputs/failures retained. Original SLF4J missing optional binding and Fontconfig no-writable-cache warnings remain in stderr; controls exit0. No cache/environment workaround was applied. These controls prove source coordinate/content emission, not renderer/PDF pixel parity.

## Source contract and selected adaptation

CellContentDrawer.java53 defaultsVerticalAlign.center;365-376 computes contentHeight=(fontSize+lineSpace)*lineCount, then baseline top=fontSize,center=(height-contentHeight)/2+fontSize,bottom=height-contentHeight+fontSize. Null behavesbottom due to unguarded else;623-625 stores null. Cell.java223-234 forwards vertical get/set. TextAlign(canvas) has start/end/left/right/center; CellContentDrawer381-390 uses left/start/null->0,center->halfspare,otherwise right. Upstream paragraph TextAlign has ONLYleft/right/center and ParagraphRender84-94 does no justification. No upstream general Table class exists.

Selected root implementation is a bounded typed FlowTableCell/AddStyledTable extension integrating original Cell-like style and alignment into existing .NET automatic unsplit table rows/header pagination. It supports per-cell explicit font/size, line-spacing, horizontal alignment/color, top/center/bottom and whole-cell MinimumHeight. New cell defaultCenter matches original drawer; legacy AddTable remainsTop/byte-compatible. MinimumHeight is an original auto-table feature using actual Canvas height as conceptual source, not a claim that original Cell has this named API.

Differences must remain explicit: .NET measured outline/font-metric line boxes replace original fontSize-only baselines/contentHeight; .NET uses scalar-aware safe wrapping and validates null/enum/spacing/fit/budgets; original nullVertical->bottom and negative overflow are NOT imported. Original .NET empty line/trailing newline conventions remain .NET semantics. No justification, row splitting, fixed-height clipping, cell images, rich-cell spans, bold/italic/fallback or general Java Cell/Canvas parity.

## Inventory mapping

Baseline14modules570mainJavafiles125Partial445Pending0Complete. The implemented typed cell style/alignment API warrants four selected Partial bindings: Cell.java,CellContentDrawer.java,canvas/TextAlign.java,VerticalAlign.java. Regenerated totals129Partial441Pending0Complete. These are bounded behavioral adaptations; general Canvas mutable APIs, image cells, rich text, decoration/bold/italic, clipping, fixed height, span/row splitting and complete table/module parity remain pending. Existing automatic table pagination is an original .NET extension; no upstream Table class is invented. MinimumHeight is a new .NET whole-cell minimum, not an upstream named API. No module becomes Complete. No new font/package/dependency; all14module statuses and upstream production declarations remain unchanged.

Eight runtime test cases are declared in FortySeventhTests.cs: Vertical,Styles,Legacy,Pagination,Empty,Atomic,Bounds,Fixtures. This upstream evidence does not claim their execution or future CLI acceptance; delivery checks record that separately. The retained Java adapter is in docs/verification/increment-47-java-reference and hashes are in increment-47-upstream-source-manifest.json. Compile failures/warnings are preserved in the evidence JSON; original successful earlier overflow-height6 control remains in ignored research.

No denied action, quota failure, pending approval or uncertain mutation occurred. Previous increment43/44pixel and46anchor evidence remains unchanged.

## Original Java reads of the delivered styled forms

[Current-form read evidence](increment-47-original-java-current-form-read.json) records the existing audited original OFDReader opening the actual new CLI workflow outputs: source.ofd3pages/2fonts/41textobjects, narrow.ofd4/2/80, edited.ofd4/2/56 and merged.ofd7/4/121. Original typed text objects have positive Size, Boundary and resolved Font references. Every complete text-object XML model matches independent source ZIP/XML in serialized object order, including text, font, size, Boundary, colors/alpha, CTM and TextCode positioning. Input hashes and ordered-text hashes are retained. The thin CurrentFormRead.java adapter is retained alongside the cell adapter; the full read output and independent Python source checker remain in preserved ignored research. This proves original-reader package/model interoperability only, with no raster, glyph-ink or PDF rendering claim. All four reads exit0; no new dependency, font or download was used.
