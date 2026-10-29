using System.Xml;
using Ofdrw.Core;
using Ofdrw.Reader;

namespace Ofdrw.Graphics;

/// <summary>Bounded, non-antialiased RGB preview of pages containing only filled straight polygons.
/// Unsupported text, images, strokes, curves and complex clips throw before any output is produced.</summary>
public static class PolygonRasterizer
{
    private sealed record Fill(PolygonRegion Polygon, PolygonClip? Clip, Box Boundary, Rgba Color);
    public static byte[] Render(OfdReader reader, int pageNumber, int width, int height, int documentIndex = 0)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(width), "Preview is limited to 1M pixels.");
        _=reader.GetPageLinks(pageNumber,documentIndex);
        var box = reader.GetPageBox(pageNumber, documentIndex);
        if(reader.Root.Documents[documentIndex].Signatures!=null)throw new NotSupportedException("Polygon preview of signed OFD requires signature appearance handling.");
        var host = reader.GetPage(pageNumber, documentIndex);
        foreach (var path in host.Templates.Select(t => reader.GetTemplatePath(t.Id, documentIndex)).Append(reader.GetPagePath(pageNumber, documentIndex)).Distinct())
        {
            var root=reader.ReadXmlPart(path).Root!;
            if(root.Attributes().Any(a=>!a.IsNamespaceDeclaration)||root.Elements().Any(e=>e.Name.Namespace!=OfdXml.Namespace||e.Name.LocalName is not("Area"or"Template"or"PageRes"or"Content")))throw new NotSupportedException("Polygon preview cannot interpret unknown Page properties.");
            if(root.Elements(OfdXml.Namespace+"Content").Take(2).Count()>1)throw new InvalidDataException("Duplicate page Content.");
            var content = root.Element(OfdXml.Namespace + "Content");
            if (content?.Elements().Any(e => e.Name != OfdXml.Namespace + "Layer") == true) throw new NotSupportedException("Polygon preview cannot interpret unknown page Content children.");
        }
        var fills = new List<Fill>(); long vertices = 0;
        foreach (var source in reader.GetDrawingSequence(pageNumber, documentIndex))
            foreach (var graphic in source.Layer.Objects)
            {
                if (graphic.Kind != "PathObject") throw new NotSupportedException($"Polygon preview does not render {graphic.Name}.");
                var style = source.ResolveStyle(graphic);
                if (!style.Visible) continue;
                var xml = graphic.ToXml();
                if (xml.Attribute("Stroke") is not { } stroke || XmlConvert.ToBoolean(stroke.Value)) throw new NotSupportedException("Polygon preview does not render strokes.");
                if (xml.Attribute("Fill") is not { } fill || !XmlConvert.ToBoolean(fill.Value)) continue;
                var boundary = graphic.Boundary ?? throw new InvalidDataException("Path has no Boundary.");
                var transform = (graphic.Style.Transform ?? AffineMatrix.Identity).Then(new AffineMatrix(1, 0, 0, 1, boundary.X, boundary.Y));
                var rule = (string?)xml.Attribute("Rule") ?? "NonZero";
                if (rule is not ("NonZero" or "Even-Odd")) throw new InvalidDataException("Unknown path fill rule.");
                var polygon = PolygonRegion.Create(graphic.Path!, transform, rule == "Even-Odd");
                var clip = graphic.Style.Clips?.Compile(boundary, graphic.Style.Transform);
                vertices += Math.Max(1, polygon.VertexCount) + (clip?.EvaluationCost ?? 0);
                if (vertices * width * height > 64 * 1024 * 1024L) throw new InvalidDataException("Polygon preview work limit exceeded.");
                var color = style.Fill with { Alpha = (byte)((style.Fill.Alpha * style.Alpha + 127) / 255) };
                fills.Add(new(polygon, clip, boundary, color));
            }
        var pixels = Enumerable.Repeat((byte)255, width * height * 3).ToArray();
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var point = new Point(box.X + (x + 0.5) * box.Width / width, box.Y + (y + 0.5) * box.Height / height);
                var offset = (y * width + x) * 3;
                foreach (var fill in fills)
                {
                    if (point.X < fill.Boundary.X || point.Y < fill.Boundary.Y || point.X > fill.Boundary.X + fill.Boundary.Width || point.Y > fill.Boundary.Y + fill.Boundary.Height ||
                        !fill.Polygon.Contains(point) || fill.Clip is not null && !fill.Clip.Contains(point)) continue;
                    var alpha = fill.Color.Alpha;
                    pixels[offset] = Blend(fill.Color.Red, pixels[offset], alpha);
                    pixels[offset + 1] = Blend(fill.Color.Green, pixels[offset + 1], alpha);
                    pixels[offset + 2] = Blend(fill.Color.Blue, pixels[offset + 2], alpha);
                }
            }
        return pixels;
    }
    private static byte Blend(byte foreground, byte background, byte alpha) => (byte)((foreground * alpha + background * (255 - alpha) + 127) / 255);
}
