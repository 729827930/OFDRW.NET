using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

public sealed record PathCommand
{
    public string Operator { get; }
    public IReadOnlyList<double> Operands { get; }
    public PathCommand(string operation, params double[] operands)
    {
        var count = operation switch { "S" or "M" or "L" => 2, "Q" => 4, "B" => 6, "A" => 7, "C" => 0, _ => -1 };
        if (count < 0 || operands.Length != count) throw new FormatException($"Invalid path operator or operand count: {operation}.");
        if (operands.Any(v => !double.IsFinite(v))) throw new FormatException("Path operands must be finite.");
        if (operation == "A" && (operands[0] < 0 || operands[1] < 0 || operands[3] is not (0 or 1) || operands[4] is not (0 or 1)))
            throw new FormatException("Arc radii must be nonnegative and arc flags zero or one.");
        Operator = operation;
        Operands = Array.AsReadOnly((double[])operands.Clone());
    }
    public override string ToString() => Operator + (Operands.Count == 0 ? "" : " " + string.Join(' ', Operands.Select(OfdXml.Number)));
}

/// <summary>Validated standard S/M/L/Q/B/A/C commands. No rasterization or nonstandard CM extension.</summary>
public sealed class PathData
{
    public IReadOnlyList<PathCommand> Commands { get; }
    public PathData(IEnumerable<PathCommand> commands)
    {
        Commands = Array.AsReadOnly(commands.ToArray());
        if (Commands.Count == 0 || Commands[0].Operator is not ("S" or "M")) throw new FormatException("A path must begin with S or M.");
    }
    public static PathData Parse(string text)
    {
        var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var commands = new List<PathCommand>();
        for (var i = 0; i < tokens.Length;)
        {
            var operation = tokens[i++];
            var values = new List<double>();
            while (i < tokens.Length && double.TryParse(tokens[i], NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                values.Add(OfdXml.ParseNumber(tokens[i++]));
            commands.Add(new PathCommand(operation, values.ToArray()));
        }
        return new(commands);
    }
    public override string ToString() => string.Join(' ', Commands);
}

public sealed record GraphicStyle(AffineMatrix? Transform = null, OfdId? DrawParameter = null,
    double? LineWidth = null, byte? Alpha = null, bool? Visible = null, ClipSet? Clips = null,
    OfdColor? FillColor = null, OfdColor? StrokeColor = null)
{
    public string? Cap {get;init;}
    public string? Join {get;init;}
    public IReadOnlyList<double>? DashPattern {get;init;}
    public double? DashOffset {get;init;}
    public double? MiterLimit {get;init;}
    internal void Apply(XElement element)
    {
        DrawParameter?.Validate();
        if (LineWidth is { } width && (!double.IsFinite(width) || width < 0)) throw new ArgumentOutOfRangeException(nameof(LineWidth));
        new DrawingParameterDefinition(LineWidth:LineWidth,Cap:Cap,Join:Join,DashPattern:DashPattern,DashOffset:DashOffset,MiterLimit:MiterLimit).Validate();
        element.SetAttributeValue("CTM", Transform?.ToString());
        element.SetAttributeValue("DrawParam", DrawParameter?.ToString());
        element.SetAttributeValue("LineWidth", LineWidth is { } line ? OfdXml.Number(line) : null);
        element.SetAttributeValue("Alpha", Alpha);
        element.SetAttributeValue("Visible", Visible is { } visible ? XmlConvert.ToString(visible) : null);
        if(Cap!=null)element.SetAttributeValue("Cap",Cap);if(Join!=null)element.SetAttributeValue("Join",Join);
        if(DashPattern!=null)element.SetAttributeValue("DashPattern",string.Join(' ',DashPattern.Select(OfdXml.Number)));
        if(DashOffset is{}offset)element.SetAttributeValue("DashOffset",OfdXml.Number(offset));if(MiterLimit is{}miter)element.SetAttributeValue("MiterLimit",OfdXml.Number(miter));
        if (Clips is not null) { element.Element(OfdXml.Namespace + "Clips")?.Remove(); element.Add(Clips.ToXml()); }
        if (FillColor is not null) { element.Element(OfdXml.Namespace + "FillColor")?.Remove(); element.Add(FillColor.ToXml("FillColor")); }
        if (StrokeColor is not null) { element.Element(OfdXml.Namespace + "StrokeColor")?.Remove(); element.Add(StrokeColor.ToXml("StrokeColor")); }
    }
    internal static GraphicStyle Parse(XElement e) => new(
        e.Attribute("CTM") is { } matrix ? AffineMatrix.Parse(matrix.Value) : null,
        e.Attribute("DrawParam") is { } draw ? OfdId.Parse(draw.Value) : null,
        e.Attribute("LineWidth") is { } line ? OfdXml.ParseNumber(line.Value) : null,
        e.Attribute("Alpha") is { } alpha ? byte.Parse(alpha.Value, CultureInfo.InvariantCulture) : null,
        e.Attribute("Visible") is { } visible ? XmlConvert.ToBoolean(visible.Value) : null,
        e.Element(OfdXml.Namespace + "Clips") is { } clips ? new ClipSet(clips) : null,
        e.Element(OfdXml.Namespace + "FillColor") is { } fill ? OfdColor.Parse(fill) : null,
            e.Element(OfdXml.Namespace + "StrokeColor") is { } stroke ? OfdColor.Parse(stroke) : null)
        {Cap=(string?)e.Attribute("Cap"),Join=(string?)e.Attribute("Join"),DashPattern=e.Attribute("DashPattern")is{}dash?DrawingParameterDefinition.ParseDashPattern(dash.Value):null,
            DashOffset=e.Attribute("DashOffset")is{}offset?OfdXml.ParseNumber(offset.Value):null,MiterLimit=e.Attribute("MiterLimit")is{}miter?OfdXml.ParseNumber(miter.Value):null};
}

public sealed record RgbColor(byte Red, byte Green, byte Blue, byte Alpha = 255)
{
    public XElement ToElement(string name) => OfdXml.Element(name,
        new XAttribute("Value", $"{Red} {Green} {Blue}"), new XAttribute("Alpha", Alpha));
}

public sealed record PathObject(OfdId Id, Box Boundary, PathData Data, bool Stroke = true, bool Fill = false,
    RgbColor? StrokeColor = null, RgbColor? FillColor = null, bool EvenOdd = false, GraphicStyle? Style = null)
{
    public XElement ToXml()
    {
        Id.Validate(); Boundary.Validate();
        var result = OfdXml.Element("PathObject", new XAttribute("ID", Id), new XAttribute("Boundary", Boundary),
            new XAttribute("Stroke", XmlConvert.ToString(Stroke)), new XAttribute("Fill", XmlConvert.ToString(Fill)),
            new XAttribute("Rule", EvenOdd ? "Even-Odd" : "NonZero"), StrokeColor?.ToElement("StrokeColor"),
            FillColor?.ToElement("FillColor"), OfdXml.Element("AbbreviatedData", Data));
        Style?.Apply(result);
        return result;
    }
}

public sealed record ImageObject(OfdId Id, Box Boundary, OfdId ResourceId, GraphicStyle? Style = null,
    OfdId? Substitution = null, OfdId? ImageMask = null)
{
    public XElement ToXml()
    {
        Id.Validate(); Boundary.Validate(); ResourceId.Validate(); Substitution?.Validate(); ImageMask?.Validate();
        var result = OfdXml.Element("ImageObject", new XAttribute("ID", Id), new XAttribute("Boundary", Boundary),
            new XAttribute("ResourceID", ResourceId), Substitution is null ? null : new XAttribute("Substitution", Substitution),
            ImageMask is null ? null : new XAttribute("ImageMask", ImageMask));
        Style?.Apply(result);
        return result;
    }
}

/// <summary>An immutable, ordered page object snapshot. Unknown object kinds remain visible in the sequence.</summary>
/// <summary>Explicit image alternate selection. Reject retains existing conversion admission.</summary>
public enum ImageSourceMode { RejectSubstitution=0, Primary=1, PreferSubstitution=2 }

public sealed class GraphicObject
{
    private readonly XElement xml;
    public XName Name => xml.Name;
    public string Kind => xml.Name.Namespace == OfdXml.Namespace ? xml.Name.LocalName : xml.Name.ToString();
    public OfdId? Id => xml.Attribute("ID") is { } id ? OfdId.Parse(id.Value) : null;
    public Box? Boundary => xml.Attribute("Boundary") is { } box ? Box.Parse(box.Value) : null;
    public GraphicStyle Style => GraphicStyle.Parse(xml);
    public OfdObjectLink? Link => OfdObjectLink.ParseOwner(xml);
    public OfdId? ResourceId => xml.Attribute("ResourceID") is { } id ? OfdId.Parse(id.Value) : null;
    public OfdId? ImageMask => xml.Attribute("ImageMask") is { } mask ? OfdId.Parse(mask.Value) : null;
    public OfdId? Substitution => xml.Attribute("Substitution") is{}alternate ? OfdId.Parse(alternate.Value) : null;
    /// <summary>Select a declared image ID, not its bytes. Primary never reads the alternate;
    /// PreferSubstitution uses ResourceID only when no alternate is declared. Selected invalid
    /// or missing resources are errors in the consuming catalog, never a fallback trigger.</summary>
    public OfdId SelectImageResource(ImageSourceMode mode)
    {
        if(!Enum.IsDefined(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        if(Kind!="ImageObject")throw new InvalidOperationException("Image source selection requires an ImageObject.");
        var primary=ResourceId??throw new InvalidDataException("Image lacks ResourceID.");
        var alternate=Substitution;
        if(alternate==null)return primary;
        if(mode==ImageSourceMode.RejectSubstitution)throw new NotSupportedException("Image Substitution requires explicit Primary or PreferSubstitution selection.");
        return mode==ImageSourceMode.Primary?primary:alternate.Value;
    }
    public PathData? Path => Kind == "PathObject" ? PathData.Parse(xml.RequiredText("AbbreviatedData")) : null;
    public XElement ToXml() => new(xml);
    /// <summary>Bounded XML snapshot cost, available before allocating a cloned snapshot.</summary>
    public CompositeXmlCost SnapshotCost => CompositeGraphicUnit.Measure(xml);
    internal CompositeXmlCost CompositeCost => SnapshotCost;
    internal GraphicObject(XElement element) => xml = new(element);
    public Point TransformPoint(Point point)
    {
        var local = (Style.Transform ?? AffineMatrix.Identity).Transform(point);
        var box = Boundary ?? throw new InvalidDataException("Graphic object has no Boundary.");
        return new(local.X + box.X, local.Y + box.Y);
    }
}

public sealed record PageLayer(OfdId Id, LayerType Type, OfdId? DrawParameter, IReadOnlyList<GraphicObject> Objects)
{
    public IReadOnlyList<PageBlockEntry>? Entries { get; init; }
}

public static class GraphicXml
{
    internal static LayerType ParseLayerType(string? text, LayerType defaultValue) => text is null ? defaultValue :
        Enum.TryParse<LayerType>(text, true, out var type) && Enum.IsDefined(type) ? type : throw new FormatException($"Unknown layer type: {text}.");

    internal static IEnumerable<XElement> Flatten(XElement parent)
    {
        // Iterative traversal avoids a managed recursion overflow on deeply nested PageBlocks.
        var stack = new Stack<IEnumerator<XElement>>();
        stack.Push(parent.Elements().GetEnumerator());
        try
        {
            while (stack.Count > 0)
            {
                if (!stack.Peek().MoveNext()) { stack.Pop().Dispose(); continue; }
                var element = stack.Peek().Current;
                if (element.Name == OfdXml.Namespace + "PageBlock") stack.Push(element.Elements().GetEnumerator());
                else yield return element;
            }
        }
        finally { foreach (var item in stack) item.Dispose(); }
    }
}
