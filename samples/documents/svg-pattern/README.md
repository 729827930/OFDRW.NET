# Vector pattern SVG documents

Owned MIT polygon cells exercise spacing gaps, negative indexes, quarter-turn,
reflection, shear and translation. `source.ofd` has2Chinese template/Composite
pages; `edited.ofd` rotates/duplicates to3, and `merged.ofd/pdf` has5pages.
`case-0..4` retain the simple lattice variants. Matching `-control.svg` files
come from the raw-OFD/Fraction/FontTools fixture reader, never from product SVG.
Font assets in OFD/PDF keep OFL.txt and COPYRIGHT.txt.

`validation.json` records38CLI calls(28success/10expected refusal),15strict0
pixel pairs and10PDF text pages. It verifies this bounded new slice, not all
Java/Batik/OFD or cross-backend pixels. Older failures remain unchanged, including
the prior17JPEG strict failures; wholeLibraryVisualPassed is false.

`initial-failures/manifest.json` maps the original10failed pairs to19unique
content-addressed SVG/PNG files. Those inputs/references/gates were not changed.
`source-1-geometric-ablation` records the mask-to-geometric-clip isolation; final
real product output closes all15original comparisons after the predicate fix.

`command-before.xml` retains the combined500001command regression and
`inverse-before.xml` the missed-cell admission regression. Both now pass their
same-input refusal assertions. `inverse-counterexample.json` contains the exact
arithmetic proof, explicitly without a claimed visible-pixel reproduction.
See docs/SVG-PATTERNS.md for numeric, cell and work limits.

Replay using ordinary acceptance assets and `scripts/acceptance_svg_pattern.py`.
The independent fixture reader is `tests/reference/ofd_svg_pattern_control.py`;
unsupported fixture constructs refuse. No browser, outside assets or deployment
is used. Remote Actions results remain unknown after the run-list read was denied.
