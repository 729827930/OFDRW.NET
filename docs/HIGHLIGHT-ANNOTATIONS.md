# Bounded static Highlight annotations

The reader now accepts `Annot Type="Highlight"` when its Appearance contains one
strict solid RGB8 Path, directly or inside the existing transparent PageBlock subset.
This lets existing files display and convert without silently dropping highlighters.
The supported path, pen, geometry/control hull, viewport, metadata, flags and resource
bounds are those of `PathAppearanceAnnotation`; no broader drawing backend is added.

`HighlightAnnotation` retains the source Type spelling while its typed inspection name
is canonical `Highlight`. It delegates validated drawing geometry and resource references
to the general Path model. It deliberately avoids the legacy rectangle model, keeping
FillColor.Alpha and PathObject.Alpha separate through rendering. For a black background,
red253 and two alpha128 fields, the independently computed output is64; prequantizing
the combined alpha to64 would produce63. Original wire fields remain unchanged.

The extra snapshot is bounded before cloning by the existing4096-node/256KiB measure.
Reader aggregate annotation input/definition/resource/character limits and canonical
failure caching remain in force. Hidden unsupported input still rejects. The source
ColorSpace resolves in the annotation's document resource scope, without page fallback.
The older Path-only `GetAnnotations()` view still rejects Highlight; use the complete
`GetAnnotationAppearances()`/`GetPageAnnotationAppearances()` APIs.

Existing grouped wrappers, date changes, moves, removals, quarter-turn page edits,
duplication and resource-rebinding merge preserve the Highlight kind. Cross-kind
`UpdateRectangle` refuses; there is no new AddHighlight or arbitrary-appearance editing
API. Removal is object removal, not a redaction guarantee. Unknown/mixed/Text/Image
Highlight appearances, unknown styles, special blend declarations and unported print,
zoom or rotation flags still reject. This does not infer selected text, OCR, a multiply
blend, PDF interactive Highlight metadata, Stamp handling or cryptographic validity.

Native drawing uses the explicit Appearance. PDF and SVG still require explicit
`flattenAnnotations` consent and export static paint rather than interactive metadata.
`inspect-annots` reports the type, Path boundary and command count; older supported
kinds retain their existing JSON fields and meaning.

Pinned upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` evidence:

- `ofdrw-core/.../annotation/pageannot/AnnotType.java` names Highlight as a distinct type.
- `ofdrw-converter/.../ItextMaker.java`, `writeAnnoAppearance`, skips Link then draws
  other Appearance page blocks. No special blend is inferred there.
- `ofdrw-converter/.../AWTMaker.java` renders Appearance from the independent annotation
  document-resource scope. This is evidence for the bounded static adaptation, not
  complete upstream enum, renderer or Java API parity. Type case is accepted without
  whitespace trimming, retaining the existing managed annotation parsing policy.

Actual verification: targeted6/0, full suite1501/0 and ordinary publish acceptance23.
The specialized45 CLI calls include39 successes and6 expected refusals with output
protection. Two Chinese source pages and all five merged occurrences have21 zero
same-backend Native/Cairo/RSVG pixel pairs at2 pixels/mm against independently authored body Path
controls. Whole PDF Unicode, dimensions, page mapping, moved date/groups and raw Type,
ColorSpace and both Alpha fields are checked. A separately constructed actual OFD binds
the original synthetic paint to its existing document RGB resource before every CLI
test; neither product output nor reference pixels are patched. The original unbound
fixture is also retained.

See `HighlightAnnotationTests`, `scripts/acceptance_highlight_annotations.py`,
`artifacts/local-increment-199` and [Chinese samples](../samples/documents/highlight-annotations/README.md).
The198 rotated SVG20/max5 failures, PNG16/Pillow6 and all earlier visual failures
remain, as do cryptographic NOT_VERIFIED and platform/GUI/PDFUA/interoperability limits.
No whole-module/whole-visual acceptance, new full restore, binary reproduction, browser,
push or deployment is claimed.
