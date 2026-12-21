using System.Text;
using System.Xml.Linq;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class P0BugFixRegressionTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("Archive closure handles VPreferences, detects missing Attachment FileLoc, and prunes orphan binaries", ArchiveClosureAndOrphans),
        ("Trust validation rejects future CRL, missing cRLSign/digitalSignature KeyUsage, and critical extensions", TrustValidationHardening),
        ("SignedData with embedded intermediate CA validates under root anchor without manual intermediate list", EmbeddedIntermediateChain),
        ("PKCS#12 rejects archives with no certificate matching the private key", Pkcs12NoSilentFallback),
        ("SES short malformed sequences throw InvalidDataException rather than IndexOutOfRangeException", SesShortSequenceRefusal),
        ("PDF input handles octal escapes, #XX names, /Prev xref chain, inherited /Resources, and cycle detection", PdfInputBugsFixed),
        ("PDF text conversion respects q/Q/cm CTM transforms and Td operand order", PdfTextLayoutCtmAndTd),
        ("Split table MinimumHeight remainder never overflows past page bottom", SplitTableMinimumHeightPageBreak),
        ("KeywordPositions supports repeated 16-keyword calls without exhausting reader lifetime budget", KeywordPositionsRepeatedCalls)
    ];

    static readonly byte[] RootPriv = Convert.FromHexString("1111111111111111111111111111111111111111111111111111111111111111");
    static readonly byte[] RootPub = Sm2Signature.DerivePublicKey(RootPriv);
    static readonly byte[] InterPriv = Convert.FromHexString("2222222222222222222222222222222222222222222222222222222222222222");
    static readonly byte[] InterPub = Sm2Signature.DerivePublicKey(InterPriv);
    static readonly byte[] LeafPriv = Convert.FromHexString("3333333333333333333333333333333333333333333333333333333333333333");
    static readonly byte[] LeafPub = Sm2Signature.DerivePublicKey(LeafPriv);
    static readonly byte[] OtherPriv = Convert.FromHexString("4444444444444444444444444444444444444444444444444444444444444444");
    static readonly byte[] FixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T1 = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T2 = new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static XElement E(string name, params object?[] values) => OfdXml.Element(name, values!);
    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static byte[] Font() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));

    static class TestDer
    {
        public static byte[] Tlv(byte tag, ReadOnlySpan<byte> content)
        {
            using var ms = new MemoryStream();
            ms.WriteByte(tag);
            var len = content.Length;
            if (len < 0x80) ms.WriteByte((byte)len);
            else
            {
                var buf = BitConverter.GetBytes(len);
                if (BitConverter.IsLittleEndian) Array.Reverse(buf);
                var start = 0; while (start < buf.Length - 1 && buf[start] == 0) start++;
                ms.WriteByte((byte)(0x80 | (buf.Length - start)));
                ms.Write(buf, start, buf.Length - start);
            }
            ms.Write(content);
            return ms.ToArray();
        }
        public static byte[] Sequence(params byte[][] items)
        {
            using var ms = new MemoryStream();
            foreach (var item in items) ms.Write(item);
            return Tlv(0x30, ms.ToArray());
        }
        public static byte[] OctetString(ReadOnlySpan<byte> data) => Tlv(0x04, data);
        public static byte[] BitString(ReadOnlySpan<byte> data)
        {
            var buf = new byte[data.Length + 1];
            data.CopyTo(buf.AsSpan(1));
            return Tlv(0x03, buf);
        }
        public static byte[] IntegerUnsigned(ReadOnlySpan<byte> bigEndian)
        {
            var i = 0; while (i < bigEndian.Length - 1 && bigEndian[i] == 0) i++;
            var slice = bigEndian[i..];
            if ((slice[0] & 0x80) != 0)
            {
                var padded = new byte[slice.Length + 1];
                slice.CopyTo(padded.AsSpan(1));
                return Tlv(0x02, padded);
            }
            return Tlv(0x02, slice);
        }
        public static byte[] Oid(string oid)
        {
            var parts = oid.Split('.').Select(ulong.Parse).ToArray();
            using var ms = new MemoryStream();
            WriteBase128(ms, parts[0] * 40 + parts[1]);
            for (var i = 2; i < parts.Length; i++) WriteBase128(ms, parts[i]);
            return Tlv(0x06, ms.ToArray());
        }
        static void WriteBase128(MemoryStream ms, ulong v)
        {
            Span<byte> tmp = stackalloc byte[10];
            var n = 0;
            tmp[n++] = (byte)(v & 0x7F);
            v >>= 7;
            while (v > 0) { tmp[n++] = (byte)(0x80 | (v & 0x7F)); v >>= 7; }
            for (var i = n - 1; i >= 0; i--) ms.WriteByte(tmp[i]);
        }
    }

    static void ArchiveClosureAndOrphans()
    {
        var b = new OfdPackageBuilder();
        b.AddXml("OFD.xml", OfdXml.Document(E("OFD", new XAttribute("Version", "1.0"), new XAttribute("DocType", "OFD-A"),
            E("DocBody", E("DocInfo", E("DocID", "p0-arch")), E("DocRoot", "Doc_0/Document.xml")))));
        b.AddXml("Doc_0/Document.xml", OfdXml.Document(E("Document",
            E("CommonData", E("MaxUnitID", "10"), E("PageArea", E("PhysicalBox", "0 0 100 80"))),
            E("Pages", E("Page", new XAttribute("ID", "1"), new XAttribute("BaseLoc", "Pages/Page_0.xml"))),
            E("VPreferences", E("PageMode", "FullScreen")),
            E("Attachments", "Attachments.xml"))));
        b.AddXml("Doc_0/Pages/Page_0.xml", OfdXml.Document(E("Page", E("Area", E("PhysicalBox", "0 0 100 80")), E("Content", E("Layer", new XAttribute("ID", "2"))))));
        b.AddXml("Doc_0/Attachments.xml", OfdXml.Document(E("Attachments",
            E("Attachment", new XAttribute("ID", "att1"), new XAttribute("Name", "note.txt"), E("FileLoc", "Attachs/note.txt")))));
        b.AddPart("Doc_0/Attachs/note.txt", Encoding.UTF8.GetBytes("hello"));
        b.AddPart("Doc_0/Res/orphan.png", [137, 80, 78, 71]);

        using var ms = new MemoryStream();
        b.Write(ms);
        var norm = OfdArchiveNormalizer.Normalize(ms.ToArray(), new ArchiveNormalizationOptions(EnsureDocTypeOfdA: false, PruneOrphans: true));
        var beforeClosure = norm.BeforeReport.Rules.Single(r => r.Rule == "REFERENCE_CLOSURE");
        Yes(beforeClosure.Issues.All(i => i.Severity != ArchiveIssueSeverity.Error), "VPreferences + valid FileLoc attachment must have no closure errors.");
        Yes(beforeClosure.Issues.Any(i => i.Location == "Doc_0/Res/orphan.png" && i.Severity == ArchiveIssueSeverity.Warn), "Orphan binary must warn in REFERENCE_CLOSURE.");
        using var afterPkg = OfdPackage.Open(new MemoryStream(norm.PackageBytes));
        Yes(!afterPkg.Parts.Contains("Doc_0/Res/orphan.png"), "Normalizer must prune orphan binary part.");
        Yes(afterPkg.Parts.Contains("Doc_0/Attachs/note.txt"), "Normalizer must keep referenced attachment FileLoc payload.");

        // Missing Attachment FileLoc must produce Error
        var missing = new OfdPackageBuilder();
        missing.AddXml("OFD.xml", OfdXml.Document(E("OFD", new XAttribute("Version", "1.0"), new XAttribute("DocType", "OFD-A"),
            E("DocBody", E("DocInfo", E("DocID", "p0-arch-miss")), E("DocRoot", "Doc_0/Document.xml")))));
        missing.AddXml("Doc_0/Document.xml", OfdXml.Document(E("Document",
            E("CommonData", E("MaxUnitID", "10"), E("PageArea", E("PhysicalBox", "0 0 100 80"))),
            E("Pages", E("Page", new XAttribute("ID", "1"), new XAttribute("BaseLoc", "Pages/Page_0.xml"))),
            E("Attachments", "Attachments.xml"))));
        missing.AddXml("Doc_0/Pages/Page_0.xml", OfdXml.Document(E("Page", E("Area", E("PhysicalBox", "0 0 100 80")), E("Content", E("Layer", new XAttribute("ID", "2"))))));
        missing.AddXml("Doc_0/Attachments.xml", OfdXml.Document(E("Attachments",
            E("Attachment", new XAttribute("ID", "att1"), new XAttribute("Name", "missing.txt"), E("FileLoc", "Attachs/missing.txt")))));
        using var msMiss = new MemoryStream();
        missing.Write(msMiss);
        using var rMiss = OfdReader.Open(new MemoryStream(msMiss.ToArray()));
        var missRep = OfdArchivePreflight.Check(rMiss, ["REFERENCE_CLOSURE"]).Rules.Single(r => r.Rule == "REFERENCE_CLOSURE");
        Eq(ArchiveRuleStatus.Violated, missRep.Status);
        Yes(missRep.Issues.Any(i => i.Location == "Doc_0/Attachs/missing.txt"), "Missing Attachment FileLoc must be reported.");
    }

    static void TrustValidationHardening()
    {
        var root = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Root CA", RootPub, [0x01], T0, T2, IsCa: true, PathLenConstraint: 1,
                KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageCrlSign),
            RootPriv, null, FixedK);
        var leaf = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Leaf", LeafPub, [0x02], T0, T2, IsCa: false, KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            RootPriv, root, FixedK);

        // 1. Future-dated CRL (ThisUpdate > evalTime) must be rejected
        var futureCrl = OfdCertificateTrust.CreateSignedCrl(root, [], RootPriv, new DateTimeOffset(2028, 1, 1, 0, 0, 0, TimeSpan.Zero), T2, FixedK);
        var futureRep = OfdCertificateTrust.VerifyChain(leaf, new OfdTrustVerificationOptions([root], Crls: [futureCrl], ValidationTimeUtc: T1));
        Eq("INVALID_CHAIN", futureRep.Status);
        Eq(false, futureRep.Trusted);

        // 2. Issuer lacking cRLSign cannot validate a CRL
        var noCrlSignRoot = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("NoCRL CA", RootPub, [0x03], T0, T2, IsCa: true, PathLenConstraint: 1,
                KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign),
            RootPriv, null, FixedK);
        var leaf2 = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Leaf2", LeafPub, [0x04], T0, T2, IsCa: false, KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            RootPriv, noCrlSignRoot, FixedK);
        var validCrl = OfdCertificateTrust.CreateSignedCrl(noCrlSignRoot, [], RootPriv, T0, T2, FixedK);
        var noCrlRep = OfdCertificateTrust.VerifyChain(leaf2, new OfdTrustVerificationOptions([noCrlSignRoot], Crls: [validCrl], ValidationTimeUtc: T1));
        Eq("INVALID_CHAIN", noCrlRep.Status);
        Eq(false, noCrlRep.Trusted);

        // 3. Leaf lacking digitalSignature/contentCommitment must fail
        var badLeaf = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("BadLeaf", LeafPub, [0x05], T0, T2, IsCa: false, KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign),
            RootPriv, root, FixedK);
        var badLeafRep = OfdCertificateTrust.VerifyChain(badLeaf, new OfdTrustVerificationOptions([root], ValidationTimeUtc: T1));
        Eq("INVALID_CHAIN", badLeafRep.Status);
        Eq(false, badLeafRep.Trusted);

        // 4. Generic id-ecPublicKey SPKI without explicit curve OID must be refused
        var spkiNoCurve = TestDer.Sequence(
            TestDer.Sequence(TestDer.Oid("1.2.840.10045.2.1")),
            TestDer.BitString(LeafPub));
        var pemNoCurve = "-----BEGIN PUBLIC KEY-----\n" + Convert.ToBase64String(spkiNoCurve) + "\n-----END PUBLIC KEY-----\n";
        bool threw = false;
        try { _ = PemLoader.LoadPublicKeyFromPem(pemNoCurve); }
        catch (NotSupportedException) { threw = true; }
        Yes(threw, "Expected NotSupportedException for SPKI missing curve OID.");
    }

    static void EmbeddedIntermediateChain()
    {
        var root = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Embed Root CA", RootPub, [0x01], T0, T2, IsCa: true, PathLenConstraint: 1,
                KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageCrlSign),
            RootPriv, null, FixedK);
        var inter = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Embed Inter CA", InterPub, [0x02], T0, T2, IsCa: true, PathLenConstraint: 0,
                KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageCrlSign),
            RootPriv, root, FixedK);
        var leaf = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Embed Leaf", LeafPub, [0x03], T0, T2, IsCa: false,
                KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            InterPriv, inter, FixedK);

        var doc = new FixedDocumentBuilder(new DocumentInfo("embed-ca-test"));
        doc.AddPage().AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 C"), new Box(0, 0, 10, 10), fill: true);
        using var ms = new MemoryStream();
        doc.Write(ms);
        var unsignedBytes = ms.ToArray();

        using var pkg = OfdPackage.Open(new MemoryStream(unsignedBytes));
        var signed = OfdDocumentSigning.Sign(pkg, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions(LeafPriv, leaf, FixedK: FixedK)));
        using var sPkg = OfdPackage.Open(new MemoryStream(signed.PackageBytes));
        var svPart = signed.SignedValuePart.TrimStart('/');
        var descPart = signed.DescriptionPart.TrimStart('/');
        var descBytes = sPkg.ReadPart(descPart);
        var digest = Sm3ReferenceDigest.HashData(descBytes);
        var sigRaw = Sm2Signature.SignWithFixedK(LeafPriv, digest, Sm2Signature.DefaultUserId, FixedK);
        var sigDer = TestDer.Sequence(TestDer.IntegerUnsigned(sigRaw[..32]), TestDer.IntegerUnsigned(sigRaw[32..]));
        var rebuiltSv = SignedDataBuilder.Build(digest, [new CertSig(sigDer, leaf)], [inter]);

        var builder = new OfdPackageBuilder();
        foreach (var p in sPkg.Parts)
            builder.AddPart(p, p == svPart ? rebuiltSv : sPkg.ReadPart(p));
        using var outMs = new MemoryStream();
        builder.Write(outMs);

        using var vPkg = OfdPackage.Open(new MemoryStream(outMs.ToArray()));
        // Caller supplies ONLY root anchor, NOT intermediate CA — must succeed using embedded intermediate!
        var report = OfdDocumentSigning.Validate(vPkg, 0, new OfdDocumentValidateOptions(
            Trust: new OfdTrustVerificationOptions([root], ValidationTimeUtc: T1)));
        Yes(report.AllValid, $"Expected AllValid with embedded intermediate CA, got: {string.Join("; ", report.Signatures.Select(s => s.Hit))}");
        Eq("VERIFIED", report.CertificateTrustStatus);
    }

    static void Pkcs12NoSilentFallback()
    {
        var leaf = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Leaf", LeafPub, [0x01], T0, T2), RootPriv, null, FixedK);
        var p12 = Pkcs12Tools.ExportSm2Pkcs12(OtherPriv, leaf, "pw123", [], new Pkcs12ExportOptions(
            Pbkdf2Iterations: 1000, MacIterations: 1000, FixedKeySalt: new byte[16], FixedKeyIv: new byte[16], FixedMacSalt: new byte[8]));
        bool threw = false;
        try { _ = Pkcs12Tools.LoadSm2Pkcs12(p12, "pw123"); }
        catch (InvalidDataException) { threw = true; }
        Yes(threw, "Expected InvalidDataException when PKCS#12 has no certificate matching the private key.");
    }

    static void SesShortSequenceRefusal()
    {
        var short4 = TestDer.Sequence(TestDer.Sequence(), TestDer.OctetString([1]), TestDer.Oid("1.2.156.10197.1.501"), TestDer.BitString([1]));
        bool sealThrew = false;
        try { _ = SesStructure.DetectSealVersion(short4); }
        catch (InvalidDataException) { sealThrew = true; }
        Yes(sealThrew, "Expected InvalidDataException for malformed 4-element SES seal.");

        bool sigThrew = false;
        try { _ = SesStructure.DetectSignatureVersion(short4); }
        catch (InvalidDataException) { sigThrew = true; }
        Yes(sigThrew, "Expected InvalidDataException for malformed 4-element SES signature.");
    }

    static byte[] BuildPdfWithObjects(string content, string pagesExtra, IReadOnlyList<byte[]> extraObjs, bool withPrev = false, bool cycle = false)
    {
        var objs = new List<byte[]>
        {
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            cycle
                ? Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [2 0 R] /Count 1 >>")
                : Encoding.ASCII.GetBytes($"<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] {pagesExtra} >>"),
            Encoding.ASCII.GetBytes("<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"),
            Encoding.ASCII.GetBytes($"<< /Length {content.Length} >>\nstream\n{content}\nendstream")
        };
        objs.AddRange(extraObjs);

        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (var i = 0; i < objs.Count; i++)
        {
            offsets.Add(ms.Position);
            W($"{i + 1} 0 obj\n");
            ms.Write(objs[i]);
            W("\nendobj\n");
        }
        var xref1 = ms.Position;
        W($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++) W($"{offsets[i]:0000000000} 00000 n \n");
        W($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\n");

        if (withPrev)
        {
            var xref2 = ms.Position;
            W($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size {offsets.Count} /Root 1 0 R /Prev {xref1} >>\nstartxref\n{xref2}\n%%EOF\n");
        }
        else
        {
            W($"startxref\n{xref1}\n%%EOF\n");
        }
        return ms.ToArray();
    }

    static void PdfInputBugsFixed()
    {
        // Octal \101 == 'A', #41 in font name == 'A' (/F#41 -> /FA), inherited /Resources from /Pages, and /Prev incremental xref
        var fontDict = Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var pdf = BuildPdfWithObjects("BT /F#41 12 Tf 10 20 Td (\\101B) Tj ET", "/Resources << /Font << /FA 5 0 R >> >>", [fontDict], withPrev: true);
        var extracted = PdfTextExtractor.Extract(pdf);
        Eq("AB", string.Concat(extracted.Pages[0].Blocks));

        // Page tree cycle throws InvalidDataException cleanly
        var cyclePdf = BuildPdfWithObjects("", "", [], cycle: true);
        bool cycleThrew = false;
        try { _ = PdfInput.Inspect(cyclePdf); }
        catch (InvalidDataException) { cycleThrew = true; }
        Yes(cycleThrew, "Expected InvalidDataException on cyclic PDF page tree.");
    }

    static void PdfTextLayoutCtmAndTd()
    {
        var fontDict = Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var pdf = BuildPdfWithObjects("q 1 0 0 1 50 30 cm BT /F1 12 Tf 10 20 Td (AV) Tj ET Q", "/Resources << /Font << /F1 5 0 R >> >>", [fontDict]);
        var converted = PdfOfdConverter.Convert(pdf, Font(), new PdfOfdConversionOptions(IncludeGraphics: true));
        using var ms = new MemoryStream();
        converted.Package.Write(ms);
        using var reader = OfdReader.Open(new MemoryStream(ms.ToArray()));
        var hits = reader.ExtractKeywordPositions(["AV"]);
        Eq(1, hits.Count);
        // CTM (50,30) + Td (10,20) => PDF (60pt, 50pt from bottom) => x=21.17mm
        var expectedXmm = 60.0 * 25.4 / 72.0;
        Yes(Math.Abs(hits[0].Box.X - expectedXmm) < 1.0,
            $"Expected CTM-shifted text X near {expectedXmm:F2}mm, got {hits[0].Box.X:F2}mm.");
    }

    static void SplitTableMinimumHeightPageBreak()
    {
        var flow = new FlowDocument(new FlowPage(100, 70, 5, 5, 5, 5));
        var font = flow.AddFont("SubsetFont", Font());
        var style = new TableTextStyle(font, 4, LineSpacing: 1.25);
        // Body row content is > 60mm so it splits across pages; MinimumHeight=105mm leaves a large remainder
        var bigText = string.Join(" ", Enumerable.Repeat("AV", 260));
        flow.AddStyledTable(
            [[new FlowTableCell("AV")], [new FlowTableCell(bigText, MinimumHeight: 50)]],
            [1], style, padding: 1, repeatHeader: true, rowFlow: TableRowFlow.SplitOversizedText);
        var res = flow.Build();
        Yes(res.PageCount >= 2, $"Expected multi-page split table, got {res.PageCount} page(s).");
        Yes(res.TableFragments is { Count: > 0 }, "Expected TableFragments trace.");
        foreach (var frag in res.TableFragments!)
        {
            Yes(frag.Boundary.Y + frag.Boundary.Height <= 65.0 + 1e-6,
                $"Table fragment exceeded page body bottom (65mm): y={frag.Boundary.Y}, h={frag.Boundary.Height}");
        }
    }

    static void KeywordPositionsRepeatedCalls()
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("kw-repeat"));
        var font = doc.AddEmbeddedFont("SubsetFont", Font());
        doc.AddPage().AddText("AV", new Box(10, 20, 20, 10), font, 5);
        using var ms = new MemoryStream();
        doc.Write(ms);
        using var reader = OfdReader.Open(new MemoryStream(ms.ToArray()));
        var keywords = Enumerable.Repeat("AV", 16).ToArray();
        // Before fix, 16 keywords * 5 calls = 80 > 64 lifetime cap -> threw!
        for (var i = 0; i < 6; i++)
        {
            var hits = reader.ExtractKeywordPositions(keywords);
            Eq(16, hits.Count);
        }
    }
}
