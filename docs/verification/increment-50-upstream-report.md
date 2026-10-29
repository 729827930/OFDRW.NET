# Increment50 bounded Span underline research

Baseline20eb162; pinned MIT upstreamcfff87a210109080fbdf2bdf4025da5c3a70d3a3. Tracked source evidence for the bounded implemented adapter.

## Implemented scope

FlowSpan accepts optional nonpositional FlowUnderline: Offset defaults to 1.2mm and Width=0 selects 5% of resolved run font size. Shared paragraph/table rich spans emit each nonempty run's TextObject immediately followed by its same-RGBA Butt-cap underline PathObject spanning full measured advance including final letter spacing. Empty runs emit no decoration; whitespace with width does. Wrapped fragments draw separate strokes. Bounded options/strict fit and MaxDecorations=20000 apply. Stroke-aware line measurement expands line height and bounds before pagination. This differs deliberately from unchecked Java options and underline-unaware original line height. No Cell heuristic underline/delete-line, strikeout, merged-cell or mixed-inline-image support is claimed.

## Exact source

Span.java67-75 defaults underlinefalse/offset1.2/width0. Setter267-283 stores values directly without validation; clone476-478 preserves them. ParagraphRender108-115 skips zero-width spans before constructing text or path.173-188 appends PathObject immediately after each underlined TextObject. Baseline is shared maxspanheight (154-157); lineY=baseline+spanUnderlineOffset (176). Width0 selects fontSize*.05 (178-180); customwidth including negative values passes through. RGB is the span RGB used for text (148-151/182/211-212), absentcolor leaves defaultblack. Paragraph opacity is copied as(int)(opacity*255) separately to text and underline (166-168/183-185). Existing .NET per-runRGBA inheritance is an adaptation of Java's spanRGB+paragraphopacity model.

ParagraphRender209-216 uses SAME Boundary as text and linefrom(0,offset)to(boundaryWidth,offset). That width includes final letterspacing because TxtGlyph39-54/Span372-382 sum all advances; nextspan begins after this width (190-191). No underline-aware line-height measurement exists in TxtLineBlock82-94/158-167. For fontSize4,lineSpace1 baseline4/height5, defaultlinecenter5.2 and stroke.2 extends to5.3 outside the declared Boundary. Mixed size4+6 uses sharedbaseline6/height7, smallspan linecenter7.2/thickness.2, again beyond7. This model fact is NOT a renderer clipping/pixel claim, but requires explicit .NET geometry handling.

## Cell decoration is a separate contract

CellContentDrawer395-418 uses fontsize/30 thickness, underlinebaseline+(fontsize/30)*3.2, and delete-linebaseline-fontsize*5/18. It invokes DrawContext.stroke with currentstrokeStyle; celltextcolor only updates fillStyle. DrawContext185-186 defaultstrokeStyle is black. Thus colored celltext can have a black underline; this must not be mistaken for Span RGB matching. No Span delete-line API is involved here.

## Executed original controls

UnderlineOriginalReference.java reuses actual fresh pinned increment47 Span/Paragraph/ParagraphRender/ResManager/CellContentDrawer/DrawContext classes and audited dependencies. It uses a controlled originalFont widthmap(ASCII.5,other1) plus the retained owned CJK font; actual Cell comparison uses the actual embedded font resource. No stubs/source changes/downloads/rasterizer. Original-font metric/ink parity is not inferred from controlled widthmap layout.

original-underline-controls-final.json passes26 actualJava assertions: defaults/clone, textthenpath, defaultthickness.2/sameBoundaryheight5/width10tailspacing/alpha127 atopacity.5, mixedsize sharedline and ownfontthickness, 2wrappedtext+2path objects, empty0, space2objects/width2, customwidth.8, uncheckednegativewidth-.4, and Celltext+underline+delete3objects. Earlier25assertion pass is preserved as attempt01. Full originalXML retainedbase64. Original negativeoffset-6 atbaseline4 serializespathcenter-2; customoffset.4 center4.4.

Independent check_underline_xml.py parses emitted originalXML and passes14 checks in independent-underline-xml-controls.json: defaultcenter5.2,RGB20/80/160+alpha127, strokeextentoutsideunchangedBoundary, endpoint10tailspacing, mixedcenter7.2/.2width, wrappedlineboundaries, spaceendpoint2,customcenter4.4/.8,negativecenter-2/width-.4, Cellunderline11.927/deleteline10.389 atbaseline11.5, CellstrokeBlack despite textFillRGB20/80/160, Cellthickness.133(originalwireprecision). DrawParams are read from actual originalResManager via test-only reflection to resolve real emitted DrawParam IDs, not guessed from object defaults.

Original optional SLF4J no-binding and Cell-font Fontconfig no-writable-cache warnings remain in stderr; exit0. No compile/runtime/check failure, denied action or quota failure occurred. No cache/fontconfig troubleshooting was performed.

## Audit and downstream evidence

underline-source-module-audit.json records14modules570Java mappings129Partial441Pending0Complete, exact selected source/adapter/input hashes. Span/ParagraphRender and existing rich layout bindings remainPartial; TxtGlyphPending staysPending despite control use. No complete/module/count promotion warranted; no upstreamTable/merged-cell schema invented. Upstream production dependency declarations unchanged; no new .NET dependency/font.

Test UnicodeCJK/Latin mixedfonts/sizes/RGBA/letterspacing; paragraph/table wrapped fragments, empty/whitespace/CRLF/supplementary spans; line/strokeBounds independent fontmetric controls; styledrows/headerrepeats/orphanwidow/strictunfit; malformed option atomicrecovery/budgets. Actual delivered formOriginalJava reads should include Text/Path/Image models and resolved colors; PDFlinepath/color and native/independentbackend pixels are separate delivery evidence. Retain43/44precision/oldvisualfalse,46anchors and47-49legacy products unchanged.

## Current delivered forms and acceptance boundary

Actual original OFDReader read source/narrow/edited/merged from workflow-enclosed with exit 0. Independent ZIP/XML compares every complete TextObject, PathObject and ImageObject, including serialized order, coordinates, path data, colors/alpha and font references. Font names/lengths/SHA256 and image payloads/decoded dimensions match. See increment-50-original-java-current-form-read.json. This is model/resource evidence, not Java raster or fontmetric parity.

- source.ofd: 3 pages, 2 fonts, 60 text, 115 paths, 11 images; 2 image resources.
- narrow.ofd: 4 pages, 2 fonts, 88 text, 148 paths, 12 images; 2 image resources.
- edited.ofd: 4 pages, 2 fonts, 82 text, 157 paths, 15 images; 2 image resources.
- merged.ofd: 7 pages, 4 fonts, 148 text, 263 paths, 23 images; 4 image resources.

Coverage remains 570 mappings: 129 Partial, 441 Pending, 0 Complete; 14 modules: 7 Partial, 7 Pending. Only six existing Partial notes/evidence change. TxtGlyph remains Pending. No new dependency/font/download. Current Native/Cairo controls pass, but Splash misses three blank underline lines at 240x200: visual acceptance remains failed. The corrected tiny bottom enclosure deficits affecting 19 paths are a distinct numeric issue and do not resolve Splash. Latest exact Fraction enclosure review covers 46 underline paths with zero top/bottom deficits.
