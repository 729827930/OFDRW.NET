# Ordinary outlines in collections carrying COLR0 / CPAL0

The collection extractor now accepts a bounded paired version0 color metadata
layout, so an ordinary glyph that already works in a standalone embedded font
also works when that same face is packaged in TTC/OTC. Previously the collection
path rejected every COLR/CPAL table before selecting any face. It does not draw
color glyphs: actual COLR base GIDs and glyf components reaching them still
refuse, including explicit CGTransform glyph mappings. No monochrome replacement,
system font discovery or similar-name fallback is introduced.

The [OpenType collection format](https://learn.microsoft.com/en-us/typography/opentype/spec/otff)
uses per-face table directories with file-relative offsets and permits shared
table data. [COLR](https://learn.microsoft.com/en-us/typography/opentype/spec/colr)
defines glyph-specific color presentations, while
[CPAL](https://learn.microsoft.com/en-us/typography/opentype/spec/cpal) supplies
palette ranges. These format facts motivate preserving the tables and checking
each face, rather than treating every glyph in the collection as a color glyph.
The paired COLR0/CPAL0 requirement is a conservative managed policy, not all
format fallback behavior or complete color-font support.

## Validation, identity and budgets

The original bounded metadata validator is now shared. Standalone SfntFont
still defers validation until outline use and keeps its Lazy base-GID/error
cache. Collection extraction validates before allocating/copying a standalone
font: whole-file absolute table extents first, then relative array extents,
versions, limits, sorted base records, layer slices/GIDs, palette indices and
CPAL range bounds. Each face supplies its own positive maxp.numGlyphs; identical
shared COLR/CPAL payloads do not grant another face a cached success.

Only the new metadata branch requires maxp at extraction time. Existing plain
byte extraction keeps its old scope and does not suddenly promise a fully valid
font. Validation-only collection calls do not allocate a base-ID array or clone
SFNT data. Header and complete bounded record-scan work are charged before the
scan/copy. Repeated failed extractions pay work; failed metadata validation does
not reserve an expanded output copy. Existing collection byte/face/table/work
and cumulative-copy limits remain, including reader-wide input/decoded-face/name
budgets. This is not a total CPU/RSS guarantee; the existing bounded standalone
Lazy metadata scan remains separate from outline DecodingWork.

After validation, the existing canonical extraction preserves all table payloads
except head.checksumAdjustment, reconstructs directory offsets/checksums and
returns owned bytes. Metadata is not stripped. Extraction/metrics acceptance is
not verification of every glyph, embedding permission or color rendering.
Reader exact PostScript-then-family selection, localized name aliases, per-path
and face identity, all-candidate validation and cached source failures are
unchanged. A malformed/unsupported candidate is never skipped to choose another.

Variable/CFF2/SVG/bitmap appearances, nonzero DSIG/signature declarations,
COLR1/CPAL1, missing pairs, malformed/out-of-budget metadata and unsupported
fonts still refuse. The separate OfdFontEmbeddingEditor/`embed-fonts` gate still
rejects these color declarations; it is not expanded by this feature. Writer
AddEmbeddedFontFace and collection CLI extraction use the new bounded extractor
and retain their existing OS/2/caller asset-right checks.

## Evidence and licenses

Pinned cfff87a210109080fbdf2bdf4025da5c3a70d3a3:
`ofdrw-font/src/main/java/org/ofdrw/converter/font/TrueTypeCollection.java` and
`ofdrw-converter/src/main/java/org/ofdrw/converter/FontLoader.java` provide the
existing collection/index/embedded-selection chain. This does not claim complete
FontBox/FontLoader or Java renderer equivalence. The collection adapter retains
its Apache-2.0 header, Collection-NOTICE and full license; it is not relicensed as
MIT. The shared original managed validator remains repository MIT code.

The small owned OFL fixture has two CFF1 faces, distinct English/Chinese names,
and a40-unit A advance difference. Each has757 glyphs, with 中 as the one color
base and 文/A as ordinary layer outlines. Source/control files, source license,
copyright and generation hashes are retained under
`tests/Ofdrw.Tests/Fixtures/CollectionMonoMetadata/`. The generator uses existing
fontTools4.61.1 and the repository's renamed OFL parent, without a font download.
[Chinese OFD samples](../samples/documents/collection-mono-metadata/README.md)
exercise shared font parts, templates, nested vectors, clips, rotated text,
annotation flattening, edits and colliding-ID merge.

Source-level tests cover table-byte preservation, all ordinary outlines,
per-face validation of shared metadata against different maxp values, bounded
failed work/copies, exact localized/case selectors, ambiguity and unknown names,
source-cache isolation, malformed unselected candidates, writer failed-ID
atomicity, real color/CG/glyf-component refusal and untouched output streams.
Measured CLI/independent results are recorded with the current receipts.

All earlier strict visual/Java/image failures retain their inputs and thresholds;
source/control equivalence within one backend is not full visual acceptance.
Signatures remain NOT_VERIFIED. GUI/HTML, Windows/macOS, PDF/UA and broad
interoperability remain unverified. No push, deployment, full restoration or
binary reproduction is part of this increment.

Final measured evidence:1370/0 logical tests and23 ordinary fresh-publish checks
pass. Targeted8/0 precedes the additional localized selector subcases included
in that full run. The only initial target failure was a test-only call to an
unavailable ResourceCatalog.OfKind helper; the compile receipt is retained.

The real clean-directory probe completes26 CLI calls:21 successes,5 expected
refusals with no refused output. FontTools compares1512 ordinary glyphs across
two extracted faces and standalone controls, cmap/metrics and every source table
except the four head adjustment bytes. Source/control PDF and both SVGs are
byte-identical; Native/Cairo two-page same-backend controls all pass tolerance0.
Pypdf reads Chinese on2 source and5 merged pages,2 Type3 fonts,34 CharProc visits
and15 vector Forms without an image fallback. Actual color-base PNG/PDF/SVG
refuse; a bad second candidate cannot be silently skipped, while explicit valid
face0 extraction remains usable. The generator reproduces6 retained fixture
files byte-for-byte in a new temporary directory on this same tool version.
60 selected earlier payloads remain byte-identical; frozen old visual failures
are inherited, not rerun. Records: `artifacts/local-increment-177/` and
`artifacts/collection-colour-177-probe/report.json`.
