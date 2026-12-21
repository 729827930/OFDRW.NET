using System.Text;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Net;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class OfdrwNetFacadeTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("OfdToolkit reads text, metadata, keyword boxes, and merges/extracts/deletes/rotates pages", ReadEditMergeFlow),
        ("OfdToolkit exports PDF, PNG, JPEG, BMP, SVG, and HTML directly without forcing ZIP output", DirectExportFlow),
        ("OfdToolkit imports images, text, and PDF bytes into valid OFD packages", ImportFlow),
        ("OfdStampPosition computes normal, riding (straddling seam), and keyword stamp specs", StampPositionsFlow),
        ("OfdToolkit signs and validates with PKCS#12, PEM, and external HSM/UKey SM2 callback", SignAndExternalCallbackFlow),
        ("OfdToolkit encrypts/decrypts with password and certificate and runs archive preflight/normalize", CryptoAndArchiveFlow)
    ];

    static readonly byte[] RootPriv = Convert.FromHexString("1111111111111111111111111111111111111111111111111111111111111111");
    static readonly byte[] RootPub = Sm2Signature.DerivePublicKey(RootPriv);
    static readonly byte[] LeafPriv = Convert.FromHexString("3333333333333333333333333333333333333333333333333333333333333333");
    static readonly byte[] LeafPub = Sm2Signature.DerivePublicKey(LeafPriv);
    static readonly byte[] FixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T1 = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T2 = new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static string FontPath() => Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf");

    static byte[] SampleOfd(int pages = 2, string title = "FacadeSample")
    {
        var font = OfdFontLoader.FromFile(FontPath());
        var doc = new FixedDocumentBuilder(new DocumentInfo("facade-" + pages, Title: title), new Box(0, 0, 100, 80));
        var fid = doc.AddEmbeddedFont(font.Name, font.Bytes);
        for (var i = 0; i < pages; i++)
            doc.AddPage().AddText("AV", new Box(10, 15, 20, 10), fid, 5);
        using var ms = new MemoryStream();
        doc.Write(ms);
        return ms.ToArray();
    }

    static void ReadEditMergeFlow()
    {
        var a = SampleOfd(2, "DocA");
        var b = SampleOfd(1, "DocB");
        Eq(2, OfdToolkit.GetPageCount(a));
        Eq("DocA", OfdToolkit.GetDocumentInfo(a).Title);
        Yes(OfdToolkit.ReadText(a).Contains("AV", StringComparison.Ordinal), "Expected AV text.");
        Eq(2, OfdToolkit.FindKeywordPositions(a, ["AV"]).Count);

        var merged = OfdToolkit.MergeBytes([a, b]);
        Eq(3, OfdToolkit.GetPageCount(merged));

        var extracted = OfdToolkit.ExtractPages(merged, [2, 3]);
        Eq(2, OfdToolkit.GetPageCount(extracted));

        var deleted = OfdToolkit.DeletePages(merged, [2]);
        Eq(2, OfdToolkit.GetPageCount(deleted));

        var rotated = OfdToolkit.RotatePages(b, 90);
        using var rr = OfdReader.Open(new MemoryStream(rotated));
        var box = rr.GetPageBox(1);
        Yes(Math.Abs(box.Width - 80) < 0.01 && Math.Abs(box.Height - 100) < 0.01, $"Expected rotated 80x100, got {box.Width}x{box.Height}");
    }

    static void DirectExportFlow()
    {
        var ofd = SampleOfd(2);
        var pdf = OfdToolkit.ToPdfBytes(ofd);
        Yes(Encoding.ASCII.GetString(pdf, 0, 5) == "%PDF-", "Expected PDF header.");

        var pngs = OfdToolkit.ToPngPages(ofd, new OfdImageOptions(Dpi: 50.8));
        Eq(2, pngs.Count);
        Eq(".png", pngs[0].Extension);
        Yes(pngs[0].Width == 200 && pngs[0].Height == 160, $"Expected 200x160 PNG at 2ppm, got {pngs[0].Width}x{pngs[0].Height}");

        var jpegs = OfdToolkit.ToJpegPages(ofd, new OfdImageOptions(Dpi: 50.8, Quality: 85));
        Eq(2, jpegs.Count);
        Yes(jpegs[0].Bytes[0] == 0xFF && jpegs[0].Bytes[1] == 0xD8, "Expected JPEG SOI marker.");

        var bmps = OfdToolkit.ToBmpPages(ofd, new OfdImageOptions(Dpi: 50.8));
        Eq(2, bmps.Count);
        Yes(bmps[0].Bytes[0] == (byte)'B' && bmps[0].Bytes[1] == (byte)'M', "Expected BMP signature.");

        var svgs = OfdToolkit.ToSvgPages(ofd, new OfdSvgOptions(Dpi: 50.8));
        Eq(2, svgs.Count);
        Yes(Encoding.UTF8.GetString(svgs[0].Bytes).Contains("<svg", StringComparison.Ordinal), "Expected SVG root.");

        var html = OfdToolkit.ToHtmlBytes(ofd, new OfdHtmlOptions(WidthPixels: 300));
        Yes(Encoding.UTF8.GetString(html).Contains("data:image/svg+xml;base64,", StringComparison.Ordinal), "Expected HTML preview.");

        var tmpDir = Path.Combine(Path.GetTempPath(), "ofdrw-facade-" + Guid.NewGuid().ToString("N"));
        try
        {
            var srcPath = Path.Combine(tmpDir, "src.ofd");
            Directory.CreateDirectory(tmpDir);
            File.WriteAllBytes(srcPath, ofd);
            var files = OfdToolkit.ToPngFiles(srcPath, Path.Combine(tmpDir, "pngs"), new OfdImageOptions(Dpi: 50.8));
            Eq(2, files.Count);
            Yes(files.All(File.Exists), "Expected written PNG files on disk.");
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
        }
    }

    static void ImportFlow()
    {
        var font = OfdFontLoader.FromFile(FontPath());
        var png = PngEncoder.EncodeRgb(4, 4, new byte[4 * 4 * 3]);
        var fromImg = OfdToolkit.FromImagesToBytes([png, png]);
        Eq(2, OfdToolkit.GetPageCount(fromImg));

        var fromText = OfdToolkit.FromTextToBytes("AV AV AV", font.Bytes, title: "FromText");
        Eq(1, OfdToolkit.GetPageCount(fromText));
        Yes(OfdToolkit.ReadText(fromText).Contains("AV", StringComparison.Ordinal), "Expected text roundtrip.");

        var pdf = BuildSimplePdf("0 0 0.8 rg 10 10 40 20 re f BT /F1 12 Tf 20 60 Td (AV) Tj ET");
        var fromPdf = OfdToolkit.FromPdfToBytes(pdf, font.Bytes, includeGraphics: true, includeImages: true);
        Eq(1, OfdToolkit.GetPageCount(fromPdf));
        Yes(OfdToolkit.ReadText(fromPdf).Contains("AV", StringComparison.Ordinal), "Expected PDF text in converted OFD.");
    }

    static byte[] BuildSimplePdf(string content)
    {
        var objs = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 120] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"
        };
        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (var i = 0; i < objs.Length; i++) { offsets.Add(ms.Position); W($"{i + 1} 0 obj\n{objs[i]}\nendobj\n"); }
        var xref = ms.Position;
        W($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++) W($"{offsets[i]:0000000000} 00000 n \n");
        W($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    static void StampPositionsFlow()
    {
        var ofd = SampleOfd(3);
        using var reader = OfdReader.Open(new MemoryStream(ofd));
        var normal = OfdStampPosition.Normal(reader, 2, 10, 20, 30, 30);
        Eq("sa1", normal.Id);
        Eq(10.0, normal.Boundary.X);

        var riding = OfdStampPosition.Riding(reader, widthMm: 30, heightMm: 30, yMm: 20, rightEdge: true);
        Eq(3, riding.Count);
        Yes(Math.Abs(riding[0].Clip!.Value.X - 0) < 1e-6 && Math.Abs(riding[0].Clip!.Value.Width - 10) < 1e-6, "Slice 0 clip mismatch.");
        Yes(Math.Abs(riding[1].Clip!.Value.X - 10) < 1e-6 && Math.Abs(riding[2].Clip!.Value.X - 20) < 1e-6, "Slice 1/2 clip mismatch.");

        var kwSpecs = OfdStampPosition.FromKeyword(reader, "AV", widthMm: 20, heightMm: 20);
        Eq(3, kwSpecs.Count);
    }

    static void SignAndExternalCallbackFlow()
    {
        var ofd = SampleOfd(1);
        var root = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Facade Root CA", RootPub, [0x01], T0, T2, IsCa: true, PathLenConstraint: 1,
                KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageCrlSign),
            RootPriv, null, FixedK);
        var leaf = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Facade Signer", LeafPub, [0x02], T0, T2, IsCa: false,
                KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            RootPriv, root, FixedK);
        var trust = new OfdTrustVerificationOptions([root], ValidationTimeUtc: T1);

        // 1. PKCS#12
        var p12 = Pkcs12Tools.ExportSm2Pkcs12(LeafPriv, leaf, "testpw");
        var signedP12 = OfdToolkit.SignWithPkcs12(ofd, p12, "testpw");
        var repP12 = OfdToolkit.ValidateSignatures(signedP12.PackageBytes, trust);
        Yes(repP12.AllValid && repP12.CertificateTrustStatus == "VERIFIED", $"PKCS#12 sign/validate failed: {repP12.CertificateTrustStatus}");

        // 2. PEM
        var signedPem = OfdToolkit.SignWithPem(ofd, PemLoader.ExportPrivateKeyPkcs8Pem(LeafPriv), PemLoader.ExportCertificatePem(leaf));
        var repPem = OfdToolkit.ValidateSignatures(signedPem.PackageBytes, trust);
        Yes(repPem.AllValid && repPem.CertificateTrustStatus == "VERIFIED", $"PEM sign/validate failed: {repPem.CertificateTrustStatus}");

        // 3. External HSM/UKey SM2 callback (zero raw private key passed to OfdDocumentSigning)
        var callbackInvoked = false;
        var ext = new OfdExternalSm2SignContainerOptions(leaf, digest =>
        {
            callbackInvoked = true;
            return Sm2Signature.Sign(LeafPriv, digest, Sm2Signature.DefaultUserId);
        });
        var signedExt = OfdToolkit.SignWithExternalSigner(ofd, ext);
        Yes(callbackInvoked, "External signer callback was not invoked.");
        var repExt = OfdToolkit.ValidateSignatures(signedExt.PackageBytes, trust);
        Yes(repExt.AllValid && repExt.CertificateTrustStatus == "VERIFIED", $"External signer validate failed: {repExt.CertificateTrustStatus}");
    }

    static void CryptoAndArchiveFlow()
    {
        var ofd = SampleOfd(1);
        var encPw = OfdToolkit.EncryptWithPassword(ofd, "Pass123!");
        var decPw = OfdToolkit.DecryptWithPassword(encPw, "Pass123!");
        Yes(OfdToolkit.ReadText(decPw).Contains("AV", StringComparison.Ordinal), "Password decrypt roundtrip failed.");

        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Enc User", LeafPub, [0x09], T0, T2), RootPriv, null, FixedK);
        var encCert = OfdToolkit.EncryptWithCertificate(ofd, cert);
        var decCert = OfdToolkit.DecryptWithPrivateKey(encCert, LeafPriv);
        Yes(OfdToolkit.ReadText(decCert).Contains("AV", StringComparison.Ordinal), "Cert decrypt roundtrip failed.");

        var norm = OfdToolkit.NormalizeArchive(decPw);
        var check = OfdToolkit.CheckArchive(norm.PackageBytes);
        Eq(24, check.Rules.Count);
        Yes(norm.AppliedActions.Count > 0, "Expected archive normalization action.");
    }
}
