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

    internal ResourceCatalog(IEnumerable<string> paths, Func<string, ResourceDocument> loadDocument, Func<string, byte[]> readPart, ResourceBudget budget, ResourceCatalog? basis = null)
    {
        this.basis = basis;
        this.readPart = readPart;
        this.budget = budget;budget.Catalog();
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
    public byte[] ReadImageData(OfdId id)
    {
        if (!string.Equals(GetMedia(id).Type, "Image", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Resource {id} is not an image.");
        return ReadData(id);
    }

    /// <summary>Merges the selected upstream DrawParam inheritance fields, rejecting cycles/missing parents.</summary>
    public XElement ResolveDrawingParameters(OfdId id)
    {
        var chain = new List<XElement>();
        var visited = new HashSet<OfdId>();
        while (true)
        {
            if (!visited.Add(id)) throw new InvalidDataException("Cyclic DrawParam Relative reference.");
            if (chain.Count >= 128) throw new InvalidDataException("DrawParam inheritance depth limit exceeded.");
            var resource = Get(id).Descriptor;
            if (resource.Kind != ResourceKind.DrawParam) throw new InvalidDataException($"Resource {id} is not a DrawParam.");
            var xml = resource.ToXml();
            chain.Add(xml);
            if (xml.Attribute("Relative") is not { } relative) break;
            id = OfdId.Parse(relative.Value);
        }
        var result = new XElement(chain[0]);
        foreach (var parent in chain.Skip(1))
        {
            foreach (var name in new[] { "LineWidth", "Join", "Cap", "DashOffset", "DashPattern", "MiterLimit" })
                if (result.Attribute(name) is null && parent.Attribute(name) is { } attribute) result.Add(new XAttribute(attribute));
            foreach (var name in new[] { "FillColor", "StrokeColor" })
                if (result.Element(OfdXml.Namespace + name) is null && parent.Element(OfdXml.Namespace + name) is { } element) result.Add(new XElement(element));
        }
        result.Attribute("Relative")?.Remove();
        return result;
    }

    public ColorSpaceDefinition GetColorSpace(OfdId id)
    {
        var descriptor = Get(id).Descriptor;
        if (descriptor.Kind != ResourceKind.ColorSpace) throw new InvalidDataException($"Resource {id} is not a color space.");
        return ColorSpaceDefinition.Parse(descriptor.ToXml());
    }
    public ResolvedGraphicStyle ResolveStyle(GraphicObject graphic, PageLayer? layer = null, OfdId? defaultColorSpace = null, bool approximateDeviceCmyk = false)
    {
        if (graphic.Kind is not ("TextObject" or "PathObject" or "ImageObject")) throw new NotSupportedException($"Style resolution for {graphic.Name} is not implemented.");
        var local = graphic.ToXml();
        var own = graphic.Style.DrawParameter is { } ownId ? ResolveDrawingParameters(ownId) : null;
        var fallback = layer?.DrawParameter is { } layerId ? ResolveDrawingParameters(layerId) : null;
        string? Attribute(string name) => (string?)local.Attribute(name) ?? (string?)own?.Attribute(name) ?? (string?)fallback?.Attribute(name);
        XElement? Color(string name) => local.Element(OfdXml.Namespace + name) ?? own?.Element(OfdXml.Namespace + name) ?? fallback?.Element(OfdXml.Namespace + name);
        double Number(string name, double value) => Attribute(name) is { } text ? OfdXml.ParseNumber(text) : value;
        Rgba Resolve(XElement? element, Rgba missing)
        {
            if (element is null) return missing;
            var color = OfdColor.Parse(element); var cs = color.ColorSpace ?? defaultColorSpace;
            return color.Resolve(cs is { } id ? GetColorSpace(id) : new ColorSpaceDefinition(), approximateDeviceCmyk);
        }
        var width = Number("LineWidth", 0.353); var miter = Number("MiterLimit", 3.528); var offset = Number("DashOffset", 0);
        if (width < 0 || miter < 0) throw new InvalidDataException("Negative line width or miter limit.");
        var join = Attribute("Join") ?? "Miter"; var cap = Attribute("Cap") ?? "Butt";
        if (!new[] { "Miter", "Round", "Bevel" }.Contains(join, StringComparer.OrdinalIgnoreCase) || !new[] { "Butt", "Round", "Square" }.Contains(cap, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Unknown line join/cap.");
        var dash = Attribute("DashPattern")?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(OfdXml.ParseNumber).ToArray() ?? [];
        if (dash.Any(v => v < 0) || dash.Length > 0 && dash.All(v => v == 0)) throw new InvalidDataException("Invalid dash pattern.");
        var isText = graphic.Kind == "TextObject";
        return new(width, join, cap, offset, Array.AsReadOnly(dash), miter,
            Resolve(Color("FillColor"), isText ? new Rgba(0, 0, 0) : new Rgba(0, 0, 0, 0)),
            Resolve(Color("StrokeColor"), isText ? new Rgba(0, 0, 0, 0) : new Rgba(0, 0, 0)),
            local.Attribute("Visible") is not { } visible || XmlConvert.ToBoolean(visible.Value),
            local.Attribute("Alpha") is { } alpha ? byte.Parse(alpha.Value, System.Globalization.CultureInfo.InvariantCulture) : (byte)255);
    }
}

/// <summary>A layer's origin is retained so page-specific resource IDs remain in the correct scope.</summary>
public sealed record SceneLayer(string PagePath, bool IsTemplate, PageLayer Layer, ResourceCatalog Resources, OfdId? DefaultColorSpace = null, bool IsAnnotation = false,int TemplateInstance = -1,OfdId? CompositeOwnerId=null,OfdId? CompositeResourceId=null)
{
    public ResolvedGraphicStyle ResolveStyle(GraphicObject graphic, bool approximateDeviceCmyk = false) => Resources.ResolveStyle(graphic, Layer, DefaultColorSpace, approximateDeviceCmyk);
}
