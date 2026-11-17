using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using static SesStructureTests;

internal static class OfdDocumentSigningTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("OFD document signing GB/T 35275 sign and validate round-trips deterministically", Gbt35275SignAndValidate),
        ("OFD document signing SHA-256 and Base64 file hash variants validate cleanly", Sha256AndBase64Variants),
        ("OFD document signing creates SES v4 and v5 seals and validates StampAnnot round-trip", SesV4AndV5SignAndValidate),
        ("OFD document signing chains mixed Relative GBT35275 + SESv4 + SESv5 signatures", MixedRelativeChain),
        ("OFD document signing isolates signatures per DocBody in multi-document packages", MultiDocumentIsolation),
        ("OFD document signing detects OFD.xml, body, description, SignedValue and inner seal tampering", TamperDetection),
        ("OFD document signing refuses malformed packages, broken chains, mismatched keys and bad IDs", Refusals),
        ("OFD document signing budgets refuse oversized packages and tight limits", Budgets)
    ];

    const string Sm2WithSm3 = "1.2.156.10197.1.501";
    const string IdEcPublicKey = "1.2.840.10045.2.1";
    const string Sm2Curve = "1.2.156.10197.1.301";

    // Synthetic SM2 private keys & fixed nonces (test fixtures only; never real keys/certs).
    static readonly byte[] MakerPriv = Convert.FromHexString("1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0");
    static readonly byte[] MakerPub = Sm2Signature.DerivePublicKey(MakerPriv);
    static readonly byte[] SignerPriv = Convert.FromHexString("3945208f7b2144b13f36e38ac6d39f95889393692860b51a42fb81ef4df7c5b8");
    static readonly byte[] SignerPub = Sm2Signature.DerivePublicKey(SignerPriv);
    static readonly byte[] Signer2Priv = Convert.FromHexString("2a8b1c4e9f7011223344556677889900aabbccddeeff00112233445566778899");
    static readonly byte[] Signer2Pub = Sm2Signature.DerivePublicKey(Signer2Priv);
    static readonly byte[] FixedK1 = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
    static readonly byte[] FixedK2 = Convert.FromHexString("59276e27d506861a16680f3ad9c02dccef3cc1fa3cdbe4ce6d54b80deac1bc21");

    // Minimal valid 1x1 RGB PNG bytes for synthetic seal picture.
    static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNgYGAAAAAEAAH2FzhVAAAAAElFTkSuQmCC");

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void True(bool cond, string msg) { if (!cond) throw new Exception(msg); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or ArgumentOutOfRangeException or InvalidOperationException or FileNotFoundException or FormatException or System.Xml.XmlException) { return; } throw new Exception("Expected bounded OFD document signing refusal."); }

    static byte[] Printable(string text) => Tlv(0x13, Encoding.ASCII.GetBytes(text));
    static byte[] Generalized(string text) => Tlv(0x18, Encoding.ASCII.GetBytes(text));
    static byte[] Alg(string oid) => Seq(Oid(oid));
    static byte[] Name(string cn) => Seq(Tlv(0x31, Seq(Oid("2.5.4.3"), Printable(cn))));

    static byte[] SyntheticCert(byte[] pub, byte[] serial, string issuerCn, string subjectCn)
    {
        var sigAlg = Alg(Sm2WithSm3);
        var spki = Seq(Seq(Oid(IdEcPublicKey), Oid(Sm2Curve)), Bit(pub));
        var tbs = Seq(Tlv(0x02, serial), sigAlg, Name(issuerCn), Seq(Utc("260101000000Z"), Generalized("20360101000000Z")), Name(subjectCn), spki);
        return Seq(tbs, sigAlg, Bit([0xde, 0xad, 0xbe, 0xef]));
    }

    static byte[] CreateSampleOfd(string text = "签章测试文档 / OFD Sign 2026")
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("00000000000000000000000000000303", Title: "签章样例", CreationDate: new DateOnly(2026, 11, 17)), new Box(0, 0, 120, 80));
        var font = doc.AddFont("Noto Sans CJK SC", "sans-serif");
        var img = doc.AddRgbImage(2, 1, [255, 0, 0, 0, 255, 0]);
        doc.AddPage().AddText(text, new Box(10, 10, 100, 12), font, 5, advances: Enumerable.Repeat(5d, text.Length - 1).ToArray());
        doc.AddPage().AddImage(img, new Box(10, 10, 40, 20));
        using var ms = new MemoryStream();
        doc.Write(ms);
        return ms.ToArray();
    }

    static OfdPackage OpenBytes(byte[] bytes) => OfdPackage.Open(new MemoryStream(bytes, writable: false));

    static void Gbt35275SignAndValidate()
    {
        var cert = SyntheticCert(SignerPub, [0x01, 0x02, 0x03], "Test CA", "Signer A");
        using var src = OpenBytes(CreateSampleOfd());

        var opts = new OfdDocumentSignOptions(
            Container: new OfdDigitalSignContainerOptions(SignerPriv, cert, EnableFileHashBase64: false, FixedK: FixedK1),
            ProviderName: "ofdrw-sign-test",
            SignatureDateTime: "2026-11-17T12:00:00");

        var r1 = OfdDocumentSigning.Sign(src, opts);
        var r2 = OfdDocumentSigning.Sign(src, opts);

        Eq(true, r1.PackageBytes.AsSpan().SequenceEqual(r2.PackageBytes));
        Eq("s001", r1.SignatureId);
        Eq<string?>(null, r1.Relative);
        Eq(OfdSignatureType.Sign, r1.SignatureType);
        Eq("GBT35275", r1.ContainerKind);
        Eq(true, r1.OfdXmlUpdated);
        Eq("NOT_VERIFIED", r1.CertificateTrustStatus);
        True(r1.ProtectedPartCount >= 4, "All non-OFD/signature parts + OFD.xml should be covered.");

        using var signedPkg = OpenBytes(r1.PackageBytes);
        var report = OfdDocumentSigning.Validate(signedPkg);
        Eq(true, report.IsSigned);
        Eq(true, report.AllValid);
        Eq(1, report.DocumentNumber);
        Eq(1, report.SignatureCount);
        Eq(0, report.MaxChainDepth);
        Eq("NOT_VERIFIED", report.CertificateTrustStatus);

        var sig = report.Signatures[0];
        Eq("s001", sig.Id);
        Eq(OfdSignatureType.Sign, sig.Type);
        Eq("GBT35275", sig.ContainerKind);
        Eq("SM3", sig.CheckMethod);
        Eq(true, sig.AllReferencesMatch);
        Eq(true, sig.CoversOfdXml);
        Eq(true, sig.CoversDocRoot);
        Eq(true, sig.DigestMatches);
        Eq(true, sig.SignatureValid);
        Eq<bool?>(null, sig.SealSignatureValid);
        Eq(true, sig.Valid);
        Eq("CN=Signer A", sig.SignerSubject);
    }

    static void Sha256AndBase64Variants()
    {
        var cert = SyntheticCert(SignerPub, [0x09, 0x08], "Test CA", "Signer B64");
        using var src = OpenBytes(CreateSampleOfd());

        var res = OfdDocumentSigning.Sign(src, new OfdDocumentSignOptions(
            Container: new OfdDigitalSignContainerOptions(SignerPriv, cert, EnableFileHashBase64: true),
            CheckMethod: "SHA256",
            SignatureDateTime: "2026-11-17T12:05:00"));

        using var signedPkg = OpenBytes(res.PackageBytes);
        var report = OfdDocumentSigning.Validate(signedPkg);
        Eq(true, report.IsSigned);
        Eq(true, report.AllValid);
        Eq("SHA256", report.Signatures[0].CheckMethod);
        Eq(true, report.Signatures[0].DigestMatches);
        Eq(true, report.Signatures[0].SignatureValid);
    }

    static byte[] BuildSealV4(byte[] signerCert, byte[] makerCert)
    {
        var info = new SesV4SealInfo(
            new SesHeader("ES", 4, "OFDRW"),
            "ES-V4-001",
            new SesV4Property(1, "Synthetic Seal V4", 1, [signerCert], [], "20260101000000Z", "20260101000000Z", "20360101000000Z"),
            new SesPicture("png", TinyPng, 40, 40),
            []);
        return OfdDocumentSigning.CreateSignedSealV4(info, makerCert, MakerPriv, FixedK1);
    }

    static byte[] BuildSealV5(byte[] signerCert, byte[] makerCert, byte[]? timeStamp = null)
    {
        var info = new SesV5SealInfo(
            new SesHeader("ES", 5, "OFDRW"),
            "ES-V5-001",
            new SesV5Property(1, "Synthetic Seal V5", 1, [signerCert], [], "20260101000000Z", "20260101000000Z", "20360101000000Z"),
            new SesPicture("png", TinyPng, 42, 42),
            []);
        return OfdDocumentSigning.CreateSignedSealV5(info, makerCert, MakerPriv, timeStamp, FixedK1);
    }

    static void SesV4AndV5SignAndValidate()
    {
        var makerCert = SyntheticCert(MakerPub, [0x11], "Maker CA", "Maker");
        var signerCert = SyntheticCert(SignerPub, [0x22], "User CA", "Seal User");

        var sealV4 = BuildSealV4(signerCert, makerCert);
        var parsedV4 = SesStructure.ParseSealV4(sealV4);
        Eq("ES-V4-001", parsedV4.Info.EsId);

        var sampleBytes = CreateSampleOfd();
        string pageId;
        using (var reader = OfdReader.Open(new MemoryStream(sampleBytes, writable: false)))
            pageId = reader.GetDocument(0).Pages[0].Id.ToString();

        using var src = OpenBytes(sampleBytes);
        var res4 = OfdDocumentSigning.Sign(src, new OfdDocumentSignOptions(
            Container: new OfdSesSignContainerOptions(sealV4, SignerPriv, signerCert, TimeInfo: "20261117121000Z", FixedK: FixedK2),
            SignatureDateTime: "2026-11-17T12:10:00",
            StampAnnots: [new OfdStampAnnotSpec("sa1", pageId, new Box(20, 20, 40, 40), new Box(0, 0, 40, 40))]));

        Eq(OfdSignatureType.Seal, res4.SignatureType);
        Eq("SESv4", res4.ContainerKind);

        using (var signedReader = OfdReader.Open(new MemoryStream(res4.PackageBytes, writable: false)))
        {
            var meta = signedReader.ReadSignatureMetadata(0);
            Eq(1, meta.Count);
            Eq(1, meta[0].Description.ExtraSummaries.Count);
            Eq("StampAnnot", meta[0].Description.ExtraSummaries[0].Field);
        }

        using (var signed4 = OpenBytes(res4.PackageBytes))
        {
            var report4 = OfdDocumentSigning.Validate(signed4);
            Eq(true, report4.IsSigned);
            Eq(true, report4.AllValid);
            Eq("SESv4", report4.Signatures[0].ContainerKind);
            Eq(true, report4.Signatures[0].PropertyInfoMatches);
            Eq(true, report4.Signatures[0].SignatureValid);
            Eq(true, report4.Signatures[0].SealSignatureValid);
            Eq("CN=Seal User", report4.Signatures[0].SignerSubject);
        }

        // Now test SES v5 with TimeStamp bytes
        var tsBytes = new byte[] { 0x30, 0x03, 0x02, 0x01, 0x01 };
        var sealV5 = BuildSealV5(signerCert, makerCert, tsBytes);
        var res5 = OfdDocumentSigning.Sign(src, new OfdDocumentSignOptions(
            Container: new OfdSesSignContainerOptions(sealV5, SignerPriv, signerCert, TimeInfo: "20261117121500Z", FixedK: FixedK2, TimeStamp: tsBytes),
            SignatureDateTime: "2026-11-17T12:15:00"));
        Eq("SESv5", res5.ContainerKind);

        using var signed5 = OpenBytes(res5.PackageBytes);
        var report5 = OfdDocumentSigning.Validate(signed5);
        Eq(true, report5.AllValid);
        Eq("SESv5", report5.Signatures[0].ContainerKind);
        Eq(true, report5.Signatures[0].SealSignatureValid);
        var parsedSig5 = SesStructure.ParseSignatureV5(signed5.ReadPart(res5.SignedValuePart.TrimStart('/')));
        Eq(true, parsedSig5.ToSign.Seal.TimeStamp is not null && parsedSig5.ToSign.Seal.TimeStamp.SequenceEqual(tsBytes));
        Eq(true, parsedSig5.TimeStamp is not null && parsedSig5.TimeStamp.SequenceEqual(tsBytes));
    }

    static void MixedRelativeChain()
    {
        var makerCert = SyntheticCert(MakerPub, [0x31], "Maker CA", "Maker");
        var signer1Cert = SyntheticCert(SignerPub, [0x32], "User CA", "Signer 1");
        var signer2Cert = SyntheticCert(Signer2Pub, [0x33], "User CA", "Signer 2");
        var sealV4 = BuildSealV4(signer1Cert, makerCert);
        var sealV5 = BuildSealV5(signer2Cert, makerCert);

        using var src = OpenBytes(CreateSampleOfd());

        // Sig 1: GB/T 35275 digital
        var s1 = OfdDocumentSigning.Sign(src, new OfdDocumentSignOptions(
            Container: new OfdDigitalSignContainerOptions(SignerPriv, signer1Cert),
            SignatureDateTime: "2026-11-17T12:20:00"));
        Eq("s001", s1.SignatureId);
        Eq<string?>(null, s1.Relative);

        // Sig 2: SES v4 chained to s001
        using var pkg1 = OpenBytes(s1.PackageBytes);
        var s2 = OfdDocumentSigning.Sign(pkg1, new OfdDocumentSignOptions(
            Container: new OfdSesSignContainerOptions(sealV4, SignerPriv, signer1Cert, TimeInfo: "20261117122100Z"),
            SignatureDateTime: "2026-11-17T12:21:00"));
        Eq("s002", s2.SignatureId);
        Eq("s001", s2.Relative);

        // Sig 3: SES v5 chained to s002
        using var pkg2 = OpenBytes(s2.PackageBytes);
        var s3 = OfdDocumentSigning.Sign(pkg2, new OfdDocumentSignOptions(
            Container: new OfdSesSignContainerOptions(sealV5, Signer2Priv, signer2Cert, TimeInfo: "20261117122200Z"),
            SignatureDateTime: "2026-11-17T12:22:00"));
        Eq("s003", s3.SignatureId);
        Eq("s002", s3.Relative);

        using var pkg3 = OpenBytes(s3.PackageBytes);
        var report = OfdDocumentSigning.Validate(pkg3);
        Eq(true, report.IsSigned);
        Eq(true, report.AllValid);
        Eq(3, report.SignatureCount);
        Eq(2, report.MaxChainDepth);
        Eq(0, report.Signatures[0].ChainDepth);
        Eq(1, report.Signatures[1].ChainDepth);
        Eq(2, report.Signatures[2].ChainDepth);
        True(report.Signatures.All(s => s.Valid), "Every chained signature must validate.");
    }

    static void MultiDocumentIsolation()
    {
        var baseBytes = CreateSampleOfd("Doc 0 Text");
        using var basePkg = OpenBytes(baseBytes);

        // Construct a clean second document body inside the same OFD package
        var doc1 = new FixedDocumentBuilder(new DocumentInfo("00000000000000000000000000000304", Title: "Doc 1", CreationDate: new DateOnly(2026, 11, 17)), new Box(0, 0, 100, 60));
        var font1 = doc1.AddFont("Noto Sans CJK SC", "sans-serif");
        doc1.AddPage().AddText("Doc1", new Box(10, 10, 80, 12), font1, 5, advances: [5d, 5d, 5d]);
        using var ms1 = new MemoryStream();
        doc1.Write(ms1);
        using var pkg1 = OpenBytes(ms1.ToArray());

        var builder = new OfdPackageBuilder();
        foreach (var p in basePkg.Parts)
            if (p != "OFD.xml") builder.AddPart(p, basePkg.ReadPart(p));
        foreach (var p in pkg1.Parts)
        {
            if (p == "OFD.xml") continue;
            var remapped = p.StartsWith("Doc_0/", StringComparison.Ordinal) ? "Doc_1/" + p[6..] : "Doc_1/" + p;
            builder.AddPart(remapped, pkg1.ReadPart(p));
        }

        var root0 = OfdRoot.Parse(basePkg.ReadXml("OFD.xml"));
        var combinedRoot = new OfdRoot([
            root0.Documents[0],
            new DocumentBody(new DocumentInfo("00000000000000000000000000000304", Title: "Doc 1", CreationDate: new DateOnly(2026, 11, 17)), "/Doc_1/Document.xml")
        ]);
        builder.AddPart("OFD.xml", OfdXml.Serialize(combinedRoot.ToXml()));

        using var multiMs = new MemoryStream();
        builder.Write(multiMs);
        using var multiPkg = OpenBytes(multiMs.ToArray());

        var cert = SyntheticCert(SignerPub, [0x44], "User CA", "Doc1 Signer");
        var signed = OfdDocumentSigning.Sign(multiPkg, new OfdDocumentSignOptions(
            Container: new OfdDigitalSignContainerOptions(SignerPriv, cert),
            DocumentIndex: 1,
            SignatureDateTime: "2026-11-17T12:25:00"));

        True(signed.SignaturesPart.StartsWith("/Doc_1/", StringComparison.Ordinal), "Doc 1 signature index must stay inside Doc_1.");

        using var signedPkg = OpenBytes(signed.PackageBytes);
        var r0 = OfdDocumentSigning.Validate(signedPkg, documentIndex: 0);
        Eq(false, r0.IsSigned);
        Eq(false, r0.AllValid);

        var r1 = OfdDocumentSigning.Validate(signedPkg, documentIndex: 1);
        Eq(true, r1.IsSigned);
        Eq(true, r1.AllValid);
        Eq(2, r1.DocumentNumber);
        Eq(1, r1.SignatureCount);
        Eq(true, r1.Signatures[0].Valid);
    }

    static byte[] MutatePart(byte[] packageBytes, string partName, Func<byte[], byte[]> mutator)
    {
        using var src = OpenBytes(packageBytes);
        var builder = new OfdPackageBuilder();
        foreach (var p in src.Parts)
        {
            var data = src.ReadPart(p);
            builder.AddPart(p, p == partName ? mutator(data) : data);
        }
        using var ms = new MemoryStream();
        builder.Write(ms);
        return ms.ToArray();
    }

    static void TamperDetection()
    {
        var makerCert = SyntheticCert(MakerPub, [0x51], "Maker CA", "Maker");
        var signerCert = SyntheticCert(SignerPub, [0x52], "User CA", "Signer");
        var sealV4 = BuildSealV4(signerCert, makerCert);

        using var src = OpenBytes(CreateSampleOfd());
        var signed = OfdDocumentSigning.Sign(src, new OfdDocumentSignOptions(
            Container: new OfdSesSignContainerOptions(sealV4, SignerPriv, signerCert, TimeInfo: "20261117123000Z"),
            SignatureDateTime: "2026-11-17T12:30:00"));

        // 1. Tamper OFD.xml (insert whitespace comment or extra CustomDatas/DocInfo change)
        var tamperOfd = MutatePart(signed.PackageBytes, "OFD.xml", bytes =>
        {
            var xml = Encoding.UTF8.GetString(bytes).Replace("签章样例", "篡改样例", StringComparison.Ordinal);
            return Encoding.UTF8.GetBytes(xml);
        });
        using (var p = OpenBytes(tamperOfd))
        {
            var rep = OfdDocumentSigning.Validate(p);
            Eq(false, rep.AllValid);
            Eq(false, rep.Signatures[0].AllReferencesMatch);
            Eq(false, rep.Signatures[0].Valid);
        }

        // 2. Tamper Doc_0/Document.xml
        var tamperBody = MutatePart(signed.PackageBytes, "Doc_0/Document.xml", bytes =>
        {
            var x = Encoding.UTF8.GetString(bytes);
            return Encoding.UTF8.GetBytes(x.Replace("<ofd:CommonData>", "<ofd:CommonData><!--x-->", StringComparison.Ordinal));
        });
        using (var p = OpenBytes(tamperBody))
        {
            var rep = OfdDocumentSigning.Validate(p);
            Eq(false, rep.AllValid);
            True(rep.Signatures[0].MismatchedReferences.Contains("/Doc_0/Document.xml"), "Mismatched reference should name /Doc_0/Document.xml");
        }

        // 3. Tamper Signature.xml ProviderName without re-signing SignedValue.dat
        var tamperDesc = MutatePart(signed.PackageBytes, signed.DescriptionPart.TrimStart('/'), bytes =>
        {
            var x = Encoding.UTF8.GetString(bytes);
            return Encoding.UTF8.GetBytes(x.Replace("ofdrw-sign", "evil-sign", StringComparison.Ordinal));
        });
        using (var p = OpenBytes(tamperDesc))
        {
            var rep = OfdDocumentSigning.Validate(p);
            Eq(false, rep.AllValid);
            Eq(false, rep.Signatures[0].DigestMatches);
        }

        // 4. Tamper SignedValue.dat byte (flip last byte of signature BIT STRING)
        var tamperSv = MutatePart(signed.PackageBytes, signed.SignedValuePart.TrimStart('/'), bytes =>
        {
            var copy = (byte[])bytes.Clone();
            copy[^1] ^= 0x01;
            return copy;
        });
        using (var p = OpenBytes(tamperSv))
        {
            var rep = OfdDocumentSigning.Validate(p);
            Eq(false, rep.AllValid);
            Eq(false, rep.Signatures[0].SignatureValid);
        }

        // 5. Inner SESeal with corrupted maker signature vs VerifySealSignature: false
        var badSeal = (byte[])sealV4.Clone();
        badSeal[^1] ^= 0x01;
        // Sign with corrupted seal (SES_Signature signs over toSign containing badSeal)
        var signedWithBadSeal = OfdDocumentSigning.Sign(src, new OfdDocumentSignOptions(
            Container: new OfdSesSignContainerOptions(badSeal, SignerPriv, signerCert, TimeInfo: "20261117123100Z")));
        using (var p = OpenBytes(signedWithBadSeal.PackageBytes))
        {
            var strict = OfdDocumentSigning.Validate(p, 0, new OfdDocumentValidateOptions(VerifySealSignature: true));
            Eq(false, strict.AllValid);
            Eq(true, strict.Signatures[0].SignatureValid);
            Eq(false, strict.Signatures[0].SealSignatureValid);

            var relaxed = OfdDocumentSigning.Validate(p, 0, new OfdDocumentValidateOptions(VerifySealSignature: false));
            Eq(true, relaxed.AllValid);
            Eq<bool?>(null, relaxed.Signatures[0].SealSignatureValid);
        }
    }

    static void Refusals()
    {
        var sampleBytes = CreateSampleOfd();
        using var unsignedPkg = OpenBytes(sampleBytes);
        var unsignedReport = OfdDocumentSigning.Validate(unsignedPkg);
        Eq(false, unsignedReport.IsSigned);
        Eq(false, unsignedReport.AllValid);

        var cert = SyntheticCert(SignerPub, [0x61], "CA", "User");
        // Non-NCName SignatureId ("1" starts with digit)
        Refuse(() => OfdDocumentSigning.Sign(unsignedPkg, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions(SignerPriv, cert), SignatureId: "1")));
        // Unsupported CheckMethod
        Refuse(() => OfdDocumentSigning.Sign(unsignedPkg, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions(SignerPriv, cert), CheckMethod: "MD5")));
        // Out-of-range DocumentIndex
        Refuse(() => OfdDocumentSigning.Sign(unsignedPkg, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions(SignerPriv, cert), DocumentIndex: 3)));
        Refuse(() => OfdDocumentSigning.Validate(unsignedPkg, documentIndex: 3));

        // Mismatched certificate (public key belongs to Signer2Priv while signing with SignerPriv) fails validation
        var wrongCert = SyntheticCert(Signer2Pub, [0x62], "CA", "Wrong");
        var wrongSigned = OfdDocumentSigning.Sign(unsignedPkg, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions(SignerPriv, wrongCert)));
        using (var wrongPkg = OpenBytes(wrongSigned.PackageBytes))
        {
            var wrongRep = OfdDocumentSigning.Validate(wrongPkg);
            Eq(false, wrongRep.AllValid);
            Eq(false, wrongRep.Signatures[0].SignatureValid);
        }

        // SES v1 seal cannot be signed with SESv4/v5 container, and wrong key size fails cleanly
        Refuse(() => OfdDocumentSigning.Sign(unsignedPkg, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions([1, 2, 3], cert))));

        // Package missing OFD.xml
        var emptyBuilder = new OfdPackageBuilder();
        emptyBuilder.AddPart("Doc_0/Document.xml", OfdXml.Serialize(new XDocument(new XElement("Dummy"))));
        using var noOfdMs = new MemoryStream();
        emptyBuilder.Write(noOfdMs);
        using var noOfdPkg = OpenBytes(noOfdMs.ToArray());
        Refuse(() => OfdDocumentSigning.Sign(noOfdPkg, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions(SignerPriv, cert))));
        Refuse(() => OfdDocumentSigning.Validate(noOfdPkg));

        // Broken Relative chain (self-loop or nonexistent Relative target)
        var signed = OfdDocumentSigning.Sign(unsignedPkg, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions(SignerPriv, cert)));
        var brokenRelative = MutatePart(signed.PackageBytes, signed.SignaturesPart.TrimStart('/'), bytes =>
        {
            var x = Encoding.UTF8.GetString(bytes);
            return Encoding.UTF8.GetBytes(x.Replace("<ofd:Signature ID=\"s001\"", "<ofd:Signature ID=\"s001\" Relative=\"missing\"", StringComparison.Ordinal));
        });
        using var brokenPkg = OpenBytes(brokenRelative);
        Refuse(() => OfdDocumentSigning.Validate(brokenPkg));
    }

    static void Budgets()
    {
        var cert = SyntheticCert(SignerPub, [0x71], "CA", "Budget");
        using var src = OpenBytes(CreateSampleOfd());

        // MaxPartBytes / MaxWorkBytes refusal
        Refuse(() => OfdDocumentSigning.Sign(src,
            new OfdDocumentSignOptions(new OfdDigitalSignContainerOptions(SignerPriv, cert)),
            new OfdDocumentSigningLimits(MaxPartBytes: 32)));
        Refuse(() => OfdDocumentSigning.Sign(src,
            new OfdDocumentSignOptions(new OfdDigitalSignContainerOptions(SignerPriv, cert)),
            new OfdDocumentSigningLimits(MaxWorkBytes: 128)));

        var signed = OfdDocumentSigning.Sign(src, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions(SignerPriv, cert)));
        using var signedPkg = OpenBytes(signed.PackageBytes);

        // MaxChainDepth = 0 / MaxSignedValueBytes = 64 refusal on Validate
        Refuse(() => OfdDocumentSigning.Validate(signedPkg, 0, null,
            new OfdDocumentSigningLimits(MaxSignedValueBytes: 64)));
        Refuse(() => OfdDocumentSigning.Validate(signedPkg, 0, null,
            new OfdDocumentSigningLimits(MaxReferencesPerSignature: 1)));

        // Out-of-range limit arguments
        Refuse(() => OfdDocumentSigning.Sign(src,
            new OfdDocumentSignOptions(new OfdDigitalSignContainerOptions(SignerPriv, cert)),
            new OfdDocumentSigningLimits(MaxSignatures: 0)));
    }
}
