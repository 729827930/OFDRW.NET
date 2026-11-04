# Reusable radial fill parameters

Paths can now obtain the existing bounded radial FillColor from a DrawParam,
its Relative chain, a Composite parent or layer. Previously the same paint
worked inline but made these resource-based documents refuse conversion.
Native, PDF and SVG use their existing radial consumers; no sampler, opacity
arithmetic, coordinates or raster threshold has changed.

The source paint is Direct, concentric and circular, with zero Eccentricity and
Angle, stable radii and2..16 opaque direct RGB8 knots. Native/PDF support the
existing Extend0..3; SVG supports Extend3 and the later
[bounded outer-circle subset](SVG-RADIAL-EXTENTS.md), retaining its normalized
interval/precision limits. A consuming object's affine CTM may map the local
circle into an ellipse: this is supported and differs from an unsupported
source paint with nonzero Eccentricity or different start/end centers.

```csharp
var paint = OfdColor.FromRadial(new RadialShading(
    new(10, 5), 2, 12, new([220, 40, 80]), new([40, 60, 220]), 3));
var parameter = document.AddDrawingParameter(new(FillColor: paint));
page.AddPath(path, boundary, stroke: false, fill: true,
    style: new(DrawParameter: parameter));
```

The fill replaces a complete field, including geometry, all knots and color
Alpha. Inline object color wins over own parameter, then Composite-parent and
layer fields. Axial↔radial↔solid replacement never merges gradients. Separate
object Alpha is preserved. The center/radii remain in the consuming Path's
local coordinates; no new resource coordinate frame or Boundary fitting is
introduced. Legacy solid-only `ResolveStyle` still refuses a selected gradient.

All active outer/stop color spaces resolve in the scene catalog. Writer checks
declared stop references before ID allocation. Composite declaration closure
includes radial Segment/Color references; every raw host Relative parameter
also checks stop reference existence/kind in its own scope, even when a child
uses a solid override. Warm models do not cache global resolved RGB across
PageRes shadowing. Merge preserves/rebinds all stop ColorSpace IDs and the
document-default fallback. The established scoped resource and ID rules remain.

StyleCache retains the actual complex Fill XML with the existing separate raw
and effective Fields charge, before parsing/cloning. No budget was increased;
wire/public-return costs and failure caching remain. This is bounded XML/work
accounting, not a total process CPU/RSS guarantee.

Only Path fill consumption expands. Text, inline Image radial fills, gradient
strokes and DrawParam Pattern remain unsupported. The later
[image radial update](IMAGE-INHERITED-RADIAL.md) also validates inherited radial
fills without painting them, extending the171 axial-only exception. Mixed/duplicate
gradient children, unknown siblings/attributes, Repeat, nonconcentric or
eccentric source definitions refuse rather than being reduced to a supported
branch. Existing visibility, clips, group-opacity and general paint limitations
remain.

## Upstream and verification boundary

Pinned `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`:
`ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/drawParam/CT_DrawParam.java`
clones CT_Color as FillColor; its
`ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/color/color/CT_Color.java`
supports RadialShd as a color family. The converter's `style/StyleResolver.java`
has whole-field precedence but scalar RGB handling. These are structure and
precedence evidence, not a Java inherited-radial renderer comparison or a proof
of complete normative OFD semantics. This feature reuses the already selected
managed local-paint contract.

[Two-page Chinese source/control](../samples/documents/radial-parameters/README.md)
compares resource inheritance with the previously supported inline form. It
contains Relative, template/layer parameters, nested Composites, shear, clipping,
independent opacity, solid/radial overrides and real OFL text. Tests also cover
PageRes positive/negative scopes, hidden host references, radial↔axial override,
all native/PDF extension flags, unsupported consumers, malformed structure,
exact16-stop XML/return budgets and cached failures, page duplication/rotation
and merge.

The original39 and170 blanket parameter-refusal assertions are superseded by
positive checks on those original definitions. The39 input additionally has an
actual native comparison against its inline control; gradient-stroke refusals
and all malformed-paint assertions remain. The first full run's1341/1342 record
is retained: its lone failure was the superseded39 refusal. No visual reference,
input, sampling rule or tolerance was changed to resolve it.

Final targeted7/0, full logical suite1342/0 and23 ordinary published checks pass.
The fresh-directory probe makes15 CLI calls (14 success,1 expected Repeat-map
refusal without a new PDF). Independent raw-ZIP resolution compares effective
whole-field styles for14 painted objects across2 pages. Pypdf checks2 source
and5 merged text pages, actual DeviceRGB ShadingType3 coordinates/radii and the
piecewise function's0.5 bound/RGB endpoints. There are18 shading-reference visits
and9 unique shading objects; visits are not unique objects. Both pages have
native and Cairo source/inline-control whole-buffer comparisons at200x160,
original tolerance0: all4 pairs zero. Both PDFs and both SVG pages are actually
byte-identical. These checks establish selected style/workflow equivalence,
not native/PDF cross-backend pixel equivalence or all-radial compatibility.

Old strict visual failures keep their original thresholds and version-scoped
explanations; this is not full visual, font or API acceptance. Signatures remain
NOT_VERIFIED. Windows/macOS, GUI/HTML, PDF/UA and broad interoperability remain
unverified. No new full restoration, binary reproduction, module promotion,
push or deployment is claimed. Actual final results are in
`artifacts/local-increment-173/` and `artifacts/radial-parameters-173-probe/`.
