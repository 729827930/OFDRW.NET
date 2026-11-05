# Explicit legacy TrueType kerning

`SfntFont.ShapeSimpleHorizontal` and the writer's explicit shaped-text methods
now apply a legacy `kern` table when the font has **no GPOS table**. This fixes
old TrueType fonts whose pairs such as AV previously used unadjusted widths.
Ordinary text writing, measurement, Flow wrapping and externally declared OFD
positions retain their existing behavior; this is not automatic document reflow.

The bounded parser accepts version0, horizontal format0, additive and override
subtables. Adjustments apply to adjacent glyphs after the existing GSUB liga
step, in font units, before final size scaling. They are represented in the
left glyph's advance. The whole table is validated, including unused pairs.
GPOS presence takes precedence even when its selected script has no kern
feature; the two sources are never added together.

Apple versions, class formats, vertical/minimum/cross-stream flags, reserved
flags, unsupported versions and CFF legacy kerning refuse explicitly. CFF can
still use the existing GPOS path. This does not add contextual/mark positioning,
BiDi, complex scripts, variable shaping, arbitrary language selection or full
font-discovery/API parity.

## Bounds and semantics

At most32subtables and65,536total pair records are admitted. Exact subtable and
table extents, search fields, sorted unique glyph pairs and glyph ranges are
checked. Duplicate pairs across subtables are intentionally allowed: ordinary
values accumulate; override replaces that pair's accumulated value. Zero-pair
subtables with zero search fields are admitted. Existing16,384UTF16 text and
1,000,000shaping-work limits remain; table work is reserved before processing
its pairs. Returned run data and caller font bytes remain independently owned.
Malformed explicit shaped writes do not append a text object.

The primary [OpenType kern specification](https://learn.microsoft.com/en-us/typography/opentype/spec/kern)
defines format0, signed pair values, additive/override coverage and the CFF
exclusion. The fixed upstream OFDRW source
`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`,
`ofdrw-font/src/main/java/org/ofdrw/font/Font.java`, exposes per-character width
maps and AWT font handling. This is a managed shaping dependency adaptation,
not a claim that the Java Font API or every upstream module is now equivalent.

## Actual validation and retained differences

`LegacyKernTests` covers spacing, overlapping pairs, ffi ligatures, additive and
override behavior, GPOS precedence, malformed ranges/flags/glyphs, every kern
prefix truncation, count limits and failed-write isolation. A metrics-only
synthetic font exercises62,700valid pairs and66,000rejected pairs; it is not used
as a renderable font. A Chinese two-page form uses an owned rectangle font for
Latin text and the existing separately licensed OFL Chinese subset. Explicit
manual position controls exercise alpha, affine transformation,90degree text,
page rotation/duplication and merge.

The published CLI runs with an empty executable PATH. FontTools4.61.1 parses the
independent fixture pairs and an explicit spec accumulation oracle matches all
18runs. HarfBuzz10.2.0 matches glyph IDs, clusters, origins and total advance in
14of18runs. Four override runs **remain strict failures**, and the combined
independent probe exits1. No tolerance or original expected value was changed.
For AV, ordinary-120 followed by override-25 produces1175units; HarfBuzz produces
1055, matching accumulation of both adjustments instead of replacement.

The inspected [HarfBuzz10.2.0 format0 application](https://raw.githubusercontent.com/harfbuzz/harfbuzz/10.2.0/src/hb-aat-layout-kerx-table.hh)
passes the cross-stream flag to its kerning machine, while its
[machine adds split advances and an offset](https://raw.githubusercontent.com/harfbuzz/harfbuzz/10.2.0/src/hb-kern.hh).
The observed four mismatches agree with that additive path. This evidence is
limited to the inspected10.2.0 source and installed10.2.0 run; it is not a
claim about all HarfBuzz builds or fonts. Raw positions and original failures
are preserved in the verification JSON. Comparing origins avoids falsely
rejecting equivalent advance/offset representations; it does not hide a
placement difference.

Thirty Native/RSVG/Cairo same-backend actual-versus-manual-control image pairs
are zero-difference, and20PDF pages retain the Chinese heading and AVA text.
This is not cross-backend visual equality. Old TIFF/GIF/PNG/JPEG/Splash/Cairo
failures remain at their original gates. Windows/macOS, GUI/HTML, PDF/UA,
broad interoperability and cryptographic signature verification remain unverified
or unfinished. Signature inspection remains NOT_VERIFIED.

Run the standalone suite filtered to `LegacyKernTests`, then
`scripts/acceptance_legacy_kern.py` using the locally published CLI and its
fresh test assets. Fixture generation is in
`tests/reference/generate_legacy_kern_font.py`. No Java runtime, HarfBuzz or
FontTools is a product runtime dependency. HarfBuzz is only an installed
independent test reference; no source was copied into the implementation.
