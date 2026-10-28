# Increment17: atomic multiple-TextCode editing

Continues746ae4a in the same independent pure .NET project and MIT upstream pin cfff87a210109080fbdf2bdf4025da5c3a70d3a3. This extends the existing measured content-editing chain to multiple fixed-position runs. Paragraph reflow, annotations, complex shaping, signing and whole-library parity remain pending.

## Public API and exact positioning contract

`OfdEditor.ReplaceTextCodes(page, originalHostObjectId, IReadOnlyList<string>)` replaces **all** original TextCode contents atomically, in original order. The array count must match exactly. CLI action is `replace-text-codes` with `texts:[...]`. `ReplaceText` remains a single-code API. Both retain original font/size/HScale/style, object boundary and source CTM; neither inserts/removes runs, changes anchors or performs automatic continuation/reflow.

Pinned `ofdrw-core/.../text/TextCode.java`69–149 says omitted X/Y inherit the previous TextCode's anchor. This is **not the previous final glyph position**. A code can change one axis, both or neither; an empty code still updates supplied axes. The first code must explicitly supply both axes in this supported subset. Original optional-coordinate presence is retained. Each output replaces the corresponding original node in place, retaining relative node order and interleaved comments/colors. Empty contents keep a code and remove stale DeltaX. Other data and original reader snapshots remain unchanged.

The pinned Java converter `PointUtil.calPdfTextCoordinate`455–457/516–518 instead resets omitted axes to zero. Managed drawing and this editor follow the core contract; no full Java-converter equivalence is claimed. Java is used only as an isolated reader/font/ImageIO reference here. Independent XML/FontTools/PDF operators verify actual positioning.

Every code is remeasured from Unicode scalars through the same actual embedded cmap/hmtx program, applying HScale exactly once. Existing manual DeltaX is replaced. All runs share their original TextObject font/style. Layout remains fixed: inter-run reserved widths/overlap and paragraph reading order are not inferred. Original hard Boundary and current physical/Application/source viewport fit use conservative ink control hulls plus baseline endpoints, and are revalidated after later geometry edits and at Build.

The previous strict subset remains: no DeltaY/vertical advances, CGTransform, explicit Clips, stroked/disabled-fill text, complex scripts/marks/BiDi, unsupported font appearances, missing glyphs or fallback. Missing first anchors, wrong run count and malformed/null content reject. Aggregate UTF16, font-byte/cache, glyph/control-hull and cumulative work limits cover the whole object. The new default MaxTextCodes is256, configurable only within1..1024; CLI enforces its bounded default before constructing the array. Caller lists are copied by bounded indexing before work/cache commits. A failure in the last run commits no earlier run or fresh font entry; existing internal lazy font caches can warm without document mutation.

```json
{"operations":[
  {"action":"replace-text-codes","page":1,"object":8,
   "texts":["测试中文","中文","NET","测试"]}
]}
```

ID8 belongs to the owned sample only. Inspect other inputs first. Original object IDs remain selectors within one editor; ambiguous mixed/template selection requires materialization/reopen/inspection. Editing, clearing, hiding and cropping are not redaction. Signed inputs continue to reject.

## Actual acceptance and limitations

Debian13 linux-x64 / SDK10.0.403/runtime10.0.14:240/240 and23fresh published-apphost checks pass. The new32-command flow produces actual two-page OFD/PDF, exercises inherited axes, an empty middle code, mixed Latin/Han and page rotation, and verifies original binary resources/unique IDs/repeated deterministic output. Independent FontTools original anchors/hmtx versus parsed Type3/TJ/Tm/CTM confirms38glyph origins within1.42e−14mm and exact ToUnicode order. Default extractors may insert geometric gaps or line breaks; GUI selection and tagged reading order are not claimed.

New multi-code FreeType comparisons meet unchanged gray128/IoU≥.95/outside1px<.005 gates: native.98335, Cairo.99293, Splash.98736, outside0. Native/Cairo/Splash both-page outputs and pinned Java reader results are retained. Old single-code, page edit/composition/object/appearance regressions are separate. Source/list mutation, all-empty/late-run errors, exact counts, script refusals, budget and geometry failure tests include actual CLI no-output behavior. Independent review adds a separate7code fixture:416FontTools controls/42hiddenPDFglyph origins within1.78e-14mm, source-derived reference renders byte-identically acrossnative/Cairo/Splash,13typedAPI/5CLIrefusals. The initial reviewer header-spacing assumption was corrected to its actual source DeltaX and recorded separately from product findings.

The original wide-rich Splash1x gate remains.9430892125931396<.95; extra native TTF rotation remains3pixels/max13different. Neither input/reference/threshold nor raster policy/budget is changed. Windows/macOS, GUI, PDFUA, paragraph/annotation editing, full font/color/graphics/OFD/PDF/signature/module behavior remain unverified or pending. Specific Partial behavior is not a whole-module completion claim.

## Small reproducible sample and delivery

`samples/documents/text-edit` is updated in place with owned two-page multi-code source/edited OFD, searchable PDF, one independent preview, plan, full OFL/font notice, manifest and README. Existing immutable746ae4a links and increment16 archived files remain available; old assets are not deleted. The same unchanged renamed OFL font is embedded only where required by OFD; no extra raw font/cache/large archive is tracked. Source generation is `SeventeenthTests.Fixture`; `acceptance_multicode.py` checks the artifacts. README Release commands execute literally into a fresh output directory and produce identical OFD/PDF.

Source-history bundle/sample archive restoration and private GitHub fast-forward SHA/tree/sample verification are performed after committing. No Library retry, Release/NuGet publication, deployment, credential creation/extraction, personal login, unrelated project or business service is used. The only authorized remote is private729827930/OFDRW.NET. Full migration continues after this bounded checkpoint.

The local increment17 sample manifest records51files;639ZIPentries retain all587historical payload hashes, including failed diagnostics. Independent copied-helper review is separate from actual postcommit restoration and remote verification.
