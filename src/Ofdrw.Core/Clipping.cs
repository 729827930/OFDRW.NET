using System.Xml;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Immutable full clip XML plus a bounded evaluator for filled straight polygon path clips.</summary>
public sealed class ClipSet
{
    private readonly XElement xml;
    public bool TransformWithObject { get; }
    public XElement ToXml() => new(xml);
    public ClipSet(XElement element)
    {
        if (element.Name != OfdXml.Namespace + "Clips") throw new InvalidDataException("Expected OFD Clips.");
        xml = new(element);
        TransformWithObject = xml.Attribute("TransFlag") is { } flag && XmlConvert.ToBoolean(flag.Value);
    }
    public static ClipSet Polygon(PathData path, AffineMatrix? areaTransform = null, bool transformWithObject = false)
    {
        return new(OfdXml.Element("Clips", new XAttribute("TransFlag", XmlConvert.ToString(transformWithObject)),
            OfdXml.Element("Clip", OfdXml.Element("Area", areaTransform is null ? null : new XAttribute("CTM", areaTransform),
                OfdXml.Element("Path", new XAttribute("Stroke", "false"), new XAttribute("Fill", "true"), OfdXml.Element("AbbreviatedData", path))))));
    }
    public PolygonClip Compile(Box boundary, AffineMatrix? objectTransform = null)
    {
        boundary.Validate();
        if (xml.Elements().Any(e => e.Name != OfdXml.Namespace + "Clip")) throw new NotSupportedException("Unknown clip content cannot be evaluated.");
        var groups = new List<IReadOnlyList<PolygonRegion>>();
        var vertexBudget = 65536;
        foreach (var clip in xml.Elements(OfdXml.Namespace + "Clip"))
        {
            if (clip.Elements().Any(e => e.Name != OfdXml.Namespace + "Area")) throw new NotSupportedException("Unknown Clip child cannot be evaluated.");
            if (groups.Count >= 128) throw new InvalidDataException("Clip group limit exceeded.");
            var areas = new List<PolygonRegion>();
            foreach (var area in clip.Elements(OfdXml.Namespace + "Area"))
            {
                if (areas.Count >= 128) throw new InvalidDataException("Clip area limit exceeded.");
                if (area.Attribute("DrawParam") is not null) throw new NotSupportedException("DrawParam-dependent clipping is not implemented.");
                var children = area.Elements().ToArray();
                if (children.Length != 1 || children[0].Name != OfdXml.Namespace + "Path") throw new NotSupportedException("Only filled polygon Path clip areas are evaluated; Text/unknown clips remain preserved.");
                var path = children[0];
                if (path.Elements().Any(e => e.Name != OfdXml.Namespace + "AbbreviatedData")) throw new NotSupportedException("Nested clips and unported Path children cannot be evaluated.");
                if (path.Elements(OfdXml.Namespace + "AbbreviatedData").Count() != 1) throw new InvalidDataException("Clip Path needs exactly one AbbreviatedData.");
                if ((string?)path.Attribute("Stroke") != "false" || (string?)path.Attribute("Fill") != "true") throw new NotSupportedException("Only explicitly filled, unstroked clip paths are evaluated.");
                var matrix = path.Attribute("CTM") is { } pathMatrix ? AffineMatrix.Parse(pathMatrix.Value) : AffineMatrix.Identity;
                if (path.Attribute("Boundary") is { } pathBox)
                {
                    _ = Box.Parse(pathBox.Value);
                    throw new NotSupportedException("Clip Path Boundary intersection is not yet implemented; this clip remains preserved.");
                }
                if (area.Attribute("CTM") is { } areaMatrix) matrix = matrix.Then(AffineMatrix.Parse(areaMatrix.Value));
                if (TransformWithObject) matrix = matrix.Then(objectTransform ?? AffineMatrix.Identity);
                matrix = matrix.Then(new(1, 0, 0, 1, boundary.X, boundary.Y));
                var rule = (string?)path.Attribute("Rule") ?? "NonZero";
                if (rule is not ("NonZero" or "Even-Odd")) throw new InvalidDataException("Unknown clip path fill rule.");
                var region = PolygonRegion.Create(PathData.Parse(path.RequiredText("AbbreviatedData")), matrix, rule == "Even-Odd");
                vertexBudget -= region.VertexCount;
                if (vertexBudget < 0) throw new InvalidDataException("Clip vertex limit exceeded.");
                areas.Add(region);
            }
            if (areas.Count == 0) throw new InvalidDataException("Clip must contain an Area.");
            groups.Add(areas.AsReadOnly());
        }
        return new(groups.AsReadOnly());
    }
}

public sealed class PolygonClip
{
    private readonly IReadOnlyList<IReadOnlyList<PolygonRegion>> groups;
    internal PolygonClip(IReadOnlyList<IReadOnlyList<PolygonRegion>> groups) => this.groups = groups;
    public int VertexCount => groups.Sum(g => g.Sum(r => r.VertexCount));
    public int EvaluationCost => groups.Sum(g => 1 + g.Sum(r => Math.Max(1, r.VertexCount)));
    // Areas union within one Clip; separate Clip groups intersect.
    public bool Contains(Point point) => groups.All(group => group.Any(region => region.Contains(point)));
}

public sealed class PolygonRegion
{
    private readonly IReadOnlyList<IReadOnlyList<Point>> contours;
    private readonly bool evenOdd;
    public int VertexCount => contours.Sum(c => c.Count);
    private PolygonRegion(IReadOnlyList<IReadOnlyList<Point>> contours, bool evenOdd) => (this.contours, this.evenOdd) = (contours, evenOdd);
    public static PolygonRegion Create(PathData path, AffineMatrix transform, bool evenOdd = false)
    {
        var contours = new List<IReadOnlyList<Point>>(); var current = new List<Point>();
        foreach (var command in path.Commands)
        {
            if (command.Operator is "M" or "S")
            {
                if (current.Count > 0) { contours.Add(current.AsReadOnly()); current = []; }
                current.Add(transform.Transform(new(command.Operands[0], command.Operands[1])));
            }
            else if (command.Operator == "L")
            {
                if (current.Count == 0) throw new InvalidDataException("Polygon line has no initial point.");
                current.Add(transform.Transform(new(command.Operands[0], command.Operands[1])));
            }
            else if (command.Operator == "C") { if (current.Count > 0) { contours.Add(current.AsReadOnly()); current = []; } }
            else throw new NotSupportedException("Polygon coverage supports S/M/L/C only; curves/arcs require a later drawing backend.");
        }
        if (current.Count > 0) contours.Add(current.AsReadOnly());
        if (contours.Count == 0 || contours.Any(c => c.Count < 3) || contours.Sum(c => c.Count) > 65536) throw new InvalidDataException("Polygon requires 3+ vertices per contour and at most 65536 total vertices.");
        if (transform.A * transform.D - transform.B * transform.C == 0) return new(Array.Empty<IReadOnlyList<Point>>(), evenOdd);
        if (contours.SelectMany(c => c).Any(p => Math.Abs(p.X) > 1e9 || Math.Abs(p.Y) > 1e9)) throw new InvalidDataException("Polygon preview coordinate limit exceeded.");
        return new(contours.AsReadOnly(), evenOdd);
    }
    public bool Contains(Point point)
    {
        var winding = 0;
        foreach (var contour in contours)
            for (var i = 0; i < contour.Count; i++)
            {
                var a = contour[i]; var b = contour[(i + 1) % contour.Count];
                var cross = (b.X - a.X) * (point.Y - a.Y) - (point.X - a.X) * (b.Y - a.Y);
                if (cross == 0 && point.X >= Math.Min(a.X, b.X) && point.X <= Math.Max(a.X, b.X) && point.Y >= Math.Min(a.Y, b.Y) && point.Y <= Math.Max(a.Y, b.Y)) return true;
                if (a.Y <= point.Y && b.Y > point.Y && cross > 0) winding++;
                else if (a.Y > point.Y && b.Y <= point.Y && cross < 0) winding--;
            }
        return evenOdd ? (winding & 1) != 0 : winding != 0;
    }
}
