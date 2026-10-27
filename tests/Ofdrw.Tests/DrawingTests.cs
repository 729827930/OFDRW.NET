using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class DrawingTests
{
    public static readonly (string Name, Action Run)[] Cases =
    [
        ("basic colors resolve hex channels palette precedence gray and explicit CMYK approximation", Colors),
        ("color ranges palette indexes ICC and gradients fail explicitly when converted", ColorErrors),
        ("style cascade honors local zero object parameter layer fallback and defaults", StyleCascade),
        ("document default color space and Profile attribute paths are respected", DefaultColorSpace),
        ("clip Areas union while Clip groups intersect", ClipGroups),
        ("clip transforms apply Area CTM and opt-in external CTM", ClipTransforms),
        ("unsupported clip Text curves Boundary and foreign nodes remain explicit", ClipUnsupported),
        ("polygon winding handles even-odd holes and singular transforms", PolygonCoverage),
        ("real polygon preview applies palette alpha and clip to RGB pixels", PreviewPixels),
        ("preview refuses text strokes curves gradients and oversized work", PreviewFailures),
        ("style snapshots preserve typed colors and unported gradient XML", StyleSnapshots),
        ("writer validates explicit color-space references and channel counts", WriterColorValidation)
    ];
    private static PathData Rectangle(double x, double y, double width, double height) => PathData.Parse($"M {x} {y} L {x+width} {y} L {x+width} {y+height} L {x} {y+height} C");
    private static XDocument Xml(string body, string root = "Page") => OfdXml.Parse($"<{root} xmlns='http://www.ofdspec.org/2016'>{body}</{root}>");
    private static OfdReader Open(OfdPackageBuilder builder) { using var stream = new MemoryStream(); builder.Write(stream); stream.Position = 0; return OfdReader.Open(stream); }
    private static OfdPackageBuilder Package(string page, string res = "", OfdId? defaultCS = null) => new OfdPackageBuilder()
        .AddXml("OFD.xml", new OfdRoot([new(new DocumentInfo("draw-test"), "D.xml")]).ToXml())
        .AddXml("D.xml", new OfdDocument(99, new Box(0, 0, 4, 4), [new(new OfdId(1), "P.xml")], res.Length == 0 ? [] : ["R.xml"], defaultColorSpace: defaultCS).ToXml())
        .AddXml("P.xml", Xml(page)).AddXml("R.xml", OfdXml.Parse("<Res xmlns='http://www.ofdspec.org/2016' BaseLoc='.'>"+res+"</Res>"));
    private static void Colors()
    {
        var color = OfdColor.Parse(OfdXml.Element("FillColor", new XAttribute("Value", "#ff 128 0"), new XAttribute("Index", 999), new XAttribute("Alpha", 64)));
        Equal(new Rgba(255, 128, 0, 64), color.Resolve(new()));
        Equal(new Rgba(255, 255, 255), new OfdColor([1]).Resolve(new(DeviceColorSpace.GRAY, 1)));
        Equal(new Rgba(128, 128, 128), new OfdColor([32768]).Resolve(new(DeviceColorSpace.GRAY, 16)));
        Equal(new Rgba(1, 2, 3), new OfdColor(index: 0).Resolve(new(palette: [new[] { 1, 2, 3 }])));
        Equal(new Rgba(0, 255, 255), new OfdColor([255, 0, 0, 0]).Resolve(new(DeviceColorSpace.CMYK), true));
        Equal(8, ColorSpaceDefinition.Parse(OfdXml.Element("ColorSpace", new XAttribute("Type", "RGB"))).BitsPerComponent);
    }
    private static void ColorErrors()
    {
        Throws<InvalidDataException>(() => new OfdColor([256, 0, 0]).Resolve(new()));
        Throws<InvalidDataException>(() => new OfdColor(index: 1).Resolve(new(palette: [new[] { 0, 0, 0 }])));
        Throws<NotSupportedException>(() => new OfdColor([0, 0, 0]).Resolve(new(profile: "p.icc")));
        Throws<NotSupportedException>(() => new OfdColor([0, 0, 0, 0]).Resolve(new(DeviceColorSpace.CMYK)));
        Throws<NotSupportedException>(() => OfdColor.Parse(OfdXml.Element("FillColor", OfdXml.Element("AxialShd"))).Resolve(new()));
        Throws<ArgumentOutOfRangeException>(() => new ColorSpaceDefinition(bitsPerComponent: 3));
    }
    private static void StyleCascade()
    {
        var res = "<DrawParams><DrawParam ID='7' LineWidth='4' Cap='Round'><StrokeColor Value='1 2 3'/></DrawParam><DrawParam ID='8'><FillColor Value='4 5 6'/></DrawParam></DrawParams>";
        using var reader = Open(Package("<Content><Layer ID='2' DrawParam='7'><PathObject ID='3' Boundary='0 0 4 4' DrawParam='8' LineWidth='0'><AbbreviatedData>M 0 0 L 4 0 L 4 4 C</AbbreviatedData></PathObject></Layer></Content>", res));
        var source = reader.GetDrawingSequence(1).Single(); var item = source.Layer.Objects.Single(); var style = source.ResolveStyle(item);
        Equal(0d, style.LineWidth); Equal("Round", style.Cap); Equal(new Rgba(4, 5, 6), style.Fill); Equal(new Rgba(1, 2, 3), style.Stroke);
        var raw = item.ToXml(); raw.Attribute("LineWidth")!.Remove();
        var modified = OfdPage.Parse(Xml("<Content><Layer ID='2'>" + raw + "</Layer></Content>")).Objects.Single();
        Equal(4d, source.Resources.ResolveStyle(modified, source.Layer).LineWidth);
        var bare = OfdPage.Parse(Xml("<Content><Layer ID='2'><PathObject ID='3' Boundary='0 0 1 1'><AbbreviatedData>M 0 0 L 1 0 L 1 1 C</AbbreviatedData></PathObject></Layer></Content>")).Objects.Single();
        Equal(0.353, source.Resources.ResolveStyle(bare).LineWidth); Equal((byte)0, source.Resources.ResolveStyle(bare).Fill.Alpha);
    }
    private static void DefaultColorSpace()
    {
        var res = "<ColorSpaces><ColorSpace ID='7' Type='GRAY'/><ColorSpace ID='8' Type='RGB' Profile='profiles/p.icc'/></ColorSpaces>";
        using var reader = Open(Package("<Content><Layer ID='2'><PathObject ID='3' Boundary='0 0 4 4'><FillColor Value='128'/><AbbreviatedData>M 0 0 L 4 0 L 4 4 C</AbbreviatedData></PathObject></Layer></Content>", res, new OfdId(7)));
        var source = reader.GetDrawingSequence(1).Single(); Equal(new Rgba(128, 128, 128), source.ResolveStyle(source.Layer.Objects.Single()).Fill);
        Equal("profiles/p.icc", source.Resources.Get(new OfdId(8)).DataPath);
        Throws<NotSupportedException>(() => new OfdColor([0, 0, 0]).Resolve(source.Resources.GetColorSpace(new OfdId(8))));
    }
    private static XElement Area(double x, double y, double width, double height) => ClipSet.Polygon(Rectangle(x, y, width, height)).ToXml().Element(OfdXml.Namespace + "Clip")!.Element(OfdXml.Namespace + "Area")!;
    private static void ClipGroups()
    {
        var xml = OfdXml.Element("Clips", OfdXml.Element("Clip", Area(0, 0, 2, 2), Area(3, 0, 2, 2)), OfdXml.Element("Clip", Area(1, -1, 3, 4)));
        var clip = new ClipSet(xml).Compile(new Box(0, 0, 10, 10));
        Equal(false, clip.Contains(new(0.5, 1))); Equal(true, clip.Contains(new(1.5, 1))); Equal(false, clip.Contains(new(2.5, 1))); Equal(true, clip.Contains(new(3.5, 1))); Equal(false, clip.Contains(new(4.5, 1)));
    }
    private static void ClipTransforms()
    {
        var matrix = new AffineMatrix(2, 0, 0, 2, 0, 0);
        var first = ClipSet.Polygon(Rectangle(0, 0, 2, 2)).Compile(new Box(10, 20, 10, 10), matrix);
        var second = ClipSet.Polygon(Rectangle(0, 0, 2, 2), transformWithObject: true).Compile(new Box(10, 20, 10, 10), matrix);
        Equal(false, first.Contains(new(13, 21))); Equal(true, second.Contains(new(13, 21)));
        var shifted = ClipSet.Polygon(Rectangle(0, 0, 2, 2), new(1, 0, 0, 1, 5, 0)).Compile(new Box(0, 0, 10, 10));
        Equal(true, shifted.Contains(new(6, 1))); Equal(false, shifted.Contains(new(1, 1)));
    }
    private static void ClipUnsupported()
    {
        foreach (var inner in new[] { "<Clip><Area><Text/></Area></Clip>", "<Clip><Area><Path Fill='true' Stroke='false' Boundary='0 0 1 1'><AbbreviatedData>M 0 0 L 3 0 L 3 3 C</AbbreviatedData></Path></Area></Clip>", "<foreign:Clip xmlns:foreign='urn:other'/>" })
        {
            var clips = new ClipSet(Xml(inner, "Clips").Root!); Equal(inner.Contains("foreign", StringComparison.Ordinal), clips.ToXml().Elements().Any(e => e.Name.NamespaceName == "urn:other"));
            Throws<NotSupportedException>(() => clips.Compile(Box.A4));
        }
        Throws<NotSupportedException>(() => ClipSet.Polygon(PathData.Parse("M 0 0 Q 1 2 3 4 C")).Compile(Box.A4));
        var nested = ClipSet.Polygon(Rectangle(0, 0, 4, 4)).ToXml(); nested.Descendants(OfdXml.Namespace + "Path").Single().Add(OfdXml.Element("Clips"));
        Throws<NotSupportedException>(() => new ClipSet(nested).Compile(Box.A4));
        var invalidRule = ClipSet.Polygon(Rectangle(0, 0, 4, 4)).ToXml(); invalidRule.Descendants(OfdXml.Namespace + "Path").Single().SetAttributeValue("Rule", "Unknown");
        Throws<InvalidDataException>(() => new ClipSet(invalidRule).Compile(Box.A4));
    }
    private static void PolygonCoverage()
    {
        var path = PathData.Parse(Rectangle(0, 0, 10, 10) + " " + Rectangle(2, 2, 6, 6));
        Equal(true, PolygonRegion.Create(path, AffineMatrix.Identity).Contains(new(5, 5)));
        Equal(false, PolygonRegion.Create(path, AffineMatrix.Identity, true).Contains(new(5, 5)));
        Equal(false, PolygonRegion.Create(Rectangle(0, 0, 10, 10), default).Contains(new(0, 0)));
    }
    public static FixedDocumentBuilder PreviewDocument()
    {
        var document = new FixedDocumentBuilder(new DocumentInfo("polygon-test"), new Box(0, 0, 4, 4));
        var cs = document.AddColorSpace(new ColorSpaceDefinition(palette: [new[] { 255, 0, 0 }]));
        document.AddPage().AddPath(Rectangle(0, 0, 4, 4), new Box(0, 0, 4, 4), stroke: false, fill: true,
            style: new(Alpha: 128, Clips: ClipSet.Polygon(Rectangle(0, 0, 2, 4)), FillColor: new(index: 0, colorSpace: cs)));
        return document;
    }
    private static void PreviewPixels()
    {
        using var reader = Open(PreviewDocument().BuildPackage()); var pixels = PolygonRasterizer.Render(reader, 1, 4, 4);
        for (var y = 0; y < 4; y++) for (var x = 0; x < 4; x++)
            Sequence(x < 2 ? new byte[] { 255, 127, 127 } : [255, 255, 255], pixels.Skip((y * 4 + x) * 3).Take(3));
        var folder = ThirdTests.AssetDirectory; Directory.CreateDirectory(folder);
        PreviewDocument().Write(Path.Combine(folder, "polygons.ofd"), overwrite: true);
        File.WriteAllBytes(Path.Combine(folder, "polygons.png"), PngEncoder.EncodeRgb(4, 4, pixels));
    }
    private static void PreviewFailures()
    {
        var writer = new FixedDocumentBuilder(); var font = writer.AddFont("Sans"); writer.AddPage().AddText("x", Box.A4, font, 3);
        using var reader = Open(writer.BuildPackage()); Throws<NotSupportedException>(() => PolygonRasterizer.Render(reader, 1, 4, 4));
        var stroke = new FixedDocumentBuilder(); stroke.AddPage().AddPath(Rectangle(0, 0, 1, 1), Box.A4, fill: true); using var stroked = Open(stroke.BuildPackage()); Throws<NotSupportedException>(() => PolygonRasterizer.Render(stroked, 1, 4, 4));
        Throws<ArgumentOutOfRangeException>(() => PolygonRasterizer.Render(reader, 1, 2000, 2000));
        var work = new FixedDocumentBuilder(); var commands = new List<PathCommand> { new("M", 0, 0) }; for (var i = 0; i < 100; i++) commands.Add(new("L", i, i % 10)); commands.Add(new("C")); work.AddPage().AddPath(new(commands), Box.A4, stroke: false, fill: true, fillColor: new(0, 0, 0));
        using var heavy = Open(work.BuildPackage()); Throws<InvalidDataException>(() => PolygonRasterizer.Render(heavy, 1, 1024, 1024));
    }
    private static void StyleSnapshots()
    {
        var xml = Xml("<Content><Layer ID='2'><TextObject ID='3' Font='4' Size='3' Boundary='0 0 4 4'><FillColor Value='1 2 3'/><StrokeColor><AxialShd/></StrokeColor><TextCode>x</TextCode></TextObject></Layer></Content>");
        var text = OfdPage.Parse(xml).TextObjects.Single(); Equal(1, text.Style!.FillColor!.Values![0]); Equal(false, text.Style.StrokeColor!.IsBasic);
        Equal(true, text.Style.StrokeColor.ToXml("StrokeColor").Element(OfdXml.Namespace + "AxialShd") is not null);
    }
    private static void WriterColorValidation()
    {
        var writer = new FixedDocumentBuilder(); var page = writer.AddPage();
        Throws<ArgumentException>(() => page.AddPath(Rectangle(0, 0, 1, 1), Box.A4, style: new(FillColor: new([0, 0, 0], colorSpace: new OfdId(99)))));
        Throws<InvalidDataException>(() => page.AddPath(Rectangle(0, 0, 1, 1), Box.A4, style: new(FillColor: new([256, 0, 0]))));
    }
    private static void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, actual {actual}."); }
    private static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual) { if (!expected.SequenceEqual(actual)) throw new Exception("Sequences differ."); }
    private static void Throws<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}."); }
}
