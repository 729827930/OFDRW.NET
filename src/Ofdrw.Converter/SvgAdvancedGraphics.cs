using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

/// <summary>
/// Opt-in SVG 1.1 advanced graphics exporter supporting group opacity (<c>&lt;g opacity&gt;</c>),
/// per-stop alpha gradients with non-concentric focal radial circles (<c>fx/fy</c>), and
/// multi-object / image-bearing tiling <c>&lt;pattern&gt;</c> elements.
/// </summary>
public static class SvgAdvancedGraphicsExporter
{
    public static string BuildPageSvg(OfdReader reader, int pageNumber = 1, int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var pagePath = reader.GetPagePath(pageNumber, documentIndex);
        var pageXml = reader.ReadXmlPart(pagePath).Root!;
        var doc = reader.GetDocument(documentIndex);
        var physText = pageXml.Element(OfdXml.Namespace + "Area")?.Element(OfdXml.Namespace + "PhysicalBox")?.Value;
        var box = physText != null ? Box.Parse(physText) : doc.DefaultArea?.PhysicalBox ?? new Box(0, 0, 210, 297);
        var content = pageXml.Element(OfdXml.Namespace + "Content");
        var resources = reader.GetResources(documentIndex);

        var defs = new StringBuilder();
        var body = new StringBuilder();
        var defSeq = 0;

        if (content != null)
        {
            foreach (var layer in content.Elements(OfdXml.Namespace + "Layer"))
                EmitContainer(resources, layer, defs, body, ref defSeq);
        }

        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"{F(box.Width)}mm\" height=\"{F(box.Height)}mm\" viewBox=\"{F(box.X)} {F(box.Y)} {F(box.Width)} {F(box.Height)}\">");
        if (defs.Length > 0) sb.Append("<defs>").Append(defs).Append("</defs>");
        sb.Append(body);
        sb.Append("</svg>");
        return sb.ToString();
    }

    private static void EmitContainer(ResourceCatalog resources, XElement container, StringBuilder defs, StringBuilder body, ref int defSeq)
    {
        foreach (var el in container.Elements())
        {
            var local = el.Name.LocalName;
            if (local == "PageBlock")
            {
                var alpha = el.Attribute("Alpha") is { } aa ? byte.Parse(aa.Value, CultureInfo.InvariantCulture) : (byte)255;
                if (alpha == 0) continue;
                body.Append(alpha < 255 ? $"<g opacity=\"{F(alpha / 255.0)}\">" : "<g>");
                EmitContainer(resources, el, defs, body, ref defSeq);
                body.Append("</g>");
            }
            else if (local == "PathObject")
            {
                var b = Box.Parse(el.RequireAttribute("Boundary"));
                var d = ToSvgPath(PathData.Parse(el.RequiredText("AbbreviatedData")));
                var fillAttr = "none";
                var fc = el.Element(OfdXml.Namespace + "FillColor");
                if ((string?)el.Attribute("Fill") == "true" && fc != null)
                {
                    if (fc.Element(OfdXml.Namespace + "AxialShd") != null)
                    {
                        var shd = ExtendedAxialShading.ParseColor(fc);
                        var id = $"ax{++defSeq}";
                        defs.Append($"<linearGradient id=\"{id}\" gradientUnits=\"userSpaceOnUse\" x1=\"{F(shd.Start.X)}\" y1=\"{F(shd.Start.Y)}\" x2=\"{F(shd.End.X)}\" y2=\"{F(shd.End.Y)}\">");
                        foreach (var s in shd.Stops)
                            defs.Append($"<stop offset=\"{F(s.Position)}\" stop-color=\"rgb({s.Color.Red},{s.Color.Green},{s.Color.Blue})\" stop-opacity=\"{F(s.Color.Alpha / 255.0)}\"/>");
                        defs.Append("</linearGradient>");
                        fillAttr = $"url(#{id})";
                    }
                    else if (fc.Element(OfdXml.Namespace + "RadialShd") != null)
                    {
                        var shd = ExtendedRadialShading.ParseColor(fc);
                        var id = $"rad{++defSeq}";
                        defs.Append($"<radialGradient id=\"{id}\" gradientUnits=\"userSpaceOnUse\" cx=\"{F(shd.EndPoint.X)}\" cy=\"{F(shd.EndPoint.Y)}\" r=\"{F(shd.EndRadius)}\" fx=\"{F(shd.StartPoint.X)}\" fy=\"{F(shd.StartPoint.Y)}\">");
                        foreach (var s in shd.Stops)
                            defs.Append($"<stop offset=\"{F(s.Position)}\" stop-color=\"rgb({s.Color.Red},{s.Color.Green},{s.Color.Blue})\" stop-opacity=\"{F(s.Color.Alpha / 255.0)}\"/>");
                        defs.Append("</radialGradient>");
                        fillAttr = $"url(#{id})";
                    }
                    else if (fc.Element(OfdXml.Namespace + "Pattern") != null)
                    {
                        var pat = RichTilingPattern.ParseColor(fc);
                        var id = $"pat{++defSeq}";
                        defs.Append($"<pattern id=\"{id}\" patternUnits=\"userSpaceOnUse\" width=\"{F(pat.XStep)}\" height=\"{F(pat.YStep)}\">");
                        foreach (var item in pat.Items)
                        {
                            if (item is RichPatternPathItem pi)
                            {
                                var fcol = pi.FillColor is { } pf ? $"rgb({pf.Red},{pf.Green},{pf.Blue})" : "none";
                                var fop = pi.FillColor is { Alpha: < 255 } pfa ? $" fill-opacity=\"{F(pfa.Alpha / 255.0)}\"" : "";
                                defs.Append($"<path d=\"{ToSvgPath(pi.Data)}\" transform=\"translate({F(pi.Boundary.X)},{F(pi.Boundary.Y)})\" fill=\"{fcol}\"{fop}/>");
                            }
                            else if (item is RichPatternImageItem ii)
                            {
                                var imgBytes = resources.ReadImageData(ii.ResourceId);
                                var b64 = Convert.ToBase64String(imgBytes);
                                var mime = Ofdrw.Imaging.EncodedImageFormat.Detect(imgBytes) == "JPEG" ? "image/jpeg" : "image/png";
                                defs.Append($"<image x=\"{F(ii.Boundary.X)}\" y=\"{F(ii.Boundary.Y)}\" width=\"{F(ii.Boundary.Width)}\" height=\"{F(ii.Boundary.Height)}\" href=\"data:{mime};base64,{b64}\"/>");
                            }
                        }
                        defs.Append("</pattern>");
                        fillAttr = $"url(#{id})";
                    }
                    else if (fc.Attribute("Value") is { } v)
                    {
                        var parts = v.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                        fillAttr = $"rgb({parts[0]},{parts[1]},{parts[2]})";
                    }
                }
                body.Append($"<path d=\"{d}\" transform=\"translate({F(b.X)},{F(b.Y)})\" fill=\"{fillAttr}\" stroke=\"none\"/>");
            }
        }
    }

    private static string ToSvgPath(PathData data)
    {
        var sb = new StringBuilder();
        foreach (var c in data.Commands)
        {
            if (c.Operator == "C") sb.Append("Z ");
            else sb.Append(c.Operator is "S" ? "M" : c.Operator).Append(' ').Append(string.Join(' ', c.Operands.Select(F))).Append(' ');
        }
        return sb.ToString().Trim();
    }

    private static string F(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
}
