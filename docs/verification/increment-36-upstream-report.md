# Increment 36: wrapper styles and opacity precision evidence

Read-only source investigation against the supplied public checkout at `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. Eleven inspected Java file hashes match the existing pinned inventory. No product commands, Java execution, new rendering, downloads, dependency installation, services, or Git operations were used. Only this evidence directory was written. The old 109/225 image/placement comparisons and every original failing visual gate remain unchanged.

## Bounded wrapper style recommendation

`CT_Composite` extends `CT_GraphicUnit` and adds only required `ResourceID` (Java lines 27, 67–89; local scanned standard §13, printed71/PDF78). Generic inherited fields are Boundary, Name, Visible, CTM, DrawParam, LineWidth, Cap, Join, MiterLimit, DashOffset, DashPattern, Alpha, Actions and Clips. There is **no direct FillColor/StrokeColor** child on GraphicUnit or Composite. Those colour nodes are legal on DrawParam and concrete Path/Text types. A wrapper can supply colours through its DrawParam; accepting a direct wrapper FillColor would broaden the selected schema improperly. Fill/Stroke switches are also concrete-leaf state, not inherited wrapper switches.

The usable slice is a document/public resource-bound wrapper DrawParam, including the existing finite Relative chain, plus finite inline generic line fields. Keep wrapper Alpha at 255, transparent PageBlocks, existing one-level composites and existing supported clips. Preserve the existing scope-shadow/PageRes-only dependency exclusions. Each leaf continues to choose its own Fill/Stroke switches and own Alpha; image pixels do not become pen colours. Template instances use their resolved host scene/Layer while annotation appearances retain their independent document resource/style context.

For a field that a source actually provides, the proposed closest-field cascade is:

1. Concrete leaf inline field (or its complete FillColor/StrokeColor).
2. Leaf DrawParam with Relative resolved base-to-derived.
3. Wrapper inline generic line field.
4. Wrapper DrawParam with Relative resolved base-to-derived.
5. Host Layer DrawParam, then the existing selected type default.

This is supported by the general own-attribute/Relative/nearest relationship rules in §8.2.1 (printed27–28/PDF34–35), and concretely by the pinned AWT `writeUnit`/`objectScope`/`writeComposite`/`StyleResolver.resolveScope` chain. The standard does not explicitly enumerate this full Composite-specific list: its application to wrapper descendants is an adaptation supported by that actual Java scope construction. For colours, step3 does not exist because a wrapper has no direct colour node. Select a colour as a whole, including its own Alpha and colour-space reference; do not merge colour channels/Alpha independently.

Actual Java is **not** an exact presence-aware oracle. DrawParamResolver starts a resolved chain with default line fields; INLINE_STYLE_BASE likewise contains populated defaults. A nearer colour-only DP or one inline line field may reset unrelated inherited line fields. The already-recorded increment35 Java control shows Layer width2 becoming .353 for an own colour-only DP and a wrapper-object colour DP. The .NET presence-aware adaptation should retain inherited width unless a closer field exists; do not port the Java reset. `StyleResolver` also explicitly excludes inherited Fill/Stroke switches and Alpha.

## Opacity: direct evidence and numerical policy

The local standard table26 defines colour Alpha in0..255 with default255 (printed32/PDF39). Table34 defines graphic-object Alpha in0..255 (printed51/PDF58). Image extends GraphicUnit (§10 figure57, printed59/PDF66). The inspected clauses do **not** specify an explicit colourAlpha×objectAlpha/bitmapAlpha equation, intermediate numeric precision, final rounding method, linear-light colour blending, or isolated Composite transparency group.

There is an internal source inconsistency: table34 prints Alpha default0, whereas Annex Page.xsd prints `default="255"` (printed119/PDF126), matching the pinned Java getter. Keep the established default255; this investigation does not silently turn the table discrepancy into a runtime change.

A useful bounded renderer policy is normalized source-over with no premature opacity-byte rounding: for an opaque-background RGB channel, `Cout = Csrc*a + Cdst*(1-a)`, using `a=(objectAlpha/255)*(colourAlpha/255)` for a painted leaf, or `(objectAlpha/255)*(intrinsicBitmapAlpha/255)` for a straight-alpha decoded pixel. This is an explicitly chosen numeric/compositing model, **not** a located OFD-specific rounding mandate or general colour-management claim. Intrinsic bitmap alpha differs from OFD's separate equal-size binary ImageMask resource. Paint colours do not multiply image channels/alpha.

For sourceRGB(20,160,80), objectAlpha128 and colourAlpha200, exact opacity is `25600/65025 = 1024/2601`; nearest final source-over-white RGB is **(162,218,186)**. The old byte-first policy rounds the product to100 and uses100/255, whose nearest final RGB is **(163,218,186)**. PDF should retain the normalized product as a sufficiently precise `/ca` or `/CA` operand; do not turn the product into an 8-bit constant. Intrinsic PNG alpha can stay an 8-bit image soft mask while the independent object constant remains normalized. Distinct opacity products must not alias in an 8-bit ExtGState cache.

Avoid rounding the RGB destination after each native draw: sourceRGB(1,1,1) with Alpha64, drawn twice over white, gives exact channel `9331199/65025`, nearest144. Rounding after the first object instead produces final143. A bounded floating/adequate fixed-precision native working buffer with final conversion prevents this demonstrated RGB8 accumulation loss. Its memory budget must include the working buffer; final output format remains RGB8. This does not by itself settle antialias sampling or all possible floating-point tie cases.

Group Alpha remains unsupported. Two overlapping opaque red leaves under hypothetical isolated wrapper opacity128/255 would have overlap(255,127,127); applying that opacity separately to each leaf yields(255,63,63). Consequently per-leaf multiplication cannot stand in for an isolated group. No inspected local clause establishes which full wrapper-isolation policy is required, and the pinned AWT does not construct such a group. Do not implement wrapperAlpha<255 from this evidence.

## Existing Cairo/Splash strict-zero control

`analyze_precision.py` only rereads the existing increment35 independent raw PDF receipt and PNG centre pixels; it does not run the source script or either renderer. Both stored outputs are(162,217,186) for the **old ca100** PDF operand. Both retain tolerance0 and maxerror1 against unchanged old expectation(163,218,186). The opaque precomposited control remains exact and the blue128 control remains(127,127,255). The newly calculated exact-product expectation does not retarget this old gate, and no prediction of exact-product Cairo/Splash output is claimed. Internal backend quantization remains unidentified. Original109/225/other visual failures remain false.

The original Java is especially unsuitable as an opacity precision oracle: AWT `getColor` returns RGB without colour Alpha; text object opacity is rounded to two decimal places and Alpha0 becomes1; its path uses normalized objectAlpha only; Graphics2D image rendering uses float SRC_OVER plus intrinsic image alpha/bilinear sampling. PDFBox's existing composite path branch replaces child Alpha with wrapper Alpha. These findings explain why matching those outputs must not dictate the intended model.

## Mapping guidance and remaining limits

`mapping-recommendations.json` contains exact source-to-target candidates. These extend existing **Partial** rows only after implemented behavior and named tests are inspected. No new status is justified by source investigation alone; AWTMaker and Graphics2DRenderer should remain Pending because this is not a port of their general APIs/backends. Current inventory116Partial/454Pending/0Complete and module7Partial/7Pending/0Complete are unaffected by this report. The fixed570-file count is not a completion rate.

Still outside this slice: group opacity, nested composite/cycles, direct wrapper paint nodes, inherited objectAlpha, extra colour models/ICC, general ImageMask, PageRes shadow ambiguity, Java default/reset and opacity bugs, general annotation composition, reference109/225 placement/sampling problems, and backend-specific exact raster parity.

Source hashes, exact ranges and pinned commit links are in `source-evidence.json`; reproducible Fraction results and unchanged pixel gate observations are in `precision-analysis.json`. Only authored analysis is stored here; no scanned standard images or third-party implementation copies were added.
