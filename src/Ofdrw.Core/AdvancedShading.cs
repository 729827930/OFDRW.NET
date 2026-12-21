using System.Globalization;
using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Gradient color stop supporting per-stop alpha (0..255).</summary>
public sealed record ExtendedGradientStop(double Position, Rgba Color);

/// <summary>
/// Extended Direct axial shading supporting per-stop alpha (0..255) alongside RGB channels.
/// Existing <see cref="AxialShading"/> retains strict opaque-only default semantics.
/// </summary>
public sealed class ExtendedAxialShading
{
    public Point Start { get; }
    public Point End { get; }
    public int Extend { get; }
    public IReadOnlyList<ExtendedGradientStop> Stops { get; }

    public ExtendedAxialShading(Point start, Point end, IEnumerable<ExtendedGradientStop> stops, int extend = 0)
    {
        var dx = end.X - start.X; var dy = end.Y - start.Y; var len = dx * dx + dy * dy;
        if (new[] { start.X, start.Y, end.X, end.Y }.Any(v => !double.IsFinite(v) || Math.Abs(v) > 1e6) || !double.IsFinite(len) || len < 1e-12)
            throw new NotSupportedException("Extended axial axis must be bounded and nondegenerate.");
        if (extend is < 0 or > 3) throw new InvalidDataException("Axial Extend must be 0..3.");
        Stops = ValidateStops(stops);
        Start = start; End = end; Extend = extend;
    }

    public static ExtendedAxialShading ParseColor(XElement color)
    {
        var axial = color.Element(OfdXml.Namespace + "AxialShd")
            ?? throw new InvalidDataException("Expected AxialShd child.");
        var start = Point.Parse(axial.RequireAttribute("StartPoint"));
        var end = Point.Parse(axial.RequireAttribute("EndPoint"));
        var extend = axial.Attribute("Extend") is { } e ? int.Parse(e.Value, CultureInfo.InvariantCulture) : 0;
        return new ExtendedAxialShading(start, end, ParseStops(axial), extend);
    }

    public XElement ToXml() => OfdXml.Element("AxialShd",
        new XAttribute("StartPoint", Start),
        new XAttribute("EndPoint", End),
        new XAttribute("MapType", "Direct"),
        new XAttribute("Extend", Extend.ToString(CultureInfo.InvariantCulture)),
        SerializeStops(Stops));

    public bool Sample(Point local, out double r, out double g, out double b, out double a)
    {
        var dx = End.X - Start.X; var dy = End.Y - Start.Y; var len = dx * dx + dy * dy;
        var t = ((local.X - Start.X) * dx + (local.Y - Start.Y) * dy) / len;
        r = g = b = a = 0;
        if (!double.IsFinite(t)) return false;
        if (t < 0 && (Extend & 1) == 0 || t > 1 && (Extend & 2) == 0) return false;
        SampleStops(Stops, Math.Clamp(t, 0, 1), out r, out g, out b, out a);
        return true;
    }

    internal static IReadOnlyList<ExtendedGradientStop> ValidateStops(IEnumerable<ExtendedGradientStop> stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        var items = stops.Take(33).ToArray();
        if (items.Length is < 2 or > 32) throw new NotSupportedException("Extended gradient supports 2..32 stops.");
        if (items[0].Position != 0 || items[^1].Position != 1) throw new NotSupportedException("Gradient stops must start at 0 and end at 1.");
        for (var i = 0; i < items.Length; i++)
        {
            if (!double.IsFinite(items[i].Position) || items[i].Position < 0 || items[i].Position > 1 ||
                (i > 0 && items[i].Position - items[i - 1].Position < 1e-6))
                throw new NotSupportedException("Gradient stops require strictly increasing positions.");
        }
        return Array.AsReadOnly(items);
    }

    internal static List<ExtendedGradientStop> ParseStops(XElement shd)
    {
        var segs = shd.Elements(OfdXml.Namespace + "Segment").Take(33).ToArray();
        if (segs.Length is < 2 or > 32) throw new NotSupportedException("Extended gradient supports 2..32 segments.");
        var list = new List<ExtendedGradientStop>(segs.Length);
        for (var i = 0; i < segs.Length; i++)
        {
            var seg = segs[i];
            var pos = seg.Attribute("Position") is { } p ? OfdXml.ParseNumber(p.Value) : (segs.Length == 2 ? i : throw new NotSupportedException("Multi-stop Position must be explicit."));
            var colEl = seg.Element(OfdXml.Namespace + "Color") ?? throw new InvalidDataException("Segment missing Color.");
            var vals = colEl.RequireAttribute("Value").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (vals.Length < 3) throw new InvalidDataException("Color Value requires 3 RGB channels.");
            var alpha = colEl.Attribute("Alpha") is { } aa ? byte.Parse(aa.Value, CultureInfo.InvariantCulture) : (byte)255;
            list.Add(new ExtendedGradientStop(pos, new Rgba(
                byte.Parse(vals[0], CultureInfo.InvariantCulture),
                byte.Parse(vals[1], CultureInfo.InvariantCulture),
                byte.Parse(vals[2], CultureInfo.InvariantCulture),
                alpha)));
        }
        return list;
    }

    internal static IEnumerable<XElement> SerializeStops(IReadOnlyList<ExtendedGradientStop> stops)
        => stops.Select(s =>
        {
            var col = OfdXml.Element("Color", new XAttribute("Value", $"{s.Color.Red} {s.Color.Green} {s.Color.Blue}"));
            if (s.Color.Alpha != 255) col.SetAttributeValue("Alpha", s.Color.Alpha.ToString(CultureInfo.InvariantCulture));
            return OfdXml.Element("Segment", new XAttribute("Position", OfdXml.Number(s.Position)), col);
        });

    internal static void SampleStops(IReadOnlyList<ExtendedGradientStop> stops, double t, out double r, out double g, out double b, out double a)
    {
        var lo = 0; var hi = stops.Count - 1;
        while (hi - lo > 1) { var mid = (lo + hi) / 2; if (t < stops[mid].Position) hi = mid; else lo = mid; }
        var s0 = stops[lo]; var s1 = stops[hi];
        var f = (t - s0.Position) / (s1.Position - s0.Position);
        r = s0.Color.Red + (s1.Color.Red - s0.Color.Red) * f;
        g = s0.Color.Green + (s1.Color.Green - s0.Color.Green) * f;
        b = s0.Color.Blue + (s1.Color.Blue - s0.Color.Blue) * f;
        a = s0.Color.Alpha + (s1.Color.Alpha - s0.Color.Alpha) * f;
    }
}

/// <summary>
/// Extended Direct radial shading supporting non-concentric focal circles (StartPoint/StartRadius -> EndPoint/EndRadius)
/// and per-stop alpha (0..255). Existing <see cref="RadialShading"/> retains strict concentric opaque semantics.
/// </summary>
public sealed class ExtendedRadialShading
{
    public Point StartPoint { get; }
    public Point EndPoint { get; }
    public double StartRadius { get; }
    public double EndRadius { get; }
    public int Extend { get; }
    public IReadOnlyList<ExtendedGradientStop> Stops { get; }

    public ExtendedRadialShading(Point startPoint, double startRadius, Point endPoint, double endRadius, IEnumerable<ExtendedGradientStop> stops, int extend = 0)
    {
        if (new[] { startPoint.X, startPoint.Y, endPoint.X, endPoint.Y, startRadius, endRadius }.Any(v => !double.IsFinite(v) || Math.Abs(v) > 1e6) ||
            startRadius < 0 || endRadius < 0 || Math.Abs(startRadius) + Math.Abs(endRadius) < 1e-6)
            throw new NotSupportedException("Invalid extended radial shading circles.");
        if (extend is < 0 or > 3) throw new InvalidDataException("Radial Extend must be 0..3.");
        Stops = ExtendedAxialShading.ValidateStops(stops);
        StartPoint = startPoint; StartRadius = startRadius; EndPoint = endPoint; EndRadius = endRadius; Extend = extend;
    }

    public static ExtendedRadialShading ParseColor(XElement color)
    {
        var radial = color.Element(OfdXml.Namespace + "RadialShd")
            ?? throw new InvalidDataException("Expected RadialShd child.");
        var sp = Point.Parse(radial.RequireAttribute("StartPoint"));
        var ep = Point.Parse(radial.RequireAttribute("EndPoint"));
        var sr = radial.Attribute("StartRadius") is { } a ? OfdXml.ParseNumber(a.Value) : 0;
        var er = OfdXml.ParseNumber(radial.RequireAttribute("EndRadius"));
        var ext = radial.Attribute("Extend") is { } e ? int.Parse(e.Value, CultureInfo.InvariantCulture) : 0;
        return new ExtendedRadialShading(sp, sr, ep, er, ExtendedAxialShading.ParseStops(radial), ext);
    }

    public XElement ToXml() => OfdXml.Element("RadialShd",
        new XAttribute("StartPoint", StartPoint),
        new XAttribute("EndPoint", EndPoint),
        new XAttribute("StartRadius", OfdXml.Number(StartRadius)),
        new XAttribute("EndRadius", OfdXml.Number(EndRadius)),
        new XAttribute("MapType", "Direct"),
        new XAttribute("Extend", Extend.ToString(CultureInfo.InvariantCulture)),
        ExtendedAxialShading.SerializeStops(Stops));

    /// <summary>Evaluates the standard PDF/SVG two-circle focal radial equation at <paramref name="local"/>.</summary>
    public bool Sample(Point local, out double r, out double g, out double b, out double a)
    {
        r = g = b = a = 0;
        var cdx = EndPoint.X - StartPoint.X;
        var cdy = EndPoint.Y - StartPoint.Y;
        var dr = EndRadius - StartRadius;
        var pdx = local.X - StartPoint.X;
        var pdy = local.Y - StartPoint.Y;

        var A = cdx * cdx + cdy * cdy - dr * dr;
        var B = -2.0 * (pdx * cdx + pdy * cdy + StartRadius * dr);
        var C = pdx * pdx + pdy * pdy - StartRadius * StartRadius;

        double t;
        if (Math.Abs(A) < 1e-12)
        {
            if (Math.Abs(B) < 1e-12) return false;
            t = -C / B;
        }
        else
        {
            var disc = B * B - 4.0 * A * C;
            if (disc < 0) return false;
            var sqrt = Math.Sqrt(disc);
            var t1 = (-B + sqrt) / (2.0 * A);
            var t2 = (-B - sqrt) / (2.0 * A);
            // Prefer largest t yielding non-negative radius r(t) = StartRadius + t * dr >= 0.
            var r1 = StartRadius + t1 * dr;
            var r2 = StartRadius + t2 * dr;
            var hi = Math.Max(t1, t2);
            var lo = Math.Min(t1, t2);
            var rHi = hi == t1 ? r1 : r2;
            var rLo = lo == t1 ? r1 : r2;
            if (rHi >= 0) t = hi;
            else if (rLo >= 0) t = lo;
            else return false;
        }
        if (!double.IsFinite(t)) return false;
        if (t < 0 && (Extend & 1) == 0 || t > 1 && (Extend & 2) == 0) return false;
        if (StartRadius + Math.Clamp(t, 0, 1) * dr < 0) return false;
        ExtendedAxialShading.SampleStops(Stops, Math.Clamp(t, 0, 1), out r, out g, out b, out a);
        return true;
    }
}

/// <summary>One graphic child inside a multi-object <see cref="RichTilingPattern"/> cell.</summary>
public abstract record RichPatternCellItem;

/// <summary>Path shape child inside a <see cref="RichTilingPattern"/> cell.</summary>
public sealed record RichPatternPathItem(
    OfdId Id,
    Box Boundary,
    PathData Data,
    Rgba? FillColor = null,
    Rgba? StrokeColor = null,
    double LineWidth = 0.25,
    bool EvenOdd = false) : RichPatternCellItem;

/// <summary>Image resource child inside a <see cref="RichTilingPattern"/> cell.</summary>
public sealed record RichPatternImageItem(
    OfdId Id,
    Box Boundary,
    OfdId ResourceId,
    byte Alpha = 255) : RichPatternCellItem;

/// <summary>
/// Multi-object / image-bearing tiling <c>Pattern</c> (GB/T 33190-2016 §8.3.4.1).
/// Existing <see cref="TilingPattern"/> keeps strict single opaque polygon semantics.
/// </summary>
public sealed class RichTilingPattern
{
    public const int MaxCellObjects = 64;
    public double Width { get; }
    public double Height { get; }
    public double XStep { get; }
    public double YStep { get; }
    public AffineMatrix Transform { get; }
    public IReadOnlyList<RichPatternCellItem> Items { get; }

    public RichTilingPattern(double width, double height, IEnumerable<RichPatternCellItem> items, double? xStep = null, double? yStep = null, AffineMatrix? transform = null)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) || width is < 0.01 or > 1000 || height is < 0.01 or > 1000)
            throw new NotSupportedException("Rich pattern cell dimensions require 0.01..1000mm.");
        ArgumentNullException.ThrowIfNull(items);
        var list = items.Take(MaxCellObjects + 1).ToArray();
        if (list.Length is 0 or > MaxCellObjects) throw new InvalidDataException($"Rich pattern cell supports 1..{MaxCellObjects} objects.");
        Width = width;
        Height = height;
        XStep = Math.Max(xStep ?? width, width);
        YStep = Math.Max(yStep ?? height, height);
        Transform = transform ?? AffineMatrix.Identity;
        var det = Transform.A * Transform.D - Transform.B * Transform.C;
        if (!double.IsFinite(det) || Math.Abs(det) < 1e-12) throw new NotSupportedException("Rich pattern CTM must be invertible.");
        Items = Array.AsReadOnly(list);
    }

    public static RichTilingPattern ParseColor(XElement color)
    {
        var p = color.Element(OfdXml.Namespace + "Pattern")
            ?? throw new InvalidDataException("Expected Pattern element.");
        var w = OfdXml.ParseNumber(p.RequireAttribute("Width"));
        var h = OfdXml.ParseNumber(p.RequireAttribute("Height"));
        var xs = p.Attribute("XStep") is { } x ? OfdXml.ParseNumber(x.Value) : (double?)null;
        var ys = p.Attribute("YStep") is { } y ? OfdXml.ParseNumber(y.Value) : (double?)null;
        var ctm = p.Attribute("CTM") is { } c ? AffineMatrix.Parse(c.Value) : AffineMatrix.Identity;
        var cell = p.Element(OfdXml.Namespace + "CellContent") ?? throw new InvalidDataException("Pattern missing CellContent.");
        var items = new List<RichPatternCellItem>();
        foreach (var child in cell.Elements())
        {
            if (child.Name == OfdXml.Namespace + "PathObject")
            {
                var id = OfdId.Parse(child.RequireAttribute("ID"));
                var b = Box.Parse(child.RequireAttribute("Boundary"));
                var data = PathData.Parse(child.RequiredText("AbbreviatedData"));
                var objAlpha = child.Attribute("Alpha") is { } aa ? byte.Parse(aa.Value, CultureInfo.InvariantCulture) : (byte)255;
                Rgba? fill = null;
                if ((string?)child.Attribute("Fill") == "true" && child.Element(OfdXml.Namespace + "FillColor") is { } fc)
                    fill = ParseRgba(fc, objAlpha);
                Rgba? stroke = null;
                if (((string?)child.Attribute("Stroke") ?? "true") == "true" && child.Element(OfdXml.Namespace + "StrokeColor") is { } sc)
                    stroke = ParseRgba(sc, objAlpha);
                var lw = child.Attribute("LineWidth") is { } lwAttr ? OfdXml.ParseNumber(lwAttr.Value) : 0.25;
                var eo = ((string?)child.Attribute("Rule") ?? "NonZero") == "Even-Odd";
                items.Add(new RichPatternPathItem(id, b, data, fill, stroke, lw, eo));
            }
            else if (child.Name == OfdXml.Namespace + "ImageObject")
            {
                var id = OfdId.Parse(child.RequireAttribute("ID"));
                var b = Box.Parse(child.RequireAttribute("Boundary"));
                var rid = OfdId.Parse(child.RequireAttribute("ResourceID"));
                var alpha = child.Attribute("Alpha") is { } aa ? byte.Parse(aa.Value, CultureInfo.InvariantCulture) : (byte)255;
                items.Add(new RichPatternImageItem(id, b, rid, alpha));
            }
            else
            {
                throw new NotSupportedException($"Unsupported CellContent object: {child.Name.LocalName}");
            }
        }
        return new RichTilingPattern(w, h, items, xs, ys, ctm);
    }

    public XElement ToXml()
    {
        var cell = OfdXml.Element("CellContent");
        foreach (var item in Items)
        {
            if (item is RichPatternPathItem pi)
            {
                var pe = OfdXml.Element("PathObject",
                    new XAttribute("ID", pi.Id),
                    new XAttribute("Boundary", pi.Boundary),
                    new XAttribute("Fill", pi.FillColor is not null ? "true" : "false"),
                    new XAttribute("Stroke", pi.StrokeColor is not null ? "true" : "false"),
                    new XAttribute("LineWidth", OfdXml.Number(pi.LineWidth)));
                if (pi.EvenOdd) pe.SetAttributeValue("Rule", "Even-Odd");
                if (pi.FillColor is { } fc) pe.Add(ColorXml("FillColor", fc));
                if (pi.StrokeColor is { } sc) pe.Add(ColorXml("StrokeColor", sc));
                pe.Add(OfdXml.Element("AbbreviatedData", pi.Data.ToString()));
                cell.Add(pe);
            }
            else if (item is RichPatternImageItem ii)
            {
                var ie = OfdXml.Element("ImageObject",
                    new XAttribute("ID", ii.Id),
                    new XAttribute("Boundary", ii.Boundary),
                    new XAttribute("ResourceID", ii.ResourceId));
                if (ii.Alpha != 255) ie.SetAttributeValue("Alpha", ii.Alpha.ToString(CultureInfo.InvariantCulture));
                cell.Add(ie);
            }
        }
        return OfdXml.Element("Pattern",
            new XAttribute("Width", OfdXml.Number(Width)),
            new XAttribute("Height", OfdXml.Number(Height)),
            new XAttribute("XStep", OfdXml.Number(XStep)),
            new XAttribute("YStep", OfdXml.Number(YStep)),
            new XAttribute("RelativeTo", "Object"),
            new XAttribute("ReflectMethod", "Normal"),
            Transform == AffineMatrix.Identity ? null : new XAttribute("CTM", Transform),
            cell);
    }

    private static Rgba ParseRgba(XElement el, byte objAlpha)
    {
        var vals = el.RequireAttribute("Value").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var ca = el.Attribute("Alpha") is { } a ? byte.Parse(a.Value, CultureInfo.InvariantCulture) : (byte)255;
        return new Rgba(
            byte.Parse(vals[0], CultureInfo.InvariantCulture),
            byte.Parse(vals[1], CultureInfo.InvariantCulture),
            byte.Parse(vals[2], CultureInfo.InvariantCulture),
            (byte)Math.Round(ca * objAlpha / 255.0));
    }

    private static XElement ColorXml(string name, Rgba c)
    {
        var el = OfdXml.Element(name, new XAttribute("Value", $"{c.Red} {c.Green} {c.Blue}"));
        if (c.Alpha != 255) el.SetAttributeValue("Alpha", c.Alpha.ToString(CultureInfo.InvariantCulture));
        return el;
    }
}
