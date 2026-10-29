# Increment48 bounded image-cell source research

Baseline20dc04d; MIT pinned public upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3. This report records the bounded implemented image-cell adapter and original-source evidence.

## Actual pinned behavior

CellContentDrawer.drawImg241-287 handles image positioning independent of text. For a30x20canvas and explicit8x6image, horizontalleft/center/right positions0/11/22; verticaltop/center/bottom0/7/14. start/end aliases mapleft/right. Both switches dereference null (NullPointerException). Explicit positive width/height are independent, allowing distortion. Neither auto-fit nor overflow rejection exists:40x30image bottom-right emits-10,-10.

If EITHER requested dimension<=0, BOTH dimensions reset from ImageIO raster pixels via ctx.mm (245-249). DrawContext183 defaultsPPM3.78;1587-1588 returnspixel/PPM. This approximates96dpi but is NOT exact96/25.4. Original STBase.fmt/ST_Array serialization rounds these noninteger model dimensions above1 to three decimals (subunit formatting has separate significant-digit handling). Retained12x6PNG/JPEG natural output CTM3.175x1.587. Existing .NET Flow AddImage uses exact25.4/96, so natural exact96dpi image cells should be documented as an intentional adaptation (height1.5875 for6pixels), not claimed bitwise Java sizing parity. Width-only aspect preservation is likewise a .NET extension; original width-only request triggers full natural reset.

Original DrawContext.drawImage662-682 adds the encoded resource through original ResManager, emits an ImageObject whose Boundary is the entire canvas, and whose CTM is(imageWidth,0,0,imageHeight,dx,dy) composed with current state. This proves placement data, not actual visible ink clipping; no renderer used here. Original empty drawer emits no objects.

## Executed original reference

ImageCellOriginalReference.java reuses fresh original increment47 layout/font classes and audited existing jars. It runs actual original OFDReader/ResManager/CellContentDrawer/DrawContext, without stubs, on retained47source.ofd. The adapter generates its own two-color12x6PNG/JPEG with JDK ImageIO, avoiding external assets/downloads. Resource generation is confined to the original reader's temporary extraction. Reference code emits no screenshots/rasterization.

original-image-cell-controls-final.json passes29controls:18alignment combinations (nine eachPNG/JPEG),2natural,2width-only reset,2height-only reset,2negative-overflow,1empty drawer and2null-alignment failures. Actual image objects and six CTM components asserted; Boundary30x20 emitted. Class origins identify fresh47classes. Existing optional SLF4J missing binding warning remains; exit0.

Failures preserved: attempt01 failed adapter compilation because ST_Array.toDouble returns Double[] instead of double[]; attempt02-natural-precision failed after9controls because the expected unroundedpixel/3.78 did not account for original3decimalwire formatting. Final assertions use observed original model precision and pass; neither original code nor classpath changed. No pixel/visual/PDF parity follows from these controls.

## Implemented .NET bounded subset

FlowImageAsset snapshots encoded PNG/JPEG bytes and actually decodes with existing bounded decoders:32MiB encoded bytes,4MP per asset. FlowTableCell.Image accepts FlowCellImage(asset,width,height,horizontalAlignment), with explicit finite positive width/height<=5000mm. Independent dimensions permit distortion, matching original explicit-size behavior. Text must be empty and Style null on image cells; common cell vertical alignment defaults Center and whole-cell MinimumHeight still applies. Only left/center/right and top/center/bottom are supported.

Existing automatic unsplit rows grow to fit image content and text neighbors. Padding, weighted columns, repeated headers and strict body/header fresh-page fit remain. Images wider than padded cell content or unfit row/header fail instead of clipping/autofitting/negative overflow. Natural sizing, width-only/aspect-preserving sizing, GIF/BMP, image/text mixed cells, rich spans, row/cell spans or splitting, crop/fixed clipping and general Canvas drawing are unsupported. Original natural3.78PPM/rounding controls are retained to document the unimplemented source behavior, not retargeted to .NET96dpi.

Per-build identity cache shares each asset resource while counting each input cell occurrence atomically against existing byte/pixel/image limits, and emitted occurrences (including repeated header placements) against MaxImages/8MP. Invalid addition leaves reservations unchanged. No limits widened. CLI accepts image data only through explicit --image arguments and resource indexes in JSON; it does not load paths/URLs from JSON. Legacy text APIs and pre47 JSON retain behavior. No new package, font or decoder dependency.

Seven FortyEighthTests cases declare Assets,Geometry,Pagination,Atomic,Overflow,Budgets,Fixtures; published/workflow execution evidence is recorded separately, not inferred from the originalJava controls. Source-image/XML/native/PDF/edit/merge checks are separate delivery gates. Previous43/44visual failures and46anchor/47table evidence remain preserved.

## Audit and next evidence

The regenerated inventory retains14modules570mainJava mappings129Partial441Pending0Complete and92 upstream dependency declarations. Exactly four existing Partial bindings have evidence/notes extended: Cell,CellContentDrawer,canvasTextAlign,VerticalAlign. No file/module status promotion and no upstream Table class is invented. The14module gap/dependency audit is in increment-48-module-gap-dependency-audit.md. Exact source hashes/adapter are retained in increment-48-upstream-source-manifest.json; original29controls and both adapter failures/warnings are retained in increment-48-upstream-image-cell-evidence.json.

Actual image-form originalJava reader interoperability checks are recorded below. No denied action, quota failure, pending approval or uncertain mutation occurred.

## Original Java reads of delivered image forms

[Current image-form read evidence](increment-48-original-java-current-form-read.json) records actual original OFDReader reads of source.ofd3pages/1font/30textobjects/11imageobjects/2image resources; narrow.ofd4/1/60/12/2; edited.ofd4/1/41/15/2; merged.ofd7/2/90/23/4. All four reads exit0. Every complete TextObject/ImageObject XML model and its serialized order match independent ZIP/XML, including Boundary, CTM, font, size, colors/alpha and TextCode data. Original Font/MultiMedia references resolve. Original resource byte counts/SHA256 and ImageIO-decoded PNG/JPEG dimensions match ZIP payload hashes and independent Pillow dimensions. File hashes and ordered-text hashes are retained; the thin CurrentImageFormRead.java adapter is tracked alongside the image-cell control adapter.

The full Java output and Python checker remain in preserved ignored research. Two independent-checker setup failures are retained: the first searched only names endingRes.xml instead of actual scoped Res root elements, and the second omitted package-root slash normalization for scoped MediaFile paths. Both were corrected in the checker; original Java all-four-file reads already exited0 and no product/package changes were needed. This evidence proves package/model/resource reader interoperability, not raster, visible ink or PDF backend parity. No new dependency/font/download or runtime change.
