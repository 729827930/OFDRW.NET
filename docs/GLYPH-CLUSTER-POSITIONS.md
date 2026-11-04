# Positions after a source cluster becomes one glyph

This fixes a display/conversion defect in existing single-output `CGTransform`
clusters. For source `ABCD`, mapping `AB` to one glyph and `CD` to another with
`DeltaX="12 13 14"` must place the two output glyphs at X=0 and12. The previous
native/PDF/SVG path placed the second at25 by taking the third source scalar's
position. The same mistake affected DeltaY and ordinary glyphs following clusters.

The renderers now take positions by the **output glyph ordinal within each
TextCode**. They reuse that TextCode's already validated position prefix, reset
the ordinal for the next TextCode, and advance it even for an empty outline.
Source ranges remain unchanged: a glyph representing `AB` still retains `AB` in
PDF ToUnicode and source-text APIs. No source characters, IDs, glyph IDs, XML
declarations, deltas, source font or object transforms are rewritten by this fix.
Native outlines, PDF outlines/search text and SVG use the corrected positions.

This is based on pinned
[AWTMaker.java](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-converter/src/main/java/org/ofdrw/converter/AWTMaker.java)
at `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`: the original first consumes source
CodeCount into an output glyph list, then indexes DeltaX/DeltaY with drawOffset.
`GlyphClusterPositionOracle.java` uses the directly compiled original declaration
model/CGTransformMap and independently expresses this ordinal arithmetic. It is
not a complete original AWT renderer or proof of general Java pixel equivalence.
FontTools independently supplies glyph IDs/empty-outline information; pypdf checks
the actual PDF glyph matrices against the numerical positions.

Every mapped cluster must now remain within one TextCode. A legacy cluster that
crosses separately positioned TextCodes explicitly refuses, rather than consuming
characters with ambiguous positions. A surrogate pair split between TextCodes
also refuses. A bounded UTF-16 owner index makes this lookup linear in source
length plus declaration work, avoiding declaration-by-TextCode quadratic scans.
Its units are charged to the existing local1MiB and caller work budgets. The
16,384 single-output declaration/TextCode floor is exercised without raising caps.

The [batch restrictions](GLYPH-BATCHES.md) remain: equal-count BMP batches within
one explicitly positioned TextCode; a batch TextObject still refuses CR/LF and
count-changing-map mixtures. This change adds neither general many-to-many shaping
nor a new automatic advance-width policy in159. Defaults still retain the
managed zero-step behavior;162 separately adds an explicit
[font-width compatibility option](TEXT-ADVANCE-MODES.md), preserving the original
default and the conflict between upstream model and AWT behavior.
Explicit origin inheritance, repeated-delta expansion, HScale and
glyph direction rules are unchanged. Complex scripts, arbitrary font replacement,
general line-break shaping and complete Java API/format parity remain unfinished.

## Verification and retained failures

- The pre-fix targeted suite reproduced six failures. After the fix eight
  targeted cases pass, including mixed ordinary/collapsed glyphs, both axes,
  empty outlines, empty TextCodes, origin inheritance, four directions, repeated
  deltas,16,384 declarations, template/Composite/PageBlock and editing/merge.
- Full standalone suite: **1,253 tests, zero failures**. Published acceptance:
  **23 checks** on Linux/SDK10.0.403, env42 and disabled certificate generation.
- On the exact original adjacent-cluster OFD/control inputs, the old published
  native output fails tolerance0 with **1,278 differing channels/max255**. The
  original input, old output and false result remain. Corrected output matches
  the independently constructed nominal glyph control.
- Six real Chinese/English scenes include mixed text, multiple TextCodes,
  mapped supplementary Unicode, empty space glyphs and90° direction. Six native
  and12 same-PDF-backend pairs (Cairo/Splash) are zero-difference; SVG trees match
  excluding only source-Unicode metadata. PDF matrices are independently checked
  at the exact declared local positions, and extraction retains original Unicode.
- Real CLI editing/rotation and merge yield3/5-page PDFs with preserved source
  Unicode and two more zero-difference native control pairs. Total independent
  work:69 CLI calls, including3 expected refusal exits;24 external PDF renders
  and6 limited Java arithmetic-reference calls. Refusals are not visual passes.
- Plain/equal-batch old/new writer ZIP and native output remain byte-identical.
  The shaped sample generator uses a fresh random DocID, so its raw ZIPs differ;
  every other part is byte-identical, OFD.xml differs only in DocID, and native
  output is unchanged. The initial invalid raw-ZIP assertion is retained.
  Early PDF-coordinate probe assertions also remain: they incorrectly treated
  grouped TJ text as one glyph, then included the next TextObject. The final
  check reads visible matrices selected by the first object's independently
  known font units/size/HScale/direction. No input or pixel threshold was changed.

Replay: `scripts/acceptance_glyph_cluster_positions.py`; small OFD/PDF/native
samples are in [glyph-clusters](../samples/documents/glyph-clusters/README.md).
All pre-existing unrelated full-library visual gates remain failed at their
original thresholds. Signatures remain NOT_VERIFIED; Windows/macOS, GUI/HTML,
PDF-UA and broad OFD interoperability remain unverified. No full restore, new
bundle, upload or deployment was made. The local Git source and prior baseline
are preserved; this is a bounded product fix, not a completed module.
