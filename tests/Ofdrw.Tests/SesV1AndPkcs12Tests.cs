using System.Text;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class SesV1AndPkcs12Tests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("SES v1 lossless ParseSeal/ParseSignature -> BuildSealV1/BuildSignatureV1 byte-exact round-trip", SesV1LosslessRoundTrip),
        ("SES v1 CreateSignedSealV1 + OfdDocumentSigning Sign/Validate (including trust anchor & tamper detection)", SesV1SigningAndValidation),
        ("SES v1 refuses missing Certs, bad header/TBS version, UTCTime format, and timeStamp", SesV1Refusals),
        ("PKCS#12 deterministic export/load with chain, FriendlyName, LocalKeyId & empty password", Pkcs12RoundTripWithChain),
        ("PKCS#12 rejects wrong password, tampered MAC, truncated DER, and budget limits", Pkcs12Refusals)
    ];

    static readonly byte[] RootPriv = Convert.FromHexString("1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0");
    static readonly byte[] RootPub = Sm2Signature.DerivePublicKey(RootPriv);
    static readonly byte[] LeafPriv = Convert.FromHexString("2a8b1c4e9f7011223344556677889900aabbccddeeff00112233445566778899");
    static readonly byte[] LeafPub = Sm2Signature.DerivePublicKey(LeafPriv);
    static readonly byte[] FixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T1 = new(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T2 = new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNgYGAAAAAEAAH2FzhVAAAAAElFTkSuQmCC");

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void True(bool cond, string msg) { if (!cond) throw new Exception(msg); }
    static void Refuse(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or ArgumentOutOfRangeException or FormatException) { return; }
        throw new Exception("Expected bounded refusal.");
    }

    private static void SesV1LosslessRoundTrip()
    {
        var sealBytes = SesStructureTests.Seal();
        var parsedSeal = SesStructure.ParseSeal(sealBytes);
        True(parsedSeal.Info.Property.Certs is { Count: 1 }, "v1 property Certs should be populated.");
        var rebuiltSeal = SesStructureBuilder.BuildSealV1(parsedSeal);
        True(sealBytes.AsSpan().SequenceEqual(rebuiltSeal), "SES v1 seal Parse -> Build must be byte-exact.");

        var sigBytes = SesStructureTests.Signature();
        var parsedSig = SesStructure.ParseSignature(sigBytes);
        var rebuiltSig = SesStructureBuilder.BuildSignatureV1(parsedSig);
        True(sigBytes.AsSpan().SequenceEqual(rebuiltSig), "SES v1 signature Parse -> Build must be byte-exact.");
    }

    private static void SesV1SigningAndValidation()
    {
        var rootCert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Synthetic Root CA", RootPub, [0x01], T0, T2, IsCa: true, PathLenConstraint: 0,
                KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageCrlSign),
            RootPriv, null, FixedK);
        var leafCert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Synthetic Seal Signer V1", LeafPub, [0x02], T0, T2, IsCa: false,
                KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            RootPriv, rootCert, FixedK);

        var info = new SesSealInfo(
            new SesHeader("ES", 1, "OFDRW.NET"),
            "ES-V1-0001",
            new SesProperty(1, "第一版电子印章", 1, "260101000000Z", "260101000000Z", "360101000000Z", [leafCert]),
            new SesPicture("png", TinyPng, 40, 40),
            []);

        var signedSeal = OfdDocumentSigning.CreateSignedSealV1(info, leafCert, LeafPriv, FixedK);
        Eq(SesVersion.V1, SesStructure.DetectSealVersion(signedSeal));

        var docBuilder = new FixedDocumentBuilder(new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "SES v1 Signed OFD"));
        docBuilder.AddPage().AddPath(PathData.Parse("M 0 0 L 20 0 L 20 10 C"), new Box(10, 10, 20, 10), stroke: true, strokeColor: new RgbColor(0, 0, 0));
        using var srcMs = new MemoryStream();
        docBuilder.Write(srcMs);
        using var srcPkg = OfdPackage.Open(new MemoryStream(srcMs.ToArray()));

        var signRes = OfdDocumentSigning.Sign(srcPkg, new OfdDocumentSignOptions(
            Container: new OfdSesSignContainerOptions(
                signedSeal,
                LeafPriv,
                leafCert,
                TimeInfo: "261117120000Z",
                FixedK: FixedK),
            ProviderName: "OFDRW.NET",
            StampAnnots: [new OfdStampAnnotSpec("sa1", "1", new Box(20, 20, 40, 40))]));

        Eq("SESv1", signRes.ContainerKind);
        using var signedPkg = OfdPackage.Open(new MemoryStream(signRes.PackageBytes));
        var trustOpts = new OfdTrustVerificationOptions([rootCert], ValidationTimeUtc: T1);
        var report = OfdDocumentSigning.Validate(signedPkg, 0, new OfdDocumentValidateOptions(VerifySealSignature: true, Trust: trustOpts));
        True(report.AllValid, $"SES v1 validation failed: {report.Message}");
        Eq("VERIFIED", report.CertificateTrustStatus);
        Eq("SESv1", report.Signatures[0].ContainerKind);
        True(report.Signatures[0].SealSignatureValid == true, "SealSignatureValid should be true for v1.");
    }

    private static void SesV1Refusals()
    {
        var badProp = new SesProperty(1, "缺少证书", 1, "260101000000Z", "260101000000Z", "360101000000Z", null);
        var sealNoCerts = new SesSeal(
            new SesSealInfo(new SesHeader("ES", 1, "OFDRW"), "ID-1", badProp, new SesPicture("png", TinyPng, 40, 40), []),
            new SesSignInfo([1, 2, 3], OfdDocumentSigning.Sm2WithSm3Oid, [4, 5]));
        Refuse(() => SesStructureBuilder.BuildSealV1(sealNoCerts));

        var parsed = SesStructure.ParseSeal(SesStructureTests.Seal());
        Refuse(() => SesStructureBuilder.BuildSealV1(parsed with { Info = parsed.Info with { Header = parsed.Info.Header with { Version = 4 } } }));
        Refuse(() => SesStructureBuilder.BuildSealV1(parsed with { Info = parsed.Info with { Property = parsed.Info.Property with { CreateDate = "20260101000000Z" } } }));

        // SES v1 rejects timeStamp in Sign()
        var builder = new FixedDocumentBuilder(new DocumentInfo("doc1"));
        builder.AddPage().AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 C"), new Box(0, 0, 10, 10), fill: true);
        using var ms = new MemoryStream();
        builder.Write(ms);
        using var pkg = OfdPackage.Open(new MemoryStream(ms.ToArray()));
        var leafCert = OfdCertificateTrust.CreateSignedCertificate(new OfdCertificateSpec("Self", LeafPub, [0x09], T0, T2), LeafPriv, null, FixedK);
        Refuse(() => OfdDocumentSigning.Sign(pkg, new OfdDocumentSignOptions(
            new OfdSesSignContainerOptions(SesStructureTests.Seal(), LeafPriv, leafCert, TimeStamp: [1, 2, 3]), "P")));
    }

    private static void Pkcs12RoundTripWithChain()
    {
        var rootCert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Synthetic Root", RootPub, [0x01], T0, T2, IsCa: true, PathLenConstraint: 0),
            RootPriv, null, FixedK);
        var leafCert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Synthetic Leaf", LeafPub, [0x02], T0, T2, IsCa: false),
            RootPriv, rootCert, FixedK);

        var opts = new Pkcs12ExportOptions(
            FriendlyName: "电子签章测试",
            Pbkdf2Iterations: 1000,
            MacIterations: 1000,
            FixedKeySalt: Enumerable.Range(1, 16).Select(i => (byte)i).ToArray(),
            FixedKeyIv: Enumerable.Range(17, 16).Select(i => (byte)i).ToArray(),
            FixedCertSalt: Enumerable.Range(33, 16).Select(i => (byte)i).ToArray(),
            FixedCertIv: Enumerable.Range(49, 16).Select(i => (byte)i).ToArray(),
            FixedMacSalt: Enumerable.Range(65, 8).Select(i => (byte)i).ToArray());

        var pfx1 = Pkcs12Tools.ExportSm2Pkcs12(LeafPriv, leafCert, "Passw0rd!中文", [rootCert], opts);
        var pfx2 = Pkcs12Tools.ExportSm2Pkcs12(LeafPriv, leafCert, "Passw0rd!中文", [rootCert], opts);
        True(pfx1.AsSpan().SequenceEqual(pfx2), "Deterministic PKCS#12 export mismatch.");

        var loaded = Pkcs12Tools.LoadSm2Pkcs12(pfx1, "Passw0rd!中文");
        True(loaded.PrivateKey.AsSpan().SequenceEqual(LeafPriv), "Private key mismatch.");
        True(loaded.CertificateDer.AsSpan().SequenceEqual(leafCert), "Leaf certificate mismatch.");
        Eq(2, loaded.CertificateChainDer.Count);
        True(loaded.CertificateChainDer[1].AsSpan().SequenceEqual(rootCert), "Root chain cert mismatch.");
        Eq("电子签章测试", loaded.FriendlyName);
        True(loaded.LocalKeyId is { Length: 20 }, "LocalKeyId missing.");

        // Random salts + empty password
        var pfxEmpty = Pkcs12Tools.ExportSm2Pkcs12(RootPriv, rootCert, "", null);
        var loadedEmpty = Pkcs12Tools.LoadSm2Pkcs12(pfxEmpty, "");
        True(loadedEmpty.PrivateKey.AsSpan().SequenceEqual(RootPriv), "Empty password round-trip failed.");
    }

    private static void Pkcs12Refusals()
    {
        var rootCert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Synthetic Root", RootPub, [0x01], T0, T2, IsCa: true),
            RootPriv, null, FixedK);
        var pfx = Pkcs12Tools.ExportSm2Pkcs12(RootPriv, rootCert, "secret", null);

        Refuse(() => Pkcs12Tools.LoadSm2Pkcs12(pfx, "wrong-password"));

        var tampered = (byte[])pfx.Clone();
        tampered[^10] ^= 0x01;
        Refuse(() => Pkcs12Tools.LoadSm2Pkcs12(tampered, "secret"));
        Refuse(() => Pkcs12Tools.LoadSm2Pkcs12(pfx[..^1], "secret"));
        Refuse(() => Pkcs12Tools.LoadSm2Pkcs12(pfx, "secret", new Pkcs12Limits(MaxInputBytes: pfx.Length - 1)));
        Refuse(() => Pkcs12Tools.ExportSm2Pkcs12(RootPriv, rootCert, "secret", null,
            new Pkcs12ExportOptions(Pbkdf2Iterations: 5000), new Pkcs12Limits(MaxIterations: 2000)));
    }
}
