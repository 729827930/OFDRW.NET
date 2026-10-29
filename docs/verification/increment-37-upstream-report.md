# Increment37: useful bounded axial Path fill

**Recommend the Direct, two-stop, opaque RGB8 axial Path-fill slice.** Its coordinate frame is sufficiently supported to implement Native sampling and actual vector PDF shading without choosing a different paint model. This is source/design evidence, not implemented behavior or interoperability acceptance. Pinned public checkout: `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`;13 inspected Java SHA values match the migration inventory. No product/Git edits, Java execution, new assets/dependencies, rendering, downloads or services were used.

## Exact source wire/defaults

The actual structure is `PathObject/FillColor/AxialShd/Segment/Color`. FillColor extends CT_Color. AxialShd has no extra CTM, resource ID, object/page-space switch, or bounding-box normalization attribute.

| AxialShd field | Model/standard rule |
|---|---|
| MapType | Optional Direct, Repeat or Reflect; defaultDirect. Pinned Java enum accepts case-insensitively, whereas the wire values shown by the standard are canonical case. |
| MapUnit | Optional length of one interval, used when MapType is notDirect; defaultaxis length. Java getter returnsnull when absent, rather than calculating it. |
| Extend | Optional0,1,2,3; default0. Bit1 permits beforeStart, bit2 permits afterEnd. Direct extension uses the corresponding endpoint segment colour. |
| StartPoint,EndPoint | Required ST_Pos; define the axis. No useful meaning is established for a coincident axis; reject it. |
| Segment | At least2, in document order. Each has one required basic CT_Color child namedColor. |
| Position | Optional0..1 increasing. First defaults0, last1; omitted interior positions are evenly allocated in their missing interval. |

These are stated by CT_AxialShd/Segment/MapType/Extend and the existing scanned GB/T33190-2016 §8.3.4.2 figure30/table29 (printed36–37/PDF43–44). §8.3.4.1 describes gradient transition; the inspected text does not prescribe final pixel rounding or a colour-management/light-space conversion. The pinned PDFBox path uses FunctionType2,N1, providing actual source evidence for linear interpolation of the endpoint channel values in its selected RGB output.

Minimal illustrative owned wire:

```xml
<ofd:FillColor Alpha="255">
  <ofd:AxialShd StartPoint="0 0" EndPoint="40 20" MapType="Direct" Extend="0">
    <ofd:Segment Position="0"><ofd:Color Value="255 0 0" Alpha="255"/></ofd:Segment>
    <ofd:Segment Position="1"><ofd:Color Value="0 0 255" Alpha="255"/></ofd:Segment>
  </ofd:AxialShd>
</ofd:FillColor>
```

The inherited `ofd` namespace and owning Path Boundary/AbbreviatedData are omitted from this fragment. No Java/standard sample source is copied into a new test asset here.

## Initial supported contract

- Inline **Path FillColor only**, one AxialShd, exactly2 basic stops. Accept missing Positions as0/1 or explicit exact0/1. Preserve canonical explicit/default omission behavior in the typed/raw representation; do not reorder stops.
- MapType missing/Direct only; **reject MapUnit even when it numerically equals axis length**. Repeat/Reflect are different paint semantics. No silent first/last-only approximation of multi-stop shading.
- All four Extend values can be implemented with the same two boundary tests; omission means0. Default0 leaves areas outside the projected axis interval unpainted. It does not clamp to endpoint colours unless the corresponding extension bit is set.
- Finite distinct local endpoints; integral three-channel Value within0..255; no Index, nested/unknown colour children or colour profiles. EndpointAlpha and outer FillColorAlpha must be255. Existing leaf objectAlpha may remain a single constant through the established high-precision pipeline; it is not a gradient-alpha stop or a wrapper group. If that integration is not implemented, reject non255 explicitly.
- Existing Path rule/geometry, Boundary, clips and accepted invertible CTM continue to govern the painted region. Composite child paths and template paths can use this inline paint under their existing scope/geometry constraints. Keep wrapperAlpha<255, nested composites and other preexisting exclusions.
- Explicit Unsupported for DP/Relative/Layer-provided gradient, Text/stroke gradient, variable stop alpha, outer mixed Value/Index+shading, multiple paint children, new paint-local CTM/ID fields, pattern/radial/other shading and unsupported endpoint colourspaces. A closer unsupported declared paint must not fall through to a solid ancestor/default.

The finite initial RGB8 restriction is an honest selected subset. Do not accept a three-number Value as proof that its effective declared colourspace is RGB8; RGB16, GRAY/CMYK and Profile can change interpretation.

## Stop colourspace and merge binding

Each Segment.Color is a separate **CT_Color**. CT_Color.getColorSpace documentation (lines171–195) says its default is the **document** setting. CT_CommonData says absence of DefaultCS meansRGB. ResourceManage.getColorSpace(null) implements that document lookup. No inspected clause or getter establishes that an endpoint inherits outer FillColor.ColorSpace. AxialShd and Segment do not pass an outer-colour context. Therefore outerRGB8 alone cannot make an otherwise GRAY/RGB16-default endpoint RGB8.

The strict first form can reject inner ColorSpace refs and require absent documentDefaultCS, or a source-scope DefaultCS independently verified to be RGB8 with no Profile/selected palette behavior. To accommodate the current merger's outer DefaultCS injection, an outer ColorSpace can be accepted **only after independently validating it as allowed RGB8 and independently validating both stops under their own document context**. It remains an outer attribute; do not treat it as an endpoint override.

Crucially, validate that eligibility in the **original source scope before merge/edit normalization**. The current `OfdMerger.Rebind` only inserts DefaultCS into FillColor/StrokeColor, then rebinds explicit reference attributes throughout descendants. A source implicit GRAY orRGB16 stop could otherwise be moved into an RGB-default output and become falsely accepted or change colour. The general safe extension is to materialize each missing nested Color.ColorSpace from its original documentDefaultCS, then remap every nested reference with the correct catalog and existing resource/character/node/traversal budgets. If sourceDefaultCS is absent and target default is different, materialize an explicit allowed RGB8 resource or keep an output context provenRGB8; never merely change the enclosing FillColor. Explicit nested refs must remain scope-bound through templates/composite definition instances, alias/shadow refusal and copy/merge accounting. This initial work need not enable all nested colourspace forms just to make merger output pass its own reader.

The old Itext ColorConvert helper's null-CS fallbackRGB and PDFBox's direct raw Value conversion are known incomplete behavior, not evidence for outer inheritance. Do not modify the .NET interpretation to match them.

## Geometry and useful independent controls

§8.1.4–5 gives object-internal Boundary-local coordinates and the affine transform. Table29's own Direct example has Path Boundary `10 10 140 40` with axis `0 0`→`140 0`, consistent with an axis local to the path. Pinned PDFBox additionally calls PointUtil.adjustPos, which adds Boundary upper-left once. There is no evidence for normalizing StartPoint/EndPoint by Boundary dimensions.

Let `M` be the **same full local-to-device mapping as the path**, including local graphics CTM, Boundary positioning and enclosing template/composite/page transforms. For a native sample, compute `pLocal = pDevice*M^-1`, then `d=end-start` and `t=dot(pLocal-start,d)/dot(d,d)`. Gate before/after extension first; only then clampt into0..1 and evaluate `(1-t)C0+tC1`. Sample through the existing path winding/coverage and intersect existing Boundary/clip groups. A world-space bounding box is not a replacement for the path or clips.

Do **not** transform the axis into world space and perform ordinary Euclidean projection there. With local axis(0,0)→(10,10), local sample(10,0) hast=1/2. Under CTM(2,0,0,1,30,40), world projection incorrectly gives4/5. Inverse mapping preserves1/2. `geometry-controls.json` derives this exactly with Fraction and includes24 Direct/Extend sample cases. Singular/nonfinite mappings should take the existing explicit refusal path; do not invent a gradient fallback.

PDF can retain the path's current local CTM and emit actual `/ShadingType 2`, `/ColorSpace /DeviceRGB`, local `/Coords`, domain[0,1], linear FunctionType2 withN1 and C0/C1 dividedby255, and `/Extend [bit1 bit2]`. Clip to the Path using its actual NonZero/EvenOdd rule (`W`/`W*`) in a saved state, paint shading, then restore; if Stroke is enabled, preserve/recreate and stroke the path separately. Reuse outer clip groups and leaf constant opacity. Avoid a bitmap image, flat colour fallback, or path-bounding rectangle masquerading as vector gradient. Existing PDF/native sampling discrepancies and strict visual gates remain separately recorded.

## Reference limitations, tests and mapping

Pinned PDFBox parseAxial selects only first/last stops and buildsN1; it does not interpret MapType, MapUnit, Extend or Position, and its path clipping branch does not establish general winding/CTM correctness. Its endpoint positioning only receives pagebox/pathBoundary, omitting a dedicated endpoint graphics-CTM argument. Pinned AWT has no axial sampling branch: Path handles Pattern or resolved basic colour, and getColor reads Value/Index rather than axial stops. Neither backend is a complete correctness oracle for this feature. No reference program was executed in this investigation.

Useful independent tests are endpoints/midpoint/quarterpoint on a fontless diagonal path, allExtend bits including default0 outside-axis background, nonzeroBoundary, rotation/nonuniform/shear inverse mapping, EvenOdd hole and existing clip intersection, constant objectAlpha if supported, and source/template/composite/merge/page-edit preservation. Inspect PDF shading/function/extension/coords independently. Use separate actual PDF-raster checks with their unchanged declared tolerances; passing typed roundtrip or same-backend root/flat controls does not establish independent visual parity. Refuse all excluded forms including hidden invalid paints, ensure no partial output, and count gradient payloads/sampling under existing cumulative limits. Two stops need no unbounded stop-list/cache; raw paint identity/effective scope must not alias different axes/colours/extensions.

`mapping-candidates.json` proposes **conditional** Pending→Partial for CT_AxialShd, colour/Segment, MapType and Extend, only after real implementation and named tests. CT_Color/PdfboxMaker/OFDMerger would extend existing Partial evidence. No status/count changed here; current570-file map remains116Partial/454Pending/0Complete and14 modules7Partial/7Pending/0Complete. FillColor and AWTMaker are not promoted merely for sharing a name/role. Exact hashes, line ranges and commit links are in `source-evidence.json`.

If the team declines the explicit selected interpolation/affine policy, a meaningful fallback is **bounded nested Composite to depth2** using the already accepted local placement equation, opaque wrappers, document-only resources, acyclic reference stack and aggregate expansion budgets. It avoids new paint interpolation semantics but still requires actual Native/PDF/merge/edit and scope tests; it is not free work or full nested/group-opacity support. The evidence found here does not require taking that fallback.
