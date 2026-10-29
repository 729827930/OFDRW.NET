using System.Xml.Linq;

namespace Ofdrw.Core;

public enum ResourceKind { Font, MultiMedia, DrawParam, ColorSpace, CompositeGraphicUnit, Unknown }
public sealed record MediaResource(OfdId Id, string Type, string MediaFile, string? Format = null);

/// <summary>Immutable resource descriptor retaining all XML, including fields not yet interpreted.</summary>
public sealed class ResourceDescriptor
{
    private readonly XElement xml;
    public OfdId Id { get; }
    public ResourceKind Kind { get; }
    public string? DataFile { get; }
    public FontResource? Font { get; }
    public MediaResource? Media { get; }
    public XElement ToXml() => new(xml);
    public CompositeXmlCost SnapshotCost => XmlSnapshot.Measure(xml,1000000,16*1024*1024);
    public CompositeXmlCost BoundedXmlCost => CompositeGraphicUnit.Measure(xml);
    public CompositeXmlCost CompositeCost => Kind==ResourceKind.CompositeGraphicUnit?CompositeGraphicUnit.Measure(xml):throw new InvalidOperationException("Resource is not a composite vector unit.");

    public ResourceDescriptor(XElement element)
    {
        _=XmlSnapshot.Measure(element,1000000,16*1024*1024);
        xml = new XElement(element);
        Id = OfdId.Parse(xml.RequireAttribute("ID"));
        Kind = xml.Name.LocalName switch
        {
            "Font" => ResourceKind.Font, "MultiMedia" => ResourceKind.MultiMedia, "DrawParam" => ResourceKind.DrawParam,
            "ColorSpace" => ResourceKind.ColorSpace, "CompositeGraphicUnit" => ResourceKind.CompositeGraphicUnit, _ => ResourceKind.Unknown
        };
        if (xml.Name.Namespace != OfdXml.Namespace) Kind = ResourceKind.Unknown;
        var fileName = Kind switch { ResourceKind.Font => "FontFile", ResourceKind.MultiMedia => "MediaFile", ResourceKind.ColorSpace => "Profile", _ => null };
        DataFile = fileName is null ? null : Kind == ResourceKind.ColorSpace ? (string?)xml.Attribute("Profile") : (string?)xml.Element(OfdXml.Namespace + fileName);
        if (DataFile is not null) DataFile = DataFile.Trim();
        if (Kind == ResourceKind.Font) Font = new(Id, xml.RequireAttribute("FontName"), (string?)xml.Attribute("FamilyName"), DataFile);
        if (Kind == ResourceKind.MultiMedia) Media = new(Id, xml.RequireAttribute("Type"), xml.RequiredText("MediaFile"), (string?)xml.Attribute("Format"));
    }
}

public sealed class ResourceDocument
{
    private readonly XDocument xml;
    public string BaseLocation { get; }
    public IReadOnlyList<ResourceDescriptor> Resources { get; }
    public XDocument ToXml() => new(xml);

    private ResourceDocument(XDocument document)
    {
        _=XmlSnapshot.Measure(document,1000000,16*1024*1024);
        xml = new XDocument(document);
        var root = OfdXml.RequireRoot(xml, "Res");
        BaseLocation = (string?)root.Attribute("BaseLoc") ?? ".";
        // A Res can contain multiple Fonts/DrawParams/etc collections. Preserve collection order.
        var collections = new Dictionary<string, string>
        {
            ["Fonts"] = "Font", ["MultiMedias"] = "MultiMedia", ["DrawParams"] = "DrawParam",
            ["ColorSpaces"] = "ColorSpace", ["CompositeGraphicUnits"] = "CompositeGraphicUnit"
        };
        Resources = Array.AsReadOnly(root.Elements().Where(e => e.Name.Namespace == OfdXml.Namespace && collections.ContainsKey(e.Name.LocalName))
            .SelectMany(collection => collection.Elements(OfdXml.Namespace + collections[collection.Name.LocalName]))
            .Select(e => new ResourceDescriptor(e)).ToArray());
        if (Resources.Select(r => r.Id).Distinct().Count() != Resources.Count)
            throw new InvalidDataException("Duplicate resource IDs in one resource document.");
    }
    public static ResourceDocument Parse(XDocument document) => new(document);
    public static ResourceDocument Create(IEnumerable<FontResource>? fonts = null, IEnumerable<MediaResource>? media = null, string baseLocation = "Res")
    {
        var root = OfdResources.CreateFonts(fonts ?? [], baseLocation).Root!;
        root.Add(OfdXml.Element("MultiMedias", (media ?? []).Select(m =>
        {
            m.Id.Validate(); ArgumentException.ThrowIfNullOrWhiteSpace(m.Type); ArgumentException.ThrowIfNullOrWhiteSpace(m.MediaFile);
            return OfdXml.Element("MultiMedia", new XAttribute("ID", m.Id), new XAttribute("Type", m.Type),
                m.Format is null ? null : new XAttribute("Format", m.Format), OfdXml.Element("MediaFile", m.MediaFile));
        })));
        return new(OfdXml.Document(root));
    }
}
