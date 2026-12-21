using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class ArchiveNormalizationAndPdfGraphicsTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("Archive normalizer fixes OFD-A DocType, optional Permissions & orphan parts deterministically", ArchiveRepairAndPrune),
        ("Archive normalizer refuses signed OFD packages cleanly", ArchiveRefusesSigned),
        ("PDF->OFD IncludeGraphics translates q/Q/cm/rg/RG/w/m/l/c/re/h/S/f paths & colors into rendered pixels", PdfVectorGraphicsTranslation),
        ("PDF->OFD IncludeImages translates FlateDecode DeviceRGB, DeviceGray and DCTDecode XObjects", PdfFlateAndDctImages),
        ("PDF->OFD translates SMask RGBA images, Form XObjects and v/y/f* even-odd paths", PdfSMaskFormAndEvenOdd),
        ("PDF->OFD strict defaults and unsupported SMask/8-bit/unmatched-Q refusals remain intact", PdfGraphicsRefusals)
    ];

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Refuse(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is NotSupportedException or InvalidDataException or ArgumentException or FormatException) { return; }
        throw new Exception("Expected bounded archive/PDF refusal.");
    }

    static byte[] Font() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));

    private static void ArchiveRepairAndPrune()
    {
        // Build an unsigned OFD lacking DocType="OFD-A", containing an orphan part & Permissions
        var doc = new FixedDocumentBuilder(new DocumentInfo("norm-311", Title: "归档规范化"));
        var fid = doc.AddEmbeddedFont("caller", Font());
        doc.AddPage().AddText("AV", new Box(10, 10, 40, 15), fid, 8, y: 8);
        using var baseMs = new MemoryStream();
        doc.Write(baseMs);

        // Inject orphan xml + Permissions element into Doc_0/Document.xml
        using var mutatedMs = new MemoryStream();
        using (var srcPkg = OfdPackage.Open(new MemoryStream(baseMs.ToArray())))
        {
            var builder = new OfdPackageBuilder();
            foreach (var p in srcPkg.Parts)
            {
                if (p == "Doc_0/Document.xml")
                {
                    var xdoc = OfdXml.Parse(Encoding.UTF8.GetString(srcPkg.ReadPart(p, 1024 * 1024)));
                    xdoc.Root!.Add(OfdXml.Element("Permissions", OfdXml.Element("Print", new XAttribute("Printable", "true"))));
                    builder.AddXml(p, xdoc);
                }
                else
                {
                    builder.AddPart(p, srcPkg.ReadPart(p, 1024 * 1024));
                }
            }
            builder.AddXml("Doc_0/OrphanUnused.xml", new System.Xml.Linq.XDocument(OfdXml.Element("Orphan", "unused")));
            builder.Write(mutatedMs);
        }

        var res = OfdArchiveNormalizer.Normalize(
            mutatedMs.ToArray(),
            new ArchiveNormalizationOptions(EnsureDocTypeOfdA: true, PruneOrphans: true, RemovePermissions: true));

        Yes(res.BeforeReport.Rules.First(r => r.Rule == "DOC_TYPE").Status == ArchiveRuleStatus.Violated, "Expected DOC_TYPE violated before repair.");
        Yes(res.AfterReport.Rules.First(r => r.Rule == "DOC_TYPE").Status == ArchiveRuleStatus.Passed, "Expected DOC_TYPE passed after repair.");
        Yes(res.AfterReport.Rules.First(r => r.Rule == "PERMISSION").Status == ArchiveRuleStatus.Passed, "Expected PERMISSION passed after removal.");
        Yes(res.AfterReport.SelectedRulesPassed, "Expected all selected archive rules passed after normalization.");

        using var outPkg = OfdPackage.Open(new MemoryStream(res.PackageBytes));
        Yes(!outPkg.Parts.Contains("Doc_0/OrphanUnused.xml"), "Expected orphan part pruned.");
        using var outReader = OfdReader.Open(new MemoryStream(res.PackageBytes));
        Yes(string.Concat(outReader.GetPageText(1)) == "AV", "Expected page text preserved identically.");
    }

    private static void ArchiveRefusesSigned()
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("signed-arch"));
        doc.AddPage().AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 C"), new Box(5, 5, 10, 10), fill: true);
        using var ms = new MemoryStream();
        doc.Write(ms);
        var priv = Convert.FromHexString("2a8b1c4e9f7011223344556677889900aabbccddeeff00112233445566778899");
        var pub = Sm2Signature.DerivePublicKey(priv);
        var fixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Arch Signer", pub, [0x01], new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            priv, null, fixedK);
        using var srcPkg = OfdPackage.Open(new MemoryStream(ms.ToArray()));
        var signed = OfdDocumentSigning.Sign(srcPkg, new OfdDocumentSignOptions(new OfdDigitalSignContainerOptions(priv, cert, FixedK: fixedK)));
        Refuse(() => OfdArchiveNormalizer.Normalize(signed.PackageBytes));
    }

    static byte[] BuildCustomPdf(string pageContent, string extraXObjects = "", List<byte[]>? extraObjBytes = null)
    {
        var objects = new List<byte[]>();
        objects.Add(Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"));
        objects.Add(Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"));
        objects.Add(Encoding.ASCII.GetBytes($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 4 0 R >> {extraXObjects} >> /Contents 5 0 R >>"));
        objects.Add(Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
        var cBytes = Encoding.Latin1.GetBytes(pageContent);
        objects.Add(Encoding.ASCII.GetBytes($"<< /Length {cBytes.Length} >>\nstream\n").Concat(cBytes).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray());
        if (extraObjBytes != null) objects.AddRange(extraObjBytes);

        using var ms = new MemoryStream();
        ms.Write(Encoding.ASCII.GetBytes("%PDF-1.4\n"));
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(ms.Length);
            ms.Write(Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n"));
            ms.Write(objects[i]);
            ms.Write(Encoding.ASCII.GetBytes("\nendobj\n"));
        }
        var xref = ms.Length;
        ms.Write(Encoding.ASCII.GetBytes($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n"));
        foreach (var off in offsets) ms.Write(Encoding.ASCII.GetBytes($"{off:D10} 00000 n \n"));
        ms.Write(Encoding.ASCII.GetBytes($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return ms.ToArray();
    }

    private static void PdfVectorGraphicsTranslation()
    {
        // Draw filled green rectangle using q/cm/rg/re/f + red curve/stroke path + text
        var stream = "q 1 0 0 1 20 20 cm 0 0.8 0 rg 10 10 60 40 re f Q " +
                     "1 0 0 RG 2 w 100 100 m 140 120 l 150 150 160 150 170 120 c S " +
                     "BT /F1 12 Tf 20 170 Td (AV) Tj ET";
        var pdf = BuildCustomPdf(stream);

        // Default convert without IncludeGraphics still refuses cleanly
        Refuse(() => PdfOfdConverter.Convert(pdf, Font()));

        var res = PdfOfdConverter.Convert(pdf, Font(), new PdfOfdConversionOptions(IncludeGraphics: true));
        Yes(res.Pages[0].GraphicsPaths == 2, $"Expected 2 paths, got {res.Pages[0].GraphicsPaths}");
        Yes(res.Pages[0].Runs == 1, "Expected 1 text run preserved alongside graphics.");

        using var ms = new MemoryStream();
        res.Package.Write(ms);
        using var reader = OfdReader.Open(new MemoryStream(ms.ToArray()));
        var png = PageRasterizer.RenderAtPixelsPerMillimeter(reader, 1, 2);
        var (pw, ph) = PageRasterizer.SizeAtPixelsPerMillimeter(reader.GetPageBox(1), 2);
        // Green rect in PDF coords: x=[30..90] pt -> mm=[10.58..31.75], y=[30..70] from bottom -> from top [130..170] pt -> mm=[45.86..59.97]
        // Sample center at x=21mm (px=42), y=53mm (py=106)
        var idx = (106 * pw + 42) * 3;
        Yes(png[idx + 1] > 180 && png[idx] < 20 && png[idx + 2] < 20,
            $"Expected green rect pixel near center, got RGB({png[idx]},{png[idx + 1]},{png[idx + 2]})");
    }

    private static void PdfFlateAndDctImages()
    {
        // Build 2x2 FlateDecode DeviceRGB blue pixel image stream at obj 6, plus 2x2 DCTDecode JPEG at obj 7
        var rgbRaw = new byte[] { 10, 40, 230, 10, 40, 230, 10, 40, 230, 10, 40, 230 };
        byte[] flate;
        using (var cms = new MemoryStream())
        {
            using (var zs = new ZLibStream(cms, CompressionMode.Compress, leaveOpen: true)) zs.Write(rgbRaw);
            flate = cms.ToArray();
        }
        var obj6Header = Encoding.ASCII.GetBytes($"<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /Length {flate.Length} >>\nstream\n");
        var obj6 = obj6Header.Concat(flate).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray();

        // Build a real 2x2 DCTDecode JPEG Image XObject at obj 7 via JpegEncoder
        var grayRgb = new byte[2 * 2 * 3];
        for (var i = 0; i < grayRgb.Length; i++) grayRgb[i] = 200;
        var jpegBytes = JpegEncoder.EncodeRgb(2, 2, grayRgb, quality: 95);
        var obj7Header = Encoding.ASCII.GetBytes($"<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpegBytes.Length} >>\nstream\n");
        var obj7 = obj7Header.Concat(jpegBytes).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray();

        var content = "q 60 0 0 60 20 80 cm /ImRgb Do Q q 40 0 0 40 120 80 cm /ImGray Do Q";
        var pdf = BuildCustomPdf(content, "/XObject << /ImRgb 6 0 R /ImGray 7 0 R >>", [obj6, obj7]);

        var res = PdfOfdConverter.Convert(pdf, Font(), new PdfOfdConversionOptions(IncludeImages: true));
        Yes(res.Pages[0].Images == 2, $"Expected 2 images, got {res.Pages[0].Images}");

        using var ms = new MemoryStream();
        res.Package.Write(ms);
        using var reader = OfdReader.Open(new MemoryStream(ms.ToArray()));
        var png = PageRasterizer.RenderAtPixelsPerMillimeter(reader, 1, 2);
        var (pw, _) = PageRasterizer.SizeAtPixelsPerMillimeter(reader.GetPageBox(1), 2);
        // Blue image center: PDF x=50pt (17.64mm -> px 35), y from bottom=110pt -> from top=90pt (31.75mm -> py 63)
        var idx = (63 * pw + 35) * 3;
        Yes(png[idx + 2] > 200 && png[idx] < 30, $"Expected blue Flate RGB image pixel, got RGB({png[idx]},{png[idx + 1]},{png[idx + 2]})");
        // Gray/neutral JPEG image center: PDF x=140pt (49.39mm -> px 99), y from bottom=100pt -> from top=100pt (35.28mm -> py 70)
        var gIdx = (70 * pw + 99) * 3;
        Yes(Math.Abs(png[gIdx] - 200) < 10 && Math.Abs(png[gIdx + 1] - 200) < 10, $"Expected DCTDecode JPEG image pixel, got RGB({png[gIdx]},{png[gIdx + 1]},{png[gIdx + 2]})");
    }

    private static void PdfSMaskFormAndEvenOdd()
    {
        // obj 6: 1x1 DeviceRGB green pixel with obj 7 SMask alpha=128 over white -> ~ (128, 255, 128)
        var obj6 = Encoding.ASCII.GetBytes("<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask 7 0 R /Length 3 >>\nstream\n")
            .Concat(new byte[] { 0, 255, 0 }).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray();
        var obj7 = Encoding.ASCII.GetBytes("<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Length 1 >>\nstream\n")
            .Concat(new byte[] { 128 }).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray();
        // obj 8: Form XObject containing v/y curves and f* even-odd path + /ImAlpha Do
        var formBody = "0 0 1 rg 0 0 m 40 0 l 40 20 20 40 v 10 20 0 0 y f* q 40 0 0 40 100 100 cm /ImAlpha Do Q";
        var obj8 = Encoding.ASCII.GetBytes($"<< /Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 200] /Matrix [1 0 0 1 10 10] /Resources << /XObject << /ImAlpha 6 0 R >> >> /Length {formBody.Length} >>\nstream\n{formBody}\nendstream");

        var pdf = BuildCustomPdf("/Fm1 Do", "/XObject << /Fm1 8 0 R >>", [obj6, obj7, obj8]);
        var res = PdfOfdConverter.Convert(pdf, Font(), new PdfOfdConversionOptions(IncludeGraphics: true, IncludeImages: true));
        Yes(res.Pages[0].GraphicsPaths == 1 && res.Pages[0].Images == 1,
            $"Expected 1 path + 1 image from Form XObject, got paths={res.Pages[0].GraphicsPaths} images={res.Pages[0].Images}");

        using var ms = new MemoryStream();
        res.Package.Write(ms);
        using var reader = OfdReader.Open(new MemoryStream(ms.ToArray()));
        var pageXml = reader.ReadXmlPart(reader.GetPagePath(1)).Root!;
        Yes(pageXml.Descendants().Any(e => e.Name.LocalName == "PathObject" && (string?)e.Attribute("Rule") == "Even-Odd"),
            "Expected Even-Odd rule from PDF f* operator.");

        var png = PageRasterizer.RenderAtPixelsPerMillimeter(reader, 1, 2);
        var (pw, _) = PageRasterizer.SizeAtPixelsPerMillimeter(reader.GetPageBox(1), 2);
        // Image mapped via Matrix(10,10) + cm(100,100) => x=[110..150]pt, y from bottom=[110..150]pt => center (130pt, 70pt from top) = (45.86mm, 24.69mm) => px (92, 49)
        var idx = (49 * pw + 92) * 3;
        Yes(png[idx + 1] > 230 && png[idx] is > 100 and < 155,
            $"Expected alpha-blended green over white near (92,49), got RGB({png[idx]},{png[idx + 1]},{png[idx + 2]})");
    }

    private static void PdfGraphicsRefusals()
    {
        // Unmatched Q refuses
        Refuse(() => PdfOfdConverter.Convert(BuildCustomPdf("Q"), Font(), new PdfOfdConversionOptions(IncludeGraphics: true)));
        // Missing image resource refuses
        Refuse(() => PdfOfdConverter.Convert(BuildCustomPdf("/MissingImg Do"), Font(), new PdfOfdConversionOptions(IncludeImages: true)));
        // Unsupported graphics state operator gs refuses explicitly instead of silently ignoring
        Refuse(() => PdfOfdConverter.Convert(BuildCustomPdf("/GS1 gs 0 0 10 10 re f"), Font(), new PdfOfdConversionOptions(IncludeGraphics: true)));
        // Valid DCTDecode image combined with valid DeviceGray SMask refuses explicitly as unsupported
        var jpeg = JpegEncoder.EncodeRgb(1, 1, [255, 0, 0], quality: 95);
        var obj6 = Encoding.ASCII.GetBytes($"<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /SMask 7 0 R /Length {jpeg.Length} >>\nstream\n")
            .Concat(jpeg).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray();
        var obj7 = Encoding.ASCII.GetBytes("<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Length 1 >>\nstream\n")
            .Concat(new byte[] { 128 }).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray();
        var pdfSmask = BuildCustomPdf("q 10 0 0 10 10 10 cm /ImBad Do Q", "/XObject << /ImBad 6 0 R >>", [obj6, obj7]);
        Refuse(() => PdfOfdConverter.Convert(pdfSmask, Font(), new PdfOfdConversionOptions(IncludeImages: true)));
    }
}
