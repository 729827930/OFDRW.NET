using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class SplitRowSpanAndVersionsTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("Split tables migrate connected body RowSpan groups whole alongside oversized split rows", SplitBodyRowSpan),
        ("Split tables honor MinimumHeight on whole and split rows and refuse oversized MinimumHeight", SplitMinimumHeight),
        ("Split tables preserve Whole mode byte-for-byte and refuse oversized RowSpan groups or header RowSpan", SplitSpanRefusalsAndWholeParity),
        ("OFD.xml DocBody Versions bounded parse, round-trip preservation, signing preservation & refusals", DocBodyVersionsRoundTripAndRefusals)
    ];

    static byte[] Font() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static FlowDocument Flow(FlowPage? page = null)
    {
        var f = new FlowDocument(page ?? new(80, 60, 5, 8, 5, 8), new("c3-c8-308", Title: "拆分合并与版本"));
        f.AddFont("Caller licensed font", Font());
        return f;
    }
    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or NotSupportedException or FormatException) { return; }
        throw new Exception("Expected bounded refusal.");
    }
    static byte[] ToBytes(OfdPackageBuilder b) { using var ms = new MemoryStream(); b.Write(ms); return ms.ToArray(); }

    private static void SplitBodyRowSpan()
    {
        var img = new FlowCellImage(new FlowImageAsset(PngEncoder.EncodeRgb(2, 1, [200, 30, 30, 30, 180, 50])), 8, 3);
        foreach (var mode in new[] { TableRowFlow.SplitOversizedText, TableRowFlow.SplitOversizedContent })
        {
            var longText = string.Join('\n', Enumerable.Repeat("中文测试表格说明", 16));
            var rows = new FlowTableCell[][]
            {
                [new("表头"), new("说明")],
                [new(longText), new("项目", VerticalAlignment: FlowVerticalAlignment.Top)],
                [new("中文表单") { RowSpan = 2 }, mode == TableRowFlow.SplitOversizedContent
                    ? new("") { Content = [new(Text: "测试"), new(Image: img)] }
                    : new("测试")],
                [new("说明", MinimumHeight: 6)],
                [new("结束"), new("项目")]
            };
            var res = Flow().AddStyledTable(rows, [1, 2], new(1, 4), 1, true, mode).Build();
            Yes(res.PageCount >= 3, $"{mode}: expected >=3 pages.");
            Yes(res.TableFragments!.Any(f => f.ContinuesNext), $"{mode}: expected split continuation on long row.");

            var spanLines = res.Lines.Where(l => l.Row == 2 && l.Column == 0).ToArray();
            Eq(1, spanLines.Length);
            var spanFrag = res.TableFragments!.Where(f => f.Row is 2 or 3 && !f.Header).ToArray();
            Eq(2, spanFrag.Length);
            Eq(spanFrag[0].Page, spanFrag[1].Page); // Connected RowSpan group migrated together onto one page
            Yes(spanFrag.All(f => !f.ContinuedFromPrevious && !f.ContinuesNext), "Connected RowSpan group must remain whole.");

            using var reader = OfdReader.Open(new MemoryStream(ToBytes(res.Package)));
            Yes(PdfExporter.Build(reader).Length > 0, "PDF export failed.");
        }
    }

    private static void SplitMinimumHeight()
    {
        foreach (var mode in new[] { TableRowFlow.SplitOversizedText, TableRowFlow.SplitOversizedContent })
        {
            var r1 = Flow().AddStyledTable([[new("头")], [new("中文", MinimumHeight: 14)]], [1], new(1, 4), 1, true, mode).Build();
            var bodyFrag = r1.TableFragments!.Single(f => !f.Header && f.Row == 1);
            Yes(bodyFrag.Boundary.Height >= 14 - 1e-6, $"Expected MinimumHeight >= 14, got {bodyFrag.Boundary.Height}.");

            // Oversized MinimumHeight exceeding available room refuses cleanly
            Refuse(() => Flow().AddStyledTable([[new("头")], [new("表格", MinimumHeight: 42)]], [1], new(1, 4), 1, true, mode).Build());
        }
    }

    private static void SplitSpanRefusalsAndWholeParity()
    {
        // Whole mode spanning table must stay untouched and byte-identical
        var rows = new FlowTableCell[][]
        {
            [new("表头") { ColumnSpan = 2 }],
            [new("表格") { RowSpan = 2 }, new("A")],
            [new("B", MinimumHeight: 5)]
        };
        var wholeA = Flow().AddStyledTable(rows, [1, 1], new(1, 4), 1, true, TableRowFlow.Whole).Build();
        var wholeB = Flow().AddStyledTable(rows, [1, 1], new(1, 4), 1, true).Build();
        Yes(ToBytes(wholeA.Package).AsSpan().SequenceEqual(ToBytes(wholeB.Package)), "Whole mode changed.");

        foreach (var mode in new[] { TableRowFlow.SplitOversizedText, TableRowFlow.SplitOversizedContent })
        {
            // Header RowSpan > 1 still refused in split modes
            Refuse(() => Flow().AddStyledTableWithHeaders(
                [[new("头") { RowSpan = 2 }, new("列")], [], [new("a"), new("b")]],
                [1, 1], new(1, 4), 2, 1, mode));

            // Body RowSpan group taller than page room refuses cleanly
            Refuse(() => Flow().AddStyledTable(
                [[new("头"), new("列")], [new("中文") { RowSpan = 2 }, new("a", MinimumHeight: 20)], [new("b", MinimumHeight: 22)]],
                [1, 1], new(1, 4), 1, true, mode).Build());
        }
    }

    private static void DocBodyVersionsRoundTripAndRefusals()
    {
        var info = new DocumentInfo("doc-versions-308", Title: "版本元数据测试");
        var versions = new[]
        {
            new OfdDocumentVersion("v1", 1, "Doc_0/Version_1/Version.xml", Current: false),
            new OfdDocumentVersion("v2", 2, "/Doc_0/Version_2/Version.xml", Current: true)
        };
        var root = new OfdRoot([new DocumentBody(info, "Doc_0/Document.xml", Versions: versions)], version: "1.2");
        var xml = root.ToXml();
        var parsed = OfdRoot.Parse(xml);
        Eq(2, parsed.Documents[0].Versions!.Count);
        Eq("v1", parsed.Documents[0].Versions![0].Id);
        Eq(false, parsed.Documents[0].Versions![0].Current);
        Eq(2, parsed.Documents[0].Versions![1].Index);
        Eq(true, parsed.Documents[0].Versions![1].Current);
        Eq(OfdXml.Serialize(xml).SequenceEqual(OfdXml.Serialize(parsed.ToXml())), true);

        // Preserve Versions cleanly when signing OFD.xml
        var b = new FixedDocumentBuilder(info);
        b.AddPage().AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 C"), new Box(5, 5, 10, 10), fill: true);
        using var origMs = new MemoryStream();
        b.Write(origMs);
        byte[] pkgWithVersions;
        using (var srcReader = OfdReader.Open(new MemoryStream(origMs.ToArray())))
        {
            var pkgBuilder = new OfdPackageBuilder();
            foreach (var part in srcReader.Parts)
            {
                if (part == "OFD.xml")
                {
                    var docRoot = new OfdRoot([srcReader.Root.Documents[0] with { Versions = versions }], srcReader.Root.Version, srcReader.Root.DocType);
                    pkgBuilder.AddXml("OFD.xml", docRoot.ToXml());
                }
                else pkgBuilder.AddPart(part, srcReader.ReadPart(part));
            }
            pkgWithVersions = ToBytes(pkgBuilder);
        }

        var kp = Sm2Signature.GenerateKeyPair();
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Version Test Signer", kp.PublicKey, [0x01],
                new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            kp.PrivateKey);
        using var pkgToSign = OfdPackage.Open(new MemoryStream(pkgWithVersions));
        var signedRes = OfdDocumentSigning.Sign(pkgToSign, new OfdDocumentSignOptions(new OfdDigitalSignContainerOptions(kp.PrivateKey, cert)));
        using var signedReader = OfdReader.Open(new MemoryStream(signedRes.PackageBytes));
        Eq(2, signedReader.Root.Documents[0].Versions!.Count);
        Eq("v2", signedReader.Root.Documents[0].Versions![1].Id);

        // Refusals: empty Versions, duplicate ID, duplicate Index, negative Index, bad Current, traversal BaseLoc
        Refuse(() => OfdRoot.Parse(XDocument.Parse(
            "<ofd:OFD xmlns:ofd=\"http://www.ofdspec.org/2016\" Version=\"1.2\" DocType=\"OFD\"><ofd:DocBody><ofd:DocInfo><ofd:DocID>a</ofd:DocID></ofd:DocInfo><ofd:DocRoot>Doc_0/Document.xml</ofd:DocRoot><ofd:Versions/></ofd:DocBody></ofd:OFD>")));
        Refuse(() => new OfdRoot([new DocumentBody(info, "Doc_0/Document.xml", Versions: [new("v1", 1, "a.xml"), new("v1", 2, "b.xml")])]));
        Refuse(() => new OfdRoot([new DocumentBody(info, "Doc_0/Document.xml", Versions: [new("v1", 1, "a.xml"), new("v2", 1, "b.xml")])]));
        Refuse(() => new OfdRoot([new DocumentBody(info, "Doc_0/Document.xml", Versions: [new("v1", -1, "a.xml")])]));
        Refuse(() => new OfdRoot([new DocumentBody(info, "Doc_0/Document.xml", Versions: [new("v1", 0, "../escape.xml")])]));
        Refuse(() => OfdRoot.Parse(XDocument.Parse(
            "<ofd:OFD xmlns:ofd=\"http://www.ofdspec.org/2016\" Version=\"1.2\" DocType=\"OFD\"><ofd:DocBody><ofd:DocInfo><ofd:DocID>a</ofd:DocID></ofd:DocInfo><ofd:DocRoot>Doc_0/Document.xml</ofd:DocRoot><ofd:Versions><ofd:Version ID=\"v1\" Index=\"0\" BaseLoc=\"v.xml\" Current=\"maybe\"/></ofd:Versions></ofd:DocBody></ofd:OFD>")));
    }
}
