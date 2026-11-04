# Reusable axial fill parameters

`DrawingParameterDefinition.FillColor` now admits the existing bounded Direct
axial paint. A Path may obtain it from its own DrawParam/Relative chain, a
Composite parent or its layer. The same selected paint is used by native,
PDF and SVG; the axis remains in the consuming Path's local space, as for the
existing inline paint. This closes a prior whole-document conversion refusal
for otherwise supported reusable gradients.

The supported paint remains2..16 opaque direct RGB8 knots and Extend0..3,
with precise separate color/object alpha. SVG keeps its existing restrictions:
non-padded local axes must be horizontal/vertical, and the stable CTM and
coordinate limits still apply. Resource radial/pattern fills, gradient strokes,
Text/Image gradient consumers, group opacity and general paint/API parity are
not added. A Text with an explicit solid override still works. Clip colors do
not paint the clip mask; this does not add a gradient-clip feature.

```csharp
var paint = OfdColor.FromAxial(new AxialShading(
    new(0, 0), new(20, 0), new([220, 40, 80]), new([40, 60, 220]), 3));
var parameter = document.AddDrawingParameter(new(FillColor: paint));
page.AddPath(path, boundary, stroke: false, fill: true,
    style: new(DrawParameter: parameter));
```

Colors replace whole fields. Object inline color precedes its effective own
DrawParam, then Composite-parent fields, then layer parameters. Relative colors
are not merged knot-by-knot or alpha-by-alpha. Solid overrides replace gradients
and gradient overrides replace the complete prior fill. `ResolvePaintStyle`
returns the typed paint; the legacy solid-only `ResolveStyle` still refuses a
selected gradient instead of returning its unused RGB placeholder.

Explicit stop color spaces are resolved in the current scene catalog, with the
existing document-default fallback. They are not cached as global resolved RGB
by descriptor. Document-vector closure cannot borrow a page-only stop resource;
Composite dependency scans include Segment/Color, and every raw host Relative
parameter checks its stop references, even when children use solid overrides.
The [page/template scope](PAGE-VECTOR-RESOURCES.md) identity/shadow rules remain.
The writer checks all declared stop resources before allocating the new ID.

## Budgets and upstream evidence

The existing StyleCache limits are unchanged. In addition to each raw/effective
wire XML tree, complex `Fields.FillColor` retains its own independent XML copy;
that copy is now charged before parsing/cloning, including inherited colors.
Public snapshot charges still use wire cost alone. This is retained-XML work
accounting, not a process-memory/RSS guarantee. A16-stop Relative test measures
raw parent, raw child and effective wire nodes: wire-only allowance refuses,
adding the two Fields copies passes, and public return exhaustion leaves usage
unchanged. Failures remain cached; basic-color paths add no extra charge.

Pinned `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`
`ofdrw-core/src/main/java/org/ofdrw/core/pageDescription/drawParam/CT_DrawParam.java`
accepts CT_Color as FillColor. Its CT_Color model represents axial shading.
`ofdrw-converter/src/main/java/org/ofdrw/converter/style/StyleResolver.java`
resolves whole-field precedence but uses scalar RGB conversion. This adaptation
reuses the managed local-paint contract; it does not claim Java inherited-gradient
renderer parity, a normative proof of every coordinate case or full OFD conformance.

## Actual verification

[Two-page Chinese source/control](../samples/documents/axial-parameters/README.md)
uses Relative, layer and Composite parameters, explicit stop color spaces,
independent stroke/alpha, solid and gradient overrides, clips and template reuse.
The control uses the prior inline Path paint representation. PageRes DP/stop
rendering and merge have a separate positive test; wrong/missing stop spaces,
page-catalog cache leakage, hidden host-only errors, cycles, Repeat, unsupported
consumers and atomic output failure are covered.

Final targeted7/0, full logical suite1322/0 and23 ordinary published checks pass.
The fresh-directory probe executes13 CLI calls (12 success,1 expected unsupported
refusal) and2 Cairo renders. An independent raw-ZIP resolver compares whole-field
styles on14 objects across both pages and validates the embedded OFL font with
FontTools. Pypdf checks Unicode, DeviceRGB axial shading and the actual piecewise
function's0.4 bound/RGB endpoints. Its18 shading-reference visits include repeated
page resources: there are9 unique page shading objects, not18 unique objects.

Only the **first page** has native and Cairo source/control whole-buffer
comparisons at200x160, tolerance0: both zero. Both source SVG pages and the two
PDFs are actually byte-identical. The duplicate/quarter-turn/merge flow yields
five readable PDF pages and an exported rotated SVG. These are selected style
and workflow equivalence checks, not all-page/all-backend visual acceptance.
Twenty-one older generated OFD/PDF/SVG/native payloads still match retained bytes.

The first targeted run retained6/7: its new test mistakenly compared integer
`OpacityMath.Product` to a normalized fraction. The assertion now checks the
exact34773 product; no production alpha arithmetic or tolerance changed. The
old37 DrawParam refusal is superseded by a real positive readback; its gradient
stroke refusal remains. Additional PageRes/host and exact-budget cases pass in
the final target3/full records. Two source-review requirements (scope positives
and the separate retained color XML accounting) were addressed before acceptance.

Earlier168 SVG1/1/2max1,167 ideal-circle96/max8, default8ppm, Splash/radial/rotation
and version-scoped Java/image gates keep their original false/inherited boundaries;
they were not rerun or promoted here. Signatures remain NOT_VERIFIED.
Windows/macOS, GUI/HTML, PDF/UA and broad interoperability remain unverified.
No new full restoration/binary reproduction, module promotion, push or deployment
is claimed. Evidence is in `artifacts/local-increment-170/` and
`artifacts/axial-parameters-170-probe/report.json`.

Later[image coexistence](IMAGE-INHERITED-FILL.md) validates but does not paint a supported inherited axial fill for images. This supersedes the earlier image-context refusal without adding image gradient coloring; original170 evidence remains unchanged.

Later[radial parameters](RADIAL-PARAMETERS.md) also support the existing bounded Direct concentric radial Path fill in resources. The170 blanket radial-parameter refusal is superseded by positive readback; its original evidence and other consumer/paint restrictions remain.
