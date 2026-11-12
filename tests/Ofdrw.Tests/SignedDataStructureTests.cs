using System.Text;
using System.Text.Json;
using Ofdrw.Tool;
using static SesStructureTests;

internal static class SignedDataStructureTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SignedData GB/T 35275 KAT structure parse", KatParse),
        ("SignedData multi-signer with attributes and CRL", MultiSigner),
        ("SignedData issuer Name and serial decoding", NameAndSerial),
        ("SignedData strict DER structure refusals", StructureRefusals),
        ("SignedData optional certificates/crls and ordering", OptionalFields),
        ("SignedData budgets refuse oversized input", Budgets),
        ("SignedData accepts PKCS#7/CMS signedData OID", Pkcs7Oid),
        ("SignedData samples and reports are deterministic", Samples)
    ];

    const string GmSigned = "1.2.156.10197.6.1.4.2.2";
    const string GmData = "1.2.156.10197.6.1.4.2.1";
    const string Pkcs7Signed = "1.2.840.113549.1.7.2";
    const string Pkcs7Data = "1.2.840.113549.1.7.1";
    const string Sm3 = "1.2.156.10197.1.401";
    const string Sm2Sign = "1.2.156.10197.1.301.1";

    // Synthetic GB/T 35275 SignedData fixture independently built in pure Python (committed
    // samples/documents/signed-data/signed-data-kat.der). The certificate is the reviewed synthetic
    // cert-v3.der; content is a synthetic 32-byte placeholder (SHA-256 of a fixed string, not a real SM3
    // digest); encryptedDigest is a synthetic SM2Signature-shaped SEQUENCE (not a real signature).
    // Structure only, nothing verified, no real SignedValue/certificate/private key.
    const string KatDer = "308201de060a2a811ccf550601040202a08201ce308201ca020101310c300a06082a811ccf550183113030060a2a811ccf550601040201a02204208151451a2ebd5815279bdaf17281d29b2d8d01e7065fabc28a5a2f1ca5c8bf91a081dd3081da3081c4a00302010202050102030405300a06082a811ccf5501837530323130300906035504061302434e300f060355040a0c08e6b58be8af954341301206035504030c0be6b58be8af95e6a0b943413020170d3236303130313030303030305a180f32303336303130313030303030305a30173115301306035504030c0ce6b58be8af95e4b8bbe4bd93301c301306072a8648ce3d020106082a811ccf5501822d03050004112233a31d301b300c0603551d130101ff04023000300b0603551d0f0404030205a0300a06082a811ccf55018375030500deadbeef3181a43081a1020101303b30323130300906035504061302434e300f060355040a0c08e6b58be8af954341301206035504030c0be6b58be8af95e6a0b9434102050102030405300a06082a811ccf55018311300b06092a811ccf5501822d010446304402201b63843cd76dd3203b5dc1e5e93be2ef528b981c6e456856b948d4f9743973c9022061ea65c400dc05759bfee49e7fc38ccaea9c9d0b98525dc232b15f0dcc477122";
    const string ContentHex = "8151451a2ebd5815279bdaf17281d29b2d8d01e7065fabc28a5a2f1ca5c8bf91";
    const string Sm2SigHex = "304402201b63843cd76dd3203b5dc1e5e93be2ef528b981c6e456856b948d4f9743973c9022061ea65c400dc05759bfee49e7fc38ccaea9c9d0b98525dc232b15f0dcc477122";
    const string SerialHex = "0102030405";
    const string CertSha = "9f1e2b4f7e234da848e4964013a9f1dec630c6c4a20d9b8ced06d93cf7d0718f";
    const string IssuerDn = "C=CN+O=测试CA+CN=测试根CA";

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException) { return; } throw new Exception("Expected bounded SignedData refusal"); }
    static byte[] Hex(string hex) => Convert.FromHexString(hex);
    static string ToHex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
    static string Sha(byte[] data) => ToHex(System.Security.Cryptography.SHA256.HashData(data));

    // Local synthetic builders for variant/refusal fixtures (certificates are opaque SEQUENCEs).
    static byte[] SetOf(params byte[][] children) => Tlv(0x31, children.SelectMany(c => c).ToArray());
    static byte[] Tagged(int no, params byte[][] children) => Tlv((byte)(0xA0 | no), children.SelectMany(c => c).ToArray());
    static byte[] Alg(string oid) => Seq(Oid(oid));
    static byte[] SimpleName() => Seq(SetOf(Seq(Oid("2.5.4.3"), Utf8("Synthetic CA"))));
    static byte[] InnerCi(string oid, byte[] content) => Seq(Oid(oid), Tagged(0, Oct(content)));
    static byte[] Signer(byte[]? auth = null, byte[]? unauth = null, string sigAlg = Sm2Sign)
    {
        var parts = new List<byte[]> { Int(1), Seq(SimpleName(), Int(0x0102030405)), Alg(Sm3) };
        if (auth != null) parts.Add(auth);
        parts.Add(Alg(sigAlg));
        parts.Add(Oct(Hex(Sm2SigHex)));
        if (unauth != null) parts.Add(unauth);
        return Seq(parts.ToArray());
    }
    static byte[] Body(byte[]? certs, byte[]? crls, params byte[][] signers)
    {
        var parts = new List<byte[]> { Int(1), SetOf(Alg(Sm3)), InnerCi(GmData, Hex(ContentHex)) };
        if (certs != null) parts.Add(certs);
        if (crls != null) parts.Add(crls);
        parts.Add(SetOf(signers));
        return Seq(parts.ToArray());
    }
    static byte[] Envelope(string outerOid, byte[] body) => Seq(Oid(outerOid), Tagged(0, body));
    static byte[] GoodBody() => Body(Tagged(0, Seq(Int(1))), null, Signer());

    static void KatParse()
    {
        var der = Hex(KatDer);
        Eq(482, der.Length);
        var e = SignedDataStructure.Parse(der);
        Eq(GmSigned, e.ContentType);
        Eq("gmSignedData", e.ContentTypeName);
        Eq(true, e.IsGmOid);
        Eq(1, e.SignedData.Version);
        Eq(1, e.SignedData.DigestAlgorithms.Count);
        Eq(Sm3, e.SignedData.DigestAlgorithms[0].Algorithm);
        Eq(GmData, e.SignedData.ContentInfo.ContentType);
        Eq(ContentHex, ToHex(e.SignedData.ContentInfo.Content));
        Eq(1, e.SignedData.Certificates.Count);
        Eq(221, e.SignedData.Certificates[0].Length);
        Eq(CertSha, Sha(e.SignedData.Certificates[0]));
        Eq(0, e.SignedData.Crls.Count);
        Eq(1, e.SignedData.SignerInfos.Count);
        var s = e.SignedData.SignerInfos[0];
        Eq(1, s.Version);
        Eq(SerialHex, ToHex(s.SerialNumber));
        Eq(Sm3, s.DigestAlgorithm.Algorithm);
        Eq(Sm2Sign, s.DigestEncryptionAlgorithm.Algorithm);
        Eq(Sm2SigHex, ToHex(s.EncryptedDigest));
        Eq(false, s.HasAuthenticatedAttributes);
        Eq(false, s.HasUnauthenticatedAttributes);
    }

    static void MultiSigner()
    {
        var auth = Tagged(0, Seq(Oid("1.2.840.113549.1.9.3"), SetOf(Oid(Pkcs7Data))), Seq(Oid("1.2.840.113549.1.9.4"), SetOf(Oct(Hex(ContentHex)))));
        var unauth = Tagged(1, Seq(Oid("1.2.840.113549.1.9.5"), SetOf(Utc("260101000000Z"))));
        var crls = Tagged(1, Seq(Int(1)));
        var der = Envelope(GmSigned, Body(Tagged(0, Seq(Int(1))), crls, Signer(auth, unauth), Signer()));
        var e = SignedDataStructure.Parse(der);
        Eq(2, e.SignedData.SignerInfos.Count);
        Eq(1, e.SignedData.Crls.Count);
        var s0 = e.SignedData.SignerInfos[0];
        Eq(true, s0.HasAuthenticatedAttributes);
        Eq(2, s0.AuthenticatedAttributeCount);
        Eq(true, s0.HasUnauthenticatedAttributes);
        Eq(1, s0.UnauthenticatedAttributeCount);
        var s1 = e.SignedData.SignerInfos[1];
        Eq(false, s1.HasAuthenticatedAttributes);
        Eq(0, s1.AuthenticatedAttributeCount);
        Eq(false, s1.HasUnauthenticatedAttributes);
    }

    static void NameAndSerial()
    {
        var e = SignedDataStructure.Parse(Hex(KatDer));
        var issuer = e.SignedData.SignerInfos[0].Issuer;
        Eq(1, issuer.Rdns.Count);
        Eq(3, issuer.Rdns[0].Attributes.Count);
        Eq("C", issuer.Rdns[0].Attributes[0].Name);
        Eq("CN", issuer.Rdns[0].Attributes[0].Value);
        Eq("O", issuer.Rdns[0].Attributes[1].Name);
        Eq("测试CA", issuer.Rdns[0].Attributes[1].Value);
        Eq("CN", issuer.Rdns[0].Attributes[2].Name);
        Eq("测试根CA", issuer.Rdns[0].Attributes[2].Value);
        Eq(IssuerDn, Dn(issuer));
        Eq(SerialHex, ToHex(e.SignedData.SignerInfos[0].SerialNumber));
    }

    static void StructureRefusals()
    {
        var good = Envelope(GmSigned, GoodBody());
        Eq(true, SignedDataStructure.Parse(good).IsGmOid);
        Refuse(() => SignedDataStructure.Parse(Array.Empty<byte>()));
        Refuse(() => SignedDataStructure.Parse(good[..^1]));
        Refuse(() => SignedDataStructure.Parse(good.Concat(new byte[] { 0 }).ToArray()));
        // Wrong outer contentType.
        Refuse(() => SignedDataStructure.Parse(Envelope(GmData, GoodBody())));
        // Missing [0] content.
        Refuse(() => SignedDataStructure.Parse(Seq(Oid(GmSigned))));
        // version != 1.
        var body = GoodBody();
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Seq(Int(2), body[2..]))));
        // Missing signerInfos.
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Seq(Int(1), SetOf(Alg(Sm3)), InnerCi(GmData, Hex(ContentHex))))));
        // Wrong inner contentType (signedData OID where data OID is required).
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Seq(Int(1), SetOf(Alg(Sm3)), Seq(Oid(GmSigned), Tagged(0, Oct(Hex(ContentHex)))), SetOf(Signer())))));
        // signerInfos not a SET.
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Seq(Int(1), SetOf(Alg(Sm3)), InnerCi(GmData, Hex(ContentHex)), Seq(Signer())))));
        // SignerInfo missing encryptedDigest (arity 4).
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Seq(Int(1), SetOf(Alg(Sm3)), InnerCi(GmData, Hex(ContentHex)), SetOf(Seq(Int(1), Seq(SimpleName(), Int(1)), Alg(Sm3), Alg(Sm2Sign)))))));
        // SignerInfo version != 1.
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Body(null, null, Seq(Int(2), Seq(SimpleName(), Int(1)), Alg(Sm3), Alg(Sm2Sign), Oct(Hex(Sm2SigHex)))))));
        // Trailing field after signerInfos.
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Seq(Int(1), SetOf(Alg(Sm3)), InnerCi(GmData, Hex(ContentHex)), SetOf(Signer()), Int(9)))));
        // Indefinite length.
        Refuse(() => SignedDataStructure.Parse([0x30, 0x80, 0x00, 0x00]));
    }

    static void OptionalFields()
    {
        // No certificates, no crls.
        var e0 = SignedDataStructure.Parse(Envelope(GmSigned, Body(null, null, Signer())));
        Eq(0, e0.SignedData.Certificates.Count);
        Eq(0, e0.SignedData.Crls.Count);
        // Certificates only.
        var e1 = SignedDataStructure.Parse(Envelope(GmSigned, Body(Tagged(0, Seq(Int(1)), Seq(Int(2))), null, Signer())));
        Eq(2, e1.SignedData.Certificates.Count);
        Eq(0, e1.SignedData.Crls.Count);
        // CRLs only (no certificates) is allowed: [1] may appear without [0].
        var e2 = SignedDataStructure.Parse(Envelope(GmSigned, Body(null, Tagged(1, Seq(Int(1))), Signer())));
        Eq(0, e2.SignedData.Certificates.Count);
        Eq(1, e2.SignedData.Crls.Count);
        // Out-of-order: crls before certificates must refuse.
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Seq(Int(1), SetOf(Alg(Sm3)), InnerCi(GmData, Hex(ContentHex)), Tagged(1, Seq(Int(1))), Tagged(0, Seq(Int(1))), SetOf(Signer())))));
        // Certificate element not a SEQUENCE.
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Body(Tagged(0, Int(1)), null, Signer()))));
    }

    static void Budgets()
    {
        var der = Hex(KatDer);
        Refuse(() => SignedDataStructure.Parse(der, new SignedDataLimits(MaxInputBytes: 10)));
        Refuse(() => SignedDataStructure.Parse(der, new SignedDataLimits(MaxContentBytes: 16)));
        Refuse(() => SignedDataStructure.Parse(der, new SignedDataLimits(MaxEncryptedDigestBytes: 16)));
        Refuse(() => SignedDataStructure.Parse(der, new SignedDataLimits(MaxCertificates: 0)));
        Refuse(() => SignedDataStructure.Parse(der, new SignedDataLimits(MaxDigestAlgorithms: 0)));
        // Exactly at the budget is accepted.
        Eq(32, SignedDataStructure.Parse(der, new SignedDataLimits(MaxContentBytes: 32)).SignedData.ContentInfo.Content.Length);
        Eq(70, SignedDataStructure.Parse(der, new SignedDataLimits(MaxEncryptedDigestBytes: 70)).SignedData.SignerInfos[0].EncryptedDigest.Length);
        // Too many signerInfos.
        var many = Enumerable.Repeat(Signer(), 17).ToArray();
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Body(null, null, many))));
        Eq(16, SignedDataStructure.Parse(Envelope(GmSigned, Body(null, null, Enumerable.Repeat(Signer(), 16).ToArray())), new SignedDataLimits(MaxSignerInfos: 16)).SignedData.SignerInfos.Count);
        // Attribute count budget.
        var auth = Tagged(0, Seq(Oid("1.2.840.113549.1.9.3"), SetOf(Oid(Pkcs7Data))), Seq(Oid("1.2.840.113549.1.9.4"), SetOf(Oct([1]))));
        Refuse(() => SignedDataStructure.Parse(Envelope(GmSigned, Body(null, null, Signer(auth))), new SignedDataLimits(MaxAttributeCount: 1)));
    }

    static void Pkcs7Oid()
    {
        var body = Seq(Int(1), SetOf(Alg("2.16.840.1.101.3.4.2.1")), Seq(Oid(Pkcs7Data), Tagged(0, Oct(Hex(ContentHex)))), SetOf(Signer(sigAlg: "1.2.840.113549.1.1.1")));
        var e = SignedDataStructure.Parse(Envelope(Pkcs7Signed, body));
        Eq(Pkcs7Signed, e.ContentType);
        Eq("pkcs7SignedData", e.ContentTypeName);
        Eq(false, e.IsGmOid);
        Eq(Pkcs7Data, e.SignedData.ContentInfo.ContentType);
        Eq("1.2.840.113549.1.1.1", e.SignedData.SignerInfos[0].DigestEncryptionAlgorithm.Algorithm);
        Eq("rsaEncryption", SignedDataStructure.OidName("1.2.840.113549.1.1.1"));
        Eq("sm2Sign", SignedDataStructure.OidName(Sm2Sign));
        Eq(null, SignedDataStructure.OidName("1.2.3.4.5.6.7.8.9"));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "signed-data"); Directory.CreateDirectory(folder);
        var der = Hex(KatDer);
        File.WriteAllBytes(Path.Combine(folder, "signed-data-kat.der"), der);
        var e = SignedDataStructure.Parse(der);
        var model = new
        {
            Kind = "SignedDataKnownAnswer",
            Standard = "GB/T 35275-2017 8.1 (SignedData) / 6.10 (ContentInfo)",
            DerBytes = der.Length,
            DerSha256 = Sha(der),
            e.ContentType,
            e.ContentTypeName,
            e.IsGmOid,
            e.SignedData.Version,
            ContentHex = ToHex(e.SignedData.ContentInfo.Content),
            CertificateCount = e.SignedData.Certificates.Count,
            CertificateSha256 = Sha(e.SignedData.Certificates[0]),
            SignerCount = e.SignedData.SignerInfos.Count,
            Issuer = Dn(e.SignedData.SignerInfos[0].Issuer),
            SerialNumber = ToHex(e.SignedData.SignerInfos[0].SerialNumber),
            EncryptedDigestHex = ToHex(e.SignedData.SignerInfos[0].EncryptedDigest),
            CryptographicStatus = "NOT_VERIFIED"
        };
        File.WriteAllText(Path.Combine(folder, "signed-data-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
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