using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Writer;
using static SesStructureTests;

internal static class OfdIntegrityProtectionTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("OFD integrity protect and verify round-trips plaintext package deterministically", PlaintextRoundTrip),
        ("OFD integrity protects and verifies an already-encrypted OFD package", EncryptedPackageIntegrity),
        ("OFD integrity supports Base64 digest, custom SignedValueLoc and re-protection cleanup", CustomLocationAndReprotect),
        ("OFD integrity detects smuggled unexpected files while reporting SignatureValid true", SmuggledFileDetected),
        ("OFD integrity detects missing declared files and duplicate manifest IDs or locations", MissingAndDuplicatesDetected),
        ("OFD integrity detects OFDEntries.xml tampering, SignedValue corruption and mismatched cert", SignatureTamperDetected),
        ("OFD integrity refuses malformed manifests, missing SignedValue, traversal and bad options", Refusals),
        ("OFD integrity budgets refuse oversized packages, manifests and work totals", Budgets)
    ];

    const string Sm2WithSm3 = "1.2.156.10197.1.501";
    const string IdEcPublicKey = "1.2.840.10045.2.1";
    const string Sm2Curve = "1.2.156.10197.1.301";

    static readonly byte[] Priv1 = Convert.FromHexString("3945208f7b2144b13f36e38ac6d39f95889393692860b51a42fb81ef4df7c5b8");
    static readonly byte[] Pub1 = Sm2Signature.DerivePublicKey(Priv1);
    static readonly byte[] Priv2 = Convert.FromHexString("1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0");
    static readonly byte[] Pub2 = Sm2Signature.DerivePublicKey(Priv2);
    static readonly byte[] FixedK = Convert.FromHexString("59276e27d506861a16680f3ad9c02dccef3cc1fa3cdbe4ce6d54b80deac1bc21");

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void True(bool cond, string msg) { if (!cond) throw new Exception(msg); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or ArgumentOutOfRangeException or InvalidOperationException or FileNotFoundException or FormatException or System.Xml.XmlException) { return; } throw new Exception("Expected bounded OFD integrity refusal."); }

    static byte[] SyntheticCert(byte[] pub, byte[] serial, string issuerCn, string subjectCn)
    {
        byte[] Printable(string s) => Tlv(0x13, Encoding.ASCII.GetBytes(s));
        byte[] Generalized(string s) => Tlv(0x18, Encoding.ASCII.GetBytes(s));
        byte[] Alg(string oid) => Seq(Oid(oid));
        byte[] Name(string cn) => Seq(Tlv(0x31, Seq(Oid("2.5.4.3"), Printable(cn))));
        var sigAlg = Alg(Sm2WithSm3);
        var spki = Seq(Seq(Oid(IdEcPublicKey), Oid(Sm2Curve)), Bit(pub));
        var tbs = Seq(Tlv(0x02, serial), sigAlg, Name(issuerCn), Seq(Utc("260101000000Z"), Generalized("20360101000000Z")), Name(subjectCn), spki);
        return Seq(tbs, sigAlg, Bit([0xde, 0xad, 0xbe, 0xef]));
    }

    static byte[] CreateSampleOfd(string text = "完整性保护测试 / OFD Integrity 2026")
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("00000000000000000000000000000304", Title: "完整性测试", CreationDate: new DateOnly(2026, 11, 17)), new Box(0, 0, 120, 80));
        var font = doc.AddFont("Noto Sans CJK SC", "sans-serif");
        doc.AddPage().AddText(text, new Box(10, 10, 100, 12), font, 5, advances: Enumerable.Repeat(5d, text.Length - 1).ToArray());
        using var ms = new MemoryStream();
        doc.Write(ms);
        return ms.ToArray();
    }

    static OfdPackage OpenBytes(byte[] bytes) => OfdPackage.Open(new MemoryStream(bytes, writable: false));

    static byte[] MutatePackage(byte[] packageBytes, Action<OfdPackage, OfdPackageBuilder> edit)
    {
        using var pkg = OpenBytes(packageBytes);
        var b = new OfdPackageBuilder();
        edit(pkg, b);
        using var ms = new MemoryStream();
        b.Write(ms);
        return ms.ToArray();
    }

    static void PlaintextRoundTrip()
    {
        var cert = SyntheticCert(Pub1, [0x01, 0x02], "Integrity CA", "Integrity Signer");
        using var src = OpenBytes(CreateSampleOfd());

        var opts = new OfdIntegrityProtectOptions(Priv1, cert, CreationDate: "2026-11-17T16:30:00", FixedK: FixedK);
        var r1 = OfdIntegrityProtection.Protect(src, opts);
        var r2 = OfdIntegrityProtection.Protect(src, opts);
        Eq(true, r1.PackageBytes.AsSpan().SequenceEqual(r2.PackageBytes));
        Eq("/OFDEntries.xml", r1.ManifestPart);
        Eq("/signedvalue.dat", r1.SignedValuePart);
        Eq("1", r1.ManifestId);
        Eq(false, r1.ReplacedExistingManifest);
        Eq("GMProtectSigner-GBT35275", r1.ContainerKind);
        Eq("NOT_VERIFIED", r1.CertificateTrustStatus);
        Eq(src.Parts.Count, r1.DeclaredFileCount);

        using var protPkg = OpenBytes(r1.PackageBytes);
        var report = OfdIntegrityProtection.Verify(protPkg);
        Eq(true, report.HasIntegrityManifest);
        Eq(true, report.SignatureValid);
        Eq(true, report.DigestMatches);
        Eq(true, report.CompleteMatch);
        Eq(true, report.AllValid);
        Eq(src.Parts.Count, report.PackageFileCount);
        Eq(src.Parts.Count, report.DeclaredFileCount);
        Eq(0, report.UnexpectedFiles.Count);
        Eq(0, report.MissingFiles.Count);
        Eq(0, report.DuplicateIds.Count);
        Eq(0, report.DuplicateLocations.Count);
        Eq("CN=Integrity Signer", report.SignerSubject);
        Eq("NOT_VERIFIED", report.CertificateTrustStatus);
    }

    static void EncryptedPackageIntegrity()
    {
        var plainBytes = CreateSampleOfd();
        using var plainPkg = OpenBytes(plainBytes);
        var enc = OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw-304", "alice")]));
        using var encPkg = OpenBytes(enc.PackageBytes);

        var cert = SyntheticCert(Pub1, [0x03], "Integrity CA", "Enc Integrity Signer");
        var prot = OfdIntegrityProtection.Protect(encPkg, new OfdIntegrityProtectOptions(Priv1, cert, CreationDate: "2026-11-17T16:35:00"));
        using var protEncPkg = OpenBytes(prot.PackageBytes);

        var rep = OfdIntegrityProtection.Verify(protEncPkg);
        Eq(true, rep.AllValid);
        Eq(encPkg.Parts.Count, rep.DeclaredFileCount);

        // Encryptions metadata inside the integrity-protected encrypted OFD stays inspectable cleanly
        var insp = OfdDocumentCrypto.Inspect(protEncPkg);
        Eq(1, insp.LayerCount);
    }

    static void CustomLocationAndReprotect()
    {
        var cert = SyntheticCert(Pub1, [0x04], "CA", "Signer 1");
        using var src = OpenBytes(CreateSampleOfd());

        var p1 = OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(
            Priv1, cert,
            SignedValueLocation: "/Integrity/custom-sig.dat",
            ManifestId: "op1",
            EnableFileHashBase64: true,
            CreationDate: "2026-11-17T16:40:00"));
        Eq("/Integrity/custom-sig.dat", p1.SignedValuePart);

        using var pkg1 = OpenBytes(p1.PackageBytes);
        var rep1 = OfdIntegrityProtection.Verify(pkg1);
        Eq(true, rep1.AllValid);

        // Re-protect at a different SignedValueLocation: old custom-sig.dat must be stripped and not left orphaned!
        var cert2 = SyntheticCert(Pub2, [0x05], "CA", "Signer 2");
        var p2 = OfdIntegrityProtection.Protect(pkg1, new OfdIntegrityProtectOptions(
            Priv2, cert2,
            SignedValueLocation: "/signedvalue2.dat",
            ManifestId: "op2",
            CreationDate: "2026-11-17T16:45:00"));
        Eq(true, p2.ReplacedExistingManifest);
        Eq(src.Parts.Count, p2.DeclaredFileCount);

        using var pkg2 = OpenBytes(p2.PackageBytes);
        Eq(false, pkg2.Contains("Integrity/custom-sig.dat"));
        var rep2 = OfdIntegrityProtection.Verify(pkg2);
        Eq(true, rep2.AllValid);
        Eq("CN=Signer 2", rep2.SignerSubject);
    }

    static void SmuggledFileDetected()
    {
        var cert = SyntheticCert(Pub1, [0x06], "CA", "Signer");
        using var src = OpenBytes(CreateSampleOfd());
        var prot = OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(Priv1, cert, CreationDate: "2026-11-17T16:50:00"));

        var smuggled = MutatePackage(prot.PackageBytes, (pkg, b) =>
        {
            foreach (var p in pkg.Parts) b.AddPart(p, pkg.ReadPart(p));
            b.AddPart("Doc_0/smuggled.txt", Encoding.UTF8.GetBytes("attacker payload"));
        });

        using var smPkg = OpenBytes(smuggled);
        var rep = OfdIntegrityProtection.Verify(smPkg);
        Eq(true, rep.HasIntegrityManifest);
        Eq(true, rep.SignatureValid);
        Eq(false, rep.CompleteMatch);
        Eq(false, rep.AllValid);
        Eq(1, rep.UnexpectedFiles.Count);
        Eq("/Doc_0/smuggled.txt", rep.UnexpectedFiles[0]);
        Eq(0, rep.MissingFiles.Count);
    }

    static void MissingAndDuplicatesDetected()
    {
        var cert = SyntheticCert(Pub1, [0x07], "CA", "Signer");
        using var src = OpenBytes(CreateSampleOfd());
        var prot = OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(Priv1, cert, CreationDate: "2026-11-17T16:55:00"));

        // 1. Delete one declared file while leaving OFDEntries.xml and signedvalue.dat signed
        var removedOne = MutatePackage(prot.PackageBytes, (pkg, b) =>
        {
            foreach (var p in pkg.Parts)
                if (!p.StartsWith("Doc_0/Pages/", StringComparison.Ordinal))
                    b.AddPart(p, pkg.ReadPart(p));
        });
        using (var rmPkg = OpenBytes(removedOne))
        {
            var rep = OfdIntegrityProtection.Verify(rmPkg);
            Eq(true, rep.SignatureValid);
            Eq(false, rep.CompleteMatch);
            Eq(false, rep.AllValid);
            True(rep.MissingFiles.Count >= 1, "Missing declared page must be reported.");
        }

        // 2. Signed manifest containing duplicate ID and duplicate FileLoc
        var dupFiles = src.Parts.Select((p, i) => new OfdEntryFile(i == 1 ? "dupId" : $"f{i}", "/" + (i == 1 ? src.Parts[0] : p)))
            .Prepend(new OfdEntryFile("dupId", "/" + src.Parts[0]))
            .ToArray();
        var dupManifest = new OfdEntryManifest("dup-op", "/signedvalue.dat", dupFiles);
        var dupBytes = OfdXml.Serialize(dupManifest.ToXml());
        var dupSig = SignedDataSigner.Sign(dupBytes, Priv1, cert);

        var dupPkgBytes = MutatePackage(CreateSampleOfd(), (pkg, b) =>
        {
            foreach (var p in pkg.Parts) b.AddPart(p, pkg.ReadPart(p));
            b.AddPart("OFDEntries.xml", dupBytes);
            b.AddPart("signedvalue.dat", dupSig);
        });
        using var dupPkg = OpenBytes(dupPkgBytes);
        var dupRep = OfdIntegrityProtection.Verify(dupPkg);
        Eq(true, dupRep.SignatureValid);
        Eq(false, dupRep.CompleteMatch);
        Eq(false, dupRep.AllValid);
        True(dupRep.DuplicateIds.Contains("dupId"), "Duplicate ID must be flagged.");
        True(dupRep.DuplicateLocations.Contains("/" + src.Parts[0]), "Duplicate location must be flagged.");
    }

    static void SignatureTamperDetected()
    {
        var cert = SyntheticCert(Pub1, [0x08], "CA", "Signer");
        using var src = OpenBytes(CreateSampleOfd());
        var prot = OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(Priv1, cert, CreationDate: "2026-11-17T17:00:00"));

        // 1. Tamper OFDEntries.xml ID without re-signing signedvalue.dat
        var tamperManifest = MutatePackage(prot.PackageBytes, (pkg, b) =>
        {
            foreach (var p in pkg.Parts)
            {
                var d = pkg.ReadPart(p);
                if (p == "OFDEntries.xml")
                    d = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(d).Replace("ID=\"1\"", "ID=\"2\"", StringComparison.Ordinal));
                b.AddPart(p, d);
            }
        });
        using (var tmPkg = OpenBytes(tamperManifest))
        {
            var rep = OfdIntegrityProtection.Verify(tmPkg);
            Eq(true, rep.HasIntegrityManifest);
            Eq(false, rep.DigestMatches);
            Eq(false, rep.SignatureValid);
            Eq(false, rep.AllValid);
        }

        // 2. Flip byte in signedvalue.dat
        var tamperSig = MutatePackage(prot.PackageBytes, (pkg, b) =>
        {
            foreach (var p in pkg.Parts)
            {
                var d = pkg.ReadPart(p);
                if (p == "signedvalue.dat") d[^1] ^= 0x01;
                b.AddPart(p, d);
            }
        });
        using (var tsPkg = OpenBytes(tamperSig))
        {
            var rep = OfdIntegrityProtection.Verify(tsPkg);
            Eq(false, rep.SignatureValid);
            Eq(false, rep.AllValid);
        }

        // 3. Sign with Priv1 while embedding Pub2 certificate
        var wrongCert = SyntheticCert(Pub2, [0x09], "CA", "Wrong");
        var mismatched = OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(Priv1, wrongCert));
        using var mmPkg = OpenBytes(mismatched.PackageBytes);
        var mmRep = OfdIntegrityProtection.Verify(mmPkg);
        Eq(false, mmRep.SignatureValid);
        Eq(false, mmRep.AllValid);
    }

    static void Refusals()
    {
        var sampleBytes = CreateSampleOfd();
        using var unprotected = OpenBytes(sampleBytes);
        var unRep = OfdIntegrityProtection.Verify(unprotected);
        Eq(false, unRep.HasIntegrityManifest);
        Eq(false, unRep.AllValid);

        var cert = SyntheticCert(Pub1, [0x0a], "CA", "User");
        // Bad key length / empty cert / forbidden SignedValueLocation
        Refuse(() => OfdIntegrityProtection.Protect(unprotected, new OfdIntegrityProtectOptions([1, 2, 3], cert)));
        Refuse(() => OfdIntegrityProtection.Protect(unprotected, new OfdIntegrityProtectOptions(Priv1, [])));
        Refuse(() => OfdIntegrityProtection.Protect(unprotected, new OfdIntegrityProtectOptions(Priv1, cert, SignedValueLocation: "/OFD.xml")));
        Refuse(() => OfdIntegrityProtection.Protect(unprotected, new OfdIntegrityProtectOptions(Priv1, cert, SignedValueLocation: "/OFDEntries.xml")));
        Refuse(() => OfdIntegrityProtection.Protect(unprotected, new OfdIntegrityProtectOptions(Priv1, cert, SignedValueLocation: "/Doc_0/../signedvalue.dat")));

        // Package missing OFD.xml
        var noOfd = MutatePackage(sampleBytes, (pkg, b) =>
        {
            foreach (var p in pkg.Parts)
                if (p != "OFD.xml") b.AddPart(p, pkg.ReadPart(p));
        });
        using var noOfdPkg = OpenBytes(noOfd);
        Refuse(() => OfdIntegrityProtection.Protect(noOfdPkg, new OfdIntegrityProtectOptions(Priv1, cert)));
        Refuse(() => OfdIntegrityProtection.Verify(noOfdPkg));

        // Missing declared signedvalue.dat
        var prot = OfdIntegrityProtection.Protect(unprotected, new OfdIntegrityProtectOptions(Priv1, cert));
        var missingSv = MutatePackage(prot.PackageBytes, (pkg, b) =>
        {
            foreach (var p in pkg.Parts)
                if (p != "signedvalue.dat") b.AddPart(p, pkg.ReadPart(p));
        });
        using var missingSvPkg = OpenBytes(missingSv);
        Refuse(() => OfdIntegrityProtection.Verify(missingSvPkg));
    }

    static void Budgets()
    {
        var cert = SyntheticCert(Pub1, [0x0b], "CA", "Budget");
        using var src = OpenBytes(CreateSampleOfd());

        Refuse(() => OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(Priv1, cert), new OfdIntegrityLimits(MaxParts: 1)));
        Refuse(() => OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(Priv1, cert), new OfdIntegrityLimits(MaxWorkBytes: 128)));
        Refuse(() => OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(Priv1, cert), new OfdIntegrityLimits(MaxManifestBytes: 32)));
        Refuse(() => OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(Priv1, cert), new OfdIntegrityLimits(MaxSignedValueBytes: 32)));

        var prot = OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(Priv1, cert));
        using var protPkg = OpenBytes(prot.PackageBytes);
        Refuse(() => OfdIntegrityProtection.Verify(protPkg, new OfdIntegrityLimits(MaxParts: 1)));
        Refuse(() => OfdIntegrityProtection.Verify(protPkg, new OfdIntegrityLimits(MaxManifestBytes: 32)));
        Refuse(() => OfdIntegrityProtection.Verify(protPkg, new OfdIntegrityLimits(MaxSignedValueBytes: 32)));
        Refuse(() => OfdIntegrityProtection.Verify(protPkg, new OfdIntegrityLimits(MaxPartBytes: 32)));
        Refuse(() => OfdIntegrityProtection.Verify(protPkg, new OfdIntegrityLimits(MaxWorkBytes: 128)));
    }
}
