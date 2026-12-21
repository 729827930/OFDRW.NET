using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Freehand <c>Ink</c> annotation with one or more polyline strokes (page millimetres).</summary>
public sealed record OfdInkAnnotation(
    IReadOnlyList<IReadOnlyList<Point>> Strokes,
    RgbColor Color,
    double LineWidth = 0.5,
    byte Alpha = 255,
    string? Remark = null,
    string Creator = "OFDRW.NET",
    DateOnly? LastModDate = null);

/// <summary>Open <c>PolyLine</c> annotation (page millimetres).</summary>
public sealed record OfdPolylineAnnotation(
    IReadOnlyList<Point> Vertices,
    RgbColor StrokeColor,
    double LineWidth = 0.5,
    byte Alpha = 255,
    string? Remark = null,
    string Creator = "OFDRW.NET",
    DateOnly? LastModDate = null);

/// <summary>Closed <c>Polygon</c> annotation with optional fill (page millimetres).</summary>
public sealed record OfdPolygonAnnotation(
    IReadOnlyList<Point> Vertices,
    RgbColor StrokeColor,
    RgbColor? FillColor = null,
    double LineWidth = 0.5,
    byte Alpha = 255,
    string? Remark = null,
    string Creator = "OFDRW.NET",
    DateOnly? LastModDate = null);

/// <summary>Parsed extended annotation entry carrying its Subtype and exact vector geometry.</summary>
public sealed record ParsedExtendedAnnotation(
    OfdId Id,
    string Subtype,
    Box Boundary,
    string? Remark,
    string Creator,
    OfdInkAnnotation? Ink = null,
    OfdPolylineAnnotation? Polyline = null,
    OfdPolygonAnnotation? Polygon = null);

/// <summary>
/// Serialization and parsing helpers for <c>Ink</c>, <c>PolyLine</c>, and <c>Polygon</c> OFD annotations.
/// Stores exact vector coordinates in <c>&lt;Parameters&gt;</c> and emits standard <c>&lt;Appearance&gt;</c>
/// <c>&lt;PathObject&gt;</c> geometry so every OFD viewer displays them identically.
/// </summary>
public static class OfdExtendedAnnotations
{
    public static XElement BuildInk(OfdId annotId, OfdId pathId, OfdInkAnnotation ink)
    {
        ArgumentNullException.ThrowIfNull(ink);
        if (ink.Strokes.Count == 0 || ink.Strokes.Any(s => s.Count < 2))
            throw new ArgumentException("Ink annotation requires >=1 stroke with >=2 points each.");
        var allPts = ink.Strokes.SelectMany(s => s).ToArray();
        var box = ComputeBounds(allPts, ink.LineWidth);
        var sb = new StringBuilder();
        var paramSb = new StringBuilder();
        for (var si = 0; si < ink.Strokes.Count; si++)
        {
            if (si > 0) paramSb.Append(';');
            var st = ink.Strokes[si];
            for (var pi = 0; pi < st.Count; pi++)
            {
                if (pi > 0) paramSb.Append(' ');
                paramSb.Append(OfdXml.Number(st[pi].X)).Append(',').Append(OfdXml.Number(st[pi].Y));
                var lx = OfdXml.Number(st[pi].X - box.X);
                var ly = OfdXml.Number(st[pi].Y - box.Y);
                if (pi == 0) sb.Append($"M {lx} {ly} ");
                else sb.Append($"L {lx} {ly} ");
            }
        }
        return BuildAnnotElement(
            annotId, pathId, "Ink", box, sb.ToString().Trim(),
            ink.Color, fillColor: null, ink.LineWidth, ink.Alpha,
            ink.Remark, ink.Creator, ink.LastModDate,
            "InkList", paramSb.ToString(), closed: false);
    }

    public static XElement BuildPolyline(OfdId annotId, OfdId pathId, OfdPolylineAnnotation poly)
    {
        ArgumentNullException.ThrowIfNull(poly);
        if (poly.Vertices.Count < 2) throw new ArgumentException("PolyLine annotation requires >=2 vertices.");
        var box = ComputeBounds(poly.Vertices, poly.LineWidth);
        var (data, vertsParam) = EncodePoints(poly.Vertices, box, close: false);
        return BuildAnnotElement(
            annotId, pathId, "PolyLine", box, data,
            poly.StrokeColor, fillColor: null, poly.LineWidth, poly.Alpha,
            poly.Remark, poly.Creator, poly.LastModDate,
            "Vertices", vertsParam, closed: false);
    }

    public static XElement BuildPolygon(OfdId annotId, OfdId pathId, OfdPolygonAnnotation poly)
    {
        ArgumentNullException.ThrowIfNull(poly);
        if (poly.Vertices.Count < 3) throw new ArgumentException("Polygon annotation requires >=3 vertices.");
        var box = ComputeBounds(poly.Vertices, poly.LineWidth);
        var (data, vertsParam) = EncodePoints(poly.Vertices, box, close: true);
        return BuildAnnotElement(
            annotId, pathId, "Polygon", box, data,
            poly.StrokeColor, poly.FillColor, poly.LineWidth, poly.Alpha,
            poly.Remark, poly.Creator, poly.LastModDate,
            "Vertices", vertsParam, closed: true);
    }

    public static IReadOnlyList<ParsedExtendedAnnotation> ParsePageAnnotations(XDocument pageAnnotDoc)
    {
        ArgumentNullException.ThrowIfNull(pageAnnotDoc);
        var root = OfdXml.RequireRoot(pageAnnotDoc, "PageAnnot");
        var list = new List<ParsedExtendedAnnotation>();
        foreach (var annot in root.Elements(OfdXml.Namespace + "Annot"))
        {
            var subtype = (string?)annot.Attribute("Subtype");
            if (subtype is not ("Ink" or "PolyLine" or "Polygon")) continue;
            var id = OfdId.Parse(annot.RequireAttribute("ID"));
            var creator = (string?)annot.Attribute("Creator") ?? "";
            var remark = annot.Element(OfdXml.Namespace + "Remark")?.Value;
            var app = annot.Element(OfdXml.Namespace + "Appearance");
            var box = app?.Attribute("Boundary") is { } ba ? Box.Parse(ba.Value) : new Box(0, 0, 1, 1);
            var pathObj = app?.Element(OfdXml.Namespace + "PathObject");
            var lw = pathObj?.Attribute("LineWidth") is { } lwa ? OfdXml.ParseNumber(lwa.Value) : 0.5;
            var alpha = pathObj?.Attribute("Alpha") is { } aa ? byte.Parse(aa.Value, CultureInfo.InvariantCulture) : (byte)255;
            var stroke = pathObj?.Element(OfdXml.Namespace + "StrokeColor") is { } sc ? ParseRgbAttr(sc) : new RgbColor(0, 0, 0);
            RgbColor? fill = pathObj?.Element(OfdXml.Namespace + "FillColor") is { } fc ? ParseRgbAttr(fc) : null;
            var paramsEl = annot.Element(OfdXml.Namespace + "Parameters");
            var paramMap = paramsEl?.Elements(OfdXml.Namespace + "Parameter")
                .ToDictionary(p => p.RequireAttribute("Name"), p => p.Value, StringComparer.Ordinal)
                ?? new Dictionary<string, string>(StringComparer.Ordinal);

            if (subtype == "Ink" && paramMap.TryGetValue("InkList", out var inkListStr))
            {
                var strokes = inkListStr.Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Select(seg => (IReadOnlyList<Point>)ParsePoints(seg))
                    .ToArray();
                list.Add(new ParsedExtendedAnnotation(id, subtype, box, remark, creator,
                    Ink: new OfdInkAnnotation(strokes, stroke, lw, alpha, remark, creator)));
            }
            else if (subtype == "PolyLine" && paramMap.TryGetValue("Vertices", out var plStr))
            {
                list.Add(new ParsedExtendedAnnotation(id, subtype, box, remark, creator,
                    Polyline: new OfdPolylineAnnotation(ParsePoints(plStr), stroke, lw, alpha, remark, creator)));
            }
            else if (subtype == "Polygon" && paramMap.TryGetValue("Vertices", out var pgStr))
            {
                list.Add(new ParsedExtendedAnnotation(id, subtype, box, remark, creator,
                    Polygon: new OfdPolygonAnnotation(ParsePoints(pgStr), stroke, fill, lw, alpha, remark, creator)));
            }
        }
        return list.AsReadOnly();
    }

    private static XElement BuildAnnotElement(
        OfdId annotId, OfdId pathId, string subtype, Box box, string pathData,
        RgbColor strokeColor, RgbColor? fillColor, double lineWidth, byte alpha,
        string? remark, string creator, DateOnly? lastModDate,
        string paramName, string paramValue, bool closed)
    {
        _ = closed;
        var pathEl = OfdXml.Element("PathObject",
            new XAttribute("ID", pathId),
            new XAttribute("Boundary", new Box(0, 0, box.Width, box.Height)),
            new XAttribute("Stroke", "true"),
            new XAttribute("Fill", fillColor is not null ? "true" : "false"),
            new XAttribute("LineWidth", OfdXml.Number(lineWidth)),
            strokeColor.ToElement("StrokeColor"));
        if (alpha != 255) pathEl.SetAttributeValue("Alpha", alpha.ToString(CultureInfo.InvariantCulture));
        if (fillColor is not null) pathEl.Add(fillColor.ToElement("FillColor"));
        pathEl.Add(OfdXml.Element("AbbreviatedData", pathData));

        var annot = OfdXml.Element("Annot",
            new XAttribute("ID", annotId),
            new XAttribute("Type", "Path"),
            new XAttribute("Subtype", subtype),
            new XAttribute("Creator", creator),
            new XAttribute("LastModDate", (lastModDate ?? DateOnly.FromDateTime(DateTime.UtcNow)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new XAttribute("Visible", "true"));
        if (remark is not null) annot.Add(OfdXml.Element("Remark", remark));
        annot.Add(OfdXml.Element("Parameters",
            OfdXml.Element("Parameter", new XAttribute("Name", paramName), paramValue)));
        annot.Add(OfdXml.Element("Appearance", new XAttribute("Boundary", box), pathEl));
        return annot;
    }

    private static (string PathData, string Param) EncodePoints(IReadOnlyList<Point> pts, Box box, bool close)
    {
        var sb = new StringBuilder();
        var psb = new StringBuilder();
        for (var i = 0; i < pts.Count; i++)
        {
            if (i > 0) psb.Append(' ');
            psb.Append(OfdXml.Number(pts[i].X)).Append(',').Append(OfdXml.Number(pts[i].Y));
            var lx = OfdXml.Number(pts[i].X - box.X);
            var ly = OfdXml.Number(pts[i].Y - box.Y);
            sb.Append(i == 0 ? $"M {lx} {ly} " : $"L {lx} {ly} ");
        }
        if (close) sb.Append('C');
        return (sb.ToString().Trim(), psb.ToString());
    }

    private static Point[] ParsePoints(string raw)
        => raw.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(tok =>
            {
                var pair = tok.Split(',');
                return new Point(OfdXml.ParseNumber(pair[0]), OfdXml.ParseNumber(pair[1]));
            }).ToArray();

    private static RgbColor ParseRgbAttr(XElement el)
    {
        var parts = el.RequireAttribute("Value").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return new RgbColor(
            byte.Parse(parts[0], CultureInfo.InvariantCulture),
            byte.Parse(parts[1], CultureInfo.InvariantCulture),
            byte.Parse(parts[2], CultureInfo.InvariantCulture));
    }

    private static Box ComputeBounds(IReadOnlyList<Point> pts, double lineWidth)
    {
        var pad = Math.Max(1.0, lineWidth * 4.0);
        var minX = Math.Max(0, pts.Min(p => p.X) - pad);
        var minY = Math.Max(0, pts.Min(p => p.Y) - pad);
        var maxX = pts.Max(p => p.X) + pad;
        var maxY = pts.Max(p => p.Y) + pad;
        return new Box(minX, minY, Math.Max(0.1, maxX - minX), Math.Max(0.1, maxY - minY));
    }
}
