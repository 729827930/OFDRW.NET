# Increment 02: resources, templates and mixed graphics

Historical milestone at `2e4684bb0f6f4a2368c165d4197459641f6d105b`. See [INCREMENT-03.md](INCREMENT-03.md) for current font/style/clip and independent Java/native acceptance evidence.

This work continues the independent repository from `208882c835c5133bad3d279480e3700fb2f3b108`. The upstream baseline remains `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`; the complete .NET migration goal and the 14-module roadmap are unchanged.

## Executable behavior added

| Area | Actual implementation | Remaining boundary |
| --- | --- | --- |
| Geometry | `Point` and six-value `AffineMatrix` parse/serialize/map/compose, finite validation; graphic CTM applied before Boundary translation | No clipping/rasterizer or glyph outline transform engine |
| Paths/images | Ordered mixed graphic snapshots, nested PageBlock traversal, path S/M/L/Q/B/A/C grammar, path/image XML generation, selected styles and RGB colors | No CM extension, arbitrary path recovery, image decoding, mask/substitution/border rendering, complex color conversion or full style cascade |
| Resources | Correctly namespaced collections, immutable descriptors retaining raw XML, typed font/media metadata, descriptor-relative BaseLoc resolution and bounded raw font/image binary reads | Fonts are bytes/metadata only; no font parser, shaping, embedding workflow or image codec |
| Scoped lookup | PublicRes → DocumentRes → owning PageRes; later definitions override in that scope; immutable shared document catalog plus page overlays | PageRes support is a deliberate extension beyond current Java ResourceManage; no all-purpose resource renderer |
| DrawParam | Actual registered writer resources; selected Relative attribute/color inheritance with child overrides, cycle/missing-parent errors and 128-level depth cap | No complete layer/object/draw-parameter style cascade or defaults materialization |
| Page areas/templates | Physical/Application/Content/Bleed snapshots; document template declarations/references and locations; area precedence and ordered template/host/layer sequence | No rasterized composition, annotation/signature appearances or recursive template expansion |
| PNG | Original managed RGB8 PNG encoder, ZLib compression, chunk CRCs; image resources and bytes packaged into generated OFD | RGB8 noninterlaced output only; no decoder, alpha/ICC/color-management engine or general image converter |
| Text placement | Caller advances retained; absent advances become explicit uniform one-em spacing instead of overlapping glyph origins | Uniform spacing is not measured font metrics, shaping or automatic line breaking |

`create-graphics` produces a native OFD with a shared header template, text, blue vector rectangle and a two-pixel red/green PNG scaled into an image Boundary. The PNG is generated from caller RGB values; no external image/font asset is copied. Its [PNG framing reference](https://www.w3.org/TR/2025/REC-png-3-20250624/) is the W3C specification. The encoder code is original to this project and adds no runtime dependency.

```sh
mkdir -p artifacts
dotnet run --project samples/Ofdrw.Cli -- create-graphics artifacts/mixed.ofd
dotnet run --project samples/Ofdrw.Cli -- inspect artifacts/mixed.ofd
```

To inspect the actual drawing/resource pipeline in C#:

```csharp
using var reader = Ofdrw.Reader.OfdReader.Open("artifacts/mixed.ofd");
foreach (var source in reader.GetDrawingSequence(1))
    foreach (var item in source.Layer.Objects)
        Console.WriteLine($"{source.PagePath}: {item.Name} / {item.Id}");
var image = reader.GetPage(1).Objects.Single(o => o.Kind == "ImageObject");
byte[] png = reader.GetPageResources(1).ReadImageData(image.ResourceId!.Value);
```

## Source semantics compared

The per-file inventory now records **44 Partial, 526 Pending, zero Complete**. These are bounded adaptations, not a migration percentage. Source concepts consulted include `CT_PageArea`, `CT_TemplatePage`, `Template`, `CT_Layer`, `CT_PageBlock`, `CT_GraphicUnit`, `CT_Path`, `AbbreviatedData`, `OptVal`, `CT_Image`, `CT_MultiMedia`, `CT_DrawParam`, `Res`, resource collections, `ResourceManage`, `TemplatePageLocator`, `PageInfo` and `OFDReader`.

- A descriptor location is resolved once against its owner (`Document.xml` or page). A binary is then resolved against the descriptor's own directory plus `Res.BaseLoc`. Absolute binary paths ignore BaseLoc; absolute BaseLoc starts from package root. `.` and `/` directory references work. The implementation does not copy the upstream nested-relative descriptor double-prefix defect.
- Missing BaseLoc is tolerated as the descriptor directory, matching upstream fallback. Invalid or missing resource documents fail explicitly; upstream's catch-and-ignore behavior is deliberately not copied. A present invalid BaseLoc is rejected even if a binary reference is absolute.
- Public/document definitions preserve list order and later IDs replace earlier ones. Within a single descriptor file, duplicate IDs are rejected. Page resources overlay the document catalog without mutating it. Caches include document scope, canonical page paths, and shared immutable parsed descriptor documents.
- Page `Area` wins as a node. Otherwise, choose a usable template area by greatest **declaration** ZOrder, first reference winning ties; then CommonData area; then A4 only when no area exists. PhysicalBox → ApplicationBox → ContentBox supplies the effective box; BleedBox is retained but never substituted. A present unusable area raises an error.
- Drawing order is separate: whole template pages use reference ZOrder, omitted reference order becomes Body to match the pinned reader's actual behavior, and the host is appended at Body. Stable sort preserves ties. Layers are sorted within each source page, with mixed object order preserved within layers. This is not a global cross-page layer interleave.
- Templates inside template pages are ineffective on read, as upstream documents. The writer rejects generating them instead of silently creating an ineffective nested reference. Missing declarations or parts fail when needed; no recursive template graph walk occurs.
- Unknown page objects retain their full QName and XML snapshot. Foreign namespaces cannot alias OFD paths/resources. Only correctly namespaced supported resource collection/descriptor pairs enter the typed catalog; unprojected XML remains in `ResourceDocument.ToXml()`.
- Missing inherited drawing attributes remain absent. DrawParam resolution merges only LineWidth, Join, Cap, DashOffset, DashPattern, MiterLimit, FillColor and StrokeColor. Cycles/missing parents are errors, unlike upstream's tolerated partial-cycle result. Raw colors can be preserved without claiming gradient/color-space rendering.

## Verification and deliberate limits

The standalone suite contains 56 cases after this increment, including the previous ZIP/XML protections plus resource traversal/URI/DTD/duplicate/missing input, correct document/page scope, template precedence, mixed ordering, matrices, path arity/arc flags, DrawParam cycles/depth, descriptor immutability/sharing, disposed-reader binary access, PNG chunks/scanlines, namespace aliasing and writer reference integrity. The current recorded results and independent review are linked from [VALIDATION.md](VALIDATION.md).

Generated PNG bytes are also inspected outside the .NET encoder: Python verifies every chunk CRC, dimensions and decompressed scanline, and an available Pillow decoder checks exact pixel values. No raster image produced by an OFD viewer has been compared. No Java-reader opening of .NET output, full XSD/semantic validator, Windows execution, complete OFD rendering, PDF conversion or cryptographic interoperability is claimed.

Eight complete public upstream fixtures were smoke-read through metadata/resources/ordered scenes: six passed; one nonmatching root namespace and one non-zero-padded creation date were rejected under current strict policies. [The complete smoke record](verification/increment-02-upstream-smoke.json) preserves both gaps and successes. A successful scene snapshot is not proof that all object types can be rendered.

There are still no external NuGet dependencies. No new third-party font, image, PDF or crypto library was selected. Existing dependency-license/font-rights findings remain unresolved for later use; no unverified upstream font is redistributed or embedded. The root MIT copyright/license remains unchanged.

## Next dependency and recovery

Next work should establish a tested font metrics/glyph mapping backend and a complete drawing/style/clip/color model before measured text layout or PDF/raster rendering. Font parser source has Apache/iText-derived provenance; choose exact implementation/version and notices first, use licensed or synthetic fixtures, bound table reads, and test CJK/subset/CFF/TTC and malformed inputs. In parallel, core actions, attachments, annotations, composite objects and complete resource semantics still need real implementations. Full layout, converters, GM/signatures/encryption, merge/delete rebasing and archival checking remain in the roadmap.

Resume in `/workspace/OFDRW.NET`, inspect `git log -1` and `git status`, then run `./scripts/test.sh` (or the documented `dotnet` commands). Container SDK setup remains in [DOTNET.md](DOTNET.md). The ignored `artifacts/OFDRW.NET.bundle` preserves the independent repository's complete local history; clone it into a new directory only for recovery, not as a duplicate active task. Continue from the latest commit and regenerate the same pinned inventory when mappings change.

GitHub upload is still pending a verified exact new private remote from the parent task. No existing remote is used, no NuGet package is published, no deployment is performed, and no business repository, credentials or database service is involved.
