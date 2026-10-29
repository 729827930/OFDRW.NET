# Increment39: useful bounded concentric radial fill

**Recommend a true Direct, two-stop, expanding concentric-circle Path fill.** It reuses the established inline-paint/style, clipping, high-precision leaf opacity, nested placement, PDF-vector and merge/edit chain without requiring an unproven group-opacity model. This report records the initial source/design phase only:12 pinned Java file hashes match the570-file inventory. The later implementation review and executed CLI/Java controls are separately documented in `implementation-review.md`, `history-audit/report.md` and `java-read/report.md`. No runtime/Git edits, dependency/source download, build or suite was performed by this agent.

Pinned checkout: `/workspace/ofdrw-upstream-reference`, commit `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`. `source-evidence.json` gives exact paths, SHA values, line ranges, commit links and local-standard page references. Original Java remains MIT; scanned standard pages were read locally and not copied into deliverables. The owned calculations/reports are MIT.

## Wire and defaults: standard vs actual getters

Actual wire is `PathObject/FillColor/RadialShd/Segment/Color`, **not AxialShd with coincident endpoints**. General CT_RadialShd describes two equal-eccentricity/equal-angle ellipses whose centres and long-semiaxis radii may differ. The local standard §8.3.4.3 figure35/table30 (printed39–41/PDF46–48) agrees with the following model.

| Field | Format rule | Pinned getter code when absent |
|---|---|---|
| MapType | Direct/Repeat/Reflect, defaultDirect | Direct via shared MapType parser |
| MapUnit | Interval length on centre-connection line, used for nonDirect; defaultcentre-line length | null; getter does not compute contextual length |
| Eccentricity |0≤e<1; default0 gives circles |0 |
| Angle | Ellipse major-axis inclination to+x, degrees; default0 |0 |
| StartPoint/EndPoint | Both required ellipse centres | Each throws when absent |
| StartRadius | Start ellipse long semiaxis; optional default0 |0 |
| EndRadius | End ellipse long semiaxis; required | Throws when absent |
| Extend |0no extension;1before start shape,2after end shape,3both; default0 |0 |
| Segment/Position | At least2 basicColor stops, ordered increasingPosition0..1; missing first/last0/1 and missing interiors allocated evenly | Segment.getPosition returnsnull, not the contextual default |

These are **active getter code observations, not an executed Java probe**. Raw setters do not enforce all the geometric/range restrictions needed by the proposed renderer. In particular, a valid circular gradient has equal centres: do not reuse AxialShading's nonzero start→end axis check. MapUnit is not evaluated inDirect, even though the selected concentric centre-line length is0.

## Initial proposed contract before implementation

- Inline **Path FillColor only**, exactly one RadialShd, exactly2 opaque directRGB8 basicColor stops. Missing Positions resolve0/1; explicit Positions must be0/1. Preserve current per-stop ownColorSpace-or-document-default resolution, original-source validation and explicit nested-reference rebinding from37/38. Outer FillColor.ColorSpace is not an endpoint override.
- MapType absent/Direct only, noMapUnit. Reject Repeat/Reflect rather than clamping them intoDirect. Eccentricity absent/0 and Angle absent/0; reject nonzero ellipse fields initially, even where a circular angle would be visually redundant.
- StartPoint and EndPoint both present and numerically identical finite bounded local coordinates. Permit **0≤StartRadius<EndRadius** with finite bounded radii; omitted StartRadius is0. Reject coincident-radius, shrinking-radius and displaced-centre cases as outside the selected subset. The standard explicitly illustrates shrinking50→10 on printed42/PDF49, so shrinking is **not universally invalid OFD**; it is deliberately unsupported here.
- EndpointAlpha and outer colourAlpha255 only, with noIndex, profile, nested/unknown colour children or unsupported effective colourspace. Preserve existing leaf objectAlpha as a single constant in the high-precision path if integrated; keep every Composite wrapperAlpha255. No variable radial opacity interpolation or new colour-management claim.
- Support Extend0..3. Under the increasing concentric restriction, bit1 permits inner regionr<r0; bit2 permits outer regionr>r1. Without the relevant bit, skip painting that region and preserve what was underneath. **Do not fill the central hole withC0 by default whenr0>0.** At r0=0 the centre ist0/C0 and bit1 adds no extra positive-radius region.
- Existing Boundary, path NonZero/EvenOdd rule, Clips, accepted invertible CTM, template/nested Composite placement and edit transforms remain applicable. A local circle under a nonuniform graphic CTM becomes a world ellipse through that already-supported transform; that is distinct from implementing the RadialShd Eccentricity/Angle model.
- ExplicitUnsupported for Text/stroke/DrawParam/Layer gradient, extra or ambiguous paint children, nonconcentric/conical/elliptical radial geometry, more2stops, arbitrary Positions, variable endpoint alpha, MapUnit/repetition/reflection and other existing excluded paint forms. A declared unsupported paint must not silently fall back to a solid colour or parent/default.

An owned minimal wire fragment, within the normal OFD namespace:

```xml
<ofd:FillColor Alpha="255">
  <ofd:RadialShd StartPoint="20 15" EndPoint="20 15"
                 EndRadius="15" MapType="Direct" Extend="0">
    <ofd:Segment Position="0"><ofd:Color Value="20 160 80" Alpha="255"/></ofd:Segment>
    <ofd:Segment Position="1"><ofd:Color Value="220 40 200" Alpha="255"/></ofd:Segment>
  </ofd:RadialShd>
</ofd:FillColor>
```

## Rendering model and independent equations

Use the same complete local-to-device matrixM as the Path, including leaf CTM/Boundary and every nested/template/page frame. Compute:

`pLocal=pDevice*M^-1; r=hypot(pLocal-center); t=(r-r0)/(r1-r0)`

Gate Extend first, then clamp t to[0,1] and interpolate each endpoint channel linearly. Retain double/adequate working precision until the existing final pixel conversion; compose existing leaf opacity once. Linear endpoint channel interpolation is supported by the actual original PDFBox FunctionType2,N1 path; the inspected OFD text does not mandate a final quantization algorithm or linear-light colour model. General displaced-circle gradients can have quadratic/multiple-root concerns; the equal-centre/increasing-radius restriction removes them rather than guessing their solution.

`geometry-controls.json` contains28 exact radius/Extend cases and independent Pythagorean points. For centre(20,15), r0=5,r1=15, points(23,19),(26,23),(29,27),(32,31) have radii5,10,15,20 andt0,1/2,1,3/2. The positive-r0 interior hole and outer no-extension cases are explicit. Under matrix(2,0,0,1,30,40), local(3,4) retains radius5 through inverse mapping; measuring world distance instead gives√52 and an incorrect gradient parameter. No single world radius scale works for all directions.

Emit actual PDF **ShadingType3**, DeviceRGB, local `/Coords [cx cy r0 cx cy r1]`, domain[0,1], FunctionType2 C0/C1 normalizedby255 withN1, and `/Extend [bit1 bit2]`, under the existing path-local CTM. Do not double-apply millimetres→points or Boundary translation, rasterize a fake gradient image, or disguise a radial paint as Type2 axial. Clip with the actual path winding rule and existing intersecting clip groups; preserve/recreate Stroke separately as in37. Reuse constant leaf opacity and its high-precision state without creating a new group-alpha interpretation.

## Actual original conversion limitations

`PdfboxMaker.parseRadial` reads the first/last raw Value, offsets centres by PathBoundary, flips pageY, converts centres/radii to points, creates Type3 with anN1 endpoint function, and supplies the two circle radii. It **does not implement Eccentricity, Angle, Extend, MapType, MapUnit or stopPositions**. Its surrounding path/graphics-CTM and inherited-opacity limitations remain those recorded in earlier increments. It is evidence of actual circular-Type3/N1 code, not full radial parity.

ItextMaker similarly constructs PdfShading.Radial from endpoint colours/centres/radii, without the extra radial controls in that path. Its endpoint ColorConvert helper has known default-colourspace/alpha limitations; do not adopt those as endpoint inheritance semantics. Pinned AWT's Path fill route handles Pattern or a basic resolved colour; it has no radial sampling branch here. None of these outputs was executed in this investigation, and none is a complete visual oracle for the new subset.

## Integration, budgets and tests

Keep a distinct radial paint kind/plan in parsing, style queries and native/PDF caches. Reuse shared stop validation, scope and clipping machinery while preserving centre/radii/Extend identity. Do not allow both axial and radial plans or accept mixed basicValue/gradient content as an alias. Preserve existing solid-style query behavior: an API unable to express radial paint should explicitly refuse it. Adding a positional optional field to a public record can break retained compiled constructor callers; preserve existing ABI where earlier probes rely on it.

The two-stop raw XML/node/character limits can remain bounded like axial; unknown fields and hidden invalid paint are still validated. Sampling costs count even when the radius test skips painting. Reject nonfinite/unstable composed inverses/radius arithmetic explicitly; use stablehypot and existing coordinate/pixel/scratch budgets rather than letting squared overflow or NaN select an endpoint. Count new parsed/effective cache entries and failures under the existing reader-wide limits. Width/height, crop, nested clips and raw radii remain local and are never auto-fit to a new Boundary.

Acceptance should include r0omitted vs explicit0, r0positive annulus, allExtend combinations with known background underneath, centre/end/mid-radius samples, nonzeroBoundary, nonuniform/shear/quarterturn inverse mapping, EvenOdd hole+existing clip intersection, constant leafAlpha if enabled, CJK/image/nested/template coexistence, typed writer/raw preservation, merge with differing documentDefaultCS and page edit/reframe. Expected samples must use the real pixel-centre/device→local mapping rather than assume an integer pixel lies at an integer millimetre. Inspect Type3/Coords/function/Extend and attachment/navigation preservation independently. Keep every old9/24/16/48, nestedSplash9>1 and other failed reference gate unchanged; a new bounded feature does not resolve those isolated sampling failures.

## Mapping and group-opacity alternative

`mapping-candidates.json` has9conditional source bindings. **Only CT_RadialShd.java is a new Pending→Partial candidate**, after real parse/write/Native/vectorPDF/scope/merge/edit behavior and named tests are inspected. Segment, Extend, MapType, CT_Color, CT_VectorG, ResourceManage, PdfboxMaker and OFDMerger would extend currentPartial evidence. AWTMaker/FillColor are not promoted merely by name association. No count changed here:120Partial/450Pending/0Complete;14modules7Partial/7Pending/0Complete.

Group opacity is a less certain immediate dependency, not a prerequisite of one radial leaf. General wrapperAlpha<255 needs a defined isolated/nonisolated group model, transparent premultiplied offscreen Native surfaces, one group compositing operation, nested viewport/clip/buffer budgets and matching PDF transparency groups. Multiplying alpha into each child gives different overlap colours and cannot substitute for that feature. The checked OFD clauses and original Java per-leaf overrides still do not settle isolation policy. A single-leaf special case would not justify claiming general group support. The bounded radial chain is therefore the more defensible next core slice under the existing evidence.
