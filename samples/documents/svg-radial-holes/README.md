# SVG radial inner-hole samples

`source.ofd` contains two Chinese pages with templates, direct and inherited radial
paint, nested Composite, local clipping and shear. Positive-inner Extend0 keeps only
the annulus; Extend2 retains the outer padded color while leaving the inner hole clear.
The original source image predicates for hole/annulus/exterior pass in Native, Cairo
and RSVG; this does not establish full-image equality across those renderers.

`merged.ofd`/PDF follows edited pages1/2/3 then original pages1/2. Edited pages1/3 are
rotated90 degrees. Complete PDF Unicode for all seven source/merged occurrences agrees
with the separate raw-OFD/FontTools reference, including Chinese text. The independent
fixture reader constructs its own far enclosure and never reads the product SVG to
make a reference. Product and reference SVGs/images are both retained.

**Strict validation is not all passed:** `validation.json` has five zero RSVG pairs,
while `merged-1` and `merged-3` each differ by20 channels/max5 at tolerance0. The probe
exits1. Original comparisons remain unchanged. Files named `isolated-*` are distinct
diagnostic copies: removing new extent references or expanding only the product outer
enclosure produces zero. These observations do not replace the original reference,
relax its threshold or prove a unique backend cause.

`coordinate-guard.json` records the final runtime version's actual precision-bound
regression and exact replay of seven normal/three legacy SVG byte streams. The pre-guard
version accepts `enclosure-overflow.ofd`, whose padded world-space extent exceeds the
old coordinate bound; the final version rejects it before output. `pre-guard-overflow.svg`
is evidence of that old acceptance, not an accepted final sample.
`unsupported-eccentric.ofd` is the genuine unsupported-paint negative control;
`existing-output-sentinel.bin` is preserved target data, not an exported SVG. Legacy
SVG bytes are referenced in the original `svg-radial-extents` directory without new copies.

Geometry/scripts are repository-authored. Existing embedded CJK font copyright and OFL
are retained under [Licenses](Licenses/). No renderer implementation is distributed.
Support limits and primary format evidence: [SVG-RADIAL-HOLES.md](../../../docs/SVG-RADIAL-HOLES.md).
No browser, push or deployment was used; earlier visual failures remain.
