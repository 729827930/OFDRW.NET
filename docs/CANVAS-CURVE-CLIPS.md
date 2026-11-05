# Canvas quadratic and cubic clip capture

`VectorCanvas.Clip()` now captures filled NonZero paths made from M/L/Q/B/C commands.
Every endpoint and quadratic/cubic control point is transformed with the current CTM
at capture time, using the existing binary64 affine arithmetic. The stored clip retains
its Q/B commands; no flattened approximation is written into the OFD. Subsequent paint
CTM changes do not transform the captured clip again (`TransFlag=false`). The fixed
canvas viewport still bounds the result.

This follows pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`,
`ofdrw-layout/src/main/java/org/ofdrw/layout/element/canvas/DrawContext.java`:
`clip()` clones and transforms the current path (lines228..240); `transform()` maps
both Q pairs and all three B pairs (lines1347..1389). No Java implementation was copied.
The original managed Native, PDF and SVG backends already handle filled curve clips;
this change closes their Canvas producer gap. It does not change renderer sampling,
PDF mask representations, or existing visual thresholds.

Existing semantics remain: a new clip replaces the previous one; Save/Restore captures
both clip and current path; a null path does nothing. Contours close implicitly for
fill. Every contour must have three noncollinear endpoint/control witnesses, a bounded
conservative admission rule, **not a proof of nonzero filled area**. Empty, collinear,
underspecified and transformed out-of-range paths refuse before replacing the old
clip. Failed operations still consume operation/work quota. All commands, operands,
serialization and stored paint snapshots retain existing budgets. Arcs and arbitrary
filled path APIs are not added. `ClipSet.Compile` and `PolygonRasterizer` remain
polygon-only; consumers requiring curves use `PageRasterizer`/PDF/SVG.

The test replaces one former valid-Q Unsupported assertion with a same-input positive
wire assertion and independent analytic inside/outside coverage checks away from the
curve edge. Other invalid-path checks remain. Explicit affine Q/B coordinates are
compared to independently calculated Decimal values, then to raw generated OFD clips.
Chinese templates mix path/image/text clips and exercise source and all merged pages
against literal pre-merge controls. These are same-backend comparisons, not a claim of
cross-backend or full Java equivalence. The first4/5 targeted record is retained: a
small test font lacked U+8868 in the unchanged Chinese header. The existing licensed
LayoutFont fixture covers the same text; no missing-glyph fallback was introduced.

Actual final reruns: targeted5/0, full suite1490/0, ordinary acceptance23 checks and
37 specialized published CLI calls (35 successes,2 expected refusals with absent/existing
output protection). All21 source/merged Native/Cairo/RSVG same-backend pairs are zero
at tolerance0, and all seven compared source/merged occurrences have the expected
complete Unicode, physical dimensions and page mapping. No browser was used. The only
post-build source edit clarifies the XML documentation as binary64 rather than exact
real-number arithmetic; executable code is unchanged after these runs.

For example, with an existing `FixedPageBuilder page` and `FlowImageAsset image`:

```csharp
var canvas = new VectorCanvas(new Box(0, 0, 80, 50));
canvas.MoveTo(10, 5).LineTo(60, 5).QuadraticTo(70, 5, 70, 15)
    .LineTo(70, 35).CubicTo(70, 42, 60, 45, 50, 45)
    .LineTo(10, 45).ClosePath().Clip();
canvas.DrawImage(image, new Box(0, 0, 80, 50)).DrawTo(page);
```

See `CanvasCurveClipTests`, `scripts/acceptance_canvas_curve_clip.py` and
`artifacts/local-increment-197`. Existing PNG16/Pillow, JPEG/GIF/TIFF, Cairo/Splash and
other strict visual failures remain, as do cryptographic NOT_VERIFIED and untested
Windows/macOS/GUI/PDFUA/broad interoperability. No browser, push or deployment.
