using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Converter;

/// <summary>Bounded pure-managed SVG vector seal rasterizer (handles <c>viewBox</c>, <c>&lt;g transform&gt;</c>,
/// <c>circle</c>, <c>ellipse</c>, <c>rect</c>, <c>line</c>, <c>polyline</c>, <c>polygon</c>, <c>path</c>
/// M/L/H/V/C/Z, hex/rgb/named colors, fill/stroke/stroke-width/opacity) producing RGBA pixels.</summary>
internal static class SvgSealRasterizer
{
    private const int DefaultSize = 256;
    private const int MaxSize = 1024;
    private const int MaxElements = 2048;

    private readonly record struct PaintStyle(
        (byte R, byte G, byte B, byte A)? Fill,
        (byte R, byte G, byte B, byte A)? Stroke,
        double StrokeWidth,
        double Opacity,
        AffineMatrix Transform);

    private sealed record ShapeCmd(List<List<Point>> Contours, bool Stroke, bool Fill, (byte R, byte G, byte B, byte A)? FillColor, (byte R, byte G, byte B, byte A)? StrokeColor, double StrokeWidth);

    internal static (int Width, int Height, byte[] Rgba) Rasterize(byte[] svgBytes)
    {
        var doc = OfdXml.Load(new MemoryStream(svgBytes, writable: false), maxCharacters: 2 * 1024 * 1024, maxDepth: 32);
        var root = doc.Root ?? throw new InvalidDataException("SVG seal missing root element.");
        if (!string.Equals(root.Name.LocalName, "svg", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected <svg> root element for vector seal.");

        double vx = 0, vy = 0, vw = DefaultSize, vh = DefaultSize;
        if (root.Attribute("viewBox") is { } vbAttr)
        {
            var nums = ParseNumbers(vbAttr.Value);
            if (nums.Count == 4 && nums[2] > 0 && nums[3] > 0)
            {
                vx = nums[0]; vy = nums[1]; vw = nums[2]; vh = nums[3];
            }
        }
        else
        {
            var wAttr = ParseLength((string?)root.Attribute("width"));
            var hAttr = ParseLength((string?)root.Attribute("height"));
            if (wAttr > 0 && hAttr > 0) { vw = wAttr; vh = hAttr; }
        }

        var scale = Math.Min(MaxSize / Math.Max(vw, vh), Math.Max(1.0, DefaultSize / Math.Max(vw, vh)));
        var outW = Math.Clamp((int)Math.Ceiling(vw * scale), 1, MaxSize);
        var outH = Math.Clamp((int)Math.Ceiling(vh * scale), 1, MaxSize);
        var rootTransform = new AffineMatrix(scale, 0, 0, scale, -vx * scale, -vy * scale);

        var shapes = new List<ShapeCmd>();
        var elemCount = 0;
        var baseStyle = new PaintStyle((0, 0, 0, 255), null, 1.0, 1.0, rootTransform);
        Walk(root, baseStyle, shapes, ref elemCount, 0);

        // Render at 1x RGBA buffer using polygon winding / segment distance with alpha blending.
        var rgba = new byte[outW * outH * 4];
        foreach (var sh in shapes)
        {
            if (sh.Fill && sh.FillColor is { A: > 0 } fc)
                FillContours(rgba, outW, outH, sh.Contours, fc);
            if (sh.Stroke && sh.StrokeColor is { A: > 0 } sc && sh.StrokeWidth > 0)
                StrokeContours(rgba, outW, outH, sh.Contours, sc, sh.StrokeWidth);
        }
        return (outW, outH, rgba);
    }

    private static void Walk(XElement el, PaintStyle parent, List<ShapeCmd> shapes, ref int count, int depth)
    {
        if (depth > 32) throw new InvalidDataException("SVG seal nesting depth exceeded.");
        if (++count > MaxElements) throw new InvalidDataException("SVG seal element budget exceeded.");

        var style = ApplyAttributes(el, parent);
        var name = el.Name.LocalName.ToLowerInvariant();
        if (name is "svg" or "g")
        {
            foreach (var child in el.Elements()) Walk(child, style, shapes, ref count, depth + 1);
            return;
        }

        List<List<Point>>? contours = name switch
        {
            "circle" => BuildEllipse(
                NumAttr(el, "cx"), NumAttr(el, "cy"), NumAttr(el, "r"), NumAttr(el, "r"), style.Transform),
            "ellipse" => BuildEllipse(
                NumAttr(el, "cx"), NumAttr(el, "cy"), NumAttr(el, "rx"), NumAttr(el, "ry"), style.Transform),
            "rect" => BuildRect(
                NumAttr(el, "x"), NumAttr(el, "y"), NumAttr(el, "width"), NumAttr(el, "height"), style.Transform),
            "line" =>
            [
                [
                    style.Transform.Transform(new Point(NumAttr(el, "x1"), NumAttr(el, "y1"))),
                    style.Transform.Transform(new Point(NumAttr(el, "x2"), NumAttr(el, "y2")))
                ]
            ],
            "polygon" => BuildPoly(el, closed: true, style.Transform),
            "polyline" => BuildPoly(el, closed: false, style.Transform),
            "path" => BuildPath((string?)el.Attribute("d") ?? "", style.Transform),
            _ => null
        };
        if (contours is null || contours.Count == 0) return;

        var matScale = Math.Sqrt(style.Transform.A * style.Transform.A + style.Transform.B * style.Transform.B);
        var fill = style.Fill is { } f ? ApplyOpacity(f, style.Opacity) : ((byte R, byte G, byte B, byte A)?)null;
        var stroke = style.Stroke is { } s ? ApplyOpacity(s, style.Opacity) : ((byte R, byte G, byte B, byte A)?)null;
        var doFill = name is not ("line" or "polyline") && fill is { A: > 0 };
        var doStroke = stroke is { A: > 0 } && style.StrokeWidth > 0;
        if (doFill || doStroke)
            shapes.Add(new ShapeCmd(contours, doStroke, doFill, fill, stroke, Math.Max(1.0, style.StrokeWidth * matScale)));
    }

    private static (byte R, byte G, byte B, byte A) ApplyOpacity((byte R, byte G, byte B, byte A) c, double op)
        => (c.R, c.G, c.B, (byte)Math.Clamp((int)Math.Round(c.A * op), 0, 255));

    private static PaintStyle ApplyAttributes(XElement el, PaintStyle s)
    {
        var t = s.Transform;
        if (el.Attribute("transform") is { } tfAttr)
        {
            var m = ParseTransform(tfAttr.Value);
            t = m.Then(t);
        }
        var fill = s.Fill;
        var stroke = s.Stroke;
        var sw = s.StrokeWidth;
        var op = s.Opacity;

        void ApplyPair(string k, string v)
        {
            switch (k.Trim().ToLowerInvariant())
            {
                case "fill": fill = ParseColor(v); break;
                case "stroke": stroke = ParseColor(v); break;
                case "stroke-width":
                    var w = ParseLength(v);
                    if (w >= 0) sw = w;
                    break;
                case "opacity":
                    if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var o))
                        op = Math.Clamp(op * o, 0, 1);
                    break;
                case "fill-opacity":
                    if (fill is { } fv && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var fo))
                        fill = (fv.R, fv.G, fv.B, (byte)Math.Clamp((int)Math.Round(fo * 255), 0, 255));
                    break;
                case "stroke-opacity":
                    if (stroke is { } sv && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var so))
                        stroke = (sv.R, sv.G, sv.B, (byte)Math.Clamp((int)Math.Round(so * 255), 0, 255));
                    break;
            }
        }

        foreach (var attr in el.Attributes())
        {
            if (attr.Name.LocalName == "style")
            {
                foreach (var decl in attr.Value.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var idx = decl.IndexOf(':');
                    if (idx > 0) ApplyPair(decl[..idx], decl[(idx + 1)..]);
                }
            }
            else ApplyPair(attr.Name.LocalName, attr.Value);
        }
        return new PaintStyle(fill, stroke, sw, op, t);
    }

    private static (byte R, byte G, byte B, byte A)? ParseColor(string raw)
    {
        var v = raw.Trim().ToLowerInvariant();
        if (v is "none" or "transparent") return null;
        if (v.StartsWith('#'))
        {
            if (v.Length == 4)
            {
                var r = Convert.ToByte(new string(v[1], 2), 16);
                var g = Convert.ToByte(new string(v[2], 2), 16);
                var b = Convert.ToByte(new string(v[3], 2), 16);
                return (r, g, b, 255);
            }
            if (v.Length == 7)
                return (Convert.ToByte(v[1..3], 16), Convert.ToByte(v[3..5], 16), Convert.ToByte(v[5..7], 16), 255);
        }
        if (v.StartsWith("rgb(", StringComparison.Ordinal) && v.EndsWith(')'))
        {
            var n = ParseNumbers(v[4..^1]);
            if (n.Count >= 3)
                return ((byte)Math.Clamp(n[0], 0, 255), (byte)Math.Clamp(n[1], 0, 255), (byte)Math.Clamp(n[2], 0, 255), 255);
        }
        return v switch
        {
            "red" => (255, 0, 0, 255),
            "green" => (0, 128, 0, 255),
            "blue" => (0, 0, 255, 255),
            "black" => (0, 0, 0, 255),
            "white" => (255, 255, 255, 255),
            "crimson" => (220, 20, 60, 255),
            _ => (0, 0, 0, 255)
        };
    }

    private static AffineMatrix ParseTransform(string raw)
    {
        var result = AffineMatrix.Identity;
        foreach (Match m in Regex.Matches(raw, @"(\w+)\s*\(([^)]*)\)"))
        {
            var op = m.Groups[1].Value.ToLowerInvariant();
            var n = ParseNumbers(m.Groups[2].Value);
            var cur = op switch
            {
                "translate" when n.Count >= 1 => new AffineMatrix(1, 0, 0, 1, n[0], n.Count > 1 ? n[1] : 0),
                "scale" when n.Count >= 1 => new AffineMatrix(n[0], 0, 0, n.Count > 1 ? n[1] : n[0], 0, 0),
                "matrix" when n.Count == 6 => new AffineMatrix(n[0], n[1], n[2], n[3], n[4], n[5]),
                "rotate" when n.Count >= 1 => MakeRotate(n[0], n.Count >= 3 ? n[1] : 0, n.Count >= 3 ? n[2] : 0),
                _ => AffineMatrix.Identity
            };
            result = cur.Then(result);
        }
        return result;

        static AffineMatrix MakeRotate(double deg, double cx, double cy)
        {
            var rad = deg * Math.PI / 180.0;
            var c = Math.Cos(rad); var s = Math.Sin(rad);
            return new AffineMatrix(1, 0, 0, 1, -cx, -cy)
                .Then(new AffineMatrix(c, s, -s, c, 0, 0))
                .Then(new AffineMatrix(1, 0, 0, 1, cx, cy));
        }
    }

    private static List<List<Point>> BuildEllipse(double cx, double cy, double rx, double ry, AffineMatrix t)
    {
        if (rx <= 0 || ry <= 0) return [];
        const int segs = 48;
        var pts = new List<Point>(segs);
        for (var i = 0; i < segs; i++)
        {
            var ang = i * 2.0 * Math.PI / segs;
            pts.Add(t.Transform(new Point(cx + rx * Math.Cos(ang), cy + ry * Math.Sin(ang))));
        }
        return [pts];
    }

    private static List<List<Point>> BuildRect(double x, double y, double w, double h, AffineMatrix t)
    {
        if (w <= 0 || h <= 0) return [];
        return [[t.Transform(new Point(x, y)), t.Transform(new Point(x + w, y)), t.Transform(new Point(x + w, y + h)), t.Transform(new Point(x, y + h))]];
    }

    private static List<List<Point>> BuildPoly(XElement el, bool closed, AffineMatrix t)
    {
        var nums = ParseNumbers((string?)el.Attribute("points") ?? "");
        var pts = new List<Point>(nums.Count / 2);
        for (var i = 0; i + 1 < nums.Count; i += 2) pts.Add(t.Transform(new Point(nums[i], nums[i + 1])));
        if (closed && pts.Count >= 3) pts.Add(pts[0]);
        return pts.Count >= 2 ? [pts] : [];
    }

    private static List<List<Point>> BuildPath(string d, AffineMatrix t)
    {
        var tokens = Regex.Matches(d, @"[MmLlHhVvCcZz]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?").Select(m => m.Value).ToList();
        var contours = new List<List<Point>>();
        List<Point>? cur = null;
        double cx = 0, cy = 0, sx = 0, sy = 0;
        var cmd = 'M';
        var i = 0;
        bool IsCmd(string tok) => tok.Length == 1 && char.IsLetter(tok[0]);
        double NextNum() => double.Parse(tokens[i++], CultureInfo.InvariantCulture);

        while (i < tokens.Count)
        {
            if (IsCmd(tokens[i])) cmd = tokens[i++][0];
            switch (cmd)
            {
                case 'M':
                case 'm':
                    if (cur is { Count: > 1 }) contours.Add(cur);
                    cur = [];
                    var mx = NextNum(); var my = NextNum();
                    if (cmd == 'm') { mx += cx; my += cy; }
                    cx = sx = mx; cy = sy = my;
                    cur.Add(t.Transform(new Point(cx, cy)));
                    cmd = cmd == 'M' ? 'L' : 'l';
                    break;
                case 'L':
                case 'l':
                    var lx = NextNum(); var ly = NextNum();
                    if (cmd == 'l') { lx += cx; ly += cy; }
                    cx = lx; cy = ly;
                    cur?.Add(t.Transform(new Point(cx, cy)));
                    break;
                case 'H':
                case 'h':
                    var hx = NextNum();
                    cx = cmd == 'h' ? cx + hx : hx;
                    cur?.Add(t.Transform(new Point(cx, cy)));
                    break;
                case 'V':
                case 'v':
                    var vy = NextNum();
                    cy = cmd == 'v' ? cy + vy : vy;
                    cur?.Add(t.Transform(new Point(cx, cy)));
                    break;
                case 'C':
                case 'c':
                    double x1 = NextNum(), y1 = NextNum(), x2 = NextNum(), y2 = NextNum(), x3 = NextNum(), y3 = NextNum();
                    if (cmd == 'c') { x1 += cx; y1 += cy; x2 += cx; y2 += cy; x3 += cx; y3 += cy; }
                    for (var s = 1; s <= 12; s++)
                    {
                        var u = s / 12.0; var iu = 1 - u;
                        var px = iu * iu * iu * cx + 3 * iu * iu * u * x1 + 3 * iu * u * u * x2 + u * u * u * x3;
                        var py = iu * iu * iu * cy + 3 * iu * iu * u * y1 + 3 * iu * u * u * y2 + u * u * u * y3;
                        cur?.Add(t.Transform(new Point(px, py)));
                    }
                    cx = x3; cy = y3;
                    break;
                case 'Z':
                case 'z':
                    if (cur is { Count: > 1 }) { cur.Add(t.Transform(new Point(sx, sy))); contours.Add(cur); }
                    cur = null; cx = sx; cy = sy;
                    break;
                default:
                    i++;
                    break;
            }
        }
        if (cur is { Count: > 1 }) contours.Add(cur);
        return contours;
    }

    private static void FillContours(byte[] rgba, int w, int h, List<List<Point>> contours, (byte R, byte G, byte B, byte A) color)
    {
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        foreach (var c in contours) foreach (var p in c) { if (p.Y < minY) minY = p.Y; if (p.Y > maxY) maxY = p.Y; }
        var y0 = Math.Max(0, (int)Math.Floor(minY));
        var y1 = Math.Min(h - 1, (int)Math.Ceiling(maxY));
        var xs = new List<double>(16);
        for (var y = y0; y <= y1; y++)
        {
            var sy = y + 0.5;
            xs.Clear();
            foreach (var c in contours)
            {
                for (var i = 0; i < c.Count; i++)
                {
                    var a = c[i]; var b = c[(i + 1) % c.Count];
                    if ((a.Y <= sy && b.Y > sy) || (b.Y <= sy && a.Y > sy))
                        xs.Add(a.X + (sy - a.Y) * (b.X - a.X) / (b.Y - a.Y));
                }
            }
            xs.Sort();
            for (var i = 0; i + 1 < xs.Count; i += 2)
            {
                var x0 = Math.Max(0, (int)Math.Floor(xs[i]));
                var x1 = Math.Min(w - 1, (int)Math.Ceiling(xs[i + 1]));
                for (var x = x0; x <= x1; x++) BlendPixel(rgba, (y * w + x) * 4, color);
            }
        }
    }

    private static void StrokeContours(byte[] rgba, int w, int h, List<List<Point>> contours, (byte R, byte G, byte B, byte A) color, double width)
    {
        var half = Math.Max(0.5, width * 0.5);
        var halfSq = half * half;
        foreach (var c in contours)
        {
            for (var i = 0; i + 1 < c.Count; i++)
            {
                var a = c[i]; var b = c[i + 1];
                var x0 = Math.Max(0, (int)Math.Floor(Math.Min(a.X, b.X) - half));
                var x1 = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(a.X, b.X) + half));
                var y0 = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, b.Y) - half));
                var y1 = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(a.Y, b.Y) + half));
                double dx = b.X - a.X, dy = b.Y - a.Y, lenSq = dx * dx + dy * dy;
                for (var y = y0; y <= y1; y++)
                {
                    var py = y + 0.5;
                    for (var x = x0; x <= x1; x++)
                    {
                        var px = x + 0.5;
                        var t = lenSq > 1e-12 ? Math.Clamp(((px - a.X) * dx + (py - a.Y) * dy) / lenSq, 0, 1) : 0;
                        double qx = a.X + t * dx - px, qy = a.Y + t * dy - py;
                        if (qx * qx + qy * qy <= halfSq) BlendPixel(rgba, (y * w + x) * 4, color);
                    }
                }
            }
        }
    }

    private static void BlendPixel(byte[] rgba, int idx, (byte R, byte G, byte B, byte A) src)
    {
        var sa = src.A / 255.0;
        var da = rgba[idx + 3] / 255.0;
        var outA = sa + da * (1 - sa);
        if (outA <= 0) return;
        rgba[idx] = (byte)Math.Clamp((src.R * sa + rgba[idx] * da * (1 - sa)) / outA, 0, 255);
        rgba[idx + 1] = (byte)Math.Clamp((src.G * sa + rgba[idx + 1] * da * (1 - sa)) / outA, 0, 255);
        rgba[idx + 2] = (byte)Math.Clamp((src.B * sa + rgba[idx + 2] * da * (1 - sa)) / outA, 0, 255);
        rgba[idx + 3] = (byte)Math.Clamp(outA * 255, 0, 255);
    }

    private static double NumAttr(XElement el, string name) => el.Attribute(name) is { } a ? ParseLength(a.Value) : 0;
    private static double ParseLength(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;
        var m = Regex.Match(raw.Trim(), @"[-+]?(?:\d+\.?\d*|\.\d+)");
        return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }
    private static List<double> ParseNumbers(string raw)
        => Regex.Matches(raw, @"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")
            .Select(m => double.Parse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture)).ToList();
}
