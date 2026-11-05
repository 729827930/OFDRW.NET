# Explicit Unicode variation sequences

The pure managed font reader now supports supplementary `cmap` format14 lookup through `SfntFont.GetGlyphId(baseCodePoint, variationSelector)`. Ordinary scalar lookup and measurement retain their existing behavior. `ShapeSimpleHorizontal` and the existing writer `AddShapedText` / `AddOrientedShapedText` consume a declared sequence as one glyph cluster, preserve its original UTF-16 text, and emit an explicit OFD CGTransform. No platform shaper or font substitution is introduced.

```csharp
var metrics = SfntFont.Load(callerFontBytes);
ushort glyph = metrics.GetGlyphId(0x4E00, 0xE0101); // 0 means undeclared/missing
var document = new FixedDocumentBuilder(new("Variant form"));
var fontId = document.AddEmbeddedFont("Caller UVS font", callerFontBytes);
document.AddPage().AddShapedText("一\U000E0101", new(10, 10, 80, 20),
    fontId, 5, script: "hani"); // refuses unless this exact sequence is declared
```

The caller must supply a licensed, embeddable supported font. The lookup does not search system fonts or fetch fallback data.

## Supported and rejected behavior

- The single Unicode platform0/encoding5 table is read lazily on a variation query. Default records use the already selected ordinary Unicode cmap; non-default records select their explicit glyph IDs. An undeclared sequence returns glyph0; explicit shaping refuses it instead of silently dropping its selector.
- Valid Unicode selectors are accepted by the lookup API. Shaping still admits only its existing Latin/Han base-character subset. This is not normalization, general mark attachment, BiDi, complex-script shaping, emoji/color rendering, automatic IVS selection, or full Unicode/IVD registry validation.
- UTF-16 clusters include both base and selector, including supplementary characters. Lone/repeated selectors and malformed UTF-16 refuse. A failed writer operation does not append a text object.
- Format14 length, payload extents, scalar ranges, sorting, duplicates, glyph bounds and disjoint default/non-default sets are checked. Selector, range and mapping records share the existing `FontLimits.MaxCmapGroups` bound. Ranges stay compressed; no Unicode-sized bitmap or expanded dictionary is allocated. Lazy results are immutable to callers.
- The optional table does not change ordinary glyph selection. Malformed unused format14 bodies are diagnosed when queried rather than breaking an otherwise supported scalar path.

SVG previously rejected a whole-TextCode single-glyph CGTransform without DeltaX/Y. That cluster has no inter-glyph position to infer. It is now admitted after structural validation, with actual-font glyph bounds still checked by layout. Multiple glyphs without declared positions retain the strict rejection. This also fixes equivalent explicit ligature clusters; it does not enable arbitrary automatic SVG text layout.

## Basis and verification

Fixed upstream `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` delegates font loading to AWT/FontBox (`ofdrw-font/.../font/Font.java#getFontObj`, `ofdrw-converter/.../converter/FontLoader.java`). The pinned bundled `CmapSubtable.processSubtype14` explicitly logs that format14 is unsupported and ignores it. This capability is therefore an explicit .NET/specification extension addressing a documented real-document limitation, not a claim to have ported an implemented Java format14 parser or to match all AWT shaping. No module/file status is promoted.

Primary specification: [OpenType cmap format14](https://learn.microsoft.com/en-us/typography/opentype/spec/cmap#format-14-unicode-variation-sequences). No parser source was copied. Owned font generation, original text and distinct rectangle outlines are in [the fixture](../tests/Ofdrw.Tests/Fixtures/VariationCmap/README.md). Independent FontTools table interpretation and HarfBuzz shaping are test-only references, not runtime dependencies.

Use `VariationCmapTests` for targeted tests and `scripts/acceptance_variation_cmap.py` with published CLI/assets from `scripts/acceptance.py`. Preserve all strict comparisons, raw original text and reference versions. Native/RSVG/Cairo pairs compare the shaped document against independently specified explicit-glyph/position controls **within each backend**; they do not imply cross-backend zero difference or closure of earlier visual failures.

## Actual result (Linux SDK10.0.403)

1607/1607 standalone tests, 5/5 focused cases and 23 ordinary publish checks passed. Independent FontTools4.61.1/HarfBuzz10.2.0 matched all8 runs including BMP and supplementary clusters. All50 CLI calls completed, 20PDF pages retained original source text, and30 same-backend pixel pairs were zero. [Compact evidence](verification/increment-216-unicode-variations.json) and [Chinese form](../samples/documents/unicode-variations/README.md) are tracked. Older failures and cold-start restrictions remain unchanged; this round did not retry them.

Follow-up217 connects these mappings to [opt-in plain paragraph flow](VARIATION-FLOW.md). Ordinary default APIs and rich/table layout do not silently enable shaping.
