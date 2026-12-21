using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Font;

namespace Ofdrw.Writer;

/// <summary>Fixed-coordinate OFD generation with embedded metrics and opt-in simple shaping. No automatic layout.</summary>
public sealed partial class FixedDocumentBuilder
{
    private readonly List<FixedPageBuilder> pages = [];
    private readonly List<FontResource> fonts = [];
    private readonly Dictionary<OfdId, SfntFont> fontMetrics = [];
    private readonly List<MediaResource> media = [];
    private readonly Dictionary<OfdId, XElement> drawingParameters = [];
    private readonly Dictionary<OfdId, XElement> colorSpaces = [];
    private readonly Dictionary<string, byte[]> binaries = new(StringComparer.Ordinal);
    private readonly List<(TemplateDefinition Definition, FixedPageBuilder Page)> templates = [];
    private readonly Dictionary<OfdId,CompositeGraphicUnit> composites=[];
    private readonly Dictionary<OfdId,int> compositeHeights=[];
    private uint lastId;
    public DocumentInfo Info { get; }
    public Box DefaultPageBox { get; }
    public OfdPermissions? Permissions {get;set;}
    public OfdViewPreferences? ViewPreferences {get;set;}
    /// <summary>When true, subsets embedded TrueType fonts during <see cref="BuildPackage"/> to glyphs actually referenced by pages/templates.</summary>
    public bool AutoSubsetEmbeddedFonts { get; set; }
    /// <summary>OFD root DocType attribute (defaults to <c>"OFD"</c>; set to <c>"OFD-H"</c> for GB/T 48666-2026 EMR or <c>"OFD-A"</c> for archive).</summary>
    public string DocType { get; set; } = "OFD";
    /// <summary>When true, orders ZIP entries linearly per GB/T 48666-2026 §6.1.3.</summary>
    public bool LinearizePackage { get; set; }

    public FixedDocumentBuilder(DocumentInfo? info = null, Box? defaultPageBox = null)
    {
        Info = info ?? new DocumentInfo(Guid.NewGuid().ToString("N"), Creator: "OFDRW.NET", CreatorVersion: "0.1.0");
        DefaultPageBox = defaultPageBox ?? Box.A4;
        ValidateBox(DefaultPageBox);
    }

    internal OfdId NextId() => new(checked(++lastId));
    internal OfdId PreviewNextId() => new(checked(lastId+1));
    internal OfdId PreviewNextId(uint offset) => new(checked(lastId+offset));

    /// <summary>References an installed viewer font. No font data is copied or embedded.</summary>
    public OfdId AddFont(string fontName, string? familyName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fontName);
        var id = NextId();
        fonts.Add(new FontResource(id, fontName, familyName));
        return id;
    }

    /// <summary>Embeds caller-supplied font bytes; requires permissive OS/2 embedding flags. Caller must hold asset rights.</summary>
    public OfdId AddEmbeddedFont(string fontName, ReadOnlySpan<byte> data, string? familyName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fontName);
        var metrics = SfntFont.Load(data);
        if (!metrics.CanEmbedOutlines) throw new NotSupportedException("Font OS/2 embedding flags are missing, restricted or bitmap-only.");
        var id = NextId();
        var file = $"font-{id}.{(metrics.IsCff ? "otf" : "ttf")}";
        fonts.Add(new(id, fontName, familyName, file));
        fontMetrics.Add(id, metrics);
        binaries.Add("Doc_0/Res/" + file, data.ToArray());
        return id;
    }

    /// <summary>Explicit zero-based collection face, extracted to standalone SFNT before embedding.
    /// No automatic fallback or still-valid font signature claim.</summary>
    public OfdId AddEmbeddedFontFace(string fontName,ReadOnlySpan<byte> collection,int faceIndex,string? familyName=null)
        =>AddEmbeddedFont(fontName,SfntFontCollection.Load(collection).ExtractFace(faceIndex),familyName);
    public OfdId AddEmbeddedFontFace(string fontName,ReadOnlySpan<byte> collection,int faceIndex,string? familyName,bool stripBitmapTables)
        =>AddEmbeddedFont(fontName,SfntFontCollection.Load(collection).ExtractFace(faceIndex,stripBitmapTables),familyName);

    internal IReadOnlyList<double> DefaultAdvances(OfdId font, string text, double size) => fontMetrics.TryGetValue(font, out var metrics)
        ? Array.AsReadOnly(metrics.Measure(text, size).Glyphs.SkipLast(1).Select(g => g.Advance).ToArray())
        : Array.AsReadOnly(Enumerable.Repeat(size, Math.Max(0, text.EnumerateRunes().Count() - 1)).ToArray());

    public FixedPageBuilder AddPage(Box? physicalBox = null)
    {
        if (physicalBox is { } box) ValidateBox(box);
        var page = new FixedPageBuilder(this, NextId(), NextId(), physicalBox);
        pages.Add(page);
        return page;
    }

    internal ShapedRun Shape(OfdId font, string text, double size, string script) => fontMetrics.TryGetValue(font, out var metrics)
        ? metrics.ShapeSimpleHorizontal(text, size, script) : throw new NotSupportedException("Shaped text requires an embedded font.");

    /// <summary>Define one reusable document-scoped vector. Nominal dimensions clip; no Boundary auto-fit.</summary>
    public OfdId AddComposite(double width,double height,Action<FixedCompositeBuilder> content)
    {
        ArgumentNullException.ThrowIfNull(content);var id=NextId();var builder=new FixedCompositeBuilder(new FixedPageBuilder(this,id,NextId(),null,isTemplate:true));content(builder);
        var vector=CompositeGraphicUnit.Create(id,width,height,builder.Objects());
        var depth=1;foreach(var child in vector.Objects.Where(o=>o.Kind=="CompositeObject"))depth=Math.Max(depth,1+compositeHeights[child.ResourceId!.Value]);
        if(depth>8)throw new InvalidDataException("Composite definition reference depth exceeds8.");
        composites.Add(id,vector);compositeHeights.Add(id,depth);return id;
    }
    internal bool HasComposite(OfdId id)=>composites.ContainsKey(id);
    internal SfntFont PositionedFont(OfdId id)=>fontMetrics.TryGetValue(id,out var font)?font:throw new NotSupportedException("Positioned text requires an explicit embedded font; viewer/system fallback is unsupported.");

    internal bool HasFont(OfdId id) => fonts.Any(f => f.Id == id);
    internal bool HasImage(OfdId id) => media.Any(m => m.Id == id && m.Type == "Image");
    internal bool HasTemplate(OfdId id) => templates.Any(t => t.Definition.Id == id);
    internal void ValidateStyle(GraphicStyle? style,bool allowAxialFill=false)
    {
        if (style?.DrawParameter is { } id && !drawingParameters.ContainsKey(id))
            throw new ArgumentException("Drawing parameter must belong to this document.", nameof(style));
        foreach (var color in new[] { style?.FillColor, style?.StrokeColor }.OfType<OfdColor>())
        {
            if (!color.IsBasic)
            {
                if(!allowAxialFill||!ReferenceEquals(color,style!.FillColor))throw new NotSupportedException("Generating gradients is limited to inline Path fill.");
                if(color.ColorSpace is{}outer)
                {
                    if(!colorSpaces.TryGetValue(outer,out var outerXml))throw new ArgumentException("Outer axial color space must belong to this document.");var outerSpace=ColorSpaceDefinition.Parse(outerXml);
                    if(outerSpace.Type!=DeviceColorSpace.RGB||outerSpace.BitsPerComponent!=8||outerSpace.Palette.Count!=0||outerSpace.Profile!=null)throw new NotSupportedException("Outer axial space requires direct RGB8.");
                }
                var matrix=style.Transform??AffineMatrix.Identity;var determinant=matrix.A*matrix.D-matrix.B*matrix.C;
                if(!double.IsFinite(determinant)||Math.Abs(determinant)<1e-12)throw new NotSupportedException("Axial paint requires a stable invertible object CTM.");
                var stops=color.HasTilingPattern?new[]{color.ReadPattern().Ink}:color.HasRadialShading?color.ReadRadial().Stops.Select(s=>s.Color):color.ReadAxial().Stops.Select(s=>s.Color);foreach(var stop in stops)
                {
                    var endpoint=stop.ColorSpace is{}sid?colorSpaces.TryGetValue(sid,out var resource)?ColorSpaceDefinition.Parse(resource):throw new ArgumentException("Axial stop color space must belong to this document."):new ColorSpaceDefinition();
                    if(endpoint.Type!=DeviceColorSpace.RGB||endpoint.BitsPerComponent!=8||endpoint.Palette.Count!=0||endpoint.Profile!=null)throw new NotSupportedException("Axial stops require direct RGB8.");endpoint.ValidateValues(stop.Values!);
                }
                continue;
            }
            var space = color.ColorSpace is { } cs ? colorSpaces.TryGetValue(cs, out var xml) ? ColorSpaceDefinition.Parse(xml)
                : throw new ArgumentException("Color space must belong to this document.", nameof(style)) : new ColorSpaceDefinition();
            var values = color.Values ?? (color.Index is { } index ? index < space.Palette.Count ? space.Palette[index] : throw new InvalidDataException("Palette index out of range.") : new int[space.Components]);
            space.ValidateValues(values);
        }
    }

    public OfdId AddColorSpace(ColorSpaceDefinition definition)
    {
        if (definition.Profile is not null) throw new NotSupportedException("Embedding ICC profiles is not implemented.");
        var id = NextId(); colorSpaces.Add(id, definition.ToXml(id)); return id;
    }

    public OfdId AddDrawingParameters(double? lineWidth = null, RgbColor? strokeColor = null, RgbColor? fillColor = null, OfdId? relative = null,
        string? cap = null, string? join = null, IReadOnlyList<double>? dashPattern = null, double? dashOffset = null, double? miterLimit = null)
    {
        if (lineWidth is { } width && (!double.IsFinite(width) || width < 0)) throw new ArgumentOutOfRangeException(nameof(lineWidth));
        if (relative is { } parent && !drawingParameters.ContainsKey(parent)) throw new ArgumentException("Relative DrawParam must already exist in this document.", nameof(relative));
        if (cap is not null && !new[]{"Butt","Round","Square"}.Contains(cap,StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Unknown cap.",nameof(cap));
        if (join is not null && !new[]{"Miter","Round","Bevel"}.Contains(join,StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Unknown join.",nameof(join));
        if (dashPattern is not null && (dashPattern.Count>256 || dashPattern.Any(v=>!double.IsFinite(v)||v<0) || dashPattern.Count>0 && dashPattern.All(v=>v==0))) throw new ArgumentException("Invalid dash pattern.",nameof(dashPattern));
        if (dashOffset is{}offset && !double.IsFinite(offset) || miterLimit is{}limit && (!double.IsFinite(limit)||limit<1)) throw new ArgumentOutOfRangeException(nameof(miterLimit));
        var id = NextId();
        var xml = OfdXml.Element("DrawParam", new XAttribute("ID", id), relative is null ? null : new XAttribute("Relative", relative),
            lineWidth is null ? null : new XAttribute("LineWidth", OfdXml.Number(lineWidth.Value)),
            cap is null ? null : new XAttribute("Cap",cap), join is null ? null : new XAttribute("Join",join),
            dashPattern is null ? null : new XAttribute("DashPattern",string.Join(' ',dashPattern.Select(OfdXml.Number))),
            dashOffset is null ? null : new XAttribute("DashOffset",OfdXml.Number(dashOffset.Value)),
            miterLimit is null ? null : new XAttribute("MiterLimit",OfdXml.Number(miterLimit.Value)),
            strokeColor?.ToElement("StrokeColor"), fillColor?.ToElement("FillColor"));
        drawingParameters.Add(id, xml);
        return id;
    }

    public OfdId AddRgbImage(int width, int height, ReadOnlySpan<byte> pixels) => AddEncodedImage(PngEncoder.EncodeRgb(width,height,pixels),"PNG");
    /// <summary>Document-owned typed solid colors and bounded Direct axial fill; no gradient stroke.</summary>
    public OfdId AddDrawingParameter(DrawingParameterDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);definition.Validate();
        if(definition.Relative is{}parent&&!drawingParameters.ContainsKey(parent))throw new ArgumentException("Relative DrawParam must already exist in this document.",nameof(definition));
        ValidateStyle(new(FillColor:definition.FillColor,StrokeColor:definition.StrokeColor),allowAxialFill:true);var id=NextId();drawingParameters.Add(id,definition.ToXml(id));return id;
    }
    public OfdId AddRgbaImage(int width, int height, ReadOnlySpan<byte> pixels) => AddEncodedImage(PngEncoder.EncodeRgba(width,height,pixels),"PNG");

    /// <summary>Registers caller-encoded PNG/JPEG/BMP/GIF/TIFF/JP2/J2K/JB2. PNG/JPEG/JP2/J2K/JB2 registration checks bounded
    /// bytes/signature; BMP/GIF/TIFF are fully decoded before mutating state. Renderers validate all codecs.</summary>
    public OfdId AddEncodedImage(ReadOnlySpan<byte> data,string format)
    {
        var normalized=Ofdrw.Imaging.EncodedImageFormat.Normalize(format)??throw new ArgumentNullException(nameof(format));
        if(data.Length>32*1024*1024)throw new InvalidDataException("Encoded image byte budget exceeded.");
        if(!(normalized switch {"PNG"=>data.StartsWith(new byte[]{137,80,78,71,13,10,26,10}),"JPEG"=>data.StartsWith(new byte[]{255,216}),"TIFF"=>data.StartsWith("II"u8)||data.StartsWith("MM"u8),"GIF"=>data.StartsWith("GIF87a"u8)||data.StartsWith("GIF89a"u8),"JP2"=>data.StartsWith(new byte[]{0,0,0,12,106,80,32,32,13,10,135,10}),"J2K"=>data.StartsWith(new byte[]{255,79,255,81}),"JB2"=>data.StartsWith(Ofdrw.Imaging.Jbig2Decoder.FileSignature),_=>data.StartsWith("BM"u8)}))throw new InvalidDataException("Invalid encoded image signature.");
        if(normalized=="BMP")_ = Ofdrw.Imaging.BmpDecoder.Decode(data);
        if(normalized=="GIF")_ = Ofdrw.Imaging.GifDecoder.Decode(data);
        if(normalized=="TIFF")_ = Ofdrw.Imaging.TiffDecoder.Decode(data);
        var id=NextId();var extension=normalized switch {"PNG"=>"png","BMP"=>"bmp","GIF"=>"gif","TIFF"=>"tif","JP2"=>"jp2","J2K"=>"j2k","JB2"=>"jb2",_=>"jpg"};var file=$"image-{id}.{extension}";
        binaries.Add($"Doc_0/Res/{file}",data.ToArray());media.Add(new(id,"Image",file,normalized));return id;
    }

    public FixedPageBuilder AddTemplate(string? name = null, Box? physicalBox = null, LayerType order = LayerType.Background)
    {
        if (!Enum.IsDefined(order)) throw new ArgumentOutOfRangeException(nameof(order));
        if (physicalBox is { } box) ValidateBox(box);
        var id = NextId();
        var page = new FixedPageBuilder(this, id, NextId(), physicalBox, isTemplate: true);
        templates.Add((new(id, $"Templates/Template_{id}/Content.xml", order, name), page));
        return page;
    }
    internal static void ValidateBox(Box box) => _ = new Box(box.X, box.Y, box.Width, box.Height);

    public OfdPackageBuilder BuildPackage()
    {
        if (pages.Count == 0) throw new InvalidOperationException("Add at least one page before generating an OFD.");
        var navigation=Navigation??OfdNavigation.Empty;
        var navigationPages=BuildNavigationSnapshot(navigation,out var navigationTemplates);
        var document = new OfdDocument(lastId, DefaultPageBox,
            pages.Select((p, index) => new PageReference(p.Id, $"Pages/Page_{index}/Content.xml")),
            fonts.Count == 0 && drawingParameters.Count == 0 && colorSpaces.Count == 0 && composites.Count == 0 ? [] : ["PublicRes.xml"], media.Count == 0 ? [] : ["DocumentRes.xml"], templates.Select(t => t.Definition),attachments:attachments.Count==0?null:"Attachments.xml",navigation:navigation){Permissions=Permissions,ViewPreferences=ViewPreferences};
        var package = new OfdPackageBuilder { LinearizeEntries = LinearizePackage }
            .AddXml("OFD.xml", new OfdRoot([new DocumentBody(Info, "Doc_0/Document.xml")], docType: DocType).ToXml())
            .AddXml("Doc_0/Document.xml", document.ToXml());
        if (fonts.Count > 0 || drawingParameters.Count > 0 || colorSpaces.Count > 0 || composites.Count > 0)
        {
            var resources = OfdResources.CreateFonts(fonts);
            if (drawingParameters.Count > 0) resources.Root!.Add(OfdXml.Element("DrawParams", drawingParameters.Values.Select(e => new XElement(e))));
            if (colorSpaces.Count > 0) resources.Root!.Add(OfdXml.Element("ColorSpaces", colorSpaces.Values.Select(e => new XElement(e))));
            if(composites.Count>0)resources.Root!.Add(OfdXml.Element("CompositeGraphicUnits",composites.Values.Select(v=>v.ToXml())));
            package.AddXml("Doc_0/PublicRes.xml", resources);
        }
        if (media.Count > 0) package.AddXml("Doc_0/DocumentRes.xml", ResourceDocument.Create(media: media).ToXml());
        foreach (var (name, bytes) in binaries)
        {
            if (AutoSubsetEmbeddedFonts && name.StartsWith("Doc_0/Res/font-", StringComparison.Ordinal) && name.EndsWith(".ttf", StringComparison.Ordinal))
            {
                var fontRes = fonts.FirstOrDefault(f => f.FontFile is not null && name.EndsWith("/" + f.FontFile, StringComparison.Ordinal));
                if (fontRes is not null && fontMetrics.TryGetValue(fontRes.Id, out var metrics) && !metrics.IsCff)
                {
                    var usedGlyphs = CollectUsedGlyphIds(fontRes.Id, metrics);
                    if (usedGlyphs.Count > 0)
                    {
                        try
                        {
                            var sub = TtfSubsetter.Subset(bytes, usedGlyphs);
                            package.AddPart(name, sub.FontBytes);
                            continue;
                        }
                        catch (Exception ex) when (ex is NotSupportedException or InvalidDataException) { }
                    }
                }
            }
            package.AddPart(name, bytes);
        }
        AddAttachmentParts(package);
        foreach (var template in templates) package.AddXml("Doc_0/" + template.Definition.BaseLocation, (navigationTemplates?.GetValueOrDefault(template.Definition.Id)??template.Page.Build()).ToXml());
        for (var i = 0; i < pages.Count; i++) package.AddXml($"Doc_0/Pages/Page_{i}/Content.xml", (navigationPages?[i]??pages[i].Build()).ToXml());
        return package;
    }

    private HashSet<ushort> CollectUsedGlyphIds(OfdId fontId, SfntFont metrics)
    {
        var used = new HashSet<ushort> { 0 };
        var idStr = fontId.ToString();
        void Scan(IEnumerable<XElement> elements)
        {
            foreach (var obj in elements)
            {
                foreach (var textObj in obj.DescendantsAndSelf(OfdXml.Namespace + "TextObject"))
                {
                    if ((string?)textObj.Attribute("Font") != idStr) continue;
                    foreach (var tc in textObj.Elements(OfdXml.Namespace + "TextCode"))
                    {
                        foreach (var rune in tc.Value.EnumerateRunes())
                        {
                            var gid = metrics.GetGlyphId(rune.Value);
                            if (gid != 0) used.Add(gid);
                        }
                    }
                    foreach (var cg in textObj.Elements(OfdXml.Namespace + "CGTransform"))
                    {
                        var glyphsAttr = (string?)cg.Element(OfdXml.Namespace + "Glyphs")?.Value;
                        if (string.IsNullOrWhiteSpace(glyphsAttr)) continue;
                        foreach (var tok in glyphsAttr.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                            if (ushort.TryParse(tok, out var gid)) used.Add(gid);
                    }
                }
            }
        }
        foreach (var p in pages) Scan(p.ContentObjects);
        foreach (var t in templates) Scan(t.Page.ContentObjects);
        return used;
    }

    public void Write(Stream output, bool leaveOpen = true) => BuildPackage().Write(output, leaveOpen);
    public void Write(string path, bool overwrite = false) => BuildPackage().Write(path, overwrite);
}

public sealed partial class FixedPageBuilder
{
    private readonly FixedDocumentBuilder document;
    private readonly OfdId layerId;
    private readonly Box? physicalBox;
    private PageArea? area;
    private readonly bool isTemplate;
    private readonly bool bodyLinksAllowed;
    private readonly int blockDepth;
    private readonly List<XElement> objects = [];
    private readonly List<TemplateReference> templates = [];
    private OfdId? layerDrawParameter;
    public OfdId Id { get; }
    /// <summary>Set this page/template layer's drawing parameters. Structural groups do not create a style scope.</summary>
    public FixedPageBuilder SetDrawingParameters(OfdId? value)
    {document.ValidateStyle(new(DrawParameter:value));layerDrawParameter=value;return this;}

    internal FixedPageBuilder(FixedDocumentBuilder document, OfdId id, OfdId layerId, Box? physicalBox, bool isTemplate = false, int blockDepth = 0, bool? bodyLinksAllowed = null) =>
        (this.document, Id, this.layerId, this.physicalBox, this.isTemplate, this.blockDepth, this.bodyLinksAllowed) =
        (document, id, layerId, physicalBox, isTemplate, blockDepth, bodyLinksAllowed ?? !isTemplate);

    /// <summary>Add an ordered structural group. Child positions stay in page coordinates;
    /// the group has no transform/style/opacity or separate resource scope.</summary>
    public FixedPageBuilder AddBlock(Action<FixedBlockBuilder> content)
    {
        objects.Add(CreateBlock(content).ToXml());return this;
    }
    internal PageBlock CreateBlock(Action<FixedBlockBuilder> content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if(blockDepth>=PageBlockTree.MaxDepth)throw new InvalidDataException("Writer PageBlock depth exceeds8.");
        var id=document.NextId();var detached=new FixedPageBuilder(document,id,id,null,true,blockDepth+1,bodyLinksAllowed);
        content(new FixedBlockBuilder(detached,id));
        return PageBlock.Create(id,detached.objects);
    }
    internal IEnumerable<XElement> ContentObjects=>objects;
    public OfdId RegisterEmbeddedFont(string name,ReadOnlySpan<byte> bytes,string? familyName=null)=>document.AddEmbeddedFont(name,bytes,familyName);
    internal void AppendBlock(PageBlock block)=>objects.Add(block.ToXml());

    /// <summary>Replace or remove one CLICK internal Goto on the last direct body Text/Path/Image.
    /// Omitted Region uses its page-world Boundary. Body PageBlock descendants can use the
    /// FixedBlockBuilder counterpart. Hidden/clipped objects, templates and Composite are
    /// unsupported. Build rechecks targets and current page viewports.
    /// Passing null removes the action; this does not redact any underlying content.</summary>
    public FixedPageBuilder SetLastObjectLink(NavigationTarget? target)
    {
        if(!bodyLinksAllowed)throw new NotSupportedException("Writer object links require a body-page graphic; template and resource content are unsupported.");
        if(objects.Count==0)throw new InvalidOperationException("Add a Text, Path or Image before assigning its link.");
        var original=objects[^1];
        if(original.Name.Namespace!=OfdXml.Namespace||original.Name.LocalName is not("TextObject"or"PathObject"or"ImageObject"))
            throw new NotSupportedException("Writer links cannot attach to PageBlock or Composite objects.");
        var candidate=new XElement(original);candidate.Elements(OfdXml.Namespace+"Actions").Remove();
        if(target!=null)
        {
            candidate.Add(OfdObjectLink.Actions(target));
            _=OfdObjectLink.ParseOwner(candidate); // Validate before mutating any builder state.
        }
        objects[^1]=candidate;return this;
    }
    internal bool HasObjectLinks=>objects.Any(o=>o.DescendantsAndSelf().Any(e=>e.Name==OfdXml.Namespace+"Actions"));

    /// <summary>All positions, font sizes and caller-supplied advances are in millimetres.</summary>
    public FixedPageBuilder AddText(string text,Box boundary,OfdId font,double size,double x=0,double? y=null,
        IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
        =>AddOrientedPaintedText(text,boundary,font,size,0,false,true,x,y,advances,style,horizontalScale);
    public FixedPageBuilder AddPaintedText(string text,Box boundary,OfdId font,double size,bool stroke,bool fill,double x=0,double? y=null,
        IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
        =>AddOrientedPaintedText(text,boundary,font,size,0,stroke,fill,x,y,advances,style,horizontalScale);
    /// <summary>Per-glyph clockwise quarter-turn; explicit baseline anchors and DeltaX are not rotated.</summary>
    public FixedPageBuilder AddOrientedText(string text,Box boundary,OfdId font,double size,int charDirection,double x=0,double? y=null,
        IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
        =>AddOrientedPaintedText(text,boundary,font,size,charDirection,false,true,x,y,advances,style,horizontalScale);
    /// <summary>Paint transformed glyph outlines with a millimetre pen, then object CTM. Stroke precedes fill.</summary>
    public FixedPageBuilder AddOrientedPaintedText(string text,Box boundary,OfdId font,double size,int charDirection,bool stroke,bool fill,double x=0,double? y=null,
        IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
        =>AddStyledText(text,boundary,font,size,stroke,fill,null,false,charDirection,x,y,advances,style,horizontalScale);
    /// <summary>Paint transformed glyph outlines with optional OFD Weight and Italic attributes.</summary>
    public FixedPageBuilder AddStyledText(string text,Box boundary,OfdId font,double size,bool stroke,bool fill,int? weight=null,bool italic=false,
        int charDirection=0,double x=0,double? y=null,IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
    {
        ArgumentNullException.ThrowIfNull(text);
        FixedDocumentBuilder.ValidateBox(boundary);
        if (!document.HasFont(font)) throw new ArgumentException("The font must belong to this document.", nameof(font));
        if (!double.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        if (!double.IsFinite(x) || !double.IsFinite(y ?? size)) throw new ArgumentOutOfRangeException(nameof(x));
        var scalarCount = text.EnumerateRunes().Count();
        // Emit explicit advances under the writer's existing policy. Reading an
        // external missing-DeltaX TextCode uses declared zero movement unless
        // a renderer explicitly selects the embedded-hmtx compatibility mode.
        ValidateHScale(horizontalScale);TextOrientation.Validate(charDirection);
        advances ??= document.DefaultAdvances(font, text, size).Select(v=>v*horizontalScale).ToArray();
        if (advances is not null && advances.Count != Math.Max(0, scalarCount - 1))
            throw new ArgumentException("Supply one advance between each pair of Unicode scalar values.", nameof(advances));
        var delta = advances is null || advances.Count == 0 ? null : string.Join(' ', advances.Select(OfdXml.Number));
        var item = new TextObject(document.NextId(), boundary, font, size,
            Array.AsReadOnly(new[] { new TextCode(text, x, y ?? size, delta) }), style, horizontalScale){CharDirection=charDirection,Stroke=stroke,Fill=fill,Weight=weight,Italic=italic};
        document.ValidateStyle(style);
        objects.Add(OfdPage.Create(layerId, [item]).Layers.Single().Objects.Single().ToXml());
        return this;
    }

    /// <summary>Write explicit scalar-gap coordinates. ReadDirection is metadata, not an automatic
    /// layout request: DX/DY are world-local offsets and are never rotated, scaled or negated.
    /// Every array needs exactly one finite gap per scalar pair. Plain Latin/Han only;
    /// canvas alignment, vertical metrics/substitution, shaping and automatic replacement are unsupported.</summary>
    public FixedPageBuilder AddPositionedText(string text,Box boundary,OfdId font,double size,Point origin,
        IReadOnlyList<double> deltaX,IReadOnlyList<double> deltaY,int readDirection=0,int charDirection=0,
        GraphicStyle? style=null,double horizontalScale=1)
    {
        ArgumentNullException.ThrowIfNull(text);ArgumentNullException.ThrowIfNull(deltaX);ArgumentNullException.ThrowIfNull(deltaY);
        FixedDocumentBuilder.ValidateBox(boundary);document.ValidateStyle(style);ValidateHScale(horizontalScale);
        TextOrientation.Validate(readDirection);TextOrientation.Validate(charDirection);
        if(!document.HasFont(font))throw new ArgumentException("The font must belong to this document.",nameof(font));
        if(!double.IsFinite(size)||size<=0||size>1000)throw new ArgumentOutOfRangeException(nameof(size));
        var metrics=document.PositionedFont(font);
        if(text.Length>32768)throw new InvalidDataException("Positioned text UTF16 budget exceeds32768.");
        var remaining=text.AsSpan();var count=0;
        while(!remaining.IsEmpty)
        {
            if(Rune.DecodeFromUtf16(remaining,out var rune,out var consumed)!=System.Buffers.OperationStatus.Done)throw new ArgumentException("Positioned text contains invalid UTF16.",nameof(text));remaining=remaining[consumed..];var cp=rune.Value;
            if(!(cp is >=0x20 and <=0x24f or >=0x3000 and <=0x303f or >=0x3400 and <=0x9fff or >=0xff01 and <=0xff60 or >=0xffe0 and <=0xffe6 or >=0x20000 and <=0x323af)||Rune.GetUnicodeCategory(rune)is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark or System.Globalization.UnicodeCategory.EnclosingMark or System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.Control)throw new NotSupportedException("Positioned text supports plain printable Latin/Han; shaping, marks and BiDi are unsupported.");
            if(metrics.GetGlyphId(cp)==0)throw new NotSupportedException($"Positioned font has no glyph for U+{cp:X}.");
            if(++count>16384)throw new InvalidDataException("Positioned text scalar budget exceeds16384.");
        }
        var gaps=Math.Max(0,count-1);if(deltaX.Count!=gaps||deltaY.Count!=gaps)throw new ArgumentException("Supply explicit DX and DY for every Unicode scalar gap, including zero gaps.");
        static void Coordinate(double value){if(!double.IsFinite(value)||Math.Abs(value)>1e9)throw new ArgumentOutOfRangeException(nameof(value),"Positioned baseline/delta must be finite and bounded.");}
        var x=origin.X;var y=origin.Y;Coordinate(x);Coordinate(y);var dx=new string[gaps];var dy=new string[gaps];
        for(var i=0;i<gaps;i++){var vx=deltaX[i];var vy=deltaY[i];Coordinate(vx);Coordinate(vy);x+=vx;y+=vy;Coordinate(x);Coordinate(y);dx[i]=OfdXml.Number(vx);dy[i]=OfdXml.Number(vy);}
        var code=new TextCode(text,origin.X,origin.Y,gaps==0?null:string.Join(' ',dx),gaps==0?null:string.Join(' ',dy));
        var item=new TextObject(document.NextId(),boundary,font,size,Array.AsReadOnly(new[]{code}),style,horizontalScale){CharDirection=charDirection,ReadDirection=readDirection};
        objects.Add(OfdPage.Create(layerId,[item]).Layers.Single().Objects.Single().ToXml());return this;
    }

    /// <summary>Opt-in Latin/Han liga+kern shaping; preserves UTF-16 cluster text and explicit origins.
    /// Requires an embedded font. Complex scripts, marks and full OpenType shaping are unsupported.</summary>
    public FixedPageBuilder AddShapedText(string text,Box boundary,OfdId font,double size,double x=0,double? y=null,
        GraphicStyle? style=null,string script="latn",double horizontalScale=1)
        =>AddOrientedShapedText(text,boundary,font,size,0,x,y,style,script,horizontalScale);
    public FixedPageBuilder AddOrientedShapedText(string text, Box boundary, OfdId font, double size, int charDirection, double x = 0, double? y = null,
        GraphicStyle? style = null, string script = "latn", double horizontalScale = 1)
    {
        FixedDocumentBuilder.ValidateBox(boundary); document.ValidateStyle(style);
        if (!double.IsFinite(x) || !double.IsFinite(y ?? size)) throw new ArgumentOutOfRangeException(nameof(x));
        ValidateHScale(horizontalScale);TextOrientation.Validate(charDirection);
        var run = document.Shape(font, text, size, script);
        if(run.Clusters.Any(c=>c.GlyphCount>1)&&(charDirection!=0||run.Clusters.Count>1024))throw new NotSupportedException("Expanded scalar writer requires horizontal text and at most1024 clusters.");
        var codes = new List<TextCode>(); double cursor = x;
        foreach(var cluster in run.Clusters)
        {
            var firstGlyph=run.Glyphs[cluster.GlyphStart];var source=text.Substring(cluster.Utf16Start,cluster.Utf16Length);
            if(cluster.GlyphCount==1)codes.Add(new(source,cursor+firstGlyph.OffsetX*horizontalScale,(y??size)-firstGlyph.OffsetY));
            else
            {
                if(cluster.GlyphCount>256||source.Length>256||source.EnumerateRunes().Count()!=1&&cluster.Utf16Length==cluster.GlyphCount)throw new NotSupportedException("Multiple-output writer clusters require one scalar or an unequal-count whole source range<=256UTF16.");
                var steps=new List<string>();for(var i=0;i<cluster.GlyphCount;i++){var g=run.Glyphs[cluster.GlyphStart+i];var nominal=document.PositionedFont(font).GetGlyphMetrics(g.GlyphId).AdvanceWidth*(size/document.PositionedFont(font).UnitsPerEm);if(g.OffsetX!=0||g.OffsetY!=0||g.Advance!=nominal)throw new NotSupportedException("Expanded scalar writer requires zero offsets and nominal advances.");if(i+1<cluster.GlyphCount)steps.Add(OfdXml.Number(g.Advance*horizontalScale));}
                if(cluster.Advance<=0)throw new NotSupportedException("Expanded scalar requires positive advance.");codes.Add(new(source,cursor,y??size,string.Join(' ',steps)));
            }
            for(var i=0;i<cluster.GlyphCount;i++)cursor+=run.Glyphs[cluster.GlyphStart+i].Advance*horizontalScale;
            if(!double.IsFinite(cursor))throw new ArgumentOutOfRangeException(nameof(size));
        }
        var item = new TextObject(new OfdId(1), boundary, font, size, codes.AsReadOnly(), style, horizontalScale){CharDirection=charDirection};
        var xml = OfdPage.Create(layerId, [item]).Layers.Single().Objects.Single().ToXml();var first=xml.Element(OfdXml.Namespace+"TextCode");
        foreach(var cluster in run.Clusters)first!.AddBeforeSelf(new OfdGlyphTransform(cluster.Utf16Start,run.Glyphs.Skip(cluster.GlyphStart).Take(cluster.GlyphCount).Select(g=>g.GlyphId),cluster.Utf16Length).ToXml());
        var validation=TextGlyphMappings.Read(xml,document.PositionedFont(font).GlyphCount);
        foreach(var map in validation.Values)if(map.Expansion!=null)map.ExpansionAdvance(id=>document.PositionedFont(font).GetGlyphMetrics(id).AdvanceWidth*(size/document.PositionedFont(font).UnitsPerEm)*horizontalScale);
        xml.SetAttributeValue("ID",document.NextId());objects.Add(xml); return this;
    }

    private static void ValidateHScale(double scale)
    {
        if(!double.IsFinite(scale)||scale<1e-6||scale>100)throw new ArgumentOutOfRangeException(nameof(scale),"Supported horizontal scale range is1e-6..100.");
    }
    public FixedPageBuilder SetArea(PageArea value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if(value.PhysicalBox==null)throw new ArgumentException("A writer page area requires PhysicalBox.",nameof(value));
        foreach(var box in new[]{value.PhysicalBox,value.ApplicationBox,value.ContentBox,value.BleedBox})box?.Validate();area=value;return this;
    }

    public FixedPageBuilder AddPath(PathData path, Box boundary, bool stroke = true, bool fill = false,
        RgbColor? strokeColor = null, RgbColor? fillColor = null, GraphicStyle? style = null, bool evenOdd = false)
    {
        ArgumentNullException.ThrowIfNull(path);
        document.ValidateStyle(style,allowAxialFill:true);
        if(style?.FillColor is{}paint&&paint.HasTilingPattern)
        {
            var raw=paint.ToXml("FillColor");raw.RequireElement("Pattern").RequireElement("CellContent").RequireElement("PathObject").SetAttributeValue("ID",document.PreviewNextId(2));
            var ownedStyle=style with{FillColor=OfdColor.Parse(raw)};var xml=new PathObject(document.PreviewNextId(),boundary,path,stroke,fill,strokeColor,fillColor,evenOdd,ownedStyle).ToXml();
            _=TilingPattern.ParseColor(xml.RequireElement("FillColor"));_=document.NextId();_=document.NextId();objects.Add(xml);
        }
        else objects.Add(new PathObject(document.NextId(), boundary, path, stroke, fill, strokeColor, fillColor, evenOdd, style).ToXml());
        return this;
    }

    public FixedPageBuilder AddImage(OfdId image, Box boundary, GraphicStyle? style = null)
    {
        if (!document.HasImage(image)) throw new ArgumentException("Image must belong to this document.", nameof(image));
        document.ValidateStyle(style);
        // OFD images use a unit square transformed into the target Boundary.
        style = (style ?? new GraphicStyle()) with { Transform = style?.Transform ?? new AffineMatrix(boundary.Width, 0, 0, boundary.Height, 0, 0) };
        objects.Add(new ImageObject(document.NextId(), boundary, image, style).ToXml());
        return this;
    }

    /// <summary>Write an explicit same-document image/mask reference pair. Pixel format,
    /// binary opacity and equal dimensions are checked by the selected renderers.</summary>
    public FixedPageBuilder AddMaskedImage(OfdId image,OfdId mask,Box boundary,GraphicStyle? style=null)
    {
        if(!document.HasImage(image)||!document.HasImage(mask))throw new ArgumentException("Image and mask must belong to this document.");
        document.ValidateStyle(style);
        var effective=(style??new GraphicStyle())with{Transform=style?.Transform??new AffineMatrix(boundary.Width,0,0,boundary.Height,0,0)};
        var xml=new ImageObject(document.PreviewNextId(),boundary,image,effective,ImageMask:mask).ToXml();
        _=document.NextId();objects.Add(xml);return this;
    }

    /// <summary>Register bytes in this page's own document, then append one image. Same codec
    /// registration rules as document.AddEncodedImage; not full PNG/JPEG validation. No caller ID alias.
    /// Predictable leaf/style/ID failures precede registration; catastrophic allocation failure is not transactional.</summary>
    public FixedPageBuilder AddEncodedImage(ReadOnlySpan<byte> data,string format,Box boundary,GraphicStyle? style=null)
    {
        document.ValidateStyle(style);
        var effective=(style??new GraphicStyle())with{Transform=style?.Transform??new AffineMatrix(boundary.Width,0,0,boundary.Height,0,0)};
        _=new ImageObject(document.PreviewNextId(2),boundary,document.PreviewNextId(),effective).ToXml();
        var image=document.AddEncodedImage(data,format);return AddImage(image,boundary,effective);
    }

    public FixedPageBuilder AddComposite(OfdId resourceId,Box boundary,GraphicStyle? style=null)
    {
        if(!document.HasComposite(resourceId))throw new ArgumentException("Composite resource must belong to this document.",nameof(resourceId));document.ValidateStyle(style);
        // Validate and snapshot every wrapper field before consuming a document identity.
        var xml=new CompositeObject(document.PreviewNextId(),boundary,resourceId,style).ToXml();
        _=document.NextId();objects.Add(xml);return this;
    }

    public FixedPageBuilder UseTemplate(OfdId template, LayerType? order = null)
    {
        if (isTemplate) throw new InvalidOperationException("Template references inside template pages have no effect and cannot be generated.");
        if (!document.HasTemplate(template)) throw new ArgumentException("Template must belong to this document.", nameof(template));
        if (order is { } value && !Enum.IsDefined(value)) throw new ArgumentOutOfRangeException(nameof(order));
        templates.Add(new(template, order));
        return this;
    }

    internal OfdPage Build() => OfdPage.CreateWithLayerParameters(layerId,layerDrawParameter,[],area==null?physicalBox:null,objects,templates,area);
}

/// <summary>Document-owned builder for an ID-bearing, bounded transparent PageBlock.</summary>
public sealed partial class FixedBlockBuilder
{
    private readonly FixedPageBuilder page;
    public OfdId Id { get; }
    /// <summary>Register caller-selected bytes in this block's owning document, using the
    /// existing AddEmbeddedFont checks. No discovery, cross-document ID reuse or whole-writer transaction.</summary>
    public OfdId RegisterEmbeddedFont(string name,ReadOnlySpan<byte> bytes,string? familyName=null)=>page.RegisterEmbeddedFont(name,bytes,familyName);
    internal FixedBlockBuilder(FixedPageBuilder page,OfdId id)=>(this.page,Id)=(page,id);
    /// <summary>Set, replace or clear the last direct Text/Path/Image's internal CLICK Goto.
    /// Only body-page groups are eligible. Nested groups add no coordinate/style scope;
    /// the default hit rectangle remains the leaf's page-world Boundary. Build validates
    /// targets and host viewports. This edits links, not underlying content or redaction.</summary>
    public FixedBlockBuilder SetLastObjectLink(NavigationTarget? target){page.SetLastObjectLink(target);return this;}
    public FixedBlockBuilder AddBlock(Action<FixedBlockBuilder> content){page.AddBlock(content);return this;}
    public FixedBlockBuilder AddPath(PathData path,Box boundary,bool stroke=true,bool fill=false,RgbColor? strokeColor=null,RgbColor? fillColor=null,GraphicStyle? style=null,bool evenOdd=false)
    {page.AddPath(path,boundary,stroke,fill,strokeColor,fillColor,style,evenOdd);return this;}
    public FixedBlockBuilder AddText(string text,Box boundary,OfdId font,double size,double x=0,double? y=null,IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
    {page.AddText(text,boundary,font,size,x,y,advances,style,horizontalScale);return this;}
    public FixedBlockBuilder AddPaintedText(string text,Box boundary,OfdId font,double size,bool stroke,bool fill,double x=0,double? y=null,IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
    {page.AddPaintedText(text,boundary,font,size,stroke,fill,x,y,advances,style,horizontalScale);return this;}
    public FixedBlockBuilder AddPositionedText(string text,Box boundary,OfdId font,double size,Point origin,IReadOnlyList<double> deltaX,IReadOnlyList<double> deltaY,int readDirection=0,int charDirection=0,GraphicStyle? style=null,double horizontalScale=1)
    {page.AddPositionedText(text,boundary,font,size,origin,deltaX,deltaY,readDirection,charDirection,style,horizontalScale);return this;}
    public FixedBlockBuilder AddOrientedText(string text,Box boundary,OfdId font,double size,int charDirection,double x=0,double? y=null,IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
    {page.AddOrientedText(text,boundary,font,size,charDirection,x,y,advances,style,horizontalScale);return this;}
    public FixedBlockBuilder AddImage(OfdId image,Box boundary,GraphicStyle? style=null){page.AddImage(image,boundary,style);return this;}
    public FixedBlockBuilder AddMaskedImage(OfdId image,OfdId mask,Box boundary,GraphicStyle? style=null){page.AddMaskedImage(image,mask,boundary,style);return this;}
    public FixedBlockBuilder AddEncodedImage(ReadOnlySpan<byte> data,string format,Box boundary,GraphicStyle? style=null)
    {page.AddEncodedImage(data,format,boundary,style);return this;}
    public FixedBlockBuilder AddComposite(OfdId resourceId,Box boundary,GraphicStyle? style=null){page.AddComposite(resourceId,boundary,style);return this;}
}

/// <summary>Document-owned bounded vector content. Children use nominal millimetre coordinates.</summary>
public sealed partial class FixedCompositeBuilder
{
    private readonly FixedPageBuilder page;
    private int count,blocks;
    private void Check(){if(count>=64)throw new InvalidDataException("Composite builder exceeds64children.");}
    internal FixedCompositeBuilder(FixedPageBuilder page)=>this.page=page;
    public FixedCompositeBuilder AddBlock(Action<FixedBlockBuilder> content)
    {
        var block=page.CreateBlock(content);var xml=block.ToXml();_=CompositeGraphicUnit.Measure(xml);var statistics=PageBlockTree.Measure(xml,true,true);
        if(statistics.Objects>64-count||statistics.Blocks>64-blocks)throw new InvalidDataException("Composite builder exceeds64leaves/64blocks.");
        page.AppendBlock(block);count+=statistics.Objects;blocks+=statistics.Blocks;return this;
    }
    public FixedCompositeBuilder AddPath(PathData path,Box boundary,bool stroke=true,bool fill=false,RgbColor? strokeColor=null,RgbColor? fillColor=null,GraphicStyle? style=null,bool evenOdd=false)
    {Check();page.AddPath(path,boundary,stroke,fill,strokeColor,fillColor,style,evenOdd);count++;return this;}
    public FixedCompositeBuilder AddText(string text,Box boundary,OfdId font,double size,double x=0,double? y=null,IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
    {Check();page.AddText(text,boundary,font,size,x,y,advances,style,horizontalScale);count++;return this;}
    public FixedCompositeBuilder AddPaintedText(string text,Box boundary,OfdId font,double size,bool stroke,bool fill,double x=0,double? y=null,IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
    {Check();page.AddPaintedText(text,boundary,font,size,stroke,fill,x,y,advances,style,horizontalScale);count++;return this;}
    public FixedCompositeBuilder AddPositionedText(string text,Box boundary,OfdId font,double size,Point origin,IReadOnlyList<double> deltaX,IReadOnlyList<double> deltaY,int readDirection=0,int charDirection=0,GraphicStyle? style=null,double horizontalScale=1)
    {Check();page.AddPositionedText(text,boundary,font,size,origin,deltaX,deltaY,readDirection,charDirection,style,horizontalScale);count++;return this;}
    public FixedCompositeBuilder AddOrientedText(string text,Box boundary,OfdId font,double size,int charDirection,double x=0,double? y=null,IReadOnlyList<double>? advances=null,GraphicStyle? style=null,double horizontalScale=1)
    {Check();page.AddOrientedText(text,boundary,font,size,charDirection,x,y,advances,style,horizontalScale);count++;return this;}
    public FixedCompositeBuilder AddImage(OfdId image,Box boundary,GraphicStyle? style=null)
    {Check();page.AddImage(image,boundary,style);count++;return this;}
    public FixedCompositeBuilder AddMaskedImage(OfdId image,OfdId mask,Box boundary,GraphicStyle? style=null)
    {Check();page.AddMaskedImage(image,mask,boundary,style);count++;return this;}
    /// <summary>Reference an already defined resource; the writer admits only backward, acyclic references.</summary>
    public FixedCompositeBuilder AddComposite(OfdId resourceId,Box boundary,GraphicStyle? style=null)
    {Check();page.AddComposite(resourceId,boundary,style);count++;return this;}
    internal IEnumerable<XElement> Objects()=>page.ContentObjects;
}
