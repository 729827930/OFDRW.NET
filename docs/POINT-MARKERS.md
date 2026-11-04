# Native solid Round zero-line markers

Native preview now draws a point marker for an explicit open subpath beginning
with M/S and containing one or more L commands whose original command-space
coordinates all coincide. The pen must have positive width, Round cap and no dash
pattern. Radius is half the line width. Existing source-space circular expansion,
full affine placement, Boundary/Path clips and winding union before opacity are
reused; repeated/overlapping marks in one Path are composited once.

```csharp
page.AddPath(PathData.Parse("M 10 10 L 10 10"), new(0, 0, 40, 30),
    stroke: true, fill: false, strokeColor: new(20, 100, 180),
    style: new(LineWidth: 4) { Cap = "Round" });
```

This repairs a concrete native refusal without changing PDF/SVG representation or
public API signatures. The same native pen supports stroked Path clip Areas.
Normal nonzero strokes/curves keep their previous behavior.

## Explicit boundaries

Bare moves, closed zero subpaths, degenerate Q/B subpaths, Butt/Square caps,
hairlines and dashed zero subpaths still refuse. Round `[0,gap]` dotted strokes
remain a separate bounded feature; their zero-length-source refusal is unchanged.
A Path containing any A command conservatively disables the new point-marker
subset, even if the A belongs to another subpath. Radius underflow or source
coordinates that cannot distinguish center±radius also refuse. Existing positive
Boundary, coordinate, curve, point, work, exact-geometry and scan limits remain.
No unrepresentable source line or flattened curve is silently turned into a dot.

This last boundary required an independent-review fix: `ToCubics` drops an A with
identical endpoints, so checking only converted commands could wrongly admit an
A+L combination. Body and clip callers now carry a conservative preconversion
admission flag; native body A+L/L+A and stroked-clip A+L regressions were added.
The initial logical suite had1303 passes before those cases were added; that
pre-review result is retained separately from final acceptance.

## Evidence and remaining strict failure

Pinned source `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`,
`ofdrw-converter/src/main/java/org/ofdrw/converter/renderer/DrawStyle.java`, directly
constructs public JDK BasicStroke in `toStroke`. The unchanged class was compiled
with the already-installed JDK compiler module for the test-only
`ZeroSegmentOracle.java`; Java is not a product dependency.
[SVG2 line caps](https://www.w3.org/TR/SVG2/painting.html#LineCaps) describe the
circle for a Round zero-length subpath. The implementation remains the narrower
open explicit-L subset above, not full SVG/Java stroke equivalence.

`ZeroSegmentTests` covers actual marks, repeated/overlap opacity, affine frames,
Boundary and stroked clipping, unsupported cases, numeric/resource budgets,
Chinese templates/vectors and real page editing/merge. Final standalone logical
suite1303/0, targeted6/0 and23 ordinary published checks pass. The real CLI probe
exports the original two pages, preserves PDF source Unicode, performs duplicate/
rotate/merge to five pages and checks both unsupported-input atomic failures.

The probe executes20 CLI calls (18 success,2 expected refusal),3 Cairo PDF renders
and3 JDK shape queries. Across three owned geometry cases,56,784 conservative
interior/exterior query points match the pinned DrawStyle/JDK21.0.12.1 geometry;
the corresponding native/PDF/SVG pixel regions agree. The0.5 local-mm edge band
is deliberately excluded from these checks and applies only to these fixed
matrices. This is neither a Java pixel-render test nor full-image acceptance.

A separate **complete-buffer** reference uses an exact integer circle at all64
native8x sample positions and half-away RGB quantization. It still fails:
**96 different channels, maximum8, tolerance0**. Probe exit remains1 and
`fullLibraryVisualAcceptancePassed=false`.

The retained circular flattener explains this tested case: DeviceScale includes
all8 native samples per output pixel, yielding55 polygon edges for radius2mm at
4px/mm. An independent exact integer sampling of those binary64 polygon vertices
matches the native buffer with0 differing channels. Its nominal radial sagitta
is0.0032617921477287037mm. This isolates this sample's ideal-circle difference;
it does not prove all circles, transforms or renderers equivalent. The production
0.15 native-sample-unit flattening bound and the ideal-circle reference were not
changed. A first diagnostic mistakenly omitted the8x scale, predicted20 edges,
and failed180/max24; that diagnostic and its script are also retained rather
than overwritten or reclassified.

Evidence is in `artifacts/local-increment-167/` and
`artifacts/point-markers-167-probe/report.json`; the licensed sample is
[point-markers](../samples/documents/point-markers/README.md). Earlier strict
8ppm, Splash, PDF radial and rotation failures remain at their original thresholds;
their dedicated strict visual probes were not rerun or reclassified; logical
regressions were rerun. Signature status remains
NOT_VERIFIED. Windows/macOS, GUI/HTML, PDF/UA and broad interoperability remain
unverified. No new full restore/binary reproduction, module promotion, push or
deployment is claimed.
