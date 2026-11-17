using System.Security.Cryptography;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class OfdDocumentCryptoTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("OFD document crypto password (1.1.1) round-trips real OFD package", PasswordRoundTrip),
        ("OFD document crypto certificate (1.1.2) round-trips real OFD package", CertificateRoundTrip),
        ("OFD document crypto multi-recipient seed unwraps any authorized user", MultiRecipient),
        ("OFD document crypto chained Relative layers and partial PartFilter round-trip", ChainedAndFiltered),
        ("OFD document crypto per-entry DecryptSeedLoc override decrypts and cleans up", PerEntryDecryptSeed),
        ("OFD document crypto handles zero-byte parts and deterministic KAT output", ZeroByteAndDeterministic),
        ("OFD document crypto refuses wrong secrets, tampering, bad chains and path escapes", Refusals),
        ("OFD document crypto budgets refuse out-of-range and oversized inputs", Budgets)
    ];

    static readonly byte[] KatPriv = Convert.FromHexString("1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0");
    static readonly byte[] KatK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
    static readonly byte[] KatCertBlob = Convert.FromHexString("3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274");
    static readonly byte[] KatFek = Convert.FromHexString("000102030405060708090a0b0c0d0e0f");
    static readonly byte[] KatIv = Convert.FromHexString("101112131415161718191a1b1c1d1e1f");

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void True(bool cond, string msg) { if (!cond) throw new Exception(msg); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or ArgumentOutOfRangeException or InvalidOperationException or FileNotFoundException or FormatException or System.Xml.XmlException) { return; } throw new Exception("Expected bounded OFD document crypto refusal."); }

    static byte[] CreateSampleOfd(string text = "加密测试文档 / OFD Crypto 2026")
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("00000000000000000000000000000302", Title: "加密样例", CreationDate: new DateOnly(2026, 11, 17)), new Box(0, 0, 120, 80));
        var font = doc.AddFont("Noto Sans CJK SC", "sans-serif");
        var img = doc.AddRgbImage(2, 1, [255, 0, 0, 0, 255, 0]);
        doc.AddPage().AddText(text, new Box(10, 10, 100, 12), font, 5, advances: Enumerable.Repeat(5d, text.Length - 1).ToArray());
        doc.AddPage().AddImage(img, new Box(10, 10, 40, 20));
        using var ms = new MemoryStream();
        doc.Write(ms);
        return ms.ToArray();
    }

    static OfdPackage OpenBytes(byte[] bytes) => OfdPackage.Open(new MemoryStream(bytes, writable: false));

    static void AssertPackagesEqual(byte[] expectedBytes, byte[] actualBytes)
    {
        using var expected = OpenBytes(expectedBytes);
        using var actual = OpenBytes(actualBytes);
        Eq(expected.Parts.Count, actual.Parts.Count);
        for (var i = 0; i < expected.Parts.Count; i++)
        {
            var part = expected.Parts[i];
            Eq(part, actual.Parts[i]);
            True(expected.ReadPart(part).AsSpan().SequenceEqual(actual.ReadPart(part)), $"Part '{part}' bytes differ after decrypt.");
        }
    }

    static void PasswordRoundTrip()
    {
        var plainBytes = CreateSampleOfd();
        using var plainPkg = OpenBytes(plainBytes);
        var encResult = OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions(
            [new OfdPasswordRecipient("ofd-pw-éñ", "alice", "Owner")],
            EncryptDate: "2026-11-17T10:20:30",
            Parameters: [new EncryptionsParameter("alg", "string", "SM4-CBC")],
            ExtendParams: [new DecryptSeedParameter("note", "synthetic")]));

        Eq("1", encResult.EncryptInfoId);
        Eq(true, encResult.Relative is null);
        Eq("1.1.1", encResult.EncryptCaseId);
        Eq("ENCRYPTED_UNVERIFIED", encResult.CryptographicStatus);
        Eq(plainPkg.Parts.Count - 1, encResult.EncryptedEntryCount);
        Eq(1, encResult.PreservedPartCount); // OFD.xml only

        using var encPkg = OpenBytes(encResult.PackageBytes);
        True(encPkg.Contains("OFD.xml"), "OFD.xml must stay unencrypted.");
        True(encPkg.Contains("Encryptions.xml"), "Encryptions.xml must exist.");
        True(encPkg.Contains("Encrypt_1/decryptseed.dat"), "decryptseed.dat must exist.");
        True(encPkg.Contains("Encrypt_1/entriesmap.dat"), "entriesmap.dat must exist.");
        True(encPkg.ReadPart("OFD.xml").AsSpan().SequenceEqual(plainPkg.ReadPart("OFD.xml")), "OFD.xml must be unchanged.");
        True(!encPkg.Contains("Doc_0/Document.xml"), "Plaintext Document.xml must be replaced by .enc.");
        True(encPkg.Contains("Doc_0/Document.xml.enc"), "Encrypted Document.xml.enc must exist.");

        var inspection = OfdDocumentCrypto.Inspect(encPkg);
        Eq(1, inspection.MaxId);
        Eq(1, inspection.LayerCount);
        Eq(0, inspection.MaxChainDepth);
        Eq("ENCRYPTED_UNVERIFIED", inspection.CryptographicStatus);
        Eq("1.1.1", inspection.Layers[0].EncryptCaseId);
        Eq("alice", inspection.Layers[0].UserNames[0]);
        Eq("Owner", inspection.Layers[0].UserTypes[0]);
        Eq(encResult.EncryptedEntryCount, inspection.Layers[0].EntryCount);

        Refuse(() => { using var r = OfdReader.Open(new MemoryStream(encResult.PackageBytes, false)); _ = r.GetPageCount(); });

        var decResult = OfdDocumentCrypto.DecryptWithPassword(encPkg, "ofd-pw-éñ");
        Eq(1, decResult.DecryptedLayerCount);
        Eq(encResult.EncryptedEntryCount, decResult.DecryptedEntryCount);
        Eq("NOT_VERIFIED", decResult.CertificateTrustStatus);
        AssertPackagesEqual(plainBytes, decResult.PackageBytes);

        using var reader = OfdReader.Open(new MemoryStream(decResult.PackageBytes, false));
        Eq(2, reader.GetPageCount());
        True(reader.ExtractText()[0].Contains("加密测试文档"), "Restored OFD text must be readable.");
    }

    static void CertificateRoundTrip()
    {
        var plainBytes = CreateSampleOfd("证书保护文档 / Cert Crypto");
        using var plainPkg = OpenBytes(plainBytes);
        var pub = Sm2Encryption.DerivePublicKey(KatPriv);
        var encResult = OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions(
            [new OfdCertRecipient(pub, KatCertBlob, "bob", "User")]));

        Eq("1.1.2", encResult.EncryptCaseId);
        using var encPkg = OpenBytes(encResult.PackageBytes);
        var inspection = OfdDocumentCrypto.Inspect(encPkg);
        Eq("1.1.2", inspection.Layers[0].EncryptCaseId);
        Eq("bob", inspection.Layers[0].UserNames[0]);

        var decResult = OfdDocumentCrypto.DecryptWithPrivateKey(encPkg, KatPriv);
        AssertPackagesEqual(plainBytes, decResult.PackageBytes);

        using var reader = OfdReader.Open(new MemoryStream(decResult.PackageBytes, false));
        Eq(2, reader.GetPageCount());
        True(reader.ExtractText()[0].Contains("证书保护文档"), "Restored cert-encrypted OFD text must be readable.");
    }

    static void MultiRecipient()
    {
        var plainBytes = CreateSampleOfd();
        using var plainPkg = OpenBytes(plainBytes);

        var pwEnc = OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions(
            [new OfdPasswordRecipient("pw-alice", "alice", "Owner"), new OfdPasswordRecipient("pw-bob", "bob", "User")]));
        using var pwPkg = OpenBytes(pwEnc.PackageBytes);
        AssertPackagesEqual(plainBytes, OfdDocumentCrypto.DecryptWithPassword(pwPkg, "pw-bob").PackageBytes);
        AssertPackagesEqual(plainBytes, OfdDocumentCrypto.DecryptWithPassword(pwPkg, "pw-alice", "alice").PackageBytes);
        Refuse(() => OfdDocumentCrypto.DecryptWithPassword(pwPkg, "pw-bob", "alice"));

        var (priv2, pub2) = Sm2Encryption.GenerateKeyPair();
        var pub1 = Sm2Encryption.DerivePublicKey(KatPriv);
        var certEnc = OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions(
            [new OfdCertRecipient(pub1, KatCertBlob, "carol", "Owner"), new OfdCertRecipient(pub2, KatCertBlob, "dave", "User")]));
        using var certPkg = OpenBytes(certEnc.PackageBytes);
        AssertPackagesEqual(plainBytes, OfdDocumentCrypto.DecryptWithPrivateKey(certPkg, priv2).PackageBytes);
        AssertPackagesEqual(plainBytes, OfdDocumentCrypto.DecryptWithPrivateKey(certPkg, KatPriv, "carol").PackageBytes);
        Refuse(() => OfdDocumentCrypto.DecryptWithPrivateKey(certPkg, priv2, "carol"));
    }

    static void ChainedAndFiltered()
    {
        var plainBytes = CreateSampleOfd("链式多层加密 / Chained Crypto");
        using var plainPkg = OpenBytes(plainBytes);

        // Layer 1: password protection over all parts
        var layer1 = OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions(
            [new OfdPasswordRecipient("layer1-pw", "alice", "Owner")],
            EncryptDate: "2026-11-17T01:02:03"));

        // Layer 2: certificate re-encryption over the already-encrypted package (Relative="1")
        using var layer1Pkg = OpenBytes(layer1.PackageBytes);
        var pub = Sm2Encryption.DerivePublicKey(KatPriv);
        var layer2 = OfdDocumentCrypto.Encrypt(layer1Pkg, new OfdEncryptOptions(
            [new OfdCertRecipient(pub, KatCertBlob, "bob", "User")],
            CiphertextSuffix: ".enc2",
            EncryptDate: "2026-11-17T02:03:04"));

        Eq("2", layer2.EncryptInfoId);
        Eq("1", layer2.Relative);
        using var layer2Pkg = OpenBytes(layer2.PackageBytes);
        var inspection = OfdDocumentCrypto.Inspect(layer2Pkg);
        Eq(2, inspection.MaxId);
        Eq(2, inspection.LayerCount);
        Eq(1, inspection.MaxChainDepth);
        True(layer2Pkg.Contains("Encrypt_1/decryptseed.dat") && layer2Pkg.Contains("Encrypt_2/decryptseed.dat"), "Both layer seeds must exist.");
        True(layer2Pkg.Contains("Doc_0/Document.xml.enc.enc2"), "Layer 2 must wrap layer 1 ciphertext.");

        var dec = OfdDocumentCrypto.Decrypt(layer2Pkg,
        [
            new OfdPasswordCredential("layer1-pw", EncryptInfoId: "1"),
            new OfdPrivateKeyCredential(KatPriv, EncryptInfoId: "2")
        ]);
        Eq(2, dec.DecryptedLayerCount);
        AssertPackagesEqual(plainBytes, dec.PackageBytes);

        // Filtered partial-scope chained encryption: layer 1 encrypts Document.xml, layer 2 encrypts Page_0/Content.xml
        var p1 = OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions(
            [new OfdPasswordRecipient("p1-pw", "u1")],
            EncryptScope: "Doc_0/Document.xml",
            PartFilter: p => p == "Doc_0/Document.xml"));
        using var p1Pkg = OpenBytes(p1.PackageBytes);
        True(p1Pkg.Contains("Doc_0/Pages/Page_0/Content.xml"), "Unselected page must remain unencrypted.");
        var p2 = OfdDocumentCrypto.Encrypt(p1Pkg, new OfdEncryptOptions(
            [new OfdPasswordRecipient("p2-pw", "u2")],
            EncryptScope: "Doc_0/Pages/Page_0/Content.xml",
            PartFilter: p => p == "Doc_0/Pages/Page_0/Content.xml"));
        using var p2Pkg = OpenBytes(p2.PackageBytes);
        var decPartial = OfdDocumentCrypto.Decrypt(p2Pkg, [new OfdPasswordCredential("p1-pw"), new OfdPasswordCredential("p2-pw")]);
        AssertPackagesEqual(plainBytes, decPartial.PackageBytes);
    }

    static void PerEntryDecryptSeed()
    {
        var plainBytes = CreateSampleOfd("Per-entry seed override");
        using var plainPkg = OpenBytes(plainBytes);
        var partNames = plainPkg.Parts.Where(p => p != "OFD.xml").ToArray();
        True(partNames.Length >= 2, "Sample OFD must have multiple parts.");

        var fek1 = KatFek;
        var iv1 = KatIv;
        var fek2 = Convert.FromHexString("0f0e0d0c0b0a09080706050403020100");
        var iv2 = Convert.FromHexString("1f1e1d1c1b1a19181716151413121110");

        var seed1 = OfdDecryptSeed.ToXml(OfdDecryptSeed.FromFekUsers("1", [OfdFekProtection.PasswordWrap("pw-main", fek1, iv1, "alice", "Owner")]));
        var seed2 = OfdDecryptSeed.ToXml(OfdDecryptSeed.FromFekUsers("1-special", [OfdFekProtection.PasswordWrap("pw-entry", fek2, iv2, "alice", "User")]));

        var builder = new OfdPackageBuilder();
        builder.AddPart("OFD.xml", plainPkg.ReadPart("OFD.xml"));
        builder.AddPart("Encrypt_1/decryptseed.dat", seed1);
        builder.AddPart("Encrypt_1/entry-seed.dat", seed2);

        var entries = new List<EntriesMapEntry>();
        for (var i = 0; i < partNames.Length; i++)
        {
            var p = partNames[i];
            var ep = p + ".enc";
            var useEntrySeed = i == 0;
            var cipher = Sm4BlockCipher.EncryptCbc(useEntrySeed ? fek2 : fek1, useEntrySeed ? iv2 : iv1, plainPkg.ReadPart(p));
            builder.AddPart(ep, cipher);
            entries.Add(new EntriesMapEntry("/" + p, "/" + ep, useEntrySeed ? "entry-seed.dat" : null));
        }

        builder.AddPart("Encrypt_1/entriesmap.dat", OfdEntriesMap.ToXml(new EntriesMapRecord("1", entries)));
        builder.AddPart("Encryptions.xml", OfdEncryptions.ToXml(new EncryptionsRecord([
            new EncryptionsInfo("1", null, new EncryptionsProvider("ofdrw-crypto", null, null, null, null), "All", null, null, "/Encrypt_1/decryptseed.dat", "/Encrypt_1/entriesmap.dat")
        ])));

        using var ms = new MemoryStream();
        builder.Write(ms);
        ms.Position = 0;
        using var encPkg = OfdPackage.Open(ms);
        var inspection = OfdDocumentCrypto.Inspect(encPkg);
        Eq(partNames.Length, inspection.Layers[0].EntryCount);

        // Missing entry credential fails; providing both restores exact bytes and strips entry-seed.dat too
        Refuse(() => OfdDocumentCrypto.DecryptWithPassword(encPkg, "pw-main"));
        var dec = OfdDocumentCrypto.Decrypt(encPkg, [new OfdPasswordCredential("pw-main"), new OfdPasswordCredential("pw-entry")]);
        AssertPackagesEqual(plainBytes, dec.PackageBytes);
    }

    static void ZeroByteAndDeterministic()
    {
        var baseBytes = CreateSampleOfd();
        using var basePkg = OpenBytes(baseBytes);
        var withEmptyBuilder = new OfdPackageBuilder();
        foreach (var p in basePkg.Parts) withEmptyBuilder.AddPart(p, basePkg.ReadPart(p));
        withEmptyBuilder.AddPart("Doc_0/Res/empty.bin", Array.Empty<byte>());
        using var ms = new MemoryStream();
        withEmptyBuilder.Write(ms);
        var withEmptyBytes = ms.ToArray();

        using var emptyPkg = OpenBytes(withEmptyBytes);
        var pub = Sm2Encryption.DerivePublicKey(KatPriv);
        var opts = new OfdEncryptOptions(
            [new OfdCertRecipient(pub, KatCertBlob, "bob", null, KatK)],
            EncryptDate: "2026-11-17T12:00:00",
            FixedFek: KatFek,
            FixedIv: KatIv);

        var run1 = OfdDocumentCrypto.Encrypt(emptyPkg, opts);
        var run2 = OfdDocumentCrypto.Encrypt(emptyPkg, opts);
        True(run1.PackageBytes.AsSpan().SequenceEqual(run2.PackageBytes), "Deterministic KAT encryption must emit byte-identical ZIP packages.");

        using var encPkg = OpenBytes(run1.PackageBytes);
        var dec = OfdDocumentCrypto.DecryptWithPrivateKey(encPkg, KatPriv);
        AssertPackagesEqual(withEmptyBytes, dec.PackageBytes);
        using var decPkg = OpenBytes(dec.PackageBytes);
        Eq(0, decPkg.ReadPart("Doc_0/Res/empty.bin").Length);
    }

    static void Refusals()
    {
        var plainBytes = CreateSampleOfd();
        using var plainPkg = OpenBytes(plainBytes);

        // Unencrypted package inspect/decrypt refuse
        Refuse(() => OfdDocumentCrypto.Inspect(plainPkg));
        Refuse(() => OfdDocumentCrypto.DecryptWithPassword(plainPkg, "pw"));

        // Invalid encrypt options
        Refuse(() => OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([])));
        Refuse(() => OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a"), new OfdCertRecipient(Sm2Encryption.DerivePublicKey(KatPriv), KatCertBlob, "b")])));
        Refuse(() => OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a")], CiphertextSuffix: "../bad")));
        Refuse(() => OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a")], FixedFek: new byte[15])));
        Refuse(() => OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a")], FixedIv: new byte[15])));
        Refuse(() => OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a")], PartFilter: _ => false)));
        Refuse(() => OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a")], DecryptSeedLoc: "/same.dat", EntriesMapLoc: "/same.dat")));
        Refuse(() => OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a")], DecryptSeedLoc: "/OFD.xml")));

        var enc = OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("good-pw", "alice")], FixedFek: KatFek, FixedIv: KatIv));
        using var encPkg = OpenBytes(enc.PackageBytes);

        // Wrong password / wrong key / empty credentials
        Refuse(() => OfdDocumentCrypto.DecryptWithPassword(encPkg, "wrong-pw"));
        Refuse(() => OfdDocumentCrypto.DecryptWithPrivateKey(encPkg, KatPriv));
        Refuse(() => OfdDocumentCrypto.Decrypt(encPkg, Array.Empty<OfdDecryptionCredential>()));

        // Tamper ciphertext
        byte[] TamperPart(string targetPart, Func<byte[], byte[]> mutator)
        {
            var b = new OfdPackageBuilder();
            foreach (var p in encPkg.Parts)
            {
                var data = encPkg.ReadPart(p);
                b.AddPart(p, p == targetPart ? mutator(data) : data);
            }
            using var s = new MemoryStream();
            b.Write(s);
            return s.ToArray();
        }

        var tamperedCipher = TamperPart("Doc_0/Document.xml.enc", bytes => { var copy = (byte[])bytes.Clone(); copy[^1] ^= 0xFF; return copy; });
        using (var tp = OpenBytes(tamperedCipher)) Refuse(() => OfdDocumentCrypto.DecryptWithPassword(tp, "good-pw"));

        // Mismatched entriesmap ID
        var badMap = TamperPart("Encrypt_1/entriesmap.dat", _ => OfdEntriesMap.ToXml(new EntriesMapRecord("999", [new EntriesMapEntry("/Doc_0/Document.xml", "/Doc_0/Document.xml.enc", null)])));
        using (var tp = OpenBytes(badMap)) { Refuse(() => OfdDocumentCrypto.Inspect(tp)); Refuse(() => OfdDocumentCrypto.DecryptWithPassword(tp, "good-pw")); }

        // Broken Relative chain (missing target & cycle)
        var missingRel = TamperPart("Encryptions.xml", _ => OfdEncryptions.ToXml(new EncryptionsRecord([
            new EncryptionsInfo("1", "99", new EncryptionsProvider("p", null, null, null, null), "All", null, null, "/Encrypt_1/decryptseed.dat", "/Encrypt_1/entriesmap.dat")
        ])));
        using (var tp = OpenBytes(missingRel)) { Refuse(() => OfdDocumentCrypto.Inspect(tp)); Refuse(() => OfdDocumentCrypto.DecryptWithPassword(tp, "good-pw")); }

        var cycleRel = TamperPart("Encryptions.xml", _ => OfdEncryptions.ToXml(new EncryptionsRecord([
            new EncryptionsInfo("1", "2", new EncryptionsProvider("p", null, null, null, null), "All", null, null, "/Encrypt_1/decryptseed.dat", "/Encrypt_1/entriesmap.dat"),
            new EncryptionsInfo("2", "1", new EncryptionsProvider("p", null, null, null, null), "All", null, null, "/Encrypt_1/decryptseed.dat", "/Encrypt_1/entriesmap.dat")
        ])));
        using (var tp = OpenBytes(cycleRel)) Refuse(() => OfdDocumentCrypto.Inspect(tp));

        // Entriesmap targeting OFD.xml or path traversal
        var targetOfd = TamperPart("Encrypt_1/entriesmap.dat", _ => OfdEntriesMap.ToXml(new EntriesMapRecord("1", [new EntriesMapEntry("/OFD.xml", "/Doc_0/Document.xml.enc", null)])));
        using (var tp = OpenBytes(targetOfd)) Refuse(() => OfdDocumentCrypto.DecryptWithPassword(tp, "good-pw"));

        var traversal = TamperPart("Encrypt_1/entriesmap.dat", _ => OfdEntriesMap.ToXml(new EntriesMapRecord("1", [new EntriesMapEntry("/Doc_0/../OFD.xml", "/Doc_0/Document.xml.enc", null)])));
        using (var tp = OpenBytes(traversal)) Refuse(() => OfdDocumentCrypto.DecryptWithPassword(tp, "good-pw"));

        // Empty Encryptions.xml
        var emptyEnc = TamperPart("Encryptions.xml", _ => OfdEncryptions.ToXml(new EncryptionsRecord([])));
        using (var tp = OpenBytes(emptyEnc)) Refuse(() => OfdDocumentCrypto.Inspect(tp));

        // Package missing OFD.xml
        var noOfdBuilder = new OfdPackageBuilder().AddPart("Encryptions.xml", encPkg.ReadPart("Encryptions.xml"));
        using var noOfdMs = new MemoryStream();
        noOfdBuilder.Write(noOfdMs);
        noOfdMs.Position = 0;
        using var noOfdPkg = OfdPackage.Open(noOfdMs);
        Refuse(() => OfdDocumentCrypto.Inspect(noOfdPkg));
        Refuse(() => OfdDocumentCrypto.Encrypt(noOfdPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a")])));
    }

    static void Budgets()
    {
        Refuse(() => OfdDocumentCrypto.Inspect(OpenBytes(CreateSampleOfd()), new OfdDocumentCryptoLimits(MaxEncryptInfos: 0)));
        Refuse(() => OfdDocumentCrypto.Inspect(OpenBytes(CreateSampleOfd()), new OfdDocumentCryptoLimits(MaxEntriesPerOperation: 0)));
        Refuse(() => OfdDocumentCrypto.Inspect(OpenBytes(CreateSampleOfd()), new OfdDocumentCryptoLimits(MaxPartBytes: 0)));
        Refuse(() => OfdDocumentCrypto.Inspect(OpenBytes(CreateSampleOfd()), new OfdDocumentCryptoLimits(MaxWorkBytes: 0)));

        var plainBytes = CreateSampleOfd();
        using var plainPkg = OpenBytes(plainBytes);
        Refuse(() => OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a")]), new OfdDocumentCryptoLimits(MaxEntriesPerOperation: 1)));
        Refuse(() => OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a")]), new OfdDocumentCryptoLimits(MaxWorkBytes: 32)));

        var enc = OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient("pw", "a")]));
        using var encPkg = OpenBytes(enc.PackageBytes);
        Refuse(() => OfdDocumentCrypto.DecryptWithPassword(encPkg, "pw", limits: new OfdDocumentCryptoLimits(MaxEntriesPerOperation: 1)));
        Refuse(() => OfdDocumentCrypto.DecryptWithPassword(encPkg, "pw", limits: new OfdDocumentCryptoLimits(MaxPartBytes: 16)));
    }
}
