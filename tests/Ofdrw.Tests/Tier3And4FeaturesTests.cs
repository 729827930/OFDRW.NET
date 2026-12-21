using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Graphics;
using Ofdrw.Layout;
using Ofdrw.Net;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class Tier3And4FeaturesTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("SvgPageExporter EmitTextElements emits selectable <text> elements while keeping default outline-only", SvgEmitTextElementsSelectable),
        ("PdfExporter EmbedTrueTypeFonts emits CIDFontType2/FontFile2 readable by PdfTextExtractor", PdfEmbedTrueTypeFontsRoundTrip),
        ("WoffFontDecoder decodes WOFF 1.0 and FixedDocumentBuilder AutoSubsetEmbeddedFonts keeps OFD valid", Woff1DecodeAndAutoSubsetFont),
        ("VectorCanvas supports Arc, linear gradient fill, and radial gradient fill rendered cleanly", VectorCanvasArcsAndGradients),
        ("OfdDocumentEditor AddWatermark and OverlayPages modify existing unsigned OFD cleanly", OfdDocumentEditorWatermarkAndOverlay),
        ("KeywordPositions CrossTextCode locates keywords split across multiple TextCode elements", CrossTextCodeKeywordPositions),
        ("OfdVersionReader lists/reads DocVersion history and OfdSealReader summarizes SES v4 seals", DocVersionsReaderAndSealOfdReader),
        ("Core extended models round-trip and OfdDir/DocDir/PageDir/SignsDir facade navigates packages", CoreExtendedModelsAndOfdDirFacade)
    ];

    static readonly byte[] RootPriv = Convert.FromHexString("1111111111111111111111111111111111111111111111111111111111111111");
    static readonly byte[] RootPub = Sm2Signature.DerivePublicKey(RootPriv);
    static readonly byte[] FixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T2 = new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static byte[] Font() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));

    static byte[] SampleOfd(string text = "AV")
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("t34-1", Title: "Tier34"), new Box(0, 0, 100, 80));
        var fid = doc.AddEmbeddedFont("overlap-wide", Font());
        doc.AddPage().AddText(text, new Box(10, 10, 40, 15), fid, 8);
        using var ms = new MemoryStream();
        doc.Write(ms);
        return ms.ToArray();
    }

    static void SvgEmitTextElementsSelectable()
    {
        var ofd = SampleOfd("AV");
        using var r = OfdReader.Open(new MemoryStream(ofd));
        var outlineSvg = Encoding.UTF8.GetString(SvgPageExporter.Build(r, 1));
        Yes(!outlineSvg.Contains("<text ", StringComparison.Ordinal), "Default SVG mode must stay outline-only.");

        var textSvg = Encoding.UTF8.GetString(SvgPageExporter.Build(r, 1, new SvgPageOptions { EmitTextElements = true }));
        Yes(textSvg.Contains("<text ", StringComparison.Ordinal) && textSvg.Contains(">AV</text>", StringComparison.Ordinal),
            "Expected selectable <text>AV</text> element in SVG output.");
    }

    static void PdfEmbedTrueTypeFontsRoundTrip()
    {
        var ofd = SampleOfd("AV");
        using var r = OfdReader.Open(new MemoryStream(ofd));
        var pdf = PdfExporter.BuildWithOptions(r, new PdfExportOptions { EmbedTrueTypeFonts = true });
        var pdfAscii = Encoding.Latin1.GetString(pdf);
        Yes(pdfAscii.Contains("/Subtype /CIDFontType2", StringComparison.Ordinal), "Expected /CIDFontType2 in PDF.");
        Yes(pdfAscii.Contains("/FontFile2 ", StringComparison.Ordinal), "Expected /FontFile2 in PDF.");

        var extracted = string.Concat(PdfTextExtractor.Extract(pdf).Pages[0].Blocks);
        Eq("AV", extracted);
    }

    static byte[] WrapAsWoff1(byte[] sfnt)
    {
        var flavor = BinaryPrimitives.ReadUInt32BigEndian(sfnt);
        var numTables = BinaryPrimitives.ReadUInt16BigEndian(sfnt.AsSpan(4));
        var entries = new (uint Tag, uint Checksum, byte[] Comp, uint OrigLen)[numTables];
        var dataOffset = 44 + numTables * 20;
        long totalSfnt = 12 + numTables * 16;
        for (var i = 0; i < numTables; i++)
        {
            var dir = sfnt.AsSpan(12 + i * 16, 16);
            var tag = BinaryPrimitives.ReadUInt32BigEndian(dir);
            var csum = BinaryPrimitives.ReadUInt32BigEndian(dir[4..]);
            var off = (int)BinaryPrimitives.ReadUInt32BigEndian(dir[8..]);
            var len = (int)BinaryPrimitives.ReadUInt32BigEndian(dir[12..]);
            var raw = sfnt.AsSpan(off, len).ToArray();
            using var ms = new MemoryStream();
            using (var zs = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) zs.Write(raw);
            var comp = ms.ToArray();
            if (comp.Length >= raw.Length) comp = raw;
            entries[i] = (tag, csum, comp, (uint)len);
            totalSfnt += (len + 3) & ~3;
        }
        var totalLen = dataOffset + entries.Sum(e => (e.Comp.Length + 3) & ~3);
        var woff = new byte[totalLen];
        BinaryPrimitives.WriteUInt32BigEndian(woff, 0x774F4646); // 'wOFF'
        BinaryPrimitives.WriteUInt32BigEndian(woff.AsSpan(4), flavor);
        BinaryPrimitives.WriteUInt32BigEndian(woff.AsSpan(8), (uint)totalLen);
        BinaryPrimitives.WriteUInt16BigEndian(woff.AsSpan(12), numTables);
        BinaryPrimitives.WriteUInt32BigEndian(woff.AsSpan(16), (uint)totalSfnt);

        var cur = dataOffset;
        for (var i = 0; i < numTables; i++)
        {
            var (tag, csum, comp, origLen) = entries[i];
            var d = woff.AsSpan(44 + i * 20, 20);
            BinaryPrimitives.WriteUInt32BigEndian(d, tag);
            BinaryPrimitives.WriteUInt32BigEndian(d[4..], (uint)cur);
            BinaryPrimitives.WriteUInt32BigEndian(d[8..], (uint)comp.Length);
            BinaryPrimitives.WriteUInt32BigEndian(d[12..], origLen);
            BinaryPrimitives.WriteUInt32BigEndian(d[16..], csum);
            Buffer.BlockCopy(comp, 0, woff, cur, comp.Length);
            cur += (comp.Length + 3) & ~3;
        }
        return woff;
    }

    static void Woff1DecodeAndAutoSubsetFont()
    {
        var origFont = Font();
        var woff = WrapAsWoff1(origFont);
        Yes(WoffFontDecoder.IsWoff1(woff), "Expected WOFF 1.0 magic.");
        var loaded = OfdFontLoader.FromBytes(woff, "woff-test");
        Yes(loaded.Bytes.Length > 100, "Decoded WOFF font unexpectedly small.");

        var doc = new FixedDocumentBuilder(new DocumentInfo("sub-1")) { AutoSubsetEmbeddedFonts = true };
        var fid = doc.AddEmbeddedFont("sub", loaded.Bytes);
        doc.AddPage(new Box(0, 0, 80, 60)).AddText("A", new Box(10, 10, 20, 15), fid, 8);
        using var ms = new MemoryStream();
        doc.Write(ms);
        using var r = OfdReader.Open(new MemoryStream(ms.ToArray()));
        Eq("A", string.Concat(r.GetPageText(1)));
        var resPath = r.Parts.Single(p => p.EndsWith(".ttf", StringComparison.Ordinal));
        Yes(r.GetPartLength(resPath) <= origFont.Length, "Subsetted font should not exceed original size.");
    }

    static void VectorCanvasArcsAndGradients()
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("vc-grad"), new Box(0, 0, 100, 80));
        var page = doc.AddPage();
        var canvas = new VectorCanvas(new Box(0, 0, 100, 80));
        canvas.BeginPath()
            .Rect(5, 5, 40, 30)
            .SetLinearGradientFill(new Point(5, 5), new Point(45, 5), [(0, new RgbColor(255, 0, 0)), (1, new RgbColor(0, 0, 255))])
            .Fill();
        canvas.BeginPath()
            .Arc(70, 35, 18, 0, 2 * Math.PI)
            .ClosePath()
            .SetRadialGradientFill(new Point(70, 35), 0, 18, [(0, new RgbColor(0, 255, 0)), (1, new RgbColor(0, 64, 0))])
            .Fill();
        canvas.DrawTo(page);

        using var ms = new MemoryStream();
        doc.Write(ms);
        using var r = OfdReader.Open(new MemoryStream(ms.ToArray()));
        var rgb = PageRasterizer.RenderAtPixelsPerMillimeter(r, 1, 2);
        var (pw, _) = PageRasterizer.SizeAtPixelsPerMillimeter(r.GetPageBox(1), 2);
        // Linear gradient left ~(10mm,20mm)->red, right ~(40mm,20mm)->blue
        var lIdx = (40 * pw + 20) * 3;
        var rIdx = (40 * pw + 80) * 3;
        Yes(rgb[lIdx] > rgb[lIdx + 2], $"Expected left linear gradient more red, got RGB({rgb[lIdx]},{rgb[lIdx + 1]},{rgb[lIdx + 2]})");
        Yes(rgb[rIdx + 2] > rgb[rIdx], $"Expected right linear gradient more blue, got RGB({rgb[rIdx]},{rgb[rIdx + 1]},{rgb[rIdx + 2]})");
        // Radial gradient center (70mm,35mm)->bright green
        var cIdx = (70 * pw + 140) * 3;
        Yes(rgb[cIdx + 1] > 200, $"Expected bright green radial center, got RGB({rgb[cIdx]},{rgb[cIdx + 1]},{rgb[cIdx + 2]})");
    }

    static void OfdDocumentEditorWatermarkAndOverlay()
    {
        var baseOfd = SampleOfd("AV");
        var wm = OfdToolkit.AddWatermark(baseOfd, new OfdWatermarkOptions("AV", Font(), Color: new RgbColor(200, 0, 0), Alpha: 96, Tiled: true, TileStepXMm: 45, TileStepYMm: 35));
        using var rWm = OfdReader.Open(new MemoryStream(wm));
        var wmText = string.Concat(rWm.GetPageText(1));
        Yes(wmText.Length > 2, $"Expected original + tiled watermark text, got '{wmText}'.");

        var overlaid = OfdToolkit.OverlayPages(baseOfd, (pageNum, box, page) =>
        {
            page.AddPath(PathData.Parse("M 0 0 L 20 0 L 20 10 L 0 10 C"), new Box(5, 5, 20, 10), stroke: false, fill: true, fillColor: new RgbColor(0, 0, 220));
        });
        using var rOv = OfdReader.Open(new MemoryStream(overlaid));
        var png = PageRasterizer.RenderAtPixelsPerMillimeter(rOv, 1, 2);
        var (pw, _) = PageRasterizer.SizeAtPixelsPerMillimeter(rOv.GetPageBox(1), 2);
        var idx = (20 * pw + 20) * 3;
        Yes(png[idx + 2] > 200 && png[idx] < 20, $"Expected blue overlay rect pixel, got RGB({png[idx]},{png[idx + 1]},{png[idx + 2]})");
    }

    static void CrossTextCodeKeywordPositions()
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("cross-tc"), new Box(0, 0, 100, 80));
        var fid = doc.AddEmbeddedFont("f", Font());
        doc.AddPage().AddText("A", new Box(10, 10, 40, 15), fid, 8);
        using var ms = new MemoryStream();
        doc.Write(ms);

        // Rewrite Page_0 Content.xml so a single TextObject splits "A" and "V" across two TextCode elements.
        using var pkg = OfdPackage.Open(new MemoryStream(ms.ToArray()));
        var builder = new OfdPackageBuilder();
        foreach (var part in pkg.Parts)
        {
            if (part == "Doc_0/Pages/Page_0/Content.xml")
            {
                var xdoc = pkg.ReadXml(part);
                var tc = xdoc.Root!.Descendants(OfdXml.Namespace + "TextCode").Single();
                tc.AddAfterSelf(OfdXml.Element("TextCode", new XAttribute("X", "5"), new XAttribute("Y", "8"), "V"));
                builder.AddXml(part, xdoc);
            }
            else builder.AddPart(part, pkg.ReadPart(part));
        }
        using var outMs = new MemoryStream();
        builder.Write(outMs);

        var hits = OfdToolkit.FindKeywordPositions(outMs.ToArray(), ["AV"]);
        Yes(hits.Count == 1 && hits[0].Keyword == "AV" && hits[0].Box.Width > 4,
            $"Expected 1 cross-TextCode match for 'AV', got {hits.Count}.");
    }

    static void DocVersionsReaderAndSealOfdReader()
    {
        var baseOfd = SampleOfd("AV");
        using var pkg = OfdPackage.Open(new MemoryStream(baseOfd));
        var verManifest = new OfdDocVersion("v1", "1.0", "Initial", "2026-01-01", [new OfdDocVersionFile("1", "/Doc_0/Document.xml")], "/Doc_0/Document.xml");
        var builder = new OfdPackageBuilder();
        foreach (var part in pkg.Parts)
        {
            if (part == "OFD.xml")
            {
                var xdoc = pkg.ReadXml(part);
                var body = xdoc.Root!.Element(OfdXml.Namespace + "DocBody")!;
                body.Add(OfdXml.Element("Versions", OfdXml.Element("Version", new XAttribute("ID", "v1"), new XAttribute("Index", "0"), new XAttribute("Current", "true"), new XAttribute("BaseLoc", "/Doc_0/Versions/v1/DocVersion.xml"))));
                builder.AddXml(part, xdoc);
            }
            else builder.AddPart(part, pkg.ReadPart(part));
        }
        builder.AddXml("Doc_0/Versions/v1/DocVersion.xml", verManifest.ToXml());
        using var verMs = new MemoryStream();
        builder.Write(verMs);
        using var vr = OfdReader.Open(new MemoryStream(verMs.ToArray()));
        var versions = OfdVersionReader.ListVersions(vr);
        Eq(1, versions.Count);
        Eq("v1", versions[0].Id);
        var histDoc = OfdVersionReader.ReadVersionDocument(vr, "v1");
        Eq(1, histDoc.Pages.Count);

        // SealOFDReader
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Seal Owner", RootPub, [0x22], T0, T2,
                IsCa: true, KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageDigitalSignature),
            RootPriv);
        var sealInfo = new SesV4SealInfo(
            new SesHeader("ES", 4, "Test"), "es-42",
            new SesV4Property(1, "Company Seal", 1, [cert], [], T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T2.UtcDateTime.ToString("yyyyMMddHHmmss'Z'")),
            new SesPicture("PNG", [137, 80, 78, 71, 13, 10, 26, 10], 30, 30), []);
        var sealDer = OfdDocumentSigning.CreateSignedSealV4(sealInfo, cert, RootPriv, FixedK);
        var signed = OfdToolkit.SignWithExternalSigner(baseOfd, new OfdSesSignContainerOptions(sealDer, RootPriv, cert, FixedK: FixedK));
        using var sr = OfdSealReader.Open(signed.PackageBytes);
        var seals = sr.GetSeals();
        Eq(1, seals.Count);
        Eq("SESv4", seals[0].ContainerKind);
        Eq("es-42", seals[0].SealId);
        Eq("Company Seal", seals[0].SealName);
        Yes(sr.ValidateAll(new OfdTrustVerificationOptions([cert], ValidationTimeUtc: T0.AddDays(10))).AllValid, "SealOFDReader validation failed.");
    }

    static void CoreExtendedModelsAndOfdDirFacade()
    {
        var dv = new OfdDocVersion("v2", "2.0", "Rev2", "2026-06-01", [new OfdDocVersionFile("1", "/Doc_0/Document.xml")], "/Doc_0/Document.xml");
        Eq("Rev2", OfdDocVersion.Parse(dv.ToXml()).Name);

        var ext = new OfdExternalExtensions([new OfdExtensionEntry("MyApp", "10", [new OfdExtensionProperty("Key", "Val", "string")], "Co", "1.0", "2026-01-01", "data", "extdata")]);
        Eq("Val", OfdExternalExtensions.Parse(ext.ToXml()).Entries[0].Properties[0].Value);

        var mm = new OfdMultiMediaResource(new OfdId(7), "Audio", "clip.mp3", "MP3");
        Eq("Audio", OfdMultiMediaResource.Parse(mm.ToXml()).Type);

        var gs = new OfdGouraudShading([new OfdMeshVertex(0, 0, new RgbColor(255, 0, 0), 0), new OfdMeshVertex(10, 0, new RgbColor(0, 255, 0), 1), new OfdMeshVertex(0, 10, new RgbColor(0, 0, 255), 2)], 1, new RgbColor(255, 255, 255));
        Eq(3, OfdGouraudShading.Parse(gs.ToXml()).Vertices.Count);

        var lgs = new OfdLaGouraudShading(2, [new OfdMeshVertex(0, 0, new RgbColor(0, 0, 0)), new OfdMeshVertex(10, 0, new RgbColor(255, 255, 255))], 0);
        Eq(2, OfdLaGouraudShading.Parse(lgs.ToXml()).VerticesPerRow);

        var ofd = SampleOfd("AV");
        using var pkg = OfdPackage.Open(new MemoryStream(ofd));
        var dir = OfdDir.Open(pkg);
        Eq(1, dir.DocumentCount);
        var docDir = dir.GetDocDir(0);
        Yes(docDir.GetPublicResXml() is not null, "Expected PublicRes.xml.");
        var pages = docDir.GetPages();
        Eq(1, pages.Count);
        Yes(pages[0].GetContentXml().Root is not null, "Expected Page Content.xml.");
    }
}
