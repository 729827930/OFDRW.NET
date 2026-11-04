# Ordinary outlines in fonts carrying COLR0 / CPAL0

Some embedded fonts contain both ordinary glyphs and a small set of color glyphs.
The old outline gate rejected the entire font whenever COLR or CPAL was present.
`SfntFont.GetOutline` now admits an ordinary requested GID after validating the
paired version0 metadata, using the same existing glyf/CFF1 decoder. A GID in
the COLR base-glyph records explicitly refuses; there is no silent monochrome
fallback for its color presentation. A layer GID that is not itself a color
base remains an ordinary outline. Conservative glyf component traversal also
refuses color-base components, even inside a nonbase parent.

The selected per-GID interpretation follows the base-record mapping described
by Microsoft's [COLR specification](https://learn.microsoft.com/en-us/typography/opentype/spec/colr).
The [CPAL specification](https://learn.microsoft.com/en-us/typography/opentype/spec/cpal)
defines the palette extents and shared color records. This is a deliberately
bounded managed policy, not a claim of full color-font or Java renderer parity.
Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`,
`ofdrw-converter/src/main/java/org/ofdrw/converter/FontLoader.java`,
`loadFontSimilar`, tries embedded data before similar/default replacement.
The managed renderer still performs no system scan or automatic replacement.

## Validation and limits

Both tables must exist, version0, with nonempty base/layer/palette/color records.
Headers, table-relative extents and array separation are checked before reading
records. Base GIDs must be valid and strictly sorted; every base layer slice
and layer GID/palette index is validated, including unused records. Palette
index0xffff is a valid foreground declaration, although actual color drawing
still refuses. Shared layer slices and shared/overlapping CPAL palette ranges
are legal and accepted. Only the structural base/layer arrays may not overlap.

Per font there are at most16,384 bases,256 palettes,4,096 entries per palette,
and uint16-bounded65,535 layer/color records. Existing source/table limits
(default32MiB/256 tables) remain. Validation is O(bases+layers+palettes), without
expanding every layer slice. A thread-safe Lazy caches the bounded base-GID
array or the validation exception once per font, with no cloned raw tables.
This metadata scan/index is separately capped; it is not included in the old
outline-only `DecodingWork`, nor a promise of total CPU/RSS accounting.

Load/metrics stay deferred: malformed/unsupported color metadata is detected on
outline use. Missing pairs, empty metadata, COLR1/CPAL1, variable/CFF2/SVG/bitmap
appearances and actual color-base glyphs remain unsupported. Increment177 adds the separate [collection extraction/selection subset](COLLECTION-MONO-METADATA.md).
`embed-fonts` tool admission and all existing font/shaping limits remain unchanged. This feature does not enable emoji shaping,
color rendering, general composites, group opacity or full font APIs.

## Actual verification

[Two-page Chinese source/control samples](../samples/documents/mono-colour-font/README.md)
use an owned, renamed OFL CFF1 derivative. It declares 中 as a color base but
draws only ordinary text, including the separate layer glyphs 文 and A.
The tests exercise templates, a reusable vector, clips, HScale, rotated text,
page duplication/quarter-turn and document merge. Both character lookup and
explicit CGTransform reaching 中 refuse; PDF/SVG stream preflight leaves an
existing stream untouched, and CLI refuses without creating a target file.

Targeted7/0, full logical suite1335/0 and23 ordinary published checks pass.
The actual clean-directory probe has18 CLI calls:14 successful and4 expected
color refusals. FontTools independently compares756 nonbase outlines, cmap and
metrics, and confirms the base/layer/palette declarations. Pypdf independently
reads Chinese on2 source and5 merged pages and inspects Type3 CharProcs/vector
Forms without an image fallback. Source/control PDF bytes and both SVG pages
are identical. Both pages have native and Cairo same-backend whole-buffer
comparisons at200x160, original tolerance0, all zero. These are ordinary-glyph
admission checks, not native/PDF cross-backend or full visual acceptance.

Old168 SVG1/1/2max1,167 ideal-circle96/max8, default8ppm and other Splash,
radial/rotation/image/Java failures retain their original records and thresholds.
They are inherited, not rerun. Signatures remain NOT_VERIFIED. Windows/macOS,
GUI/HTML, PDF/UA and broad interoperability remain unverified. No new full
restore, binary reproduction, module completion, push or deployment is claimed.
Evidence: `artifacts/local-increment-172/` and
`artifacts/mono-colour-172-probe/report.json`.
