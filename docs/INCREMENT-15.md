# Increment15: original-object appearance editing

Continues d49acbb in the same independent pure .NET project and MIT upstream pin cfff87a210109080fbdf2bdf4025da5c3a70d3a3. This is a bounded object-editing slice; annotation/content editing and full library parity remain pending. No new runtime dependency, font or codec is introduced.

## Public API and upstream semantics

`OfdEditor.SetObjectAppearance(currentPage, originalHostObjectId, ObjectAppearance)` edits one original direct host graphic, including supported nested PageBlocks. Page numbers are1-based; IDs come from `inspect-objects`. Templates or multiple mixed source pieces require Build/reopen/inspect before selection. Selection and immutable per-ordinal snapshots share the previous affine editing rules; copying a page then changing one copy cannot change the other.

`ObjectAppearance` fields are optional. Null means keep the previous explicit field or its inheritance, not reset/remove. Later explicit fields win. The supported matrix is:

| Field | Text | Path | Image |
| --- | --- | --- | --- |
| FillColor RGB8/RGBA8 | yes | yes | rejected |
| StrokeColor RGB8/RGBA8 | rejected | yes | rejected |
| LineWidth0.01..1000 | rejected | yes | rejected |
| Object Alpha0..255, Visible | yes | yes | yes |

Paint-enabled Fill/Stroke flags do not change. Setting a dormant color does not enable painting. Color alpha and object alpha remain separate; their existing renderer multiplication applies. LineWidth is a source-object attribute transformed with the pen by its CTM, including nonuniform affine transforms; it is not a fixed world-width pen. An empty patch, incompatible object kind, invalid width/ID or unknown CLI field is an explicit error. Alpha0, Visiblefalse and a subsequent Visibletrue are distinct from omission.

Pinned `ofdrw-core/.../pageDescription/CT_GraphicUnit.java`198–223 documents local line width overriding DrawParam;454–488 supplies object alpha. `.../pageDescription/color/color/CT_Color.java` describes channel values, palette Index, default-document ColorSpace and separate color Alpha. `.../graph/pathObj/CT_Path.java`152–208 and `.../text/text/CT_Text.java`379–428 set colors without changing Fill/Stroke flags. Managed byte inputs reject out-of-range CLI values rather than use Java setters' clamping. The new editing facade is an adaptation, not an upstream API parity claim.

Each edited color completely replaces the selected local color leaf, including its old Value/Index/ColorSpace/Alpha state. One fresh explicit RGB8 resource is allocated after the imported maximum ID, declared in PublicRes and included in resource/part/node/byte/hash limits. It is shared by all color edits in that output. Source default GRAY/CMYK/palette resources, Relative DrawParams, layer bindings and unselected objects keep their original values. No shared DrawParam is rewritten. Existing resource/font/image bytes are retained; no implicit ICC/CMYK/gradient conversion is claimed. Repeated materialization may retain unused old RGB resources; compaction is not implemented.

## CLI usage

```sh
Ofdrw.Cli inspect-objects source.ofd 1
Ofdrw.Cli edit-ofd appearance.json edited.ofd source.ofd
Ofdrw.Cli convert-pdf edited.ofd edited.pdf
```

```json
{
  "operations": [
    {"action":"set-appearance","page":1,"object":13,
     "fill":[20,160,80,128],"stroke":[20,40,200,191],
     "lineWidth":2,"alpha":171}
  ]
}
```

Use that input's inspected ID;13 is only the owned fixture's example. RGB arrays have3or4byte values; omitted alpha in a color means255. Explicit JSON null is invalid, as are duplicate/irrelevant properties. Output files remain protected. Signed OFD inputs reject; hiding, cropping or editing is not redaction, and source content can remain recoverable.

## Actual verification and known limits

Debian13 linux-x64 / .NET SDK10.0.403 runtime10.0.14:226/226 standalone tests and23fresh published-apphost checks pass. `acceptance_appearance.py` runs from a clean directory with empty executable PATH. Its33checks generate an actual two-page CJK OFD/PDF with palette→RGBA edits, inherited GRAY16/Relative pens, explicit RGB resource, duplicate divergence, image alpha and rotation. Strict independent XML/PDF/ToUnicode and original Java reader/font/ImageIO verify structure, text, pages and binaries. Analytic native/Cairo/Splash regions check fill, stroke, unselected gray and both image colors. Invalid fields/ranges/kinds/nulls/mixed selection and protected files return handled failures without partial output. The independent review and targeted old edit/composition/object regressions are recorded separately.

The extra native TTF rotation still differs by3pixels/max13. Original wide-rich Splash1x IoU.9430892125931396 remains below.95. Their input/reference/threshold/raster implementations and budgets are unchanged; neither is waived. Windows/macOS, GUI selection/copy, tagged accessibility/PDFUA, text replacement, annotations, full font/color/ICC/gradient/painting semantics and signing remain unverified or pending. Test counts do not measure whole-module coverage.

## Files and delivery

Small owned/OFL samples are retained locally under artifacts/samples/increment-15 with39manifested files+manifest (527ZIPentries); all487historical hashes remain unchanged. Full-history recovery verification is recorded after committing. At the starting verified GitHub commit d49acbb, no OFD/PDF/PNG file is tracked: existing local artifacts are ignored, so there is no verified GitHub sample-file link to offer. The repository contains runnable sample generation/acceptance source and the audited font fixture. This phase makes no Library attempt: the two previous attempts failed before preparation and returned no confirmed IDs. No alternate upload service is used.

Validated source checkpoints may fast-forward only private729827930/OFDRW.NET, followed by remote SHA/tree verification. No force, deployment/NuGet, credentials, personal login, unrelated repository or real business service is involved. Next dependencies include true content/annotation edits, complete color/font/graphics behavior, cryptography/signature verification and all remaining inventory modules.
