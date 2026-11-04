# Non-cardinal canvas rotation

`VectorCanvas.Rotate(double degrees)` accepts finite angles from -360 through 360. It rotates clockwise in OFD's downward Y coordinate system, around the local origin, before the existing CTM. Translate to a pivot first when needed. `Rotate(int)` remains available and delegates once; 0/90/180/270 keep their original exact matrices. Negative cardinals and ±360 also use exact matrices. Other angles use managed double `sin`/`cos`; a nonzero angle whose radians underflow to zero refuses.

The pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, `ofdrw-layout/.../canvas/DrawContext.java`, implements `rotate(double)` with degree-to-radian conversion and a local rotation multiplied before the current matrix. `.../edit/WatermarkDrawer.java` uses it for slanted text. This supplies that drawing prerequisite; it does not implement the complete watermark drawer, annotation layout, shaping, or Java trigonometry bit parity.

Rotation keeps the current path unchanged and affects subsequent paint snapshots. Save/Restore, captured polygon clips, global alpha, source-space pens, explicit-font text and PNG images retain their existing semantics. A captured clip remains in canvas coordinates; it does not rotate again when later paints rotate. The fixed viewport still clips content. Failed rotation consumes one existing operation/work charge and leaves the transform and prior paints unchanged. Existing matrix, coordinate, paint, storage and work limits remain active; no new cache or unbounded recursion is introduced.

The published sample command accepts an optional angle:

```sh
dotnet run --project samples/Ofdrw.Cli -c Release -- create-vector-canvas /tmp/rotated.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf 37.5
```

Omitting the angle retains the previous 90° sample. In this execution environment SDK callers first source `/tmp/ofdrw-env42.sh`, retain its existing CLI Home and explicitly set `DOTNET_GENERATE_ASPNET_CERTIFICATE=false`.

Targeted tests cover exact cardinals and the old integer method signature, known non-cardinal geometry and composition, clip/save/paint snapshots, failed-operation charging and actual mixed Chinese text/image/path drawings in nested vector resources and templates. The independent probe uses 80-digit decimal Taylor-series trigonometry to check serialized OFD matrices, then supplies independently rounded matrices as same-backend Native/PDF/SVG controls. Geometry comparison has an explicit numeric bound; pixel comparisons retain zero tolerance. Published CLI optional/default inputs, PDF search text, editing/rotation/merging and failed output preservation are checked separately. See [Chinese sample and commands](../samples/documents/canvas-rotation/README.md).

The original ExtractText API reads direct page text and does not expand template/vector text; this change does not alter it. The sample checks the renderable sequence and independent PDF text for those placements. Prior strict visual failures, platform/GUI/PDF-UA uncertainty, `NOT_VERIFIED` signature status and blocked HTML display remain. No full cross-backend visual, watermark, Java API, or cross-platform trigonometric parity is claimed. Inventory counts remain source mappings: 14 modules (0 Complete/9 Partial/5 Pending), 570 main Java files (0 Complete/212 Partial/358 Pending), not a feature completion percentage.

One new strict observation remains **failed**: Native rendering after a page quarter-turn versus transposing the original Native image differs in two red channels by 1, at output pixels (88,97) and (79,108), tolerance 0. Independently supplied high-precision matrices reproduce the same discrepancy; source/control outputs after editing are exact. Removing the image and stroked path still reproduces it with clipped translucent CFF Chinese text alone. This isolates the observed orientation behavior without establishing its exact numerical root or a safe renderer fix. The probe completes the other checks, writes `semanticWorkflowsPassed=true` but `functionalPassed=false`, and exits 1 while this strict pixel gate remains false. Neither its threshold nor reference pixels are changed.
