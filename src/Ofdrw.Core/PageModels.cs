using System.Xml.Linq;
using System.Text.Json.Serialization;

namespace Ofdrw.Core;

// Omitted X/Y remain null: inherited text positions require text metrics and are not resolved here.
public sealed record TextCode(string Text, double? X, double? Y, string? DeltaX = null, string? DeltaY = null);
public sealed record TextObject(OfdId Id, Box Boundary, OfdId Font, double Size, IReadOnlyList<TextCode> Codes, GraphicStyle? Style = null, double HorizontalScale = 1)
{
    public bool Stroke {get;init;}
    public bool Fill {get;init;}=true;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int CharDirection {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public int ReadDirection {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? Weight {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Italic {get;init;}
}
public sealed record FontResource(OfdId Id, string FontName, string? FamilyName = null, string? FontFile = null);

/// <summary>A page XML snapshot. Raw XML retains unported objects; TextObjects is a limited projection.</summary>
public sealed class OfdPage
{
    private readonly XDocument xml;
    public XDocument ToXml() => new(xml);
    public Box? PhysicalBox { get; }
    public PageArea? Area { get; }
    public IReadOnlyList<TemplateReference> Templates { get; }
    public IReadOnlyList<string> ResourcePaths { get; }
    public IReadOnlyList<PageLayer> Layers { get; }
    public IReadOnlyList<GraphicObject> Objects { get; }
    public IReadOnlyList<TextObject> TextObjects { get; }
    public IReadOnlyList<OfdObjectLink> Links { get; }
    public IReadOnlyList<OfdExternalLink> ExternalLinks { get; }
    public IReadOnlyList<OfdUnsupportedAction> UnsupportedActions { get; }
    public bool HasTemplates => Templates.Count > 0;
    public PageStructureStatistics Structure { get; }

    private OfdPage(XDocument document, OfdParsingOptions? parsing = null)
    {
        Structure = PageBlockTree.MeasurePage(document, !(parsing?.AllowAnonymousPageBlocks ?? true));
        xml = new XDocument(document);
        var root = OfdXml.RequireRoot(xml, "Page");
        var parsedLinks = OfdObjectLink.ParsePageLinks(xml); Links = parsedLinks.Internal; ExternalLinks = parsedLinks.External; UnsupportedActions = parsedLinks.Unsupported;
        Area = PageArea.Parse(root.Element(OfdXml.Namespace + "Area"));
        PhysicalBox = Area?.PhysicalBox;
        Templates = Array.AsReadOnly(root.Elements(OfdXml.Namespace + "Template").Select(t => new TemplateReference(
            OfdId.Parse(t.RequireAttribute("TemplateID")), t.Attribute("ZOrder") is { } order ? GraphicXml.ParseLayerType(order.Value, LayerType.Background) : null)).ToArray());
        ResourcePaths = Array.AsReadOnly(root.Elements(OfdXml.Namespace + "PageRes").Select(e => e.Value.Trim()).ToArray());
        var content = root.Element(OfdXml.Namespace + "Content");
        Layers = Array.AsReadOnly(content?.Elements(OfdXml.Namespace + "Layer").Select(l => {
            var entries = PageBlockTree.Entries(l);
            return new PageLayer(
            OfdId.Parse(l.RequireAttribute("ID")), GraphicXml.ParseLayerType((string?)l.Attribute("Type"), LayerType.Body),
            l.Attribute("DrawParam") is { } draw ? OfdId.Parse(draw.Value) : null,
            Array.AsReadOnly(PageBlockTree.Leaves(entries).ToArray())) { Entries=entries }; }).ToArray() ?? []);
        Objects = Array.AsReadOnly(Layers.SelectMany(l => l.Objects).ToArray());
        TextObjects = Array.AsReadOnly(Objects.Where(o => o.Name == OfdXml.Namespace + "TextObject").Select(o => o.ToXml()).Select(t => new TextObject(
            OfdId.Parse(t.RequireAttribute("ID")), Box.Parse(t.RequireAttribute("Boundary")), OfdId.Parse(t.RequireAttribute("Font")),
            OfdXml.ParseNumber(t.RequireAttribute("Size")),
            Array.AsReadOnly(t.Elements(OfdXml.Namespace + "TextCode").Select(c => new TextCode(c.Value,
                (string?)c.Attribute("X") is { } x ? OfdXml.ParseNumber(x) : null,
                (string?)c.Attribute("Y") is { } y ? OfdXml.ParseNumber(y) : null,
                (string?)c.Attribute("DeltaX"), (string?)c.Attribute("DeltaY"))).ToArray()), GraphicStyle.Parse(t), t.Attribute("HScale") is{}hs ? OfdXml.ParseNumber(hs.Value) : 1){Stroke=(bool?)t.Attribute("Stroke")??false,Fill=(bool?)t.Attribute("Fill")??true,CharDirection=TextOrientation.Parse((string?)t.Attribute("CharDirection")),ReadDirection=TextOrientation.ParseReading((string?)t.Attribute("ReadDirection")),Weight=t.Attribute("Weight") is{}w?int.Parse(w.Value,System.Globalization.CultureInfo.InvariantCulture):null,Italic=(bool?)t.Attribute("Italic")??false}).ToArray());
    }

    public static OfdPage Parse(XDocument document, OfdParsingOptions? parsing = null) => new(document,parsing);

    public static OfdPage Create(OfdId layerId, IEnumerable<TextObject> textObjects, Box? physicalBox = null,
        IEnumerable<XElement>? additionalObjects = null, IEnumerable<TemplateReference>? templates = null, PageArea? pageArea = null)
        =>CreateLayer(layerId,textObjects,physicalBox,additionalObjects,templates,pageArea,null);
    public static OfdPage CreateWithLayerParameters(OfdId layerId,OfdId? drawParameter,IEnumerable<TextObject> textObjects,Box? physicalBox=null,
        IEnumerable<XElement>? additionalObjects=null,IEnumerable<TemplateReference>? templates=null,PageArea? pageArea=null)
        =>CreateLayer(layerId,textObjects,physicalBox,additionalObjects,templates,pageArea,drawParameter);
    private static OfdPage CreateLayer(OfdId layerId,IEnumerable<TextObject> textObjects,Box? physicalBox,
        IEnumerable<XElement>? additionalObjects,IEnumerable<TemplateReference>? templates,PageArea? pageArea,OfdId? drawParameter)
    {
        layerId.Validate();drawParameter?.Validate();
        physicalBox?.Validate();pageArea?.Validate();
        if(pageArea!=null&&physicalBox!=null)throw new ArgumentException("Specify pageArea or physicalBox, not both.");
        var layer = OfdXml.Element("Layer", new XAttribute("ID", layerId),drawParameter is{}dp?new XAttribute("DrawParam",dp):null);
        foreach (var text in textObjects)
        {
            text.Id.Validate();
            text.Font.Validate();
            text.Boundary.Validate();
            if (!double.IsFinite(text.Size) || text.Size <= 0) throw new ArgumentOutOfRangeException(nameof(textObjects), "Text size must be positive and finite.");
            if(!double.IsFinite(text.HorizontalScale)||text.HorizontalScale<=0)throw new ArgumentOutOfRangeException(nameof(textObjects),"Horizontal scale must be positive and finite.");
            if(text.Weight is{}w&&w is<0 or>1000)throw new ArgumentOutOfRangeException(nameof(textObjects),"Text weight must be within 0..1000.");
            TextOrientation.Validate(text.CharDirection);TextOrientation.Validate(text.ReadDirection);
            layer.Add(OfdXml.Element("TextObject", new XAttribute("ID", text.Id), new XAttribute("Boundary", text.Boundary),
                new XAttribute("Font", text.Font), new XAttribute("Size", OfdXml.Number(text.Size)),
                text.HorizontalScale==1?null:new XAttribute("HScale",OfdXml.Number(text.HorizontalScale)),
                text.CharDirection==0?null:new XAttribute("CharDirection",text.CharDirection),
                text.ReadDirection==0?null:new XAttribute("ReadDirection",text.ReadDirection),
                text.Weight is{}wt&&wt!=400?new XAttribute("Weight",wt):null,
                text.Italic?new XAttribute("Italic",true):null,
                text.Stroke?new XAttribute("Stroke",true):null,
                text.Fill?null:new XAttribute("Fill",false),
                text.Codes.Select(c => OfdXml.Element("TextCode",
                    c.X is null ? null : new XAttribute("X", OfdXml.Number(c.X.Value)),
                    c.Y is null ? null : new XAttribute("Y", OfdXml.Number(c.Y.Value)),
                    c.DeltaX is null ? null : new XAttribute("DeltaX", c.DeltaX),
                    c.DeltaY is null ? null : new XAttribute("DeltaY", c.DeltaY), c.Text))));
            text.Style?.Apply(layer.Elements().Last());
        }
        if (additionalObjects is not null)
        {
            long nodes=1,characters=128;
            foreach(var item in additionalObjects)
            {
                var cost=PageBlockTree.Measure(item);nodes+=cost.XmlNodes;characters+=cost.Characters;
                if(nodes>PageBlockTree.MaxXmlNodes||characters>PageBlockTree.MaxCharacters)throw new InvalidDataException("Page writer additional XML budget exceeded before cloning.");
                layer.Add(new XElement(item));
            }
        }
        return new OfdPage(OfdXml.Document(OfdXml.Element("Page",
            pageArea?.ToElement("Area") ?? (physicalBox is null ? null : OfdXml.Element("Area", OfdXml.Element("PhysicalBox", physicalBox))),
            templates?.Select(t => OfdXml.Element("Template", new XAttribute("TemplateID", t.Id), t.Order is null ? null : new XAttribute("ZOrder", t.Order))),
            OfdXml.Element("Content", layer))));
    }
}

public static class OfdResources
{
    public static XDocument CreateFonts(IEnumerable<FontResource> fonts, string baseLocation = "Res")
    {
        var items = fonts.ToArray();
        foreach (var font in items)
        {
            font.Id.Validate();
            ArgumentException.ThrowIfNullOrWhiteSpace(font.FontName);
        }
        return OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", baseLocation), OfdXml.Element("Fonts", items.Select(f =>
            OfdXml.Element("Font", new XAttribute("ID", f.Id), new XAttribute("FontName", f.FontName),
                f.FamilyName is null ? null : new XAttribute("FamilyName", f.FamilyName),
                f.FontFile is null ? null : OfdXml.Element("FontFile", f.FontFile))))));
    }

    public static IReadOnlyList<FontResource> ReadFonts(XDocument document) => Array.AsReadOnly(
        OfdXml.RequireRoot(document, "Res").Element(OfdXml.Namespace + "Fonts")?.Elements(OfdXml.Namespace + "Font")
            .Select(f => new FontResource(OfdId.Parse(f.RequireAttribute("ID")), f.RequireAttribute("FontName"),
                (string?)f.Attribute("FamilyName"), (string?)f.Element(OfdXml.Namespace + "FontFile"))).ToArray() ?? []);
}
