using System.Text;
using System.Text.Json;
using Ofdrw.Tool;
using static SesStructureTests;

internal static class SignedDataBuilderTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SignedData builder reproduces 293 KAT byte-for-byte", KatBuild),
        ("SignedData builder multi-signer with extra certificate", MultiSignerBuild),
        ("SignedData builder round-trips through the reader", RoundTrip),
        ("SignedData builder certificate ordering and signer count", CertOrdering),
        ("SignedData builder input and structure refusals", Refusals),
        ("SignedData builder budgets refuse oversized input", Budgets),
        ("SignedData builder samples and reports are deterministic", Samples)
    ];

    const string GmSigned = "1.2.156.10197.6.1.4.2.2";
    const string GmData = "1.2.156.10197.6.1.4.2.1";
    const string Sm3 = "1.2.156.10197.1.401";
    const string Sm2Sign = "1.2.156.10197.1.301.1";

    // The committed 293 synthetic KAT (samples/documents/signed-data/signed-data-kat.der, independently built
    // in pure Python) and its opaque inputs. content is a synthetic 32-byte placeholder (SHA-256 of a fixed
    // string, not a real SM3 digest); the signatures are synthetic SM2Signature-shaped SEQUENCEs (not real
    // signatures); cert-v3/cert-v1 are reviewed synthetic certificates. Structure only, nothing verified, no
    // real SignedValue/certificate/private key.
    const string KatDer = "308201de060a2a811ccf550601040202a08201ce308201ca020101310c300a06082a811ccf550183113030060a2a811ccf550601040201a02204208151451a2ebd5815279bdaf17281d29b2d8d01e7065fabc28a5a2f1ca5c8bf91a081dd3081da3081c4a00302010202050102030405300a06082a811ccf5501837530323130300906035504061302434e300f060355040a0c08e6b58be8af954341301206035504030c0be6b58be8af95e6a0b943413020170d3236303130313030303030305a180f32303336303130313030303030305a30173115301306035504030c0ce6b58be8af95e4b8bbe4bd93301c301306072a8648ce3d020106082a811ccf5501822d03050004112233a31d301b300c0603551d130101ff04023000300b0603551d0f0404030205a0300a06082a811ccf55018375030500deadbeef3181a43081a1020101303b30323130300906035504061302434e300f060355040a0c08e6b58be8af954341301206035504030c0be6b58be8af95e6a0b9434102050102030405300a06082a811ccf55018311300b06092a811ccf5501822d010446304402201b63843cd76dd3203b5dc1e5e93be2ef528b981c6e456856b948d4f9743973c9022061ea65c400dc05759bfee49e7fc38ccaea9c9d0b98525dc232b15f0dcc477122";
    const string ContentHex = "8151451a2ebd5815279bdaf17281d29b2d8d01e7065fabc28a5a2f1ca5c8bf91";
    const string Sm2SigHex = "304402201b63843cd76dd3203b5dc1e5e93be2ef528b981c6e456856b948d4f9743973c9022061ea65c400dc05759bfee49e7fc38ccaea9c9d0b98525dc232b15f0dcc477122";
    const string Sig2Hex = "304402201b63843cd76dd3203b5dc1e5e93be2ef528b981c6e456856b948d4f9743973ca022061ea65c400dc05759bfee49e7fc38ccaea9c9d0b98525dc232b15f0dcc477123";
    const string CertV3Hex = "3081da3081c4a00302010202050102030405300a06082a811ccf5501837530323130300906035504061302434e300f060355040a0c08e6b58be8af954341301206035504030c0be6b58be8af95e6a0b943413020170d3236303130313030303030305a180f32303336303130313030303030305a30173115301306035504030c0ce6b58be8af95e4b8bbe4bd93301c301306072a8648ce3d020106082a811ccf5501822d03050004112233a31d301b300c0603551d130101ff04023000300b0603551d0f0404030205a0300a06082a811ccf55018375030500deadbeef";
    const string CertV3Sha = "9f1e2b4f7e234da848e4964013a9f1dec630c6c4a20d9b8ced06d93cf7d0718f";
    const string V3IssuerTlv = "30323130300906035504061302434e300f060355040a0c08e6b58be8af954341301206035504030c0be6b58be8af95e6a0b94341";
    const string V3SerialTlv = "02050102030405";
    const string CertV1Hex = "307c3066020101300d06092a864886f70d01010b0500300c310a300806035504031301543020170d3236303130313030303030305a180f32303336303130313030303030305a300c310a300806035504031301543014300d06092a864886f70d01010105000303000102300d06092a864886f70d01010b05000303000908";
    const string CertV1Sha = "4e5c4543767ad619a8c07551b34e645a2cc3f57b71c8ffc31dc88aa6087cc10e";
    const string V1IssuerTlv = "300c310a30080603550403130154";
    const string V1SerialTlv = "020101";

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException) { return; } throw new Exception("Expected bounded SignedData builder refusal"); }
    static byte[] Hex(string hex) => Convert.FromHexString(hex);
    static string ToHex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
    static string Sha(byte[] data) => ToHex(System.Security.Cryptography.SHA256.HashData(data));

    // Independent DER encoder (test-local primitives, not the product DerWriter) mirroring the Python
    // acceptance build_signed_data: GM OIDs, AlgId = SEQUENCE{OID} with no parameters, attached content,
    // [0] IMPLICIT certificates, insertion-order SETs, one SignerInfo per signer, no CRLs/attributes.
    static byte[] SetOf(params byte[][] children) => Tlv(0x31, children.SelectMany(c => c).ToArray());
    static byte[] ImplicitSet(int no, params byte[][] children) => Tlv((byte)(0xA0 | no), children.SelectMany(c => c).ToArray());
    static byte[] Explicit(int no, byte[] child) => Tlv((byte)(0xA0 | no), child);
    static byte[] Alg(string oid) => Seq(Oid(oid));
    static byte[] InnerCi(byte[] content) => Seq(Oid(GmData), Explicit(0, Oct(content)));
    static byte[] SignerInfo(byte[] issuerTlv, byte[] serialTlv, byte[] signature) => Seq(Int(1), Seq(issuerTlv, serialTlv), Alg(Sm3), Alg(Sm2Sign), Oct(signature));
    static byte[] ExpectedEnvelope(byte[] content, (byte[] Issuer, byte[] Serial, byte[] Sig)[] signers, byte[][] certs) =>
        Seq(Oid(GmSigned), Explicit(0, Seq(Int(1), SetOf(Alg(Sm3)), InnerCi(content), ImplicitSet(0, certs),
            SetOf(signers.Select(s => SignerInfo(s.Issuer, s.Serial, s.Sig)).ToArray()))));

    static void KatBuild()
    {
        var cert = Hex(CertV3Hex);
        Eq(221, cert.Length);
        Eq(CertV3Sha, Sha(cert));
        var built = SignedDataBuilder.Build(Hex(ContentHex), Hex(Sm2SigHex), cert);
        Eq(482, built.Length);
        // Byte-for-byte against the committed, independently Python-built 293 KAT.
        Eq(KatDer, ToHex(built));
        // The test-local independent encoder agrees on the same bytes.
        var expected = ExpectedEnvelope(Hex(ContentHex), [(Hex(V3IssuerTlv), Hex(V3SerialTlv), Hex(Sm2SigHex))], [cert]);
        Eq(KatDer, ToHex(expected));
    }

    static void MultiSignerBuild()
    {
        var c3 = Hex(CertV3Hex); var c1 = Hex(CertV1Hex);
        Eq(CertV1Sha, Sha(c1));
        var signers = new CertSig[] { new(Hex(Sm2SigHex), c3), new(Hex(Sig2Hex), c1) };
        var built = SignedDataBuilder.Build(Hex(ContentHex), signers, [c3]);
        var expected = ExpectedEnvelope(Hex(ContentHex),
            [(Hex(V3IssuerTlv), Hex(V3SerialTlv), Hex(Sm2SigHex)), (Hex(V1IssuerTlv), Hex(V1SerialTlv), Hex(Sig2Hex))],
            [c3, c1, c3]);
        Eq(ToHex(expected), ToHex(built));
        var e = SignedDataStructure.Parse(built);
        Eq(true, e.IsGmOid);
        Eq(2, e.SignedData.SignerInfos.Count);
        Eq(3, e.SignedData.Certificates.Count);
        Eq(0, e.SignedData.Crls.Count);
        // Signer 0 uses cert-v3 (v3, [0] version present).
        Eq("0102030405", ToHex(e.SignedData.SignerInfos[0].SerialNumber));
        Eq(Sm2SigHex, ToHex(e.SignedData.SignerInfos[0].EncryptedDigest));
        Eq("C=CN+O=测试CA+CN=测试根CA", Dn(e.SignedData.SignerInfos[0].Issuer));
        // Signer 1 uses cert-v1 (v1, no version tag) — exercises the other issuer/serial extraction branch.
        Eq("01", ToHex(e.SignedData.SignerInfos[1].SerialNumber));
        Eq(Sig2Hex, ToHex(e.SignedData.SignerInfos[1].EncryptedDigest));
        Eq("CN=T", Dn(e.SignedData.SignerInfos[1].Issuer));
        // Certificate order: signer certs first, then the extra certificate.
        Eq(CertV3Sha, Sha(e.SignedData.Certificates[0]));
        Eq(CertV1Sha, Sha(e.SignedData.Certificates[1]));
        Eq(CertV3Sha, Sha(e.SignedData.Certificates[2]));
        Eq(false, e.SignedData.SignerInfos[0].HasAuthenticatedAttributes);
        Eq(false, e.SignedData.SignerInfos[0].HasUnauthenticatedAttributes);
        Eq(false, e.SignedData.SignerInfos[1].HasAuthenticatedAttributes);
        Eq(false, e.SignedData.SignerInfos[1].HasUnauthenticatedAttributes);
    }

    static void RoundTrip()
    {
        var built = SignedDataBuilder.Build(Hex(ContentHex), Hex(Sm2SigHex), Hex(CertV3Hex));
        var e = SignedDataStructure.Parse(built);
        Eq(GmSigned, e.ContentType);
        Eq(1, e.SignedData.Version);
        Eq(1, e.SignedData.DigestAlgorithms.Count);
        Eq(Sm3, e.SignedData.DigestAlgorithms[0].Algorithm);
        Eq(true, e.SignedData.DigestAlgorithms[0].Parameters is null);
        Eq(GmData, e.SignedData.ContentInfo.ContentType);
        Eq(ContentHex, ToHex(e.SignedData.ContentInfo.Content));
        var s = e.SignedData.SignerInfos[0];
        Eq(Sm3, s.DigestAlgorithm.Algorithm);
        Eq(true, s.DigestAlgorithm.Parameters is null);
        Eq(Sm2Sign, s.DigestEncryptionAlgorithm.Algorithm);
        Eq(true, s.DigestEncryptionAlgorithm.Parameters is null);
        Eq(Sm2SigHex, ToHex(s.EncryptedDigest));
        // Re-building from the parsed opaque inputs reproduces the same bytes.
        var rebuilt = SignedDataBuilder.Build(e.SignedData.ContentInfo.Content, s.EncryptedDigest, e.SignedData.Certificates[0]);
        Eq(ToHex(built), ToHex(rebuilt));
    }

    static void CertOrdering()
    {
        var c3 = Hex(CertV3Hex); var c1 = Hex(CertV1Hex);
        // One signer plus two extra certificates -> three certificates, still one SignerInfo.
        var e = SignedDataStructure.Parse(SignedDataBuilder.Build(Hex(ContentHex), [new CertSig(Hex(Sm2SigHex), c3)], [c1, c3]));
        Eq(1, e.SignedData.SignerInfos.Count);
        Eq(3, e.SignedData.Certificates.Count);
        Eq(CertV3Sha, Sha(e.SignedData.Certificates[0]));
        Eq(CertV1Sha, Sha(e.SignedData.Certificates[1]));
        Eq(CertV3Sha, Sha(e.SignedData.Certificates[2]));
        // No extra certificates -> just the signing certificate.
        var solo = SignedDataStructure.Parse(SignedDataBuilder.Build(Hex(ContentHex), Hex(Sm2SigHex), c3));
        Eq(1, solo.SignedData.Certificates.Count);
        Eq(1, solo.SignedData.SignerInfos.Count);
    }

    static void Refusals()
    {
        var cert = Hex(CertV3Hex); var content = Hex(ContentHex); var sig = Hex(Sm2SigHex);
        Refuse(() => SignedDataBuilder.Build(Array.Empty<byte>(), sig, cert));
        Refuse(() => SignedDataBuilder.Build(content, Array.Empty<byte>(), cert));
        Refuse(() => SignedDataBuilder.Build(content, sig, Array.Empty<byte>()));
        Refuse(() => SignedDataBuilder.Build(null!, sig, cert));
        Refuse(() => SignedDataBuilder.Build(content, null!, cert));
        Refuse(() => SignedDataBuilder.Build(content, sig, null!));
        Refuse(() => SignedDataBuilder.Build(content, Array.Empty<CertSig>(), null));
        Refuse(() => SignedDataBuilder.Build(content, (IReadOnlyList<CertSig>)null!, null));
        // Malformed signing certificate (an OCTET STRING, not a Certificate SEQUENCE).
        Refuse(() => SignedDataBuilder.Build(content, [new CertSig(sig, Oct([1, 2, 3]))], null));
        // Truncated signing certificate.
        Refuse(() => SignedDataBuilder.Build(content, [new CertSig(sig, cert[..^1])], null));
        // Malformed extra certificate.
        Refuse(() => SignedDataBuilder.Build(content, [new CertSig(sig, cert)], [Oct([1, 2, 3])]));
        // A valid build still succeeds.
        Eq(482, SignedDataBuilder.Build(content, sig, cert).Length);
    }

    static void Budgets()
    {
        var cert = Hex(CertV3Hex); var content = Hex(ContentHex); var sig = Hex(Sm2SigHex);
        Refuse(() => SignedDataBuilder.Build(content, sig, cert, new SignedDataBuilderLimits(MaxPlaintextBytes: 16)));
        Refuse(() => SignedDataBuilder.Build(content, sig, cert, new SignedDataBuilderLimits(MaxSignatureBytes: 16)));
        Refuse(() => SignedDataBuilder.Build(content, sig, cert, new SignedDataBuilderLimits(MaxCertificateBytes: 100)));
        // Exactly at the budget is accepted.
        Eq(482, SignedDataBuilder.Build(content, sig, cert, new SignedDataBuilderLimits(MaxPlaintextBytes: 32, MaxSignatureBytes: 70, MaxCertificateBytes: 221)).Length);
        var two = new CertSig[] { new(sig, cert), new(Hex(Sig2Hex), cert) };
        Refuse(() => SignedDataBuilder.Build(content, two, null, new SignedDataBuilderLimits(MaxSigners: 1)));
        Eq(2, SignedDataStructure.Parse(SignedDataBuilder.Build(content, two, null, new SignedDataBuilderLimits(MaxSigners: 2))).SignedData.SignerInfos.Count);
        Refuse(() => SignedDataBuilder.Build(content, [new CertSig(sig, cert)], [cert, cert], new SignedDataBuilderLimits(MaxExtraCertificates: 1)));
        Refuse(() => SignedDataBuilder.Build(content, [new CertSig(sig, cert)], [cert], new SignedDataBuilderLimits(MaxTotalCertificateBytes: 300)));
        Refuse(() => SignedDataBuilder.Build(content, two, null, new SignedDataBuilderLimits(MaxTotalSignatureBytes: 100)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "signed-data-builder"); Directory.CreateDirectory(folder);
        var c3 = Hex(CertV3Hex); var c1 = Hex(CertV1Hex);
        var kat = SignedDataBuilder.Build(Hex(ContentHex), Hex(Sm2SigHex), c3);
        File.WriteAllBytes(Path.Combine(folder, "build-kat.der"), kat);
        var multi = SignedDataBuilder.Build(Hex(ContentHex), [new CertSig(Hex(Sm2SigHex), c3), new CertSig(Hex(Sig2Hex), c1)], [c3]);
        File.WriteAllBytes(Path.Combine(folder, "build-multi.der"), multi);
        var model = new
        {
            Kind = "SignedDataBuilderKnownAnswer",
            Standard = "GB/T 35275-2017 8.1 (SignedData) / 6.10 (ContentInfo)",
            Kat = Block(kat),
            Multi = Block(multi),
            CryptographicStatus = "NOT_VERIFIED"
        };
        File.WriteAllText(Path.Combine(folder, "signed-data-builder-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }

    static object Block(byte[] der)
    {
        var e = SignedDataStructure.Parse(der);
        return new
        {
            DerBytes = der.Length,
            DerSha256 = Sha(der),
            e.ContentType,
            e.IsGmOid,
            CertificateCount = e.SignedData.Certificates.Count,
            SignerCount = e.SignedData.SignerInfos.Count,
            ContentHex = ToHex(e.SignedData.ContentInfo.Content),
            Issuers = e.SignedData.SignerInfos.Select(s => Dn(s.Issuer)).ToArray(),
            Serials = e.SignedData.SignerInfos.Select(s => ToHex(s.SerialNumber)).ToArray()
        };
    }

    static string Dn(X509Name name)
    {
        var rdns = new List<string>();
        foreach (var rdn in name.Rdns)
        {
            var parts = new List<string>();
            foreach (var attr in rdn.Attributes) parts.Add((attr.Name ?? attr.Type) + "=" + attr.Value);
            rdns.Add(string.Join("+", parts));
        }
        return string.Join(",", rdns);
    }
}