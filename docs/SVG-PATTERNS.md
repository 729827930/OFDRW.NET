# Bounded vector pattern fills in SVG

SVG export now accepts the existing managed `Object/Normal` pattern subset, so
these patterned documents can convert through `SvgPageExporter` and `export-svg`.
No new option or graphics model is required. The existing Native/PDF algorithms
and source pattern data are unchanged.

Each cell contains one simple, opaque directRGB8 polygon, up to64vertices, with
the existing cell dimensions, effective step-clamping and invertible pattern
CTM. The converter emits finite compound vector ink under the owner's geometric
clip. Its child transform applies the lattice CTM; the enclosing group applies
the object/Boundary frame. Gaps and negative lattice indexes remain. One compound
fill applies object×color opacity once; the owner's stroke is separate with its
own color and alpha. Nested Composite/viewports and caller clips use geometric
clipping for this new paint, as the existing gradient/text routes already do.
It emits paths rather than a cached raster texture or unrestricted SVG pattern
server. Reflection methods other than Normal, Page-relative lattices, complex/
translucent cells, general inherited patterns, text/image pattern paints and
unlimited tile expansion remain unsupported.

The pinned source `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` has
`SVGMaker` inheriting `AWTMaker` path-pattern paint and `SVGExporter` delegating
through Batik. That implementation rasterizes cells/steps before texture filling.
This is a bounded vector dependency adaptation of its useful subset, not Java/
Batik output, bitmap sampling or full API/module parity. The SVG clipping and
coordinate model follows [SVG1.1 paint servers](https://www.w3.org/TR/SVG11/pservers.html#PatternElement).
No upstream renderer or third-party codec source was copied. Original MIT and
actual Apache-source notices remain distinct; sample fonts retain OFL/COPYRIGHT.

Admission keeps the existing64Mi abstract work,500000commands,4MiBsingle-path
and16MiBoutput caps, plus at most1000000conservatively counted cells. The finite
enclosure inverts the exact rational composition of the emitted binary64 lattice
and object matrices; rectangle endpoint addition, step division and signed
floor/ceil are exact too. No rounded inverse is repaired by an arbitrary epsilon.
One additional cell at either end covers edge ownership and bounded local point
rounding. Absolute determinant must be at least1e-12 and its ratio to the square
of the largest linear coefficient at least1e-12. Ill-conditioned combinations
refuse. Local coordinates must fit±1M and transformed points±1B. Arithmetic has
8192bit operands and precharged operation/normalization work. These are numerical
and processing envelopes, not whole-process RSS, wall-clock or arbitrary-CTM
pixel guarantees. Original stream/file failure handling and ownership remain.

Independent review found and closed two actual admission defects before delivery:

- Cell commands were checked before the owner's commands, allowing499995+6 to
  exceed500000. The same input now refuses before expanded geometry allocation,
  with a dedicated under1MiB refusal check. The original failure is retained.
- A cancellation-prone inverse used double determinant2 instead of exact
  390625/262144 and omitted a mathematically intersecting cell(-41,41).
  Exact enclosure and the conditioning refusal close that counterexample.
  This is a mathematical admission reproduction, not a claimed visible-pixel
  failure on the tiny declared Boundary.

The initial Chinese fixture also exposed missing geometric clipping selection:
10nominal-reference pairs differed by246/256channels, max56/58. Replacing the
five masks in one retained SVG with geometric clips isolated that cause at
tolerance0; the production predicate was then fixed. All original failed bytes
are kept by content hash. Final published output is compared against the same
raw-OFD/Fraction/FontTools reference and original zero gate, not a revised image.

Final SDK10.0.403/Linux results:8targeted cases and1569full functional tests pass;
ordinary acceptance23expected-exit checks pass. The published CLI probe has38calls
(28success/10expected refusal),15exact whole-SVG raster pairs covering five
lattice variants, Chinese two-page source, three-page edits and five-page merge.
All10PDF pages retain matching source Unicode. The unchanged historical44affine
files now export SVG; two old nonpattern radial SVGs retain exact bytes. Original
43/44native precision assertions remain in the passing full suite. This does not
assert cross-backend equality or resolve any unrelated historical visual failure.
The CLI negative case labelled `command-count` actually hits its conservative
cell cap under the combined CTM. It is not separate proof of the command cap;
the dedicated owner+499995unit counterexample establishes that admission check.

Remote CI for the prior pushed commit could not be verified: Actions run-list
reading returned Forbidden. No alternate credentials/path or retry was used;
an empty legacy status list is not a CI pass. Signatures remain `NOT_VERIFIED`;
Windows/macOS, GUI/admin-restricted HTML, PDF/UA and broad interoperability remain
unverified here. Whole14-module migration and whole-library visual acceptance
remain incomplete. No deployment or new full restore copy is part of this work.

[Small samples, initial failures and counterexamples](../samples/documents/svg-pattern/README.md).
