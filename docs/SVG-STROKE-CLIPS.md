# Straight stroked Path clip Areas in static SVG

SVG export now accepts a bounded stroke silhouette inside a boundaryless Path
clip Area, so supported clipped documents can export instead of rejecting all
stroked clip Paths. Native/PDF behavior and the default renderer are unchanged.
This is an additive SVG subset, not a general clip or Java/Batik parity claim.

Supported original commands are M/S/L/C, positive pen width at most1e6, Butt or
Square caps, Miter or Bevel joins and no dash pattern. The existing source-space
pen expands straight segments into opaque polygons before Path CTM, Area CTM,
conditional owner CTM (TransFlag) and Boundary translation. It uses the existing
managed clipping coordinate contract; upstream AWT's normalized-coordinate
heuristics and centerline-only clipPath are not a parity oracle. MiterLimit uses
the existing managed/SVG pen ratio contract, not a claim to resolve every OFD
implementation's interpretation.

Area DrawParam/Relative supplies the pen; local Path fields override it. Pen
color/alpha does not fade the clipping silhouette. A supported stroked Clip contains exclusively unfilled stroked Path Areas.
Their source polygons are mapped to world coordinates and normalized to one
winding before forming a single nonzero path. This unions their silhouettes;
separate Clip groups still intersect. Mixing a stroked Area with filled Path or
Text silhouettes in the same Clip, including one Path with Stroke+Fill, refuses
explicitly. Filled-only Clip groups retain their NonZero/Even-Odd rule. A ClipSet
with a stroked Path selects geometric clipPath for its groups and Composite
viewports. Previously accepted pure filled Path sets retain their prior mode.

Round caps/joins, dash arrays, hairlines, curves/arcs, bare moves, zero-length
subpaths, mixed filled unions, singular/unstable transformed stroke contours,
unknown properties and unsupported nested/Boundary clip constructs
refuse explicitly. This does not enable stroked Text clipping. Caller output
remains unchanged on pre-output validation failure; output-stream I/O failures
retain their existing partial-write boundary.

The Converter already depends on Graphics; an internal friend assembly reuses
its original MIT stroke geometry without a new dependency, public API, native
backend or system permission. Every source/output point pays work and a shared
65,536-point SVG stroke-expansion cap. World transform/copies and exact
double-dyadic determinant/area signs also consume bounded work. Exact signs of
the final round-trip-serialized double coordinates prevent rounded determinant
cancellation from reversing an Area or letting reflected Areas cancel one
another. Collapsed contours or orientation inconsistent with the exact frame
refuse, rather than silently disappearing. Existing128 Clip/128 Area,200k nodes,64Mi work
and16MiB encoded output budgets still apply. These are bounded operation limits,
not a total RSS/CPU guarantee.

Pinned upstream cfff87a210109080fbdf2bdf4025da5c3a70d3a3: Area.java exposes
DrawParam/CTM and CT_Path; CT_Path.java exposes Stroke/Fill/Rule; CT_DrawParam.java
models Relative and nearest parameter precedence. CT_Clip.java describes Area
unions. AWTMaker.clipPath builds the centerline and skips Text, and therefore
cannot independently validate this managed stroke silhouette extension.

The owned Chinese sample contains two pages, template and nested Composite,
Miter/Bevel/Square and miter fallback, diagonal segments, a pure-stroke ring with a filled Even-Odd analytic control,
transparent gradients, both TransFlag values, mirror/shear, duplicate/rotation
and colliding-ID merge. Independent control contours are specified analytically,
including the diagonal's exact normal(-8,6)/10*2; a separate raw-OFD/FontTools
reader consumes only those filled control paths. No product stroke expansion
or product pixels are input to that independent reader.

See the sample README for measured results. The original93 input combines Stroke+Fill and its exact refusal assertion
remains. New positive pure-stroke inputs and mixed-group rejection subcases
cover the newly defined subset; no old93 assertion was weakened. All historical failure
receipts remain unchanged. The separate text-clip investigation is documented
in [TEXT-CLIP-DIAGNOSIS.md](TEXT-CLIP-DIAGNOSIS.md); it did not establish a default
Native/PDF fix. Full API/module equivalence, full visual acceptance, Windows,
macOS, GUI/HTML, PDF/UA and broad interoperability remain incomplete. Signatures
remain NOT_VERIFIED. No push/deployment is part of this work.

The first broad draft passed its managed6 cases and1355 logical checks, yet
independent SVG pixels exposed1158/1128 differing channels, max167. This original
mixed-fill input, output and failure receipt remain under
`artifacts/svg-stroke-clip-175-probe/`. Separate use references did not remove
the problem; joining pure stroke pieces reduced errors but did not eliminate
them. This evidence motivated the explicit mixed-group refusal and one-path
representation, rather than a changed reference or tolerance. The subsequent
full1354/1355 failure was a temporary93 positive assertion incompatible with
that restriction; the original refusal assertion was restored exactly. The
new supported fixture is saved separately and cannot replace the original
failure. A test-only compact SVG tokenizer failure is also retained.

Final code:1355/0 logical tests,23 ordinary clean-publish checks,16 real CLI
calls (14 successes and2 expected atomic refusals: Round cap and the retained
original mixed input). Pypdf reads2+2 source/control and5 merged pages with
expected Chinese source text. Independent raw SVG membership sampling compares
200,000 points in10 groups per page,400,000 total, with no differing membership.
This is sampled evidence, not a continuous proof. Whole SVG pixels still fail:

| Strict comparison | Page1 channels/max | Page2 channels/max |
|---|---:|---:|
| Source SVG vs independent analytic SVG |148/7|118/7|
| Control SVG vs independent analytic SVG |0/0|0/0|
| Native source vs analytic control |0/0|0/0|
| PDF Cairo source vs analytic control |145/7|125/7|
| Native vs independent SVG |1408/26|1329/42|
| PDF Cairo vs independent SVG |194/9|267/9|

The final probe exits1 because8 of12 strict pixel pairs fail; expected CLI
refusals are not counted as visual passes. Remaining raster boundary differences
are not fully attributed. Final records are in
`artifacts/svg-stroke-clip-175-final-probe/report.json`.47 selected historical
fixture outputs (including174) remain byte-identical; unchanged earlier strict
receipts are inherited, not rerun. No new full restoration or published-file
binary reproduction was performed.
