using System.Xml.Linq;
using System.Xml;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Reader;

public sealed record ResolvedResource(ResourceDescriptor Descriptor, string DescriptorPath, string? DataPath);

/// <summary>Document/page-scoped descriptor index and bounded binary loading. No image or font decoding.</summary>
public sealed class ResourceCatalog
{
    private readonly Dictionary<OfdId, ResolvedResource> resources = [];
    private readonly ResourceCatalog? basis;
    private readonly Func<string, byte[]> readPart;
    private readonly ResourceBudget budget;
    private readonly EmbeddedFontCache fonts;
    private IReadOnlyList<ResolvedResource>? effective;
    public IReadOnlyList<ResolvedResource> Resources
    {
        get
        {
            if(effective!=null)return effective;
            var inherited=basis?.Resources??Array.Empty<ResolvedResource>();budget.Visit(inherited.Count+resources.Count);
            var count=resources.Count+inherited.Count(r=>!resources.ContainsKey(r.Descriptor.Id));budget.Effective(count);
            effective=Array.AsReadOnly(inherited.Where(r=>!resources.ContainsKey(r.Descriptor.Id)).Concat(resources.Values).ToArray());return effective;
        }
    }

    internal ResourceCatalog(IEnumerable<string> paths, Func<string, ResourceDocument> loadDocument, Func<string, byte[]> readPart, ResourceBudget budget, EmbeddedFontCache fonts, ResourceCatalog? basis = null)
    {
        this.basis = basis;
        this.readPart = readPart;
        this.budget = budget;budget.Catalog();
        this.fonts = fonts;
        foreach (var path in paths)
        {
            var document = loadDocument(path);
            var directory = PackagePath.Directory(path);
            budget.Reference(directory,document.BaseLocation);
            var dataDirectory = PackagePath.ResolveDirectory(directory, document.BaseLocation);
            foreach (var descriptor in document.Resources)
            {
                budget.Visit(1);
                if(descriptor.DataFile is{}file)budget.Reference(dataDirectory,file);
                var dataPath = descriptor.DataFile is null ? null : PackagePath.Resolve(dataDirectory, descriptor.DataFile);
                // Upstream loads public then document descriptors, with later entries replacing earlier entries.
                resources[descriptor.Id] = new(descriptor, path, dataPath);
            }
        }
    }

    // Catalog construction is reader-owned: page/template overlays have one
    // document root. Keep declaration visibility distinct from instance lookup.
    internal ResourceCatalog DocumentScope => basis?.DocumentScope ?? this;
    internal ResourceCatalog DeclarationScope(OfdId id)
    {
        id.Validate();if(resources.ContainsKey(id))return this;
        return basis?.DeclarationScope(id) ?? throw new KeyNotFoundException($"Resource {id} was not found in this scope.");
    }

    public ResolvedResource Get(OfdId id)
    {
        id.Validate();
        if (resources.TryGetValue(id, out var resource)) return resource;
        return basis?.Get(id) ?? throw new KeyNotFoundException($"Resource {id} was not found in this scope.");
    }
    public FontResource GetFont(OfdId id) => Get(id).Descriptor.Font ?? throw new InvalidDataException($"Resource {id} is not a font.");
    public MediaResource GetMedia(OfdId id) => Get(id).Descriptor.Media ?? throw new InvalidDataException($"Resource {id} is not multimedia.");
    public byte[] ReadData(OfdId id) => readPart(Get(id).DataPath ?? throw new InvalidOperationException($"Resource {id} references no embedded binary data."));
    public byte[] ReadFontData(OfdId id) { _ = GetFont(id); return ReadData(id); }
    /// <summary>Standalone fonts retain existing descriptor-alias semantics. Collections require
    /// a unique exact FontName, then FamilyName match against supported localized Unicode PS/family records. No fallback.</summary>
    public ResolvedEmbeddedFont ResolveEmbeddedFont(OfdId id)
    {
        var descriptor=GetFont(id);var path=Get(id).DataPath??throw new NotSupportedException("Font requires embedded data; system fallback is unsupported.");
        return fonts.Load(path,descriptor.FontName,descriptor.FamilyName);
    }
    public byte[] ReadImageData(OfdId id)
    {
        if (!string.Equals(GetMedia(id).Type, "Image", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Resource {id} is not an image.");
        return ReadData(id);
    }

    public StyleUsage StyleUsage => budget.Styles.Usage;
    /// <summary>Immutable-cache resolution; every returned XML is an independent budgeted snapshot.</summary>
    public XElement ResolveDrawingParameters(OfdId id) => budget.Styles.Snapshot(budget.Styles.Parameters(this,id));
    /// <summary>Validate the supported full Relative chain without allocating a public XML snapshot.</summary>
    public void ValidateDrawingParameters(OfdId id) => _=budget.Styles.Parameters(this,id);
    internal DrawingParameterDefinition DrawingParameterFields(OfdId id) => budget.Styles.RawParameters(this,id).Fields;
    internal DrawingParameterDefinition? CompositeParameters(GraphicObject owner,DrawingParameterDefinition? parent=null)
    {
        var inline=owner.Style;var pen=inline.DrawParameter is{}id?budget.Styles.Parameters(this,id).Fields:null;
        if(pen==null&&inline.LineWidth==null&&inline.Cap==null&&inline.Join==null&&inline.DashPattern==null&&inline.DashOffset==null&&inline.MiterLimit==null)return parent;
        return new(inline.LineWidth??pen?.LineWidth??parent?.LineWidth,pen?.StrokeColor??parent?.StrokeColor,pen?.FillColor??parent?.FillColor,null,inline.Cap??pen?.Cap??parent?.Cap,inline.Join??pen?.Join??parent?.Join,inline.DashPattern??pen?.DashPattern??parent?.DashPattern,inline.DashOffset??pen?.DashOffset??parent?.DashOffset,inline.MiterLimit??pen?.MiterLimit??parent?.MiterLimit);
    }
    public ColorSpaceDefinition GetColorSpace(OfdId id)
    {
        var descriptor=Get(id).Descriptor;if(descriptor.Kind!=ResourceKind.ColorSpace)throw new InvalidDataException("Resource is not a color space.");
        return budget.Styles.ColorSpace(descriptor);
    }
    public ResolvedGraphicStyle ResolveStyle(GraphicObject graphic,PageLayer? layer=null,OfdId? defaultColorSpace=null,bool approximateDeviceCmyk=false)
        =>ResolveStyleWithParent(graphic,null,layer,defaultColorSpace,approximateDeviceCmyk);
    public ResolvedGraphicStyle ResolveStyleWithParent(GraphicObject graphic,DrawingParameterDefinition? parent,PageLayer? layer=null,OfdId? defaultColorSpace=null,bool approximateDeviceCmyk=false)
        =>ResolvePaintCore(graphic,parent,layer,defaultColorSpace,approximateDeviceCmyk,false).Style;
    public ResolvedPaintStyle ResolvePaintStyleWithParent(GraphicObject graphic,DrawingParameterDefinition? parent,PageLayer? layer=null,OfdId? defaultColorSpace=null)
        =>ResolvePaintCore(graphic,parent,layer,defaultColorSpace,false,true);
    private ResolvedPaintStyle ResolvePaintCore(GraphicObject graphic,DrawingParameterDefinition? parent,PageLayer? layer,OfdId? defaultColorSpace,bool approximateDeviceCmyk,bool allowComplexFill)
    {
        parent?.Validate();if(parent?.Relative!=null)throw new ArgumentException("Parent context must have an already resolved Relative chain.",nameof(parent));
        if(graphic.Kind is not("TextObject"or"PathObject"or"ImageObject"))throw new NotSupportedException($"Style resolution for {graphic.Name} is not implemented.");
        var local=graphic.ToXml();var declared=graphic.Style;
        var own=declared.DrawParameter is{}oid?budget.Styles.Parameters(this,oid).Fields:null;
        var fallback=layer?.DrawParameter is{}lid?budget.Styles.Parameters(this,lid).Fields:null;
        double Number(string name,double? inherited,double missing)=>local.Attribute(name)is{}a?OfdXml.ParseNumber(a.Value):inherited??missing;
        ResolvedAxialShading? axial=null;ResolvedRadialShading? radial=null;ResolvedTilingPattern? pattern=null;
        static void Rgb8(ColorSpaceDefinition space)
        {if(space.Type!=DeviceColorSpace.RGB||space.BitsPerComponent!=8||space.Palette.Count!=0||space.Profile!=null)throw new NotSupportedException("Axial endpoints require unprofiled direct RGB8.");}
        Rgba Color(OfdColor? color,Rgba missing,bool fill=false)
        {
            if(color==null)return missing;var cs=color.ColorSpace??defaultColorSpace;
            if(!color.IsBasic&&fill&&allowComplexFill)
            {
                var unusedImageFill=graphic.Kind=="ImageObject"&&(color.HasAxialShading||color.HasRadialShading)&&!ReferenceEquals(color,declared.FillColor);
                if(!unusedImageFill&&(graphic.Kind!="PathObject"||!ReferenceEquals(color,declared.FillColor)&&!color.HasAxialShading&&!color.HasRadialShading))throw new NotSupportedException("Non-solid paint requires supported Path fill; inherited paints support bounded Direct axial/radial only.");
                if(color.ColorSpace is{}outer)Rgb8(GetColorSpace(outer));
                Rgba Endpoint(OfdColor stop){var stopCs=stop.ColorSpace??defaultColorSpace;var space=stopCs is{}sid?GetColorSpace(sid):DefaultRgb;Rgb8(space);return stop.Resolve(space);}
                // Images use decoded pixels and object Alpha, not a pen fill.
                // Validate the inherited axial/radial declaration/references, but do not
                // compile a shader or let its color Alpha affect image opacity.
                if(unusedImageFill){var stops=color.HasAxialShading?color.ReadAxial().Stops:color.ReadRadial().Stops;foreach(var stop in stops)_=Endpoint(stop.Color);return missing;}
                if(color.HasTilingPattern){var m=declared.Transform??AffineMatrix.Identity;var det=m.A*m.D-m.B*m.C;if(!double.IsFinite(det)||Math.Abs(det)<1e-12)throw new NotSupportedException("Pattern requires a stable invertible object CTM even when hidden.");var definition=color.ReadPattern();pattern=new(definition,Endpoint(definition.Ink));}
                else if(color.HasRadialShading){var definition=color.ReadRadial();radial=definition.Stops.Count==2?new(definition.Center,definition.StartRadius,definition.EndRadius,Endpoint(definition.First),Endpoint(definition.Last),definition.Extend):new(definition.Center,definition.StartRadius,definition.EndRadius,new ResolvedColorRamp(definition.Stops.Select(s=>new ResolvedGradientStop(s.Position,Endpoint(s.Color)))),definition.Extend);}
                else{var definition=color.ReadAxial();axial=definition.Stops.Count==2?new(definition.Start,definition.End,Endpoint(definition.First),Endpoint(definition.Last),definition.Extend):new(definition.Start,definition.End,new ResolvedColorRamp(definition.Stops.Select(s=>new ResolvedGradientStop(s.Position,Endpoint(s.Color)))),definition.Extend);}
                return new(0,0,0,color.Alpha);
            }
            return color.Resolve(cs is{}id?GetColorSpace(id):DefaultRgb,approximateDeviceCmyk);
        }
        var width=Number("LineWidth",own?.LineWidth??parent?.LineWidth??fallback?.LineWidth,0.353);var miter=Number("MiterLimit",own?.MiterLimit??parent?.MiterLimit??fallback?.MiterLimit,3.528);var offset=Number("DashOffset",own?.DashOffset??parent?.DashOffset??fallback?.DashOffset,0);
        if(width<0||miter<0)throw new InvalidDataException("Negative line width or miter limit.");
        var join=(string?)local.Attribute("Join")??own?.Join??parent?.Join??fallback?.Join??"Miter";var cap=(string?)local.Attribute("Cap")??own?.Cap??parent?.Cap??fallback?.Cap??"Butt";
        if(!new[]{"Miter","Round","Bevel"}.Contains(join,StringComparer.OrdinalIgnoreCase)||!new[]{"Butt","Round","Square"}.Contains(cap,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("Unknown line join/cap.");
        var dash=local.Attribute("DashPattern")is{}d?DrawingParameterDefinition.ParseDashPattern(d.Value):own?.DashPattern??parent?.DashPattern??fallback?.DashPattern??Array.Empty<double>();
        var isText=graphic.Kind=="TextObject";
        var style=new ResolvedGraphicStyle(width,join,cap,offset,dash,miter,
            Color(declared.FillColor??own?.FillColor??parent?.FillColor??fallback?.FillColor,isText?new(0,0,0):new(0,0,0,0),true),
            Color(declared.StrokeColor??own?.StrokeColor??parent?.StrokeColor??fallback?.StrokeColor,isText&&!((bool?)local.Attribute("Stroke")??false)?new(0,0,0,0):new(0,0,0)),declared.Visible??true,declared.Alpha??255);
        return new(style,axial){RadialFill=radial,PatternFill=pattern};
    }
    private static readonly ColorSpaceDefinition DefaultRgb=new();

}

/// <summary>A layer's origin is retained so page-specific resource IDs remain in the correct scope.</summary>
public sealed record SceneLayer(string PagePath, bool IsTemplate, PageLayer Layer, ResourceCatalog Resources, OfdId? DefaultColorSpace = null, bool IsAnnotation = false,int TemplateInstance = -1,OfdId? CompositeOwnerId=null,OfdId? CompositeResourceId=null)
{
    public DrawingParameterDefinition? ParentDrawingParameters {get;init;}
    public ResolvedPaintStyle ResolvePaintStyle(GraphicObject graphic)=>Resources.ResolvePaintStyleWithParent(graphic,ParentDrawingParameters,Layer,DefaultColorSpace);
    public ResolvedGraphicStyle ResolveStyle(GraphicObject graphic, bool approximateDeviceCmyk = false) => Resources.ResolveStyleWithParent(graphic,ParentDrawingParameters,Layer,DefaultColorSpace,approximateDeviceCmyk);
}
