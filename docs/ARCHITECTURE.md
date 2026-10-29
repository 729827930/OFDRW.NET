# Foundation architecture

Dependency flow:

```mermaid
graph TD
    Core[Ofdrw.Core] --> Packaging[Ofdrw.Packaging]
    Core --> Reader[Ofdrw.Reader]
    Packaging --> Reader
    Core --> Writer[Ofdrw.Writer]
    Packaging --> Writer
    Font[Ofdrw.Font] --> Reader
    Font --> Writer
    Reader --> Graphics[Ofdrw.Graphics]
    Graphics --> CLI[Sample CLI / regression tests]
    Reader --> CLI
    Writer --> CLI
```

The arrows show foundation dependencies feeding higher layers. The libraries are ordinary C# projects; no Java process, JVM bridge, network service or database is part of execution.

## Adaptation rather than API equivalence

The C# names and immutable models do not mirror dom4j fluent wrappers one for one. Serialization follows the selected OFD structures observed in the pinned upstream source. Java's inconsistent validation is not copied as a compatibility requirement: box dimensions must be positive and finite, object IDs positive, and namespace matching strict. `MaxUnitID` may be zero separately from a valid object ID. .NET object IDs currently use `uint`; wider or nonstandard upstream lexical values are outside this subset.

| C# surface | Source concepts consulted | Current boundary |
| --- | --- | --- |
| `OfdXml` | `Const`, `OFDElement`, `SAXReaderFactory` | 2016 namespace; no DTD/entity resolution; bounded XML; invariant decimal numbers |
| `Box`, `OfdId` | `ST_Box`, `ST_ID`, `ST_RefID` | Immutable selected scalar types, stronger validation |
| `OfdRoot`, `DocumentBody`, `DocumentInfo` | `OFD`, `DocBody`, `CT_DocInfo` | Ordered entries and selected metadata; signatures path is metadata only |
| `OfdDocument` | `Document`, `CT_CommonData`, `CT_PageArea`, page-tree `Pages/Page` | Page references, physical default box, max ID, public/document resource paths |
| `OfdPage`, text/resource records | page-object `Page`, `Content`, `CT_Layer`, `TextObject`, `TextCode`, font resource structures | Raw page XML snapshot and direct text projection; resource descriptions, no font decoder |
| `PackagePath`, `OfdPackage`, `OfdPackageBuilder` | `ST_Loc`, `ResourceLocator`, `ZipUtil`, package directory/container concepts | OS-independent package resolution and bounded classic ZIP; no virtual directory parity |
| `OfdReader` | `OFDReader`, `ContentExtractor` | Metadata, one-based pages, selected physical-box fallback, literal direct text, raw parts |
| `FixedDocumentBuilder` | Basic document/page/text/resource structures, `OFDDoc` output organization | New fixed-position documents, not upstream pagination/layout |

Per-file partial mappings and remaining behavior are maintained in [inventory/migration-status.json](inventory/migration-status.json). No class-level or module-level completeness follows from the conceptual table above.

## Package and XML boundaries

Input is copied to a bounded in-memory ZIP snapshot; a caller-owned stream remains open by default, and the reader owns its snapshot. No entries are extracted to host paths. Case-sensitive canonical ZIP names reject traversal, backslashes, drive/URI syntax and duplicate entries. OFD references support `/`, `.`, and `..` inside the package, but cannot escape its root. Nonstandard fallback or case-insensitive path searches from the Java reader are not implemented.

Before `ZipArchive` materializes entries, `ZipDirectoryGuard` checks classic central-directory extent/counts, validates record boundaries, and enforces the entry-count limit. ZIP64 and multi-disk structures are explicitly unsupported. The default compressed input bound is 100 MiB, individual uncompressed entry bound 64 MiB, aggregate declared uncompressed bound 256 MiB, entry count 10,000, XML character bound 16 Mi characters, and XML nesting depth 256. Individual reads also enforce actual output size. These are configurable input policies, not an exact process-memory or CPU-time budget; archive buffers and parsed object graphs consume additional memory. The writer is intended for trusted constructed content and does not impose the reader's input limits.

XML uses `System.Xml` / LINQ to XML with `DtdProcessing.Prohibit`, null resolver and a document-character bound. Serialization preserves finite double values using decimal expansion of roundtrip-formatted values. It does not reproduce original bytes or promise canonicalization suitable for signatures.

`OfdPage` stores a copied XML document and returns copies, so unknown nodes survive that page-snapshot API. Other typed models are selected projections and their serializers omit unmodeled content. There is no whole-document edit/save API yet. Resource and signature paths are exposed without resolving a renderer, validating certificates or making authenticity claims.

`FixedDocumentBuilder` allocates IDs across fonts, pages, layers and text objects. Caller-provided advances are per Unicode scalar, in millimetres. Embedded SFNT fonts now supply measured horizontal advances; name-only fonts retain explicit uniform one-em spacing. Shaping, kerning, outlines and fallback are not implemented. File output completes a sibling temporary archive before moving it to the target; existing targets are protected unless the caller explicitly requests overwrite. Stream writes can leave partial output on an IO failure, as expected for an output stream API.

## Second increment

The resource/template/graphics increment adds immutable shared resource catalogs, page overlays, relative binary paths, bounded DrawParam inheritance, four-box areas, template declaration/reference models, stable page/layer sequences, affine coordinates and ordered graphic snapshots. The writer now registers drawing parameters, emits templates and interleaved text/path/image objects, and encodes caller RGB pixels as PNG. See [INCREMENT-02.md](INCREMENT-02.md) for source semantics, deliberate differences and remaining rendering/font dependencies.

## Third increment

`Ofdrw.Font` is a bounded managed SFNT metrics/cmap engine; `Ofdrw.Graphics` consumes ordered reader scenes and emits RGB for a strict filled-polygon subset. Basic colors, selected style precedence and explicit polygon clip coverage are real implementations; unported draw/clip/color features fail before preview output is created. Namespace compatibility is a per-reader exact allowlist, date compatibility an explicit calendar-format list, and XML nesting is bounded before graph copies. See [INCREMENT-03.md](INCREMENT-03.md) for supported behavior, strict options, licensed assets and independent packaged/reference validation.


## Increment06 historical PDF/image dependencies

At increment06 the ten-project solution included eight libraries plus CLI/tests. `Ofdrw.Imaging` is a shared BCL-only JPEG dependency of Graphics (and transitively Converter); it owns bounded compressed decode rather than spawning ImageIO/native tools. Converter emits original PDF objects, Type3 vectors/Unicode, stroke/arc paths, clip transparency forms and real image objects. The structural `Ofdrw.Converter.JpegImageInfo` API delegates metadata parsing but does not pretend to decode. PDF/native pipelines must call the actual decoder.

HScale is an explicit text-model property: writer default physical advances and glyph outlines scale, while caller physical origins/Delta remain unchanged. ContentBox→ArtBox and BleedBox mapping changes PDF hints only; PhysicalBox sizes the page and ApplicationBox clips visible drawing. Inside-area subset/precision failures are explicit. Current semantic limits, actual independent evidence and recovery artifacts supersede the historical foundation descriptions above: [INCREMENT-06.md](INCREMENT-06.md).


## Increment07 historical merge/image snapshot

At increment07 the solution had eleven projects: nine libraries plus CLI/tests. Tool depends on Reader/Core/Packaging and stages a new package only after strict source checks and scope-bound rebinding. Output declares globally fresh resources, retaining each original effective binding without PageRes shadowing. Reader and package expose a per-read remaining-byte cap, applied before decompression. Signed and unported semantic inputs refuse; no edit/signature-preservation abstraction is faked.

Imaging now converts the selected JPEG RGB matrix/TRC profile subset to sRGB; Converter emits those transformed pixels as a separate RGB image and retains DCT only for plain validated JPEG. PDF mask CTMs transform stroke geometry; font Size/HScale changes outlines independently of the area-space pen. See [current exact scope and evidence](INCREMENT-07.md); foundation and earlier increment descriptions above are historical.


## Increment08 current automatic flow

The twelve-project solution has ten libraries plus CLI/tests. Layout composes existing managed Font/Writer/Graphics primitives: callers provide blocks/page/margins/styles; a bounded engine measures glyph advances and safe ink extents, prepares lines, chooses pages and emits fixed OFD primitives. The emitted coordinates are layout results, not caller hard-coded line positions. Images actually decode for dimensions; tables use filled-rectangle borders and whole-row pagination/repeated headers. A separate TableTextStyle avoids pretending paragraph-only spacing options apply to cells.

Source spans remain scalar-safe UTF16 ranges; source/prepared/emitted/repeatedheader budgets are separate. Unsupported/unfit input fails before stream/file semantic output. Existing merging/signature refusal and conversion safety remain unchanged. [INCREMENT-08.md](INCREMENT-08.md) records exact language/layout coverage and the original native small-font failure; [INCREMENT-09.md](INCREMENT-09.md) resolves it using bounded8x tiles and adds filled arcs; successful PDF acceptance does not imply a complete raster renderer.

## Increment10 pen/clip and pagination flow

FlowDocument wraps into measured line records, computes prefix heights and suffix feasibility, then emits only complete legal fragments. Defaults preserve previous output. KeepTogether/OrphanLines/WidowLines are bounded policy inputs, with the latter two explicitly managed extensions; inability to satisfy them aborts package generation atomically.

PageRasterizer caches immutable object-specific source-pen/clip world geometry per page. StrokeGeometry flattens against the full device transform, expands positive pens before CTM, orients primitive contours for one nonzero coverage union, and applies alpha once. Clip Areas OR into one shared sample-bit buffer, Clip groups AND into the other; masks are reused across tiles. RGB sampling still uses the unchanged8x global sample phase and shared page work/geometry/intersection budgets. Ordinary glyph strokes and degenerate/dotted/hairline native pens remain Unsupported. PdfExporter separately paints PDF stroke and soft-mask forms, with canonical even dash cycles/phase and scalar-leaf rejection. Type3 vector/ToUnicode output is not original font binary embedding; renderer-specific low-DPI differences remain documented in INCREMENT-10.md.

## Increment11 selected rich flow and subpixel-safe PDF text

FlowSpan explicitly selects an embedded font/size/RGBA and nonnegative trailing letter advance. RichFlow measures scalars across all spans, chooses breaks without treating style boundaries as line breaks, computes one safe shared baseline from participating font/ink extents, and emits styled runs into the same line boundary. Empty/trailing line metrics retain the owning newline span. Legacy uniform Wrap and common suffix-feasibility Paginate are preserved. Unknown rich JSON properties/duplicate fields, controls/complex shaping, split scalar spans and unsupported font properties fail explicitly.

PDF text paints a shared(font,glyph) Form in source font coordinates before retaining original BT/TJ/ToUnicode operations under3Tr, restoring0Tr afterward. Visible painting avoids the measured Cairo d0Type3 quarter-pixel origin loss; original text order, metrics, graphics color/alpha/clip and searchable Unicode remain. Forms/streams/operators are charged against existing caps. Rejected d1 candidates and new wide styled Splash1x AA failures remain diagnostics, not silently accepted output equivalence. Native masks inspect32bit words and visit covered runs only; actual OR/word/runs are charged and old64sample average/global budgets remain.


## Increment12 unsigned page edit plan and logical PDF text

OfdEditor holds a bounded list of caller-owned(reader,document,sourcePage,optionalCrop) selections. Mutating operations validate a full selection before changing state, charge list work, and retain current metadata/date policy. Adjacent source groups feed the strict merger; resources/templates/IDs are rebuilt before crops intersect materialized effective areas. All source signatures and unknown semantic document structures reject. Emitted content plus domain-separated metadata determine a new identity. This is a supported new-package editing subset, not an arbitrary raw XML save/redaction/cryptographic API.

PdfExporter paints visible graphics in source z-order and appends a separate logical text queue once per page. The exact per-object Boundary/clip/CTM/alpha/color prefix is copied before Form painting; text retains original Type3 metrics/Unicode and3Tr, with its own balanced graphics state. Visible+logical content share16MiB and work caps. Independent character/space/newline/position/Form checks cover source order and font shards; image pixels remain unchanged. Untagged output does not establish accessible reading order, and clipped/invisible text can remain copyable. ModDate and CreationDate map to date-only PDF precision. Details and known Splashfailure remain in INCREMENT-12.md.


## Increment13 source-piece page composition

Quarter-turn/whole-scene operations accumulate immutable world transforms and source physical/application viewports. Existing crop/move/duplicate/insert compose with them; source reader ownership and signatures/unknown semantic refusal remain. Unique original pages import through the strict merger, then resource scopes/binaries retain rebound IDs while each flattened scene gets new object/layer/page IDs. Common Body layer types preserve whole-source stacking; original Layer.DrawParam remains. All four target boxes transform. Host Physical/Application remain the global canvas; overlays add source viewport intersection and do not replace host print hints.

Object CTMs compose originalC, originalBoundary translation, worldW and inverse newBoundary translation. Clip Areas append originalC only when TransFlag wastrue, then the same world relocation; normalizedfalse avoids needing a matrix inverse and preserves shape CTMs/pen units. Independent viewport Clip groups AND with existing groups. Components/objects/layers/nodes/bytes are separately bounded, raw output caps unchanged; temporary ZIP allowance includes bounded codec/header overhead. Plain noncomposition editor output stays on the previous merger path. See INCREMENT-13.md for deliberate differences from Java addMix's template union, text/template flattening, exact tests and continuing Splashfailedgate.


## Increment14 original-host object world transforms

Single-piece page state can override the total world matrix of a selected original direct host ordinal. IDs are resolved against immutable original page order; after scope/ID import, a new ID→rawordinal map keeps selection correct while scene layers are sorted independently. Template instances are guarded. Page rotations update object totals; overlays require materializing/reinspecting before object selection. Generic nonsingular world matrices preserve all clip/Boundary geometry, adding a transformed hard-rectangle quadrilateral when its envelope alone would relax clipping. Page/source viewports stay fixed during object edits.

The ID inspector allows only exact known OFD object names before expanded-name access, serializes typed bounded fields and caps both count4096 and UTF8 output2MiB. Core text projection filters exact XNames before cloning/Kind expansion; foreign raw nodes remain preserved without aliasing. Separate reviewer32kURI fanout evidence and allocation/CLI regressions distinguish this real safety fix from geometry work. PageRasterizer is unchanged: the TTF residual has an exact binary sample-edge cause and a proposed finite four-phase fix has a counterexample, so both oldfalse diagnostics and all old budgets remain.

Increment15 stores immutable appearance patches by original host ordinal separately from world matrices. Missing fields inherit, explicit0/false survive, and copies diverge without mutation. Applying after import/resource rebinding replaces whole color leaves with one output-scoped RGB8 resource; original defaults/palette/Relative DrawParams remain. Source pen coordinates/paint flags are preserved. New resources are charged and hashed with the rest of composed output; signed/mixed/template selection policies remain explicit.

Increment16 stores immutable measured TextReplacement snapshots with source-world control hulls by original host ordinal. It replaces TextCode after resource rebind, without changing fonts/style/baseline; current world/viewports are revalidated before geometry changes and Build. Staged font caches key by reader+canonical part; raw-byte/character/work/hull limits bound the operation. There is no paragraph reflow or clipping fallback.

Increment17 TextReplacement holds a readonly sequence of measured code snapshots plus one shared source-world hull. Original optional axes are retained and resolved through independent anchor state (never glyph cursor), including empty codes. Input counts/combined characters are bounded before measurement; Apply replaces each original node in place. Shared font/outline budgets and all-or-nothing commit cover every code.

Increment22 adds `AnnotationAppearance` with the existing strict rectangle Path and a single-PNG Watermark model. Reader exposes a new mixed-appearance query while the old Path-only query rejects mixed inputs. The PNG decoder resides in existing Imaging; Graphics forwards through its compatible facade, and Reader uses the shared bounded decoder without holding/exposing RGBA arrays. AnnotationEditor owns separate new media definitions/assets, and page composition/merge reuses existing document-scope resource rebinding. Rendering/PDF consume ordinary image objects after body with explicit PDF flatten consent. See [bounded API and visual limits](INCREMENT-22.md).

Increment23 adds `TextAnnotationDefinition`/`TextAnnotation`, a strict plain Latin/Han single-code Watermark. Reader validates actual embedded document-font cmap/metrics/outlines with separate shared quotas, preserving body/template extraction contracts. AnnotationEditor measures and stores explicit scalar gaps before mutation; page transforms preserve logical baselines and compose millimetre quarterturn frames. Merger/Composition pre-count text and fresh-read completed annotated packages before returning, enforcing aggregate font/glyph/work/PNG limits across inputs/repeated pages. The bounded temporary ZIP validation is separate from product rendering; valid bytes stay unchanged.

## Document attachments (increment24)

Core immutable metadata/index → Reader bounded index/path/actual-byte access → dedicated Tool part-copy editor and explicit CLI extraction. Attachments remain outside drawing scenes. Reader IDs are opaque strings independent of graphical MaxUnitID. Edit-only pointer/index rewriting preserves original OFD identity and all unrelated bytes; unlinked old payloads/indexes remain, so removal is not redaction. Active Document.xml payload alias refuses edits. General page/merge/PDF adapters explicitly reject attachment pointers until preservation/embedding is implemented. OfdPackage verifies uncompressed CRC-32 as well as bounded length on every read; CRC does not authenticate content.

Increment25: Merger collects document attachments separately from graphical IDs/pages; Editor registers attached source documents independently of surviving pages; Composition carries the staged active index plus opaque binaries and fresh-validates output. Leaf AnnotationEditor retains its strict refusal. PdfAttachments builds bounded Filespec/EmbeddedFile/name-tree objects only with explicit embedAttachments consent; safe UF matches its sorted unique name-tree key, original parsed metadata fields are serialized separately, shared streams carry only actualSize. PdfFile skips compression for zero-byte streams to avoid invalid empty Flate members. No viewer actions/associated-file/signature behavior is implied.

Increment26: immutable inline navigation is part of OfdDocument; Reader interns immutable Document.xml models by canonicalpartpath and validates/caches navigation or expected failures oncesamepath, with distinct definition/text/input budgets. Root.DocBody metadata remains separate. NavigationCollector maps original(reader,document,PageID) to first output ID/viewport/world transform; page edits register navigation sources separately from surviving pages. Staging suppresses valid navigation then remaps originals in final composition. ExplicitClear never implies redaction. PDFNavigation creates hierarchical internal outlines and named destinations after actual PDFpage refs exist; one combined CatalogNames contains Dests+EmbeddedFiles. No automatic/external/region actions or GUI/fullparity claims.


Increment27: OfdObjectLink is a strict singleCLICK/defaultBoundary wire projection. Reader interns physical page models and caches canonical(docpath,pagepath) resolution/failures with physical/resolved/input limits. ObjectLinkCollector defers scoped target rebinding until all final output pages are known; composition validates originals, suppresses stage links and reattaches host links with exact rectangle-preserving transforms. PDFObjectLinks emits invisible-border internal link annotations after actual page refs exist. PageActions/Region/external execution are not supported. See INCREMENT-27.md.


Increment28 adds immutable physical-template link provenance and source-scoped repeated instances; TemplateInstance is an original host-ref ordinal carried through drawing sources to page composition. Merge keeps shared definitions, composition flattens instances, and both rebind target pages only after final output identities. World coordinates do not use Template.Area as placement. Cached canonical package key strings and128MiB uncached-template-path work join the existing1Mref/physical/resolved/model budgets; CLI inspectors reserve2MiB before serialization. See INCREMENT-28.md.


Increment29 separates owner drawing Boundary from OfdObjectLink.HitBox/OfdLinkRegion and resolved actual world hit Boundary/HasExplicitRegion. Source coordinate support deliberately intersects page/local space at owner origin0 andidentityCTM; unknown ancestor transforms/ambiguous drawingClips refuse. Collector preserves Region, merge treats Region Area separately from clip Area, identity composition preserves source Region while target mappings may rotate. Target-only updates retain activation geometry; explicit default reset alone widens it. See INCREMENT-29.md.

Increment30: [bounded nonzero owner-local Region/identityCTM and pure world translation evidence, validation and remaining ambiguity](INCREMENT-30.md). No new dependencies/fonts or Complete mappings;107Partial/463Pending/0Complete. Action-specific/OFDGUI hit semantics and all historical visual failures remain unverified/failed. Next recommended core chain: bounded reusable composite vector resource expansion, not implemented in30.

Increment31: [document-scoped single-level composite vector read/write/render/PDF/merge/page chain, budgets, P2 fix and explicit renderer limits](INCREMENT-31.md). Existing MIT/OFL assets only, no new dependency.112Partial/458Pending/0Complete; five new bounded core mappings. Raw scene identity remains separate from placed renderable snapshots; actual clipping/style/resource restrictions and new Splash29>1 false gates remain explicit. Rejected hard-clip candidate is preserved, not shipped. Region/GUI/full API parity is not expanded.

## Increment33 structural PageBlock

PageLayer.Entries retains an immutable ordered tree beside stable DFS leaf Objects. PageBlock child views share private owned XML; leaves own snapshots. No group coordinate/style/resource state. Preflight allXNodes/names/characters/depth before normalization/model clones; canonical physical and raw drawing-scene successes/failures have finite admission/aggregate work. Drawing-scene key includes canonical document, host path and logicalPageID for annotation context. Composition rebuilds group shells with fresh IDs around the same transformed leaf order; merge preserves structure and validates grouped outputs using a fresh reader. Render-only vector expansion clears structural Entries, keeping raw structural ownership separate from expanded children. See INCREMENT-33.md for exactbudgets/anonymouscompatibility and Unsupported scope.
