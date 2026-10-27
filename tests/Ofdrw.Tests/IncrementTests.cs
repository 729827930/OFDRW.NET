using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class IncrementTests
{
    public static readonly (string Name, Action Run)[] Cases =
    [
        ("affine mapping and noncommuting composition match OFD coordinate semantics", MatrixSemantics),
        ("standard path commands validate counts flags finite values and retain precision", PathCommands),
        ("resource binaries resolve from descriptor location and BaseLoc", ResourceLocations),
        ("public document and page resource precedence stays scope specific", ResourceScopes),
        ("resource traversal URI DTD duplicate and missing descriptors fail", MaliciousResources),
        ("name-only fonts and missing or wrong resource kinds fail explicitly", ResourceErrors),
        ("DrawParam inheritance keeps child overrides and raw colors", DrawingParameterInheritance),
        ("DrawParam cycles missing parents and deep chains are bounded", DrawingParameterCycles),
        ("template area uses declaration order and first wins ties", TemplateAreaPrecedence),
        ("page area nodes override templates and support application content fallback", PageAreas),
        ("scene ordering keeps whole pages then layer order and nested mixed objects", DrawingOrder),
        ("template references in template pages are ineffective on read and refused on write", NestedTemplates),
        ("mixed writer retains text path image insertion order and reference integrity", MixedWriter),
        ("embedded RGB PNG dimensions chunks and scanlines are valid", PngStructure),
        ("image encoding and writer reject invalid dimensions references and style values", WriterBoundaries),
        ("page and resource snapshots resist caller mutation", ImmutableSnapshots),
        ("retained resource catalogs cannot read after reader disposal", CatalogLifetime),
        ("foreign namespaces cannot alias path objects or resource collections", NamespaceIsolation),
        ("writer registers inherited drawing parameters and supplies nonzero text advances", WriterParameters),
        ("page catalogs share immutable document descriptors without duplicating their XML", SharedResources)
    ];

    private static XDocument Xml(string inner, string root = "Page") => OfdXml.Parse($"<{root} xmlns='http://www.ofdspec.org/2016'>{inner}</{root}>");
    private static OfdReader Open(OfdPackageBuilder builder)
    {
        using var data = new MemoryStream(); builder.Write(data); data.Position = 0; return OfdReader.Open(data);
    }
    private static OfdPackageBuilder Package(string page, string[]? publicRes = null, string[]? documentRes = null,
        IEnumerable<TemplateDefinition>? templates = null, PageArea? area = null)
    {
        return new OfdPackageBuilder().AddXml("OFD.xml", new OfdRoot([new(new DocumentInfo("test"), "D/Document.xml")]).ToXml())
            .AddXml("D/Document.xml", new OfdDocument(1000, null, [new(new OfdId(1), "Pages/P/Content.xml")], publicRes, documentRes, templates, area).ToXml())
            .AddXml("D/Pages/P/Content.xml", Xml(page));
    }
    private static XDocument Res(string content, string baseLoc = ".") => OfdXml.Parse($"<Res xmlns='http://www.ofdspec.org/2016' BaseLoc='{baseLoc}'>{content}</Res>");
    private static string Font(uint id, string file, string name = "Test") => $"<Fonts><Font ID='{id}' FontName='{name}'><FontFile>{file}</FontFile></Font></Fonts>";

    private static void MatrixSemantics()
    {
        var matrix = AffineMatrix.Parse("2 3 4 5 6 7");
        Equal(new Point(20, 25), matrix.Transform(new Point(1, 3)));
        var scale = new AffineMatrix(2, 0, 0, 3, 0, 0);
        var translate = new AffineMatrix(1, 0, 0, 1, 5, 7);
        Equal(new Point(7, 10), scale.Then(translate).Transform(new Point(1, 1)));
        Equal(new Point(12, 24), translate.Then(scale).Transform(new Point(1, 1)));
        Equal(matrix, AffineMatrix.Parse(matrix.ToString()));
        Equal(new Point(1.5, 2), Point.Parse("1.5 2"));
        Equal("1.5 2", new Point(1.5, 2).ToString());
        Throws<FormatException>(() => AffineMatrix.Parse("1 2 3"));
        Throws<FormatException>(() => AffineMatrix.Parse("NaN 0 0 1 0 0"));
    }

    private static void PathCommands()
    {
        var text = "S 0 0 M 1 2 L 3 4 Q 1 2 3 4 B 1 2 3 4 5 6 A 5 6 30 1 0 7 8 C";
        Equal(text, PathData.Parse(text).ToString());
        foreach (var invalid in new[] { "L 1 2", "M 0 0 Q 1 2", "M 0 0 CM 1 2", "M 0 0 L NaN 1", "M 0 0 A 1 1 0 2 0 1 1" })
            Throws<FormatException>(() => PathData.Parse(invalid));
        var tiny = new PathData([new("M", 1e-20, 0), new("L", 1, 2)]);
        Equal(1e-20, PathData.Parse(tiny.ToString()).Commands[0].Operands[0]);
    }

    private static void ResourceLocations()
    {
        foreach (var (baseLoc, file, expected) in new[] { (".", "font.bin", "D/Refs/font.bin"), ("/", "font.bin", "font.bin"),
            ("../Data", "font.bin", "D/Data/font.bin"), ("/Root", "font.bin", "Root/font.bin"), ("ignored", "/absolute.bin", "absolute.bin") })
        {
            var builder = Package("", ["Refs/Resources.xml"]).AddXml("D/Refs/Resources.xml", Res(Font(7, file), baseLoc)).AddPart(expected, [1, 2, 3]);
            using var reader = Open(builder);
            var catalog = reader.GetResources();
            Equal(expected, catalog.Get(new OfdId(7)).DataPath);
            Sequence(new byte[] { 1, 2, 3 }, catalog.ReadFontData(new OfdId(7)));
        }
        Equal("", PackagePath.ResolveDirectory("D", ".."));
        Equal("", PackagePath.ResolveDirectory("D", "/"));
    }

    private static void ResourceScopes()
    {
        var builder = Package("<PageRes>Resources.xml</PageRes>", ["Public.xml"], ["DocumentRes.xml"])
            .AddXml("D/Public.xml", Res(Font(7, "/a.bin", "public")))
            .AddXml("D/DocumentRes.xml", Res(Font(7, "/b.bin", "document")))
            .AddXml("D/Pages/P/Resources.xml", Res(Font(7, "/c.bin", "page")))
            .AddPart("a.bin", [1]).AddPart("b.bin", [2]).AddPart("c.bin", [3]);
        using var reader = Open(builder);
        Equal("document", reader.GetResources().GetFont(new OfdId(7)).FontName);
        Equal("page", reader.GetPageResources(1).GetFont(new OfdId(7)).FontName);
        Sequence(new byte[] { 3 }, reader.GetPageResources(1).ReadData(new OfdId(7)));
        Equal("document", reader.GetResources().GetFont(new OfdId(7)).FontName);
        // A second document with the same IDs must not reuse the first document's catalog.
        var two = new OfdPackageBuilder().AddXml("OFD.xml", new OfdRoot([new(new DocumentInfo("a"), "A/D.xml"), new(new DocumentInfo("b"), "B/D.xml")]).ToXml());
        foreach (var name in new[] { "A", "B" })
        {
            two.AddXml(name + "/D.xml", new OfdDocument(9, Box.A4, [], ["R.xml"]).ToXml());
            two.AddXml(name + "/R.xml", Res(Font(7, "/x", name)));
        }
        using var multi = Open(two);
        Equal("A", multi.GetResources(0).GetFont(new OfdId(7)).FontName);
        Equal("B", multi.GetResources(1).GetFont(new OfdId(7)).FontName);
    }

    private static void MaliciousResources()
    {
        foreach (var file in new[] { "../../../../escape", "https://outside.test/x", "C:/key", "x\\y" })
        {
            using var reader = Open(Package("", ["R.xml"]).AddXml("D/R.xml", Res(Font(7, file))));
            Throws<InvalidDataException>(() => reader.GetResources());
        }
        using (var reader = Open(Package("", ["R.xml"]).AddXml("D/R.xml", Res(Font(7, "x"), "../../.."))))
            Throws<InvalidDataException>(() => reader.GetResources());
        using (var reader = Open(Package("<PageRes>../../../../outside</PageRes>")))
            Throws<InvalidDataException>(() => reader.GetPageResources(1));
        using (var reader = Open(Package("", ["missing.xml"]))) Throws<FileNotFoundException>(() => reader.GetResources());
        using (var reader = Open(Package("", ["R.xml"]).AddPart("D/R.xml", Encoding.UTF8.GetBytes("<!DOCTYPE Res [<!ENTITY x 'test'>]><Res/>"))))
            Throws<XmlException>(() => reader.GetResources());
        Throws<InvalidDataException>(() => ResourceDocument.Parse(Res(Font(7, "x") + Font(7, "y"))));
        Throws<InvalidDataException>(() => ResourceDocument.Parse(Res("<Fonts><Font FontName='missing ID'/></Fonts>")));
    }

    private static void ResourceErrors()
    {
        var doc = Res("<Fonts><Font ID='7' FontName='NameOnly'/></Fonts><MultiMedias><MultiMedia ID='8' Type='Image'><MediaFile>missing.png</MediaFile></MultiMedia></MultiMedias>");
        using var reader = Open(Package("", ["R.xml"]).AddXml("D/R.xml", doc));
        var resources = reader.GetResources();
        Throws<InvalidOperationException>(() => resources.ReadData(new OfdId(7)));
        Throws<FileNotFoundException>(() => resources.ReadData(new OfdId(8)));
        Throws<InvalidDataException>(() => resources.GetFont(new OfdId(8)));
        Throws<InvalidDataException>(() => resources.ReadImageData(new OfdId(7)));
        Throws<KeyNotFoundException>(() => resources.Get(new OfdId(99)));
    }

    private static void DrawingParameterInheritance()
    {
        var xml = Res("<DrawParams><DrawParam ID='7' LineWidth='2' Join='Round'><FillColor Value='1 2 3'/></DrawParam><DrawParam ID='8' Relative='7' LineWidth='0'/></DrawParams>");
        using var reader = Open(Package("", ["R.xml"]).AddXml("D/R.xml", xml));
        var result = reader.GetResources().ResolveDrawingParameters(new OfdId(8));
        Equal("0", (string?)result.Attribute("LineWidth"));
        Equal("Round", (string?)result.Attribute("Join"));
        Equal("1 2 3", (string?)result.Element(OfdXml.Namespace + "FillColor")?.Attribute("Value"));
        Equal(false, result.Attribute("Relative") is not null);
        result.SetAttributeValue("LineWidth", "999");
        Equal("2", (string?)reader.GetResources().Get(new OfdId(7)).Descriptor.ToXml().Attribute("LineWidth"));
    }

    private static void DrawingParameterCycles()
    {
        foreach (var body in new[] { "<DrawParam ID='7' Relative='8'/><DrawParam ID='8' Relative='7'/>",
            string.Concat(Enumerable.Range(1, 130).Select(i => $"<DrawParam ID='{i}' Relative='{i+1}'/>")) })
        {
            using var reader = Open(Package("", ["R.xml"]).AddXml("D/R.xml", Res("<DrawParams>" + body + "</DrawParams>")));
            Throws<InvalidDataException>(() => reader.GetResources().ResolveDrawingParameters(new OfdId(body.StartsWith("<DrawParam ID='7'", StringComparison.Ordinal) ? 7u : 1u)));
        }
        using var missing = Open(Package("", ["R.xml"]).AddXml("D/R.xml", Res("<DrawParams><DrawParam ID='7' Relative='8'/></DrawParams>")));
        Throws<KeyNotFoundException>(() => missing.GetResources().ResolveDrawingParameters(new OfdId(7)));
    }

    private static void TemplateAreaPrecedence()
    {
        var defs = new[] { new TemplateDefinition(new(7), "T/first.xml", LayerType.Foreground, "not an ID"), new TemplateDefinition(new(8), "T/second.xml", LayerType.Foreground) };
        var builder = Package("<Template TemplateID='7' ZOrder='Background'/><Template TemplateID='8' ZOrder='Foreground'/>", templates: defs, area: new PageArea(Box.A4))
            .AddXml("D/T/first.xml", Xml("<Area><PhysicalBox>0 0 100 200</PhysicalBox></Area>"))
            .AddXml("D/T/second.xml", Xml("<Area><PhysicalBox>0 0 300 400</PhysicalBox></Area>"));
        using var reader = Open(builder);
        Equal(new Box(0, 0, 100, 200), reader.GetPageBox(1));
        Equal("not an ID", reader.GetDocument().Templates[0].Name);
        Equal("D/T/first.xml", reader.GetTemplatePath(new OfdId(7)));
    }

    private static void PageAreas()
    {
        using (var reader = Open(Package("<Area><ApplicationBox>1 2 80 90</ApplicationBox></Area><Template TemplateID='999'/>", area: new PageArea(Box.A4))))
            Equal(new Box(1, 2, 80, 90), reader.GetPageBox(1));
        using (var reader = Open(Package("", area: new PageArea(ContentBox: new Box(2, 3, 40, 50)))))
            Equal(new Box(2, 3, 40, 50), reader.GetPageBox(1));
        using (var reader = Open(Package("<Area><BleedBox>0 0 1 1</BleedBox></Area>", area: new PageArea(Box.A4))))
            Throws<InvalidDataException>(() => reader.GetPageBox(1));
    }

    private static string Layer(int id, string type, string content) => $"<Layer ID='{id}' Type='{type}'>{content}</Layer>";
    private static string Path(int id) => $"<PathObject ID='{id}' Boundary='10 20 100 100' CTM='2 0 0 3 1 2'><AbbreviatedData>M 0 0 L 1 1</AbbreviatedData></PathObject>";
    private static void DrawingOrder()
    {
        var defs = new[] { new TemplateDefinition(new(7), "T.xml") };
        var host = "<Template TemplateID='7'/><Content>" + Layer(2, "Foreground", Path(4)) + Layer(3, "Background", "<PageBlock>" + Path(5) + "<Unknown ID='9'/></PageBlock>") + "</Content>";
        using var reader = Open(Package(host, templates: defs).AddXml("D/T.xml", Xml("<Content>" + Layer(6, "Foreground", Path(8)) + "</Content>")));
        var sequence = reader.GetDrawingSequence(1);
        Sequence(new uint[] { 6, 3, 2 }, sequence.Select(s => s.Layer.Id.Value));
        Sequence(new[] { "PathObject", "Unknown" }, sequence[1].Layer.Objects.Select(o => o.Kind));
        Equal(new Point(13, 25), sequence[2].Layer.Objects.Single().TransformPoint(new Point(1, 1)));
    }

    private static void NestedTemplates()
    {
        using var reader = Open(Package("<Template TemplateID='7'/>", templates: [new(new OfdId(7), "T.xml")])
            .AddXml("D/T.xml", Xml("<Template TemplateID='999'/><Area><PhysicalBox>0 0 50 60</PhysicalBox></Area>")));
        Equal(new Box(0, 0, 50, 60), reader.GetPageBox(1));
        Equal(0, reader.GetDrawingSequence(1).Count);
        var writer = new FixedDocumentBuilder();
        var template = writer.AddTemplate();
        Throws<InvalidOperationException>(() => template.UseTemplate(template.Id));
    }

    internal static FixedDocumentBuilder MixedDocument()
    {
        var writer = new FixedDocumentBuilder(new DocumentInfo("mixed-test", "Mixed graphics"));
        var font = writer.AddFont("Sans");
        var image = writer.AddRgbImage(2, 1, [255, 0, 0, 0, 255, 0]);
        var baseStyle = writer.AddDrawingParameters(lineWidth: 0.2, strokeColor: new(0, 0, 0));
        var pathStyle = writer.AddDrawingParameters(fillColor: new(0, 0, 255), relative: baseStyle);
        var template = writer.AddTemplate("Header", new Box(0, 0, 180, 250));
        template.AddText("header", new Box(10, 5, 100, 8), font, 3);
        writer.AddPage().UseTemplate(template.Id, LayerType.Background)
            .AddText("before", new Box(10, 20, 100, 8), font, 3)
            .AddPath(PathData.Parse("M 0 0 L 20 0 L 20 10 C"), new Box(10, 30, 20, 10), fill: true, style: new(DrawParameter: pathStyle))
            .AddImage(image, new Box(10, 50, 40, 20), new GraphicStyle(Alpha: 128))
            .AddText("after", new Box(10, 80, 100, 8), font, 3);
        return writer;
    }

    private static void MixedWriter()
    {
        using var reader = Open(MixedDocument().BuildPackage());
        Sequence(new[] { "TextObject", "PathObject", "ImageObject", "TextObject" }, reader.GetPage(1).Objects.Select(o => o.Kind));
        Sequence(new[] { "before", "after" }, reader.GetPageText(1));
        Sequence(new[] { "header", "before", "after" }, reader.GetPageTextWithTemplates(1));
        Equal(new Box(0, 0, 180, 250), reader.GetPageBox(1));
        var image = reader.GetPage(1).Objects.Single(o => o.Kind == "ImageObject");
        Equal(new AffineMatrix(40, 0, 0, 20, 0, 0), image.Style.Transform);
        Equal<byte?>(128, image.Style.Alpha);
        var resources = reader.GetPageResources(1);
        Equal("PNG", resources.GetMedia(image.ResourceId!.Value).Format);
        Equal((byte)137, resources.ReadImageData(image.ResourceId.Value)[0]);
        var ids = reader.Parts.Where(p => p.EndsWith(".xml", StringComparison.Ordinal)).SelectMany(p => reader.ReadXmlPart(p).Descendants().Attributes("ID"))
            .Select(a => uint.Parse(a.Value)).ToArray();
        Equal(ids.Length, ids.Distinct().Count()); Equal(reader.GetDocument().MaxUnitId, ids.Max());
    }

    private static void PngStructure()
    {
        var png = PngEncoder.EncodeRgb(2, 1, [255, 0, 0, 0, 255, 0]);
        Sequence(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, png[..8]);
        var types = new List<string>();
        for (var offset = 8; offset < png.Length;)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset));
            var type = Encoding.ASCII.GetString(png, offset + 4, 4); types.Add(type);
            if (type == "IHDR")
            {
                Equal(2u, BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + 8)));
                Equal(1u, BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset + 12)));
                Equal((byte)8, png[offset + 16]); Equal((byte)2, png[offset + 17]);
            }
            if (type == "IDAT")
            {
                using var input = new MemoryStream(png, offset + 8, length);
                using var zlib = new ZLibStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream(); zlib.CopyTo(output);
                Sequence(new byte[] { 0, 255, 0, 0, 0, 255, 0 }, output.ToArray());
            }
            offset += length + 12;
        }
        Sequence(new[] { "IHDR", "IDAT", "IEND" }, types);
        // Known PNG IEND CRC, independent of image contents.
        Sequence(new byte[] { 0xae, 0x42, 0x60, 0x82 }, png[^4..]);
    }

    private static void WriterBoundaries()
    {
        Throws<ArgumentException>(() => PngEncoder.EncodeRgb(1, 1, [0]));
        Throws<ArgumentOutOfRangeException>(() => PngEncoder.EncodeRgb(int.MaxValue, int.MaxValue, []));
        var writer = new FixedDocumentBuilder(); var page = writer.AddPage();
        Throws<ArgumentException>(() => page.AddImage(new OfdId(99), Box.A4));
        Throws<ArgumentOutOfRangeException>(() => page.AddPath(PathData.Parse("M 0 0 L 1 1"), Box.A4, style: new(LineWidth: -1)));
    }

    private static void ImmutableSnapshots()
    {
        using var reader = Open(MixedDocument().BuildPackage());
        var page = reader.GetPage(1); page.Objects[0].ToXml().RemoveNodes(); page.ToXml().Root!.RemoveNodes();
        Equal(4, reader.GetPage(1).Objects.Count); Equal("before", reader.GetPageText(1)[0]);
        var resource = reader.GetResources().Resources.First(); resource.Descriptor.ToXml().SetAttributeValue("ID", "999");
        Equal(false, reader.GetResources().Resources.Any(r => r.Descriptor.Id.Value == 999));
    }

    private static void CatalogLifetime()
    {
        var reader = Open(MixedDocument().BuildPackage());
        var catalog = reader.GetResources(); var image = catalog.Resources.Single(r => r.Descriptor.Kind == ResourceKind.MultiMedia);
        reader.Dispose(); Throws<ObjectDisposedException>(() => catalog.ReadData(image.Descriptor.Id));
    }

    private static void NamespaceIsolation()
    {
        var page = OfdPage.Parse(Xml("<Content><Layer ID='1'><ext:PathObject xmlns:ext='urn:foreign' ID='2' Boundary='0 0 1 1'><AbbreviatedData>M 0 0 L 1 1</AbbreviatedData></ext:PathObject></Layer></Content>"));
        Equal<XNamespace>("urn:foreign", page.Objects.Single().Name.Namespace);
        Equal<PathData?>(null, page.Objects.Single().Path);
        Equal(false, page.Objects.Single().Kind == "PathObject");
        var resource = ResourceDocument.Parse(Res("<ext:Fonts xmlns:ext='urn:foreign'><Font ID='7' FontName='hidden'/></ext:Fonts><Custom><Font ID='8' FontName='hidden2'/></Custom>"));
        Equal(0, resource.Resources.Count);
        Equal(2, resource.ToXml().Root!.Elements().Count());
    }

    private static void WriterParameters()
    {
        using var reader = Open(MixedDocument().BuildPackage());
        var text = reader.GetPage(1).TextObjects[0];
        Equal("3 3 3 3 3", text.Codes.Single().DeltaX);
        var parameter = reader.GetPage(1).Objects.Single(o => o.Kind == "PathObject").Style.DrawParameter!.Value;
        var resolved = reader.GetResources().ResolveDrawingParameters(parameter);
        Equal("0.2", (string?)resolved.Attribute("LineWidth"));
        Equal("0 0 255", (string?)resolved.Element(OfdXml.Namespace + "FillColor")!.Attribute("Value"));
        var writer = new FixedDocumentBuilder(); var page = writer.AddPage();
        Throws<ArgumentException>(() => page.AddPath(PathData.Parse("M 0 0 L 1 1"), Box.A4, style: new(DrawParameter: new OfdId(99))));
        Throws<ArgumentException>(() => writer.AddDrawingParameters(relative: new OfdId(99)));
    }

    private static void SharedResources()
    {
        var builder = Package("<PageRes>Local.xml</PageRes>", ["R.xml"])
            .AddXml("D/R.xml", Res(Font(7, "/font") + "<DrawParams><DrawParam ID='8' LineWidth='1'/></DrawParams>"))
            .AddXml("D/Pages/P/Local.xml", Res("<DrawParams><DrawParam ID='9' Relative='8'/></DrawParams>"));
        using var reader = Open(builder);
        Equal(true, ReferenceEquals(reader.GetResources().Get(new OfdId(7)), reader.GetPageResources(1).Get(new OfdId(7))));
        Equal("1", (string?)reader.GetPageResources(1).ResolveDrawingParameters(new OfdId(9)).Attribute("LineWidth"));
        Equal(3, reader.GetPageResources(1).Resources.Count);
        Equal(2, reader.GetResources().Resources.Count);
    }

    private static void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, actual {actual}."); }
    private static void Sequence<T>(IEnumerable<T> expected, IEnumerable<T> actual) { if (!expected.SequenceEqual(actual)) throw new Exception("Sequences differ."); }
    private static void Throws<T>(Action action) where T : Exception { try { action(); } catch (T) { return; } throw new Exception($"Expected {typeof(T).Name}."); }
}
