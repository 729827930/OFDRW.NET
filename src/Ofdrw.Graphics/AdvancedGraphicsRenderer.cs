using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;

namespace Ofdrw.Graphics;

/// <summary>
/// Opt-in advanced graphics rasterizer supporting:
/// <list type="bullet">
/// <item>True offscreen group opacity for <c>PageBlock</c> and <c>CompositeObject</c> (<c>Alpha &lt; 255</c>)</item>
/// <item>Per-stop alpha axial/radial gradients and non-concentric focal radial circles</item>
/// <item>Pure managed barycentric <c>GouraudShd</c> / <c>LaGouraudShd</c> mesh rasterization</item>
/// <item>Multi-object and image-bearing <c>RichTilingPattern</c> offscreen cell tiling</item>
/// </list>
/// </summary>
internal static class AdvancedGraphicsRenderer
{
    private const int MaxTriangles = 16384;
    private const int MaxPatternTilePx = 512;
    private const int MaxGroupNesting = 8;

    internal static byte[] RenderPage(OfdReader reader, int pageNumber, int width, int height, PageRasterOptions options)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 4 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(width), "Advanced preview is limited to 4M pixels.");
        var pagePath = reader.GetPagePath(pageNumber, options.DocumentIndex);
        var pageXml = reader.ReadXmlPart(pagePath).Root!;
        var doc = reader.GetDocument(options.DocumentIndex);
        var physText = pageXml.Element(OfdXml.Namespace + "Area")?.Element(OfdXml.Namespace + "PhysicalBox")?.Value;
        var box = physText != null ? Box.Parse(physText) : doc.DefaultArea?.PhysicalBox ?? new Box(0, 0, 210, 297);
        var content = pageXml.Element(OfdXml.Namespace + "Content");
        var resources = reader.GetResources(options.DocumentIndex);

        var sx = width / box.Width;
        var sy = height / box.Height;

        var buf = new double[width * height * 4];
        var bg = options.Background;
        for (var i = 0; i < width * height; i++)
        {
            buf[i * 4] = bg.Red;
            buf[i * 4 + 1] = bg.Green;
            buf[i * 4 + 2] = bg.Blue;
            buf[i * 4 + 3] = 255.0;
        }

        if (content != null)
        {
            foreach (var layer in content.Elements(OfdXml.Namespace + "Layer"))
                RenderContainer(reader, resources, layer, box, width, height, sx, sy, buf, depth: 0);
        }

        var outRgb = new byte[width * height * 3];
        for (var i = 0; i < width * height; i++)
        {
            outRgb[i * 3] = (byte)Math.Clamp(Math.Round(buf[i * 4]), 0, 255);
            outRgb[i * 3 + 1] = (byte)Math.Clamp(Math.Round(buf[i * 4 + 1]), 0, 255);
            outRgb[i * 3 + 2] = (byte)Math.Clamp(Math.Round(buf[i * 4 + 2]), 0, 255);
        }
        return outRgb;
    }

    private static void RenderContainer(
        OfdReader reader,
        ResourceCatalog resources,
        XElement container,
        Box pageBox,
        int width,
        int height,
        double sx,
        double sy,
        double[] dstRgba,
        int depth)
    {
        if (depth > MaxGroupNesting) throw new InvalidDataException("Advanced group opacity nesting depth exceeded.");
        foreach (var child in container.Elements())
        {
            var local = child.Name.LocalName;
            if (local == "PageBlock")
            {
                var alpha = child.Attribute("Alpha") is { } aa ? byte.Parse(aa.Value, CultureInfo.InvariantCulture) : (byte)255;
                if (alpha == 0) continue;
                if (alpha == 255)
                {
                    RenderContainer(reader, resources, child, pageBox, width, height, sx, sy, dstRgba, depth + 1);
                }
                else
                {
                    // True group opacity: composite all children onto a transparent offscreen RGBA buffer first,
                    // then blend the flattened result once with group Alpha!
                    var off = new double[width * height * 4];
                    RenderContainer(reader, resources, child, pageBox, width, height, sx, sy, off, depth + 1);
                    CompositeGroupOver(dstRgba, off, width * height, alpha / 255.0);
                }
            }
            else if (local == "CompositeObject")
            {
                var rid = OfdId.Parse(child.RequireAttribute("ResourceID"));
                var alpha = child.Attribute("Alpha") is { } aa ? byte.Parse(aa.Value, CultureInfo.InvariantCulture) : (byte)255;
                if (alpha == 0) continue;
                var b = Box.Parse(child.RequireAttribute("Boundary"));
                var unitEl = resources.Get(rid).Descriptor.ToXml();
                var unitContent = unitEl.Element(OfdXml.Namespace + "Content");
                if (unitContent is null) continue;
                var off = new double[width * height * 4];
                // Offset child coordinates by composite Boundary
                var shiftedBox = new Box(pageBox.X - b.X, pageBox.Y - b.Y, pageBox.Width, pageBox.Height);
                RenderContainer(reader, resources, unitContent, shiftedBox, width, height, sx, sy, off, depth + 1);
                CompositeGroupOver(dstRgba, off, width * height, alpha / 255.0);
            }
            else if (local == "PathObject")
            {
                RenderPathObject(reader, resources, child, pageBox, width, height, sx, sy, dstRgba);
            }
            else if (local == "ImageObject")
            {
                RenderImageObject(resources, child, pageBox, width, height, sx, sy, dstRgba);
            }
        }
    }

    private static void RenderPathObject(
        OfdReader reader,
        ResourceCatalog resources,
        XElement el,
        Box pageBox,
        int width,
        int height,
        double sx,
        double sy,
        double[] dst)
    {
        if (el.Attribute("Visible") is { } v && !XmlConvert.ToBoolean(v.Value)) return;
        var boundary = Box.Parse(el.RequireAttribute("Boundary"));
        var objAlpha = el.Attribute("Alpha") is { } aa ? byte.Parse(aa.Value, CultureInfo.InvariantCulture) : (byte)255;
        var ctm = el.Attribute("CTM") is { } cm ? AffineMatrix.Parse(cm.Value) : AffineMatrix.Identity;
        var world = ctm.Then(new AffineMatrix(1, 0, 0, 1, boundary.X, boundary.Y));
        var abbrev = el.Element(OfdXml.Namespace + "AbbreviatedData")?.Value;
        if (string.IsNullOrWhiteSpace(abbrev)) return;
        var path = PathGeometry.ToCubics(PathData.Parse(abbrev));
        var contours = FlattenPath(path, world);
        if (contours.Count == 0) return;

        var fill = el.Attribute("Fill") is { } fa && XmlConvert.ToBoolean(fa.Value);
        var stroke = el.Attribute("Stroke") is not { } sa || XmlConvert.ToBoolean(sa.Value);
        var evenOdd = ((string?)el.Attribute("Rule") ?? "NonZero") == "Even-Odd";

        if (fill)
        {
            var fc = el.Element(OfdXml.Namespace + "FillColor");
            if (fc?.Element(OfdXml.Namespace + "GouraudShd") is { })
            {
                var shd = OfdGouraudShading.Parse(fc.Element(OfdXml.Namespace + "GouraudShd")!);
                var tris = ExpandGouraudTriangles(shd);
                RasterizeTriangles(tris, contours, evenOdd, world, pageBox, width, height, sx, sy, objAlpha / 255.0, dst);
            }
            else if (fc?.Element(OfdXml.Namespace + "LaGouraudShd") is { })
            {
                var shd = OfdLaGouraudShading.Parse(fc.Element(OfdXml.Namespace + "LaGouraudShd")!);
                var tris = ExpandLaGouraudTriangles(shd);
                RasterizeTriangles(tris, contours, evenOdd, world, pageBox, width, height, sx, sy, objAlpha / 255.0, dst);
            }
            else if (fc?.Element(OfdXml.Namespace + "AxialShd") is { })
            {
                var shd = ExtendedAxialShading.ParseColor(fc);
                var fa2 = fc.Attribute("Alpha") is { } faa ? byte.Parse(faa.Value, CultureInfo.InvariantCulture) : (byte)255;
                FillWithSampler(contours, evenOdd, world, pageBox, width, height, sx, sy, dst, (Point local, out double outR, out double outG, out double outB, out double outA) =>
                {
                    if (!shd.Sample(local, out var r, out var g, out var b, out var a)) { outR = outG = outB = outA = 0; return false; }
                    outR = r; outG = g; outB = b; outA = (a / 255.0) * (fa2 / 255.0) * (objAlpha / 255.0);
                    return true;
                });
            }
            else if (fc?.Element(OfdXml.Namespace + "RadialShd") is { })
            {
                var shd = ExtendedRadialShading.ParseColor(fc);
                var fa2 = fc.Attribute("Alpha") is { } faa ? byte.Parse(faa.Value, CultureInfo.InvariantCulture) : (byte)255;
                FillWithSampler(contours, evenOdd, world, pageBox, width, height, sx, sy, dst, (Point local, out double outR, out double outG, out double outB, out double outA) =>
                {
                    if (!shd.Sample(local, out var r, out var g, out var b, out var a)) { outR = outG = outB = outA = 0; return false; }
                    outR = r; outG = g; outB = b; outA = (a / 255.0) * (fa2 / 255.0) * (objAlpha / 255.0);
                    return true;
                });
            }
            else if (fc?.Element(OfdXml.Namespace + "Pattern") is { })
            {
                var pat = RichTilingPattern.ParseColor(fc);
                var (tile, tw, th) = RenderPatternTile(resources, pat);
                var patDet = pat.Transform.A * pat.Transform.D - pat.Transform.B * pat.Transform.C;
                var fa2 = fc.Attribute("Alpha") is { } faa ? byte.Parse(faa.Value, CultureInfo.InvariantCulture) : (byte)255;
                FillWithSampler(contours, evenOdd, world, pageBox, width, height, sx, sy, dst, (Point local, out double outR, out double outG, out double outB, out double outA) =>
                {
                    var lx = local.X - pat.Transform.E;
                    var ly = local.Y - pat.Transform.F;
                    var plx = (pat.Transform.D * lx - pat.Transform.C * ly) / patDet;
                    var ply = (-pat.Transform.B * lx + pat.Transform.A * ly) / patDet;
                    var u = plx - Math.Floor(plx / pat.XStep) * pat.XStep;
                    var v = ply - Math.Floor(ply / pat.YStep) * pat.YStep;
                    if (u < 0 || v < 0 || u >= pat.Width || v >= pat.Height) { outR = outG = outB = outA = 0; return false; }
                    var px = Math.Clamp((int)(u / pat.Width * tw), 0, tw - 1);
                    var py = Math.Clamp((int)(v / pat.Height * th), 0, th - 1);
                    var idx = (py * tw + px) * 4;
                    outR = tile[idx]; outG = tile[idx + 1]; outB = tile[idx + 2];
                    outA = (tile[idx + 3] / 255.0) * (fa2 / 255.0) * (objAlpha / 255.0);
                    return outA > 0;
                });
            }
            else
            {
                var rgba = ParseSolidColor(fc, new Rgba(0, 0, 0, 255));
                var alpha = (rgba.Alpha / 255.0) * (objAlpha / 255.0);
                FillSolid(contours, evenOdd, pageBox, width, height, sx, sy, rgba.Red, rgba.Green, rgba.Blue, alpha, dst);
            }
        }

        if (stroke)
        {
            var sc = el.Element(OfdXml.Namespace + "StrokeColor");
            var rgba = ParseSolidColor(sc, new Rgba(0, 0, 0, 255));
            var lw = el.Attribute("LineWidth") is { } lwa ? OfdXml.ParseNumber(lwa.Value) : 0.353;
            var alpha = (rgba.Alpha / 255.0) * (objAlpha / 255.0);
            StrokePolyline(contours, lw, pageBox, width, height, sx, sy, rgba.Red, rgba.Green, rgba.Blue, alpha, dst);
        }
    }

    private static (double[] Tile, int W, int H) RenderPatternTile(ResourceCatalog resources, RichTilingPattern pat)
    {
        var scale = Math.Min(MaxPatternTilePx / Math.Max(pat.Width, pat.Height), 20.0);
        var tw = Math.Clamp((int)Math.Ceiling(pat.Width * scale), 4, MaxPatternTilePx);
        var th = Math.Clamp((int)Math.Ceiling(pat.Height * scale), 4, MaxPatternTilePx);
        var tile = new double[tw * th * 4];
        var cellBox = new Box(0, 0, pat.Width, pat.Height);
        var sx = tw / pat.Width;
        var sy = th / pat.Height;

        foreach (var item in pat.Items)
        {
            if (item is RichPatternPathItem pi)
            {
                var world = new AffineMatrix(1, 0, 0, 1, pi.Boundary.X, pi.Boundary.Y);
                var contours = FlattenPath(PathGeometry.ToCubics(pi.Data), world);
                if (pi.FillColor is { } fc)
                    FillSolid(contours, pi.EvenOdd, cellBox, tw, th, sx, sy, fc.Red, fc.Green, fc.Blue, fc.Alpha / 255.0, tile);
                if (pi.StrokeColor is { } sc)
                    StrokePolyline(contours, pi.LineWidth, cellBox, tw, th, sx, sy, sc.Red, sc.Green, sc.Blue, sc.Alpha / 255.0, tile);
            }
            else if (item is RichPatternImageItem ii)
            {
                var bytes = resources.ReadImageData(ii.ResourceId);
                var decoded = DecodeAnyImage(bytes);
                var x0 = Math.Clamp((int)Math.Floor(ii.Boundary.X * sx), 0, tw);
                var x1 = Math.Clamp((int)Math.Ceiling((ii.Boundary.X + ii.Boundary.Width) * sx), 0, tw);
                var y0 = Math.Clamp((int)Math.Floor(ii.Boundary.Y * sy), 0, th);
                var y1 = Math.Clamp((int)Math.Ceiling((ii.Boundary.Y + ii.Boundary.Height) * sy), 0, th);
                for (var py = y0; py < y1; py++)
                for (var px = x0; px < x1; px++)
                {
                    var u = (px + 0.5) / sx - ii.Boundary.X;
                    var v = (py + 0.5) / sy - ii.Boundary.Y;
                    if (u < 0 || v < 0 || u >= ii.Boundary.Width || v >= ii.Boundary.Height) continue;
                    var ix = Math.Clamp((int)(u / ii.Boundary.Width * decoded.Width), 0, decoded.Width - 1);
                    var iy = Math.Clamp((int)(v / ii.Boundary.Height * decoded.Height), 0, decoded.Height - 1);
                    var si = (iy * decoded.Width + ix) * 4;
                    var a = (decoded.Rgba[si + 3] / 255.0) * (ii.Alpha / 255.0);
                    BlendRgbaOver(tile, py * tw + px, decoded.Rgba[si], decoded.Rgba[si + 1], decoded.Rgba[si + 2], a);
                }
            }
        }
        return (tile, tw, th);
    }

    private static void RenderImageObject(ResourceCatalog resources, XElement el, Box pageBox, int width, int height, double sx, double sy, double[] dst)
    {
        var rid = OfdId.Parse(el.RequireAttribute("ResourceID"));
        var b = Box.Parse(el.RequireAttribute("Boundary"));
        var alpha = el.Attribute("Alpha") is { } aa ? byte.Parse(aa.Value, CultureInfo.InvariantCulture) : (byte)255;
        var decoded = DecodeAnyImage(resources.ReadImageData(rid));
        var x0 = Math.Clamp((int)Math.Floor((b.X - pageBox.X) * sx), 0, width);
        var x1 = Math.Clamp((int)Math.Ceiling((b.X + b.Width - pageBox.X) * sx), 0, width);
        var y0 = Math.Clamp((int)Math.Floor((b.Y - pageBox.Y) * sy), 0, height);
        var y1 = Math.Clamp((int)Math.Ceiling((b.Y + b.Height - pageBox.Y) * sy), 0, height);
        for (var py = y0; py < y1; py++)
        for (var px = x0; px < x1; px++)
        {
            var u = pageBox.X + (px + 0.5) / sx - b.X;
            var v = pageBox.Y + (py + 0.5) / sy - b.Y;
            if (u < 0 || v < 0 || u >= b.Width || v >= b.Height) continue;
            var ix = Math.Clamp((int)(u / b.Width * decoded.Width), 0, decoded.Width - 1);
            var iy = Math.Clamp((int)(v / b.Height * decoded.Height), 0, decoded.Height - 1);
            var si = (iy * decoded.Width + ix) * 4;
            BlendRgbaOver(dst, py * width + px, decoded.Rgba[si], decoded.Rgba[si + 1], decoded.Rgba[si + 2], (decoded.Rgba[si + 3] / 255.0) * (alpha / 255.0));
        }
    }

    private static PngImage DecodeAnyImage(byte[] bytes)
    {
        var actual = Ofdrw.Imaging.EncodedImageFormat.Detect(bytes);
        return actual switch
        {
            "JPEG" => FromDecoded(Ofdrw.Imaging.JpegDecoder.Decode(bytes)),
            "BMP" => FromDecoded(Ofdrw.Imaging.BmpDecoder.Decode(bytes)),
            "GIF" => FromDecoded(Ofdrw.Imaging.GifDecoder.Decode(bytes)),
            "TIFF" => FromDecoded(Ofdrw.Imaging.TiffDecoder.Decode(bytes)),
            "JP2" or "J2K" => FromDecoded(Ofdrw.Imaging.Jpeg2000Decoder.Decode(bytes)),
            "JB2" => FromDecoded(Ofdrw.Imaging.Jbig2Decoder.Decode(bytes)),
            _ => PngImage.Decode(bytes)
        };
        static PngImage FromDecoded(dynamic d) => new(d.Width, d.Height, d.Rgba);
    }

    private static List<(OfdMeshVertex A, OfdMeshVertex B, OfdMeshVertex C)> ExpandGouraudTriangles(OfdGouraudShading shd)
    {
        var tris = new List<(OfdMeshVertex, OfdMeshVertex, OfdMeshVertex)>();
        var verts = shd.Vertices;
        if (verts.Count < 3) return tris;
        if (verts.All(v => v.EdgeFlag is null))
        {
            for (var i = 0; i + 2 < verts.Count; i += 3)
            {
                if (tris.Count >= MaxTriangles) throw new InvalidDataException("Gouraud triangle limit exceeded.");
                tris.Add((verts[i], verts[i + 1], verts[i + 2]));
            }
            return tris;
        }
        OfdMeshVertex? v0 = null, v1 = null, v2 = null;
        for (var i = 0; i < verts.Count; i++)
        {
            var cur = verts[i];
            var flag = cur.EdgeFlag ?? 0;
            if (flag == 0)
            {
                if (i + 2 >= verts.Count) break;
                v0 = verts[i++]; v1 = verts[i++]; v2 = verts[i];
                tris.Add((v0, v1, v2));
            }
            else if (flag == 1 && v1 is not null && v2 is not null)
            {
                v0 = v1; v1 = v2; v2 = cur;
                tris.Add((v0, v1, v2));
            }
            else if (flag == 2 && v0 is not null && v2 is not null)
            {
                v1 = v2; v2 = cur;
                tris.Add((v0, v1, v2));
            }
            if (tris.Count > MaxTriangles) throw new InvalidDataException("Gouraud triangle limit exceeded.");
        }
        return tris;
    }

    private static List<(OfdMeshVertex A, OfdMeshVertex B, OfdMeshVertex C)> ExpandLaGouraudTriangles(OfdLaGouraudShading shd)
    {
        var cols = shd.VerticesPerRow;
        if (cols < 2 || shd.Vertices.Count < cols * 2) throw new InvalidDataException("Invalid LaGouraud lattice dimensions.");
        var rows = shd.Vertices.Count / cols;
        if ((rows - 1) * (cols - 1) * 2 > MaxTriangles) throw new InvalidDataException("LaGouraud triangle limit exceeded.");
        var tris = new List<(OfdMeshVertex, OfdMeshVertex, OfdMeshVertex)>((rows - 1) * (cols - 1) * 2);
        for (var r = 0; r < rows - 1; r++)
        for (var c = 0; c < cols - 1; c++)
        {
            var p00 = shd.Vertices[r * cols + c];
            var p10 = shd.Vertices[r * cols + c + 1];
            var p01 = shd.Vertices[(r + 1) * cols + c];
            var p11 = shd.Vertices[(r + 1) * cols + c + 1];
            tris.Add((p00, p10, p11));
            tris.Add((p00, p11, p01));
        }
        return tris;
    }

    private static void RasterizeTriangles(
        List<(OfdMeshVertex A, OfdMeshVertex B, OfdMeshVertex C)> tris,
        List<List<Point>> clipContours,
        bool evenOdd,
        AffineMatrix world,
        Box pageBox,
        int width,
        int height,
        double sx,
        double sy,
        double alpha,
        double[] dst)
    {
        foreach (var (a, b, c) in tris)
        {
            var pa = world.Transform(new Point(a.X, a.Y));
            var pb = world.Transform(new Point(b.X, b.Y));
            var pc = world.Transform(new Point(c.X, c.Y));
            var minX = Math.Clamp((int)Math.Floor((Math.Min(pa.X, Math.Min(pb.X, pc.X)) - pageBox.X) * sx), 0, width - 1);
            var maxX = Math.Clamp((int)Math.Ceiling((Math.Max(pa.X, Math.Max(pb.X, pc.X)) - pageBox.X) * sx), 0, width - 1);
            var minY = Math.Clamp((int)Math.Floor((Math.Min(pa.Y, Math.Min(pb.Y, pc.Y)) - pageBox.Y) * sy), 0, height - 1);
            var maxY = Math.Clamp((int)Math.Ceiling((Math.Max(pa.Y, Math.Max(pb.Y, pc.Y)) - pageBox.Y) * sy), 0, height - 1);
            var denom = (pb.Y - pc.Y) * (pa.X - pc.X) + (pc.X - pb.X) * (pa.Y - pc.Y);
            if (Math.Abs(denom) < 1e-12) continue;

            for (var py = minY; py <= maxY; py++)
            for (var px = minX; px <= maxX; px++)
            {
                var wp = new Point(pageBox.X + (px + 0.5) / sx, pageBox.Y + (py + 0.5) / sy);
                var w0 = ((pb.Y - pc.Y) * (wp.X - pc.X) + (pc.X - pb.X) * (wp.Y - pc.Y)) / denom;
                var w1 = ((pc.Y - pa.Y) * (wp.X - pc.X) + (pa.X - pc.X) * (wp.Y - pc.Y)) / denom;
                var w2 = 1.0 - w0 - w1;
                if (w0 < -1e-4 || w1 < -1e-4 || w2 < -1e-4) continue;
                if (!PointInContours(wp, clipContours, evenOdd)) continue;
                var r = w0 * a.Color.Red + w1 * b.Color.Red + w2 * c.Color.Red;
                var g = w0 * a.Color.Green + w1 * b.Color.Green + w2 * c.Color.Green;
                var bl = w0 * a.Color.Blue + w1 * b.Color.Blue + w2 * c.Color.Blue;
                BlendRgbaOver(dst, py * width + px, r, g, bl, alpha);
            }
        }
    }

    private delegate bool RgbaSampler(Point local, out double r, out double g, out double b, out double a);

    private static void FillWithSampler(List<List<Point>> contours, bool evenOdd, AffineMatrix world, Box pageBox, int width, int height, double sx, double sy, double[] dst, RgbaSampler sampler)
    {
        var det = world.A * world.D - world.B * world.C;
        if (Math.Abs(det) < 1e-12) return;
        var all = contours.SelectMany(c => c).ToArray();
        var minX = Math.Clamp((int)Math.Floor((all.Min(p => p.X) - pageBox.X) * sx), 0, width - 1);
        var maxX = Math.Clamp((int)Math.Ceiling((all.Max(p => p.X) - pageBox.X) * sx), 0, width - 1);
        var minY = Math.Clamp((int)Math.Floor((all.Min(p => p.Y) - pageBox.Y) * sy), 0, height - 1);
        var maxY = Math.Clamp((int)Math.Ceiling((all.Max(p => p.Y) - pageBox.Y) * sy), 0, height - 1);
        for (var py = minY; py <= maxY; py++)
        for (var px = minX; px <= maxX; px++)
        {
            var wp = new Point(pageBox.X + (px + 0.5) / sx, pageBox.Y + (py + 0.5) / sy);
            if (!PointInContours(wp, contours, evenOdd)) continue;
            var dx = wp.X - world.E; var dy = wp.Y - world.F;
            var local = new Point((world.D * dx - world.C * dy) / det, (-world.B * dx + world.A * dy) / det);
            if (sampler(local, out var r, out var g, out var b, out var a) && a > 0)
                BlendRgbaOver(dst, py * width + px, r, g, b, a);
        }
    }

    private static void FillSolid(List<List<Point>> contours, bool evenOdd, Box pageBox, int width, int height, double sx, double sy, double r, double g, double b, double a, double[] dst)
    {
        if (a <= 0) return;
        var all = contours.SelectMany(c => c).ToArray();
        if (all.Length == 0) return;
        var minX = Math.Clamp((int)Math.Floor((all.Min(p => p.X) - pageBox.X) * sx), 0, width - 1);
        var maxX = Math.Clamp((int)Math.Ceiling((all.Max(p => p.X) - pageBox.X) * sx), 0, width - 1);
        var minY = Math.Clamp((int)Math.Floor((all.Min(p => p.Y) - pageBox.Y) * sy), 0, height - 1);
        var maxY = Math.Clamp((int)Math.Ceiling((all.Max(p => p.Y) - pageBox.Y) * sy), 0, height - 1);
        for (var py = minY; py <= maxY; py++)
        for (var px = minX; px <= maxX; px++)
        {
            var wp = new Point(pageBox.X + (px + 0.5) / sx, pageBox.Y + (py + 0.5) / sy);
            if (PointInContours(wp, contours, evenOdd))
                BlendRgbaOver(dst, py * width + px, r, g, b, a);
        }
    }

    private static void StrokePolyline(List<List<Point>> contours, double lineWidthMm, Box pageBox, int width, int height, double sx, double sy, double r, double g, double b, double a, double[] dst)
    {
        var half = Math.Max(0.15, lineWidthMm / 2.0);
        foreach (var c in contours)
        {
            for (var i = 0; i + 1 < c.Count; i++)
            {
                var p0 = c[i]; var p1 = c[i + 1];
                var minX = Math.Clamp((int)Math.Floor((Math.Min(p0.X, p1.X) - half - pageBox.X) * sx), 0, width - 1);
                var maxX = Math.Clamp((int)Math.Ceiling((Math.Max(p0.X, p1.X) + half - pageBox.X) * sx), 0, width - 1);
                var minY = Math.Clamp((int)Math.Floor((Math.Min(p0.Y, p1.Y) - half - pageBox.Y) * sy), 0, height - 1);
                var maxY = Math.Clamp((int)Math.Ceiling((Math.Max(p0.Y, p1.Y) + half - pageBox.Y) * sy), 0, height - 1);
                var dx = p1.X - p0.X; var dy = p1.Y - p0.Y; var len2 = dx * dx + dy * dy;
                for (var py = minY; py <= maxY; py++)
                for (var px = minX; px <= maxX; px++)
                {
                    var wx = pageBox.X + (px + 0.5) / sx;
                    var wy = pageBox.Y + (py + 0.5) / sy;
                    var t = len2 < 1e-12 ? 0 : Math.Clamp(((wx - p0.X) * dx + (wy - p0.Y) * dy) / len2, 0, 1);
                    var ex = wx - (p0.X + t * dx); var ey = wy - (p0.Y + t * dy);
                    if (ex * ex + ey * ey <= half * half)
                        BlendRgbaOver(dst, py * width + px, r, g, b, a);
                }
            }
        }
    }

    private static void CompositeGroupOver(double[] dst, double[] srcOffscreen, int pixelCount, double groupAlpha)
    {
        for (var i = 0; i < pixelCount; i++)
        {
            var si = i * 4;
            var sa = (srcOffscreen[si + 3] / 255.0) * groupAlpha;
            if (sa <= 0) continue;
            BlendRgbaOver(dst, i, srcOffscreen[si], srcOffscreen[si + 1], srcOffscreen[si + 2], sa);
        }
    }

    private static void BlendRgbaOver(double[] buf, int pixelIdx, double sr, double sg, double sb, double sa)
    {
        if (sa <= 0) return;
        sa = Math.Clamp(sa, 0, 1);
        var i = pixelIdx * 4;
        var da = buf[i + 3] / 255.0;
        var outA = sa + da * (1.0 - sa);
        if (outA <= 1e-9) { buf[i] = buf[i + 1] = buf[i + 2] = buf[i + 3] = 0; return; }
        buf[i] = (sr * sa + buf[i] * da * (1.0 - sa)) / outA;
        buf[i + 1] = (sg * sa + buf[i + 1] * da * (1.0 - sa)) / outA;
        buf[i + 2] = (sb * sa + buf[i + 2] * da * (1.0 - sa)) / outA;
        buf[i + 3] = outA * 255.0;
    }

    private static List<List<Point>> FlattenPath(PathData path, AffineMatrix world)
    {
        var contours = new List<List<Point>>();
        List<Point>? cur = null;
        var last = new Point(0, 0);
        foreach (var cmd in path.Commands)
        {
            switch (cmd.Operator)
            {
                case "M":
                case "S":
                    cur = [world.Transform(new Point(cmd.Operands[0], cmd.Operands[1]))];
                    last = new Point(cmd.Operands[0], cmd.Operands[1]);
                    contours.Add(cur);
                    break;
                case "L":
                    if (cur is null) { cur = []; contours.Add(cur); }
                    last = new Point(cmd.Operands[0], cmd.Operands[1]);
                    cur.Add(world.Transform(last));
                    break;
                case "B":
                    if (cur is null) { cur = []; contours.Add(cur); }
                    var p0 = last;
                    var p1 = new Point(cmd.Operands[0], cmd.Operands[1]);
                    var p2 = new Point(cmd.Operands[2], cmd.Operands[3]);
                    var p3 = new Point(cmd.Operands[4], cmd.Operands[5]);
                    for (var step = 1; step <= 12; step++)
                    {
                        var t = step / 12.0; var mt = 1.0 - t;
                        var x = mt * mt * mt * p0.X + 3 * mt * mt * t * p1.X + 3 * mt * t * t * p2.X + t * t * t * p3.X;
                        var y = mt * mt * mt * p0.Y + 3 * mt * mt * t * p1.Y + 3 * mt * t * t * p2.Y + t * t * t * p3.Y;
                        cur.Add(world.Transform(new Point(x, y)));
                    }
                    last = p3;
                    break;
                case "C":
                    if (cur is { Count: > 1 } && cur[^1] != cur[0]) cur.Add(cur[0]);
                    break;
            }
        }
        return contours;
    }

    private static bool PointInContours(Point p, List<List<Point>> contours, bool evenOdd)
    {
        var winding = 0;
        foreach (var c in contours)
        {
            for (var i = 0; i < c.Count; i++)
            {
                var a = c[i];
                var b = c[(i + 1) % c.Count];
                var cross = (b.X - a.X) * (p.Y - a.Y) - (p.X - a.X) * (b.Y - a.Y);
                if (a.Y <= p.Y && b.Y > p.Y && cross > 0) winding++;
                else if (a.Y > p.Y && b.Y <= p.Y && cross < 0) winding--;
            }
        }
        return evenOdd ? (winding & 1) != 0 : winding != 0;
    }

    private static Rgba ParseSolidColor(XElement? el, Rgba fallback)
    {
        if (el?.Attribute("Value") is not { } va) return fallback;
        var parts = va.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) return fallback;
        var alpha = el.Attribute("Alpha") is { } aa ? byte.Parse(aa.Value, CultureInfo.InvariantCulture) : (byte)255;
        return new Rgba(
            byte.Parse(parts[0], CultureInfo.InvariantCulture),
            byte.Parse(parts[1], CultureInfo.InvariantCulture),
            byte.Parse(parts[2], CultureInfo.InvariantCulture),
            alpha);
    }
}
