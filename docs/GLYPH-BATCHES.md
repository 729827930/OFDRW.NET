# Explicit glyph batches

OFD text can retain its original Unicode while selecting different glyph IDs from
its embedded font. The reader/renderers now accept bounded `CGTransform` batches,
and the fixed writer can replace or clear those declarations without replacing
the source text. Native rendering, vector PDF and SVG share the same validated
mapping plan. PDF search/extraction retains the original Unicode, even when the
chosen glyphs look different. This is not OCR, visible-text recognition or redaction.

```csharp
// font must be an embedded font added to this FixedDocumentBuilder.
page.AddText("ABC", new Box(10, 10, 75, 25), font, 7,
    y: 14, advances: [12, 13]);
page.SetLastTextGlyphTransforms([
    new OfdGlyphTransform(0, glyphIdsForChineseAndA, codeCount: 3)
]);
// Remove declarations, keeping the same source Unicode, IDs and positioning.
page.SetLastTextGlyphTransforms([]);
```

`OfdGlyphTransform` copies its input and returns detached XML snapshots.
`SetLastTextGlyphTransforms` replaces the complete declaration list on the last
direct TextObject. Page, nested PageBlock and Composite builders expose it;
template builders use the page API. Validation finishes on a bounded clone before
the writer commits the replacement. Ordinary invalid input does not consume object
IDs or modify the previous object. An empty list clears the mappings. Nonempty
lists require this writer's embedded font; no system font search or substitute
font is used to interpret glyph IDs.

## Supported rendering subset

- Existing one-glyph clusters include a multi-unit Unicode scalar or source
  cluster mapped to one glyph. Their output-ordinal positioning defect is now
  fixed as described in [GLYPH-CLUSTER-POSITIONS](GLYPH-CLUSTER-POSITIONS.md).
- A new batch contains 2–256 glyph IDs and must have equal `CodeCount` and
  `GlyphCount`. Its range stays within one TextCode. That entire TextCode must
  contain BMP characters and explicit nonblank `DeltaX`; optional `DeltaY` uses
  the existing positioning parser. No automatic advance-width estimation is added.
- `CodePosition` is a zero-based UTF-16 offset across the TextObject's TextCodes.
  Scalar boundaries, ranges, duplicate/overlapping declarations and actual font
  glyph bounds are validated. Missing CodePosition is rejected. Declaration order
  does not change positions. Raw declarations remain intact through page editing
  and merging; only the rendering plan expands a batch into one-glyph entries.
- A TextObject containing a batch cannot also contain a count-changing cluster
  or CR/LF. One-to-many/general many-to-many mapping, supplementary characters
  within a batch's TextCode, and batches spanning TextCodes explicitly refuse.

The pinned Java AWT renderer advances by **output glyph ordinal**. The initial
batch implementation preserved an older managed single-glyph positioning defect;
the subsequent [cluster-position fix](GLYPH-CLUSTER-POSITIONS.md) corrects explicit
deltas for those clusters too. Batch/count-changing mixtures still refuse; this
does not create general many-to-many support. Every cluster must stay within one
TextCode, with valid UTF-16 in that code. The selected path has not become a
general Java positioning/shaping implementation. Complex shaping, BiDi,
marks, arbitrary replacement fonts and cmap-less glyph-only fonts remain outside
this change.

Limits are explicit: 32,768 source UTF-16 units and 16,384 mapped glyph IDs per
TextObject; batch objects allow at most 1,024 declarations and 1,024 TextCodes.
The legacy single-glyph path retains the 16,384 declaration/TextCode ceiling.
Individual declarations allow 256 glyphs and 4,096 characters of Glyphs text.
Shared validation has a local 1 MiB work-unit cap and also charges the caller's
rendering work budget. Attribute/node/text chunks are charged before collection
or concatenation. Writer replacement independently bounds both XML snapshots to
65,536 nodes, 1 MiB and depth32; it allows 1,024 declarations/16,384 glyphs.
These are local admission limits, not an RSS guarantee or full XML conformance.

## Upstream basis and compatibility

The fixed source is OFDRW commit
`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`:

- [CT_CGTransform.java](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-core/src/main/java/org/ofdrw/core/text/CT_CGTransform.java)
  supplies declaration fields/defaults and glyph arrays.
- [CGTransformMap.java](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-converter/src/main/java/org/ofdrw/converter/CGTransformMap.java)
  looks up global source offsets at declaration starts. Its duplicate-position
  policy is last-wins; the managed plan deliberately rejects ambiguity.
- [AWTMaker.java](https://github.com/ofdrw/ofdrw/blob/cfff87a210109080fbdf2bdf4025da5c3a70d3a3/ofdrw-converter/src/main/java/org/ofdrw/converter/AWTMaker.java)
  consumes CodeCount, emits GlyphCount paths, then applies deltas by output ordinal.

`tests/reference/GlyphBatchOracle.java` compiles the first two original classes
directly. It verifies their actual XML, raw start-offset lookup and last-wins
behavior. The original missing-position compatibility filter throws from its
getter before repair; the initial oracle failure and corrected observation are
both retained. This test does not prove general Java renderer pixel equivalence.
Managed mapping is a bounded adaptation, not the Java mutable API or raw-map API.

No dependency was added. Original MIT provenance remains in root LICENSE/NOTICE;
the embedded generated CJK fixture retains its separate OFL and copyright files.

## Actual verification

`GlyphBatchTests` covers immutable snapshots, global offsets, Unicode boundaries,
negative inputs, pre-concatenation budgets, legacy leading-zero/NBSP syntax,
replacement failure atomicity, clear, native output and template/Composite/block
editing/merge. The current full suite ran **1,245 tests with zero failures**;
published CLI acceptance ran **23 checks** on SDK10.0.403/Linux with env42 and
development certificate generation disabled.

`scripts/acceptance_glyph_batches.py` independently uses FontTools to select five
known Chinese/English glyph arrays. Two-page source Unicode documents are compared
with separately generated nominal-text controls at the same explicit positions:
four native pairs and four same-PDF-backend pairs (Cairo/Splash) are byte/pixel
equal at tolerance0. SVG rendering trees match after excluding only the original
Unicode metadata attribute. Pypdf retrieves original source text from source,
three-page edited/rotated and five-page merged PDFs. It also exercises seven bad
packages through native/PDF/SVG export and verifies no output, plus existing-target
atomic failure. There were **51 CLI calls**, including **22 expected nonzero
exits**, and eight external PDF render processes. Expected refusal exits are not
visual passes. An old unmapped writer control remains raw-ZIP-byte identical.

See [small Chinese/English samples](../samples/documents/glyph-batches/README.md).
All previous full-library visual failures remain failed with their original
thresholds; these controlled sample comparisons do not replace those gates.
Signatures remain NOT_VERIFIED. Windows/macOS, GUI/HTML, PDF-UA and broad OFD
interoperability were not tested. No full recovery copy, upload or deployment was
created for this change; source is preserved in local Git and the prior baseline.
