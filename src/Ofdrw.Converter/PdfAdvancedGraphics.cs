using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

/// <summary>
/// Opt-in PDF 1.7 advanced graphics helpers:
/// <list type="bullet">
/// <item>PDF ShadingType 4 (<c>GouraudShd</c>) and ShadingType 5 (<c>LaGouraudShd</c>) mesh streams</item>
/// <item>PDF Type 3 non-concentric focal radial shading with Extend</item>
/// <item>PDF interactive <c>/Annots</c> dictionaries (<c>/Ink</c>, <c>/PolyLine</c>, <c>/Polygon</c>)</item>
/// </list>
/// </summary>
internal static class PdfAdvancedGraphics
{
    private const double PointsPerMm = 72d / 25.4;

    internal static int EmitGouraudType4(PdfFile file, OfdGouraudShading shd)
    {
        if (shd.Vertices.Count < 3) throw new InvalidDataException("GouraudShd requires >= 3 vertices.");
        var minX = shd.Vertices.Min(v => v.X);
        var maxX = shd.Vertices.Max(v => v.X);
        var minY = shd.Vertices.Min(v => v.Y);
        var maxY = shd.Vertices.Max(v => v.Y);
        if (Math.Abs(maxX - minX) < 1e-6) maxX = minX + 1;
        if (Math.Abs(maxY - minY) < 1e-6) maxY = minY + 1;

        using var ms = new MemoryStream();
        Span<byte> buf = stackalloc byte[8];
        for (var i = 0; i < shd.Vertices.Count; i++)
        {
            var v = shd.Vertices[i];
            var flag = v.EdgeFlag ?? (byte)(i % 3 == 0 ? 0 : 0);
            buf[0] = (byte)Math.Clamp(flag, 0, 2);
            var qx = (ushort)Math.Clamp(Math.Round((v.X - minX) / (maxX - minX) * 65535.0), 0, 65535);
            var qy = (ushort)Math.Clamp(Math.Round((v.Y - minY) / (maxY - minY) * 65535.0), 0, 65535);
            BinaryPrimitives.WriteUInt16BigEndian(buf.Slice(1, 2), qx);
            BinaryPrimitives.WriteUInt16BigEndian(buf.Slice(3, 2), qy);
            buf[5] = v.Color.Red;
            buf[6] = v.Color.Green;
            buf[7] = v.Color.Blue;
            ms.Write(buf);
        }
        var decode = $"[{N(minX)} {N(maxX)} {N(minY)} {N(maxY)} 0 1 0 1 0 1]";
        var dict = $"/ShadingType 4 /ColorSpace /DeviceRGB /BitsPerCoordinate 16 /BitsPerComponent 8 /BitsPerFlag 8 /Decode {decode}";
        return file.Stream(dict, ms.ToArray());
    }

    internal static int EmitLaGouraudType5(PdfFile file, OfdLaGouraudShading shd)
    {
        if (shd.VerticesPerRow < 2 || shd.Vertices.Count < shd.VerticesPerRow * 2)
            throw new InvalidDataException("LaGouraudShd requires >= 2 rows and >= 2 vertices per row.");
        var minX = shd.Vertices.Min(v => v.X);
        var maxX = shd.Vertices.Max(v => v.X);
        var minY = shd.Vertices.Min(v => v.Y);
        var maxY = shd.Vertices.Max(v => v.Y);
        if (Math.Abs(maxX - minX) < 1e-6) maxX = minX + 1;
        if (Math.Abs(maxY - minY) < 1e-6) maxY = minY + 1;

        using var ms = new MemoryStream();
        Span<byte> buf = stackalloc byte[7];
        foreach (var v in shd.Vertices)
        {
            var qx = (ushort)Math.Clamp(Math.Round((v.X - minX) / (maxX - minX) * 65535.0), 0, 65535);
            var qy = (ushort)Math.Clamp(Math.Round((v.Y - minY) / (maxY - minY) * 65535.0), 0, 65535);
            BinaryPrimitives.WriteUInt16BigEndian(buf.Slice(0, 2), qx);
            BinaryPrimitives.WriteUInt16BigEndian(buf.Slice(2, 2), qy);
            buf[4] = v.Color.Red;
            buf[5] = v.Color.Green;
            buf[6] = v.Color.Blue;
            ms.Write(buf);
        }
        var decode = $"[{N(minX)} {N(maxX)} {N(minY)} {N(maxY)} 0 1 0 1 0 1]";
        var dict = $"/ShadingType 5 /ColorSpace /DeviceRGB /BitsPerCoordinate 16 /BitsPerComponent 8 /VerticesPerRow {shd.VerticesPerRow} /Decode {decode}";
        return file.Stream(dict, ms.ToArray());
    }

    internal static int EmitExtendedRadialType3(PdfFile file, ExtendedRadialShading shd)
    {
        var fnId = EmitStopsFunction(file, shd.Stops);
        var ext0 = (shd.Extend & 1) != 0 ? "true" : "false";
        var ext1 = (shd.Extend & 2) != 0 ? "true" : "false";
        return file.Add($"<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [{N(shd.StartPoint.X)} {N(shd.StartPoint.Y)} {N(shd.StartRadius)} {N(shd.EndPoint.X)} {N(shd.EndPoint.Y)} {N(shd.EndRadius)}] /Function {fnId} 0 R /Extend [{ext0} {ext1}] >>");
    }

    private static int EmitStopsFunction(PdfFile file, IReadOnlyList<ExtendedGradientStop> stops)
    {
        if (stops.Count == 2)
        {
            var c0 = stops[0].Color;
            var c1 = stops[1].Color;
            return file.Add($"<< /FunctionType 2 /Domain [0 1] /N 1 /C0 [{N(c0.Red / 255d)} {N(c0.Green / 255d)} {N(c0.Blue / 255d)}] /C1 [{N(c1.Red / 255d)} {N(c1.Green / 255d)} {N(c1.Blue / 255d)}] >>");
        }
        var fnIds = new List<int>();
        var bounds = new List<string>();
        var encodes = new List<string>();
        for (var i = 0; i < stops.Count - 1; i++)
        {
            var c0 = stops[i].Color;
            var c1 = stops[i + 1].Color;
            fnIds.Add(file.Add($"<< /FunctionType 2 /Domain [0 1] /N 1 /C0 [{N(c0.Red / 255d)} {N(c0.Green / 255d)} {N(c0.Blue / 255d)}] /C1 [{N(c1.Red / 255d)} {N(c1.Green / 255d)} {N(c1.Blue / 255d)}] >>"));
            encodes.Add("0 1");
            if (i > 0) bounds.Add(N(stops[i].Position));
        }
        return file.Add($"<< /FunctionType 3 /Domain [0 1] /Functions [{string.Join(' ', fnIds.Select(id => $"{id} 0 R"))}] /Bounds [{string.Join(' ', bounds)}] /Encode [{string.Join(' ', encodes)}] >>");
    }

    internal static List<int> BuildInteractiveAnnotations(PdfFile file, OfdReader reader, int docIndex, int pageNumber, Box pageBox)
    {
        var ids = new List<int>();
        var docRoot = reader.ReadXmlPart(reader.GetDocumentPath(docIndex)).Root!;
        var annotsEl = docRoot.Element(OfdXml.Namespace + "Annotations");
        if (annotsEl is null) return ids;
        var docPath = reader.GetDocumentPath(docIndex);
        var annotsPath = PackagePath.Resolve(PackagePath.Directory(docPath), annotsEl.Value);
        if (!reader.Parts.Contains(annotsPath, StringComparer.Ordinal)) return ids;
        var pageId = reader.GetDocument(docIndex).Pages[pageNumber - 1].Id;
        var annotListRoot = reader.ReadXmlPart(annotsPath).Root!;
        foreach (var pageEntry in annotListRoot.Elements(OfdXml.Namespace + "Page"))
        {
            if (pageEntry.Attribute("PageID")?.Value != pageId.ToString()) continue;
            var fileLoc = pageEntry.Element(OfdXml.Namespace + "FileLoc")?.Value;
            if (string.IsNullOrWhiteSpace(fileLoc)) continue;
            var pageAnnotPath = PackagePath.Resolve(PackagePath.Directory(annotsPath), fileLoc);
            if (!reader.Parts.Contains(pageAnnotPath, StringComparer.Ordinal)) continue;
            var pageAnnotDoc = reader.ReadXmlPart(pageAnnotPath);
            var parsed = OfdExtendedAnnotations.ParsePageAnnotations(pageAnnotDoc);
            foreach (var item in parsed)
            {
                var rect = ToPdfRect(item.Boundary, pageBox);
                var contents = item.Remark is null ? "" : $" /Contents {PdfFile.Unicode(item.Remark)}";
                var title = string.IsNullOrEmpty(item.Creator) ? "" : $" /T {PdfFile.Unicode(item.Creator)}";
                if (item.Ink is { } ink)
                {
                    var inkLists = string.Join(' ', ink.Strokes.Select(st =>
                        "[" + string.Join(' ', st.Select(p => $"{N((p.X - pageBox.X) * PointsPerMm)} {N((pageBox.Y + pageBox.Height - p.Y) * PointsPerMm)}")) + "]"));
                    var c = $"[{N(ink.Color.Red / 255d)} {N(ink.Color.Green / 255d)} {N(ink.Color.Blue / 255d)}]";
                    ids.Add(file.Add($"<< /Type /Annot /Subtype /Ink /Rect {rect} /C {c} /BS << /W {N(ink.LineWidth * PointsPerMm)} >> /InkList [{inkLists}]{contents}{title} >>"));
                }
                else if (item.Polyline is { } pl)
                {
                    var verts = string.Join(' ', pl.Vertices.Select(p => $"{N((p.X - pageBox.X) * PointsPerMm)} {N((pageBox.Y + pageBox.Height - p.Y) * PointsPerMm)}"));
                    var c = $"[{N(pl.StrokeColor.Red / 255d)} {N(pl.StrokeColor.Green / 255d)} {N(pl.StrokeColor.Blue / 255d)}]";
                    ids.Add(file.Add($"<< /Type /Annot /Subtype /PolyLine /Rect {rect} /C {c} /BS << /W {N(pl.LineWidth * PointsPerMm)} >> /Vertices [{verts}]{contents}{title} >>"));
                }
                else if (item.Polygon is { } pg)
                {
                    var verts = string.Join(' ', pg.Vertices.Select(p => $"{N((p.X - pageBox.X) * PointsPerMm)} {N((pageBox.Y + pageBox.Height - p.Y) * PointsPerMm)}"));
                    var c = $"[{N(pg.StrokeColor.Red / 255d)} {N(pg.StrokeColor.Green / 255d)} {N(pg.StrokeColor.Blue / 255d)}]";
                    var ic = pg.FillColor is { } fc ? $" /IC [{N(fc.Red / 255d)} {N(fc.Green / 255d)} {N(fc.Blue / 255d)}]" : "";
                    ids.Add(file.Add($"<< /Type /Annot /Subtype /Polygon /Rect {rect} /C {c}{ic} /BS << /W {N(pg.LineWidth * PointsPerMm)} >> /Vertices [{verts}]{contents}{title} >>"));
                }
            }
        }
        return ids;
    }

    internal static string MergeAnnotEntry(string existingEntry, List<int> extraIds)
    {
        if (extraIds.Count == 0) return existingEntry;
        var extraRefs = string.Join(' ', extraIds.Select(id => $"{id} 0 R"));
        if (string.IsNullOrEmpty(existingEntry)) return $" /Annots [{extraRefs}]";
        var close = existingEntry.LastIndexOf(']');
        if (close < 0) return existingEntry;
        return existingEntry.Insert(close, " " + extraRefs);
    }

    internal static void ExportPageAdvancedShadings(PdfFile file, OfdReader reader, int docIndex, int pageNumber, StringBuilder output, Dictionary<object, (string Name, int Id)> shadings)
    {
        var pageXml = reader.ReadXmlPart(reader.GetPagePath(pageNumber, docIndex)).Root!;
        var content = pageXml.Element(OfdXml.Namespace + "Content");
        if (content is null) return;
        foreach (var pathEl in content.Descendants(OfdXml.Namespace + "PathObject"))
        {
            var fc = pathEl.Element(OfdXml.Namespace + "FillColor");
            if (fc is null) continue;
            if (fc.Element(OfdXml.Namespace + "GouraudShd") is { } gEl)
            {
                var shd = OfdGouraudShading.Parse(gEl);
                var shId = EmitGouraudType4(file, shd);
                var shName = "ShG" + (shadings.Count + 1);
                shadings[new object()] = (shName, shId);
                var b = Box.Parse(pathEl.RequireAttribute("Boundary"));
                output.AppendLine($"q 1 0 0 1 {N(b.X)} {N(b.Y)} cm /{shName} sh Q");
            }
            else if (fc.Element(OfdXml.Namespace + "LaGouraudShd") is { } lgEl)
            {
                var shd = OfdLaGouraudShading.Parse(lgEl);
                var shId = EmitLaGouraudType5(file, shd);
                var shName = "ShLG" + (shadings.Count + 1);
                shadings[new object()] = (shName, shId);
                var b = Box.Parse(pathEl.RequireAttribute("Boundary"));
                output.AppendLine($"q 1 0 0 1 {N(b.X)} {N(b.Y)} cm /{shName} sh Q");
            }
            else if (fc.Element(OfdXml.Namespace + "RadialShd") is { })
            {
                var shd = ExtendedRadialShading.ParseColor(fc);
                var shId = EmitExtendedRadialType3(file, shd);
                var shName = "ShR" + (shadings.Count + 1);
                shadings[new object()] = (shName, shId);
                var b = Box.Parse(pathEl.RequireAttribute("Boundary"));
                output.AppendLine($"q 1 0 0 1 {N(b.X)} {N(b.Y)} cm /{shName} sh Q");
            }
        }
    }

    private static string ToPdfRect(Box b, Box pageBox)
        => $"[{N((b.X - pageBox.X) * PointsPerMm)} {N((pageBox.Y + pageBox.Height - (b.Y + b.Height)) * PointsPerMm)} {N((b.X + b.Width - pageBox.X) * PointsPerMm)} {N((pageBox.Y + pageBox.Height - b.Y) * PointsPerMm)}]";

    private static string N(double v) => PdfFile.Number(v);
}
