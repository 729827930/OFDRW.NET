using System.Text;
using System.Xml.Linq;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class M06AdvancedGraphicsTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("M06: Group opacity composites overlapping PageBlock and CompositeObject children offscreen without bleed-through", GroupOpacityDistinction),
        ("M06: Extended per-stop alpha axial and non-concentric focal radial gradients rasterize and export SVG/PDF", ExtendedGradientsPerStopAlphaAndFocal),
        ("M06: Gouraud and LaGouraud triangle mesh shadings rasterize with barycentric interpolation and export PDF Type 4/5", GouraudAndLaGouraudMeshShading),
        ("M06: Rich multi-object and image tiling Pattern rasterizes and exports SVG <pattern>", RichMultiObjectAndImagePattern),
        ("M06: Ink, PolyLine, and Polygon annotations round-trip XML and export interactive PDF /Annots", ExtendedAnnotationsAndInteractivePdf)
    ];

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected '{expected}'; actual '{actual}'"); }

    static OfdPackageBuilder BasePackage(XElement layerContent, IEnumerable<(string Path, byte[] Bytes)>? extraParts = null, XElement? documentRes = null, XElement? pageAnnots = null)
    {
        var docRoot = OfdXml.Element("Document",
            OfdXml.Element("CommonData",
                OfdXml.Element("MaxUnitID", 100),
                OfdXml.Element("PageArea", OfdXml.Element("PhysicalBox", "0 0 100 100")),
                documentRes != null ? OfdXml.Element("DocumentRes", "DocumentRes.xml") : null),
            OfdXml.Element("Pages", OfdXml.Element("Page", new XAttribute("ID", 1), new XAttribute("BaseLoc", "Pages/Page_0/Content.xml"))),
            pageAnnots != null ? OfdXml.Element("Annotations", "Annotations.xml") : null);

        var pageRoot = OfdXml.Element("Page",
            OfdXml.Element("Content", OfdXml.Element("Layer", new XAttribute("ID", 2), layerContent)));

        var pkg = new OfdPackageBuilder()
            .AddXml("OFD.xml", OfdXml.Document(OfdXml.Element("OFD", new XAttribute("Version", "1.1"), new XAttribute("DocType", "OFD"),
                OfdXml.Element("DocBody",
                    OfdXml.Element("DocInfo", OfdXml.Element("DocID", Guid.NewGuid().ToString("N"))),
                    OfdXml.Element("DocRoot", "Doc_0/Document.xml")))))
            .AddXml("Doc_0/Document.xml", OfdXml.Document(docRoot))
            .AddXml("Doc_0/Pages/Page_0/Content.xml", OfdXml.Document(pageRoot));

        if (documentRes != null) pkg.AddXml("Doc_0/DocumentRes.xml", OfdXml.Document(documentRes));
        if (pageAnnots != null)
        {
            pkg.AddXml("Doc_0/Annotations.xml", OfdXml.Document(OfdXml.Element("Annotations",
                OfdXml.Element("Page", new XAttribute("PageID", 1), OfdXml.Element("FileLoc", "Pages/Page_0/Annot_0.xml")))));
            pkg.AddXml("Doc_0/Pages/Page_0/Annot_0.xml", OfdXml.Document(pageAnnots));
        }
        if (extraParts != null)
            foreach (var (p, b) in extraParts) pkg.AddPart(p, b);
        return pkg;
    }

    static OfdReader Open(OfdPackageBuilder pkg)
    {
        var ms = new MemoryStream();
        pkg.Write(ms);
        ms.Position = 0;
        return OfdReader.Open(ms);
    }

    static void GroupOpacityDistinction()
    {
        // Two overlapping OPAQUE squares (red bottom, blue top) inside a PageBlock with Alpha=128 over white.
        // True group opacity yields 50% blue + 50% white = (128, 128, 255) — ZERO red bleed-through!
        var redRect = OfdXml.Element("PathObject",
            new XAttribute("ID", 10), new XAttribute("Boundary", "10 10 60 60"),
            new XAttribute("Fill", "true"), new XAttribute("Stroke", "false"),
            OfdXml.Element("FillColor", new XAttribute("Value", "255 0 0")),
            OfdXml.Element("AbbreviatedData", "M 0 0 L 60 0 L 60 60 L 0 60 C"));
        var blueRect = OfdXml.Element("PathObject",
            new XAttribute("ID", 11), new XAttribute("Boundary", "25 25 45 45"),
            new XAttribute("Fill", "true"), new XAttribute("Stroke", "false"),
            OfdXml.Element("FillColor", new XAttribute("Value", "0 0 255")),
            OfdXml.Element("AbbreviatedData", "M 0 0 L 45 0 L 45 45 L 0 45 C"));
        var group = OfdXml.Element("PageBlock", new XAttribute("ID", 5), new XAttribute("Alpha", 128), redRect, blueRect);

        using var reader = Open(BasePackage(group));
        var rgb = PageRasterizer.RenderWithOptions(reader, 1, 100, 100, new PageRasterOptions { EnableAdvancedGraphics = true });

        // Inside overlap (50, 50): should be ~ (127, 127, 255), NOT containing extra red bleed!
        var oi = (50 * 100 + 50) * 3;
        int rr = rgb[oi], gg = rgb[oi + 1], bb = rgb[oi + 2];
        Yes(Math.Abs(rr - 127) <= 3 && Math.Abs(gg - 127) <= 3 && bb >= 253,
            $"Expected true group opacity overlap ~(127,127,255), got ({rr},{gg},{bb})");

        // Outside overlap (red only at 15, 15): should be ~ (255, 127, 127)
        var ri = (15 * 100 + 15) * 3;
        Yes(rgb[ri] >= 253 && Math.Abs(rgb[ri + 1] - 127) <= 3 && Math.Abs(rgb[ri + 2] - 127) <= 3,
            $"Expected red-only ~(255,127,127), got ({rgb[ri]},{rgb[ri + 1]},{rgb[ri + 2]})");

        // SVG group opacity export
        var svg = SvgAdvancedGraphicsExporter.BuildPageSvg(reader, 1);
        Yes(svg.Contains("<g opacity=", StringComparison.Ordinal), "Expected SVG <g opacity=...>.");

        // CompositeObject group opacity
        var compDef = OfdXml.Element("CompositeGraphicUnit",
            new XAttribute("ID", 50), new XAttribute("Width", 50), new XAttribute("Height", 50),
            OfdXml.Element("Content",
                OfdXml.Element("PathObject", new XAttribute("ID", 51), new XAttribute("Boundary", "0 0 50 50"), new XAttribute("Fill", "true"), new XAttribute("Stroke", "false"),
                    OfdXml.Element("FillColor", new XAttribute("Value", "255 0 0")), OfdXml.Element("AbbreviatedData", "M 0 0 L 50 0 L 50 50 L 0 50 C")),
                OfdXml.Element("PathObject", new XAttribute("ID", 52), new XAttribute("Boundary", "10 10 30 30"), new XAttribute("Fill", "true"), new XAttribute("Stroke", "false"),
                    OfdXml.Element("FillColor", new XAttribute("Value", "0 255 0")), OfdXml.Element("AbbreviatedData", "M 0 0 L 30 0 L 30 30 L 0 30 C"))));
        var res = OfdXml.Element("Res", OfdXml.Element("CompositeGraphicUnits", compDef));
        var compInst = OfdXml.Element("CompositeObject", new XAttribute("ID", 60), new XAttribute("Boundary", "20 20 50 50"), new XAttribute("ResourceID", 50), new XAttribute("Alpha", 128));
        using var compReader = Open(BasePackage(compInst, documentRes: res));
        var crgb = PageRasterizer.RenderWithOptions(compReader, 1, 100, 100, new PageRasterOptions { EnableAdvancedGraphics = true });
        var ci = (45 * 100 + 45) * 3;
        Yes(Math.Abs(crgb[ci] - 127) <= 3 && crgb[ci + 1] >= 253 && Math.Abs(crgb[ci + 2] - 127) <= 3,
            $"Expected CompositeObject group opacity overlap ~(127,255,127), got ({crgb[ci]},{crgb[ci + 1]},{crgb[ci + 2]})");
    }

    static void ExtendedGradientsPerStopAlphaAndFocal()
    {
        var axial = new ExtendedAxialShading(new Point(0, 0), new Point(80, 0),
            [new(0, new Rgba(255, 0, 0, 255)), new(1, new Rgba(0, 0, 255, 0))], extend: 3);
        var radial = new ExtendedRadialShading(new Point(20, 20), 2, new Point(50, 50), 40,
            [new(0, new Rgba(255, 255, 0, 255)), new(1, new Rgba(0, 128, 255, 128))], extend: 3);

        var p1 = OfdXml.Element("PathObject", new XAttribute("ID", 10), new XAttribute("Boundary", "0 0 80 40"),
            new XAttribute("Fill", "true"), new XAttribute("Stroke", "false"),
            OfdXml.Element("FillColor", axial.ToXml()),
            OfdXml.Element("AbbreviatedData", "M 0 0 L 80 0 L 80 40 L 0 40 C"));
        var p2 = OfdXml.Element("PathObject", new XAttribute("ID", 11), new XAttribute("Boundary", "0 45 80 50"),
            new XAttribute("Fill", "true"), new XAttribute("Stroke", "false"),
            OfdXml.Element("FillColor", radial.ToXml()),
            OfdXml.Element("AbbreviatedData", "M 0 0 L 80 0 L 80 50 L 0 50 C"));

        var layer = OfdXml.Element("PageBlock", new XAttribute("ID", 5), p1, p2);
        using var reader = Open(BasePackage(layer));
        var rgb = PageRasterizer.RenderWithOptions(reader, 1, 100, 100, new PageRasterOptions { EnableAdvancedGraphics = true });

        // Axial start (2, 20) is opaque red; axial end (78, 20) is almost transparent (nearly white background)
        var s0 = (20 * 100 + 2) * 3;
        var s1 = (20 * 100 + 78) * 3;
        Yes(rgb[s0] > 240 && rgb[s0 + 1] < 20, $"Expected red at axial start, got ({rgb[s0]},{rgb[s0 + 1]},{rgb[s0 + 2]})");
        Yes(rgb[s1] > 220 && rgb[s1 + 1] > 220 && rgb[s1 + 2] > 230, $"Expected faded white at alpha-0 axial end, got ({rgb[s1]},{rgb[s1 + 1]},{rgb[s1 + 2]})");

        var svg = SvgAdvancedGraphicsExporter.BuildPageSvg(reader, 1);
        Yes(svg.Contains("stop-opacity=", StringComparison.Ordinal) && svg.Contains("fx=\"20\"", StringComparison.Ordinal),
            "Expected SVG stop-opacity and non-concentric focal fx.");
    }

    static void GouraudAndLaGouraudMeshShading()
    {
        var gouraud = new OfdGouraudShading([
            new OfdMeshVertex(0, 0, new RgbColor(255, 0, 0), EdgeFlag: 0),
            new OfdMeshVertex(80, 0, new RgbColor(0, 255, 0), EdgeFlag: 0),
            new OfdMeshVertex(40, 80, new RgbColor(0, 0, 255), EdgeFlag: 0)
        ]);
        var la = new OfdLaGouraudShading(2, [
            new OfdMeshVertex(0, 0, new RgbColor(255, 0, 0)),
            new OfdMeshVertex(40, 0, new RgbColor(0, 255, 0)),
            new OfdMeshVertex(0, 40, new RgbColor(0, 0, 255)),
            new OfdMeshVertex(40, 40, new RgbColor(255, 255, 0))
        ]);

        var gObj = OfdXml.Element("PathObject", new XAttribute("ID", 10), new XAttribute("Boundary", "10 10 80 80"),
            new XAttribute("Fill", "true"), new XAttribute("Stroke", "false"),
            OfdXml.Element("FillColor", gouraud.ToXml()),
            OfdXml.Element("AbbreviatedData", "M 0 0 L 80 0 L 80 80 L 0 80 C"));
        using var r1 = Open(BasePackage(gObj));
        var rgb = PageRasterizer.RenderWithOptions(r1, 1, 100, 100, new PageRasterOptions { EnableAdvancedGraphics = true });
        // Centroid of triangle (10,10)-(90,10)-(50,90) is (50, 37) -> ~ (85, 85, 85)
        var ci = (37 * 100 + 50) * 3;
        Yes(Math.Abs(rgb[ci] - rgb[ci + 1]) < 30 && rgb[ci] > 40 && rgb[ci] < 140,
            $"Expected Gouraud interpolated gray near centroid, got ({rgb[ci]},{rgb[ci + 1]},{rgb[ci + 2]})");

        var pdfG = Encoding.Latin1.GetString(PdfExporter.BuildWithOptions(r1, new PdfExportOptions { EnableAdvancedGraphics = true }));
        Yes(pdfG.Contains("/ShadingType 4", StringComparison.Ordinal), "Expected PDF /ShadingType 4 for GouraudShd.");

        var lObj = OfdXml.Element("PathObject", new XAttribute("ID", 11), new XAttribute("Boundary", "10 10 40 40"),
            new XAttribute("Fill", "true"), new XAttribute("Stroke", "false"),
            OfdXml.Element("FillColor", la.ToXml()),
            OfdXml.Element("AbbreviatedData", "M 0 0 L 40 0 L 40 40 L 0 40 C"));
        using var r2 = Open(BasePackage(lObj));
        var pdfL = Encoding.Latin1.GetString(PdfExporter.BuildWithOptions(r2, new PdfExportOptions { EnableAdvancedGraphics = true }));
        Yes(pdfL.Contains("/ShadingType 5", StringComparison.Ordinal), "Expected PDF /ShadingType 5 for LaGouraudShd.");
    }

    static void RichMultiObjectAndImagePattern()
    {
        var imgBytes = PngEncoder.EncodeRgba(2, 2, [
            0, 200, 0, 255,   0, 200, 0, 255,
            0, 200, 0, 255,   0, 200, 0, 255
        ]);
        var res = OfdXml.Element("Res", new XAttribute("BaseLoc", "Res"),
            OfdXml.Element("MultiMedias",
                OfdXml.Element("MultiMedia", new XAttribute("ID", 40), new XAttribute("Type", "Image"), new XAttribute("Format", "PNG"),
                    OfdXml.Element("MediaFile", "dot.png"))));

        var pat = new RichTilingPattern(10, 10, [
            new RichPatternPathItem(new OfdId(41), new Box(0, 0, 5, 5), PathData.Parse("M 0 0 L 5 0 L 5 5 L 0 5 C"), FillColor: new Rgba(220, 40, 40, 255)),
            new RichPatternImageItem(new OfdId(42), new Box(5, 5, 5, 5), new OfdId(40))
        ]);
        var pObj = OfdXml.Element("PathObject", new XAttribute("ID", 10), new XAttribute("Boundary", "0 0 60 60"),
            new XAttribute("Fill", "true"), new XAttribute("Stroke", "false"),
            OfdXml.Element("FillColor", pat.ToXml()),
            OfdXml.Element("AbbreviatedData", "M 0 0 L 60 0 L 60 60 L 0 60 C"));

        using var reader = Open(BasePackage(pObj, [("Doc_0/Res/dot.png", imgBytes)], documentRes: res));
        var rgb = PageRasterizer.RenderWithOptions(reader, 1, 100, 100, new PageRasterOptions { EnableAdvancedGraphics = true });
        // Red quadrant at (2, 2)mm and green image quadrant at (7, 7)mm (1px = 1mm)
        var rIdx = (2 * 100 + 2) * 3;
        var gIdx = (7 * 100 + 7) * 3;
        Yes(rgb[rIdx] > 200 && rgb[rIdx + 1] < 60, $"Expected red path tile, got ({rgb[rIdx]},{rgb[rIdx + 1]},{rgb[rIdx + 2]})");
        Yes(rgb[gIdx + 1] > 180 && rgb[gIdx] < 40, $"Expected green image tile, got ({rgb[gIdx]},{rgb[gIdx + 1]},{rgb[gIdx + 2]})");

        var svg = SvgAdvancedGraphicsExporter.BuildPageSvg(reader, 1);
        Yes(svg.Contains("<pattern", StringComparison.Ordinal) && svg.Contains("<image", StringComparison.Ordinal),
            "Expected SVG <pattern> containing <image>.");
    }

    static void ExtendedAnnotationsAndInteractivePdf()
    {
        var inkEl = OfdExtendedAnnotations.BuildInk(new OfdId(70), new OfdId(71),
            new OfdInkAnnotation([[new(10, 10), new(30, 20), new(50, 15)]], new RgbColor(200, 0, 0), LineWidth: 1.0, Remark: "Doctor ink"));
        var plEl = OfdExtendedAnnotations.BuildPolyline(new OfdId(72), new OfdId(73),
            new OfdPolylineAnnotation([new(10, 40), new(40, 50), new(70, 35)], new RgbColor(0, 120, 220), LineWidth: 0.8, Remark: "Polyline note"));
        var pgEl = OfdExtendedAnnotations.BuildPolygon(new OfdId(74), new OfdId(75),
            new OfdPolygonAnnotation([new(15, 65), new(55, 65), new(35, 90)], new RgbColor(0, 150, 60), new RgbColor(200, 255, 210), LineWidth: 0.6, Remark: "Highlight region"));

        var pageAnnots = OfdXml.Element("PageAnnot", inkEl, plEl, pgEl);
        var parsed = OfdExtendedAnnotations.ParsePageAnnotations(OfdXml.Document(pageAnnots));
        Eq(3, parsed.Count);
        Eq("Ink", parsed[0].Subtype);
        Eq(3, parsed[0].Ink!.Strokes[0].Count);
        Eq("PolyLine", parsed[1].Subtype);
        Eq("Polygon", parsed[2].Subtype);

        using var reader = Open(BasePackage(
            OfdXml.Element("PathObject", new XAttribute("ID", 10), new XAttribute("Boundary", "0 0 10 10"),
                new XAttribute("Fill", "true"), new XAttribute("Stroke", "false"),
                OfdXml.Element("FillColor", new XAttribute("Value", "255 255 255")),
                OfdXml.Element("AbbreviatedData", "M 0 0 L 10 0 L 10 10 L 0 10 C")),
            pageAnnots: pageAnnots));

        var pdfBytes = PdfExporter.BuildWithOptions(reader, new PdfExportOptions { ExportInteractiveAnnotations = true });
        var pdfText = Encoding.Latin1.GetString(pdfBytes);
        Yes(pdfText.Contains("/Subtype /Ink", StringComparison.Ordinal) && pdfText.Contains("/InkList", StringComparison.Ordinal), "Missing interactive /Ink annotation.");
        Yes(pdfText.Contains("/Subtype /PolyLine", StringComparison.Ordinal) && pdfText.Contains("/Vertices", StringComparison.Ordinal), "Missing interactive /PolyLine annotation.");
        Yes(pdfText.Contains("/Subtype /Polygon", StringComparison.Ordinal), "Missing interactive /Polygon annotation.");
    }
}
