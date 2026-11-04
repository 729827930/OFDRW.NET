# Ordinary glyphs with color metadata

These two renamed **OfdrwMonoMetadata** CFF1 fonts derive from the existing
[OFL CJK fixture](../LayoutFont/provenance.json). The adjacent OFL.txt and
COPYRIGHT.txt apply to both font files, separately from the repository code MIT
license. The original CJK source/copyright/provenance chain remains unchanged.

`Regular.otf` adds one COLR0 base glyph for 中, with layers 文 and A and a CPAL0
palette. `Control.otf` is the same renamed font without those two tables.
This is a test asset for preserving ordinary glyphs while refusing actual color
presentation; it is not an example of color-font rendering. Family/PostScript
and CFF names are renamed, and existing glyph programs/cmap/metrics are kept.

Regenerate with `python3 tests/reference/make_mono_colour_metadata.py` using the
existing test-only FontTools4.61.1. No download or font installation is needed.
`provenance.json` binds the source and both output hashes. All756 nonbase glyph
outlines are independently compared using FontTools RecordingPen; the managed
tests also compare their exact commands and metrics against Control.
