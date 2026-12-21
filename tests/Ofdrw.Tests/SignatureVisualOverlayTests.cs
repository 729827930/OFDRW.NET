using System.Text;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class SignatureVisualOverlayTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("Signed OFD export still refuses without FlattenSignatures consent across PNG/JPEG/BMP/PDF/SVG/HTML", DefaultRefusalPreserved),
        ("FlattenSignatures composites SES v4 & v1 RGBA seal pictures onto target PageRef PNG with Clip support", PngAndRotationOverlay),
        ("FlattenSignatures emits PDF XObject/SMask, SVG data-URI <image>, and HTML preview cleanly", PdfSvgHtmlOverlay),
        ("Digital GBT35275 without StampAnnot passes with FlattenSignatures while GBT35275 with StampAnnot or bad image refuses", EdgeCasesAndRefusals)
    ];

    static readonly byte[] SignerPriv = Convert.FromHexString("2a8b1c4e9f7011223344556677889900aabbccddeeff00112233445566778899");
    static readonly byte[] SignerPub = Sm2Signature.DerivePublicKey(SignerPriv);
    static readonly byte[] FixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T2 = new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Refuse(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is NotSupportedException or InvalidDataException or ArgumentException) { return; }
        throw new Exception("Expected bounded visual signature overlay refusal.");
    }

    static string DecompressPdfStreams(byte[] pdfBytes)
    {
        var text = Encoding.Latin1.GetString(pdfBytes);
        var sb = new StringBuilder();
        var pos = 0;
        while ((pos = text.IndexOf("stream\n", pos, StringComparison.Ordinal)) >= 0)
        {
            var start = pos + 7;
            var end = text.IndexOf("\nendstream", start, StringComparison.Ordinal);
            if (end < 0) break;
            try
            {
                using var ms = new MemoryStream(pdfBytes, start, end - start);
                using var zlib = new System.IO.Compression.ZLibStream(ms, System.IO.Compression.CompressionMode.Decompress);
                using var outMs = new MemoryStream();
                zlib.CopyTo(outMs);
                sb.AppendLine(Encoding.Latin1.GetString(outMs.ToArray()));
            }
            catch { }
            pos = end + 10;
        }
        return sb.ToString();
    }

    static byte[] RedRgbaPng()
    {
        // 4x4 RGBA: opaque red center/all, semi-transparent corners to exercise SMask & alpha blend
        var rgba = new byte[4 * 4 * 4];
        for (var i = 0; i < 16; i++)
        {
            rgba[i * 4] = 220;
            rgba[i * 4 + 1] = 20;
            rgba[i * 4 + 2] = 20;
            rgba[i * 4 + 3] = (byte)(i == 0 ? 128 : 255);
        }
        return PngEncoder.EncodeRgba(4, 4, rgba);
    }

    static (byte[] SignedOfd, byte[] UnsignedOfd) BuildSignedPair(Box? clip = null, bool useV1 = false)
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("stamp-vis-310", Title: "印章外观叠加"), new Box(0, 0, 100, 80));
        var p1 = doc.AddPage();
        p1.AddPath(PathData.Parse("M 10 10 L 40 10 L 40 20 L 10 20 C"), new Box(10, 10, 30, 10), fill: true, fillColor: new RgbColor(20, 60, 180));
        doc.AddPage().AddPath(PathData.Parse("M 10 10 L 40 10 L 40 20 L 10 20 C"), new Box(10, 10, 30, 10), fill: true, fillColor: new RgbColor(20, 140, 60));
        using var ms = new MemoryStream();
        doc.Write(ms);
        var unsignedBytes = ms.ToArray();

        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Synthetic Seal Overlay", SignerPub, [0x01], T0, T2), SignerPriv, null, FixedK);
        byte[] sealDer;
        if (useV1)
        {
            var sealInfoV1 = new SesSealInfo(
                new SesHeader("ES", 1, "OFDRW.NET"),
                "ES-VIS-V1",
                new SesProperty(1, "可视化印章V1", 1, "260101000000Z", "260101000000Z", "360101000000Z", [cert]),
                new SesPicture("png", RedRgbaPng(), 30, 30),
                []);
            sealDer = OfdDocumentSigning.CreateSignedSealV1(sealInfoV1, cert, SignerPriv, FixedK);
        }
        else
        {
            var sealInfo = new SesV4SealInfo(
                new SesHeader("ES", 4, "OFDRW.NET"),
                "ES-VIS-001",
                new SesV4Property(1, "可视化印章", 1, [cert], [], "20260101000000Z", "20260101000000Z", "20360101000000Z"),
                new SesPicture("png", RedRgbaPng(), 30, 30),
                []);
            sealDer = OfdDocumentSigning.CreateSignedSealV4(sealInfo, cert, SignerPriv, FixedK);
        }

        using var srcPkg = OfdPackage.Open(new MemoryStream(unsignedBytes));
        var signRes = OfdDocumentSigning.Sign(srcPkg, new OfdDocumentSignOptions(
            new OfdSesSignContainerOptions(sealDer, SignerPriv, cert, TimeInfo: useV1 ? "261117120000Z" : "20261117120000Z", FixedK: FixedK),
            StampAnnots: [new OfdStampAnnotSpec("sa1", p1.Id.ToString(), new Box(50, 30, 30, 30), clip)]));
        return (signRes.PackageBytes, unsignedBytes);
    }

    private static void DefaultRefusalPreserved()
    {
        var (signedBytes, unsignedBytes) = BuildSignedPair();
        using var signed = OfdReader.Open(new MemoryStream(signedBytes));
        Refuse(() => PdfExporter.Build(signed));
        Refuse(() => SvgPageExporter.Build(signed, 1));
        Refuse(() => HtmlExporter.Build(signed));
        Refuse(() => CanvasPngExporter.Build(signed));
        Refuse(() => CanvasJpegExporter.Build(signed));
        Refuse(() => CanvasBmpExporter.Build(signed));

        // Unsigned export must remain untouched
        using var unsigned = OfdReader.Open(new MemoryStream(unsignedBytes));
        var p1 = CanvasPngExporter.Build(unsigned, new CanvasPngOptions { PixelsPerMillimeter = 2 });
        var p2 = CanvasPngExporter.Build(unsigned, new CanvasPngOptions { PixelsPerMillimeter = 2, FlattenSignatures = true });
        Yes(p1[0].GetPngBytes().AsSpan().SequenceEqual(p2[0].GetPngBytes()), "Unsigned PNG output changed with FlattenSignatures.");
    }

    private static void PngAndRotationOverlay()
    {
        var (signedBytes, _) = BuildSignedPair(clip: new Box(0, 0, 15, 30));
        using var reader = OfdReader.Open(new MemoryStream(signedBytes));

        var pngs = CanvasPngExporter.Build(reader, new CanvasPngOptions(PixelsPerMillimeter: 2) { FlattenSignatures = true });
        Yes(pngs.Count == 2, "Expected 2 pages.");

        // Page 1 (200x160 pixels at 2 ppm): Stamp Boundary (50..80, 30..60) with Clip(0, 0, 15, 30) -> stamped in x=[100..130), y=[60..120), unclipped x>=132 stays white!
        var p1 = PngImage.Decode(pngs[0].GetPngBytes());
        Yes(p1.Width == 200 && p1.Height == 160, "Unexpected p1 size.");
        var insideIdx = (90 * p1.Width + 115) * 4; // mm (57.5, 45) -> inside red seal
        var clippedOutIdx = (90 * p1.Width + 140) * 4; // mm (70, 45) -> inside Boundary but clipped out!
        Yes(p1.Rgba[insideIdx] > 180 && p1.Rgba[insideIdx + 1] < 50, $"Expected red seal pixel inside Clip, got R={p1.Rgba[insideIdx]},G={p1.Rgba[insideIdx + 1]}.");
        Yes(p1.Rgba[clippedOutIdx] == 255 && p1.Rgba[clippedOutIdx + 1] == 255, "Pixel outside StampAnnot Clip should stay white.");

        // Page 2 has no StampAnnot: should not have red stamp pixels at (115, 90)
        var p2 = PngImage.Decode(pngs[1].GetPngBytes());
        var p2Idx = (90 * p2.Width + 115) * 4;
        Yes(p2.Rgba[p2Idx] == 255 && p2.Rgba[p2Idx + 1] == 255, "Unstamped page 2 should remain clean.");

        // Quarter-turn rotated JPEG & BMP export also succeed with stamp compositing
        var jpegs = CanvasJpegExporter.Build(reader, new CanvasJpegOptions(PixelsPerMillimeter: 2, Rotation: 90) { FlattenSignatures = true });
        var bmps = CanvasBmpExporter.Build(reader, new CanvasBmpOptions(PixelsPerMillimeter: 2, Rotation: 180) { FlattenSignatures = true });
        Yes(jpegs[0].Info.Width == 160 && bmps[0].Info.Width == 200, "Rotated JPEG/BMP export dimensions mismatch.");

        // Also exercise SES v1 seal visual overlay end-to-end
        var (signedV1Bytes, _) = BuildSignedPair(clip: new Box(0, 0, 15, 30), useV1: true);
        using var v1Reader = OfdReader.Open(new MemoryStream(signedV1Bytes));
        var v1Pngs = CanvasPngExporter.Build(v1Reader, new CanvasPngOptions(PixelsPerMillimeter: 2) { FlattenSignatures = true });
        var v1P1 = PngImage.Decode(v1Pngs[0].GetPngBytes());
        var v1InsideIdx = (90 * v1P1.Width + 115) * 4;
        var v1ClippedOutIdx = (90 * v1P1.Width + 140) * 4;
        Yes(v1P1.Rgba[v1InsideIdx] > 180 && v1P1.Rgba[v1InsideIdx + 1] < 50, $"SES v1 seal pixel missing inside Clip, got R={v1P1.Rgba[v1InsideIdx]},G={v1P1.Rgba[v1InsideIdx + 1]}.");
        Yes(v1P1.Rgba[v1ClippedOutIdx] == 255 && v1P1.Rgba[v1ClippedOutIdx + 1] == 255, "SES v1 pixel outside Clip should stay white.");
    }

    private static void PdfSvgHtmlOverlay()
    {
        var (signedBytes, _) = BuildSignedPair(clip: new Box(2, 2, 20, 20));
        using var reader = OfdReader.Open(new MemoryStream(signedBytes));

        var pdfBytes = PdfExporter.BuildWithOptions(reader, new PdfExportOptions { FlattenSignatures = true });
        var pdfText = Encoding.Latin1.GetString(pdfBytes);
        Yes(pdfText.Contains("/StampIm1 ", StringComparison.Ordinal), "PDF missing /StampIm1 XObject resource.");
        Yes(pdfText.Contains("/SMask", StringComparison.Ordinal), "PDF missing /SMask for RGBA seal image.");
        Yes(DecompressPdfStreams(pdfBytes).Contains("/StampIm1 Do", StringComparison.Ordinal), "PDF content stream missing /StampIm1 Do.");

        var svgBytes = SvgPageExporter.Build(reader, 1, new SvgPageOptions(PixelsPerMillimeter: 4) { FlattenSignatures = true });
        var svgText = Encoding.UTF8.GetString(svgBytes);
        Yes(svgText.Contains("<image ", StringComparison.Ordinal) && svgText.Contains("data:image/png;base64,", StringComparison.Ordinal),
            "SVG page 1 missing embedded stamp <image>.");
        Yes(svgText.Contains("clipPath", StringComparison.Ordinal), "SVG stamp Clip missing clipPath.");

        var htmlBytes = HtmlExporter.Build(reader, new HtmlExportOptions { WidthPixels = 400, FlattenSignatures = true });
        Yes(Encoding.UTF8.GetString(htmlBytes).Contains("data:image/svg+xml;base64,", StringComparison.Ordinal), "HTML export failed.");
    }

    private static void EdgeCasesAndRefusals()
    {
        // Digital GBT35275 signature with 0 StampAnnots exports cleanly with FlattenSignatures=true
        var doc = new FixedDocumentBuilder(new DocumentInfo("gb35275-only"));
        var p1 = doc.AddPage();
        p1.AddPath(PathData.Parse("M 0 0 L 20 0 L 20 10 C"), new Box(5, 5, 20, 10), fill: true);
        using var ms = new MemoryStream();
        doc.Write(ms);
        var cert = OfdCertificateTrust.CreateSignedCertificate(new OfdCertificateSpec("Signer", SignerPub, [0x01], T0, T2), SignerPriv, null, FixedK);
        using var srcPkg = OfdPackage.Open(new MemoryStream(ms.ToArray()));
        var digital = OfdDocumentSigning.Sign(srcPkg, new OfdDocumentSignOptions(new OfdDigitalSignContainerOptions(SignerPriv, cert, FixedK: FixedK)));
        using var digitalReader = OfdReader.Open(new MemoryStream(digital.PackageBytes));
        Yes(PdfExporter.BuildWithOptions(digitalReader, new PdfExportOptions { FlattenSignatures = true }).Length > 100, "Digital signature without stamps should export.");

        // GBT35275 declaring a StampAnnot without SESeal visual image must refuse cleanly
        using var srcPkg2 = OfdPackage.Open(new MemoryStream(ms.ToArray()));
        var digitalStamp = OfdDocumentSigning.Sign(srcPkg2, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions(SignerPriv, cert, FixedK: FixedK),
            StampAnnots: [new OfdStampAnnotSpec("bad1", p1.Id.ToString(), new Box(10, 10, 20, 20))]));
        using var badReader = OfdReader.Open(new MemoryStream(digitalStamp.PackageBytes));
        Refuse(() => PdfExporter.BuildWithOptions(badReader, new PdfExportOptions { FlattenSignatures = true }));
    }
}
