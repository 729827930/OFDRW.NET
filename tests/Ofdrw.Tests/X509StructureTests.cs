using System.Text;
using System.Text.Json;
using Ofdrw.Tool;
using static SesStructureTests;

internal static class X509StructureTests
{
    internal static readonly (string, Action)[] Cases = [
        ("X.509 v3 certificate parses all structure fields", CertV3RoundTrip),
        ("X.509 v1 certificate parses without version or optionals", CertV1RoundTrip),
        ("X.509 DirectoryString supports BMP UTF8 IA5 and refuses T61", DirectoryStrings),
        ("X.509 v2 v3 unique IDs parse as opaque", UniqueIds),
        ("X.509 algorithm parameters stay opaque", AlgorithmParameters),
        ("X.509 malformed and inconsistent DER refuses", MalformedRefusals),
        ("X.509 budgets refuse oversized input", Budgets),
        ("X.509 samples and reports are deterministic", Samples)
    ];
    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException) { return; } throw new Exception("Expected bounded X.509 refusal"); }

    // Owned synthetic DER builders; public key/signature/parameters are arbitrary opaque bytes,
    // never a real certificate, key pair or signature. Not product code.
    static byte[] Gen(string text) => Tlv(0x18, Encoding.ASCII.GetBytes(text));
    static byte[] Printable(string text) => Tlv(0x13, Encoding.ASCII.GetBytes(text));
    static byte[] Bmp(string text) => Tlv(0x1E, Encoding.BigEndianUnicode.GetBytes(text));
    static byte[] Set(params byte[][] children) => Tlv(0x31, children.SelectMany(c => c).ToArray());
    static byte[] Null() => Tlv(0x05, []);
    static byte[] AlgId(string oid, byte[]? parameters = null) => parameters is null ? Seq(Oid(oid)) : Seq(Oid(oid), parameters);
    static byte[] Rdn(params (string Oid, byte[] Value)[] attrs) => Set(attrs.Select(a => Seq(Oid(a.Oid), a.Value)).ToArray());
    static byte[] Name(params byte[][] rdns) => Seq(rdns);
    static byte[] SimpleName() => Name(Rdn(("2.5.4.3", Printable("T"))));
    static byte[] Validity() => Seq(Utc("260101000000Z"), Gen("20360101000000Z"));
    static byte[] Spki() => Seq(AlgId("1.2.840.10045.2.1", Oid("1.2.156.10197.1.301")), Bit([0x04, 0x11, 0x22, 0x33]));
    static byte[] Extensions() => Tlv(0xA3, Seq(
        Seq(Oid("2.5.29.19"), Bool(true), Oct([0x30, 0x00])),
        Seq(Oid("2.5.29.15"), Oct([0x03, 0x02, 0x05, 0xA0]))));

    static byte[] TbsSkeleton(byte[] serial, byte[] sigAlg, byte[] validity, int? version, params byte[][] optionals)
    {
        var fields = new List<byte[]>();
        if (version is int v) fields.Add(Tlv(0xA0, Int(v)));
        fields.Add(serial); fields.Add(sigAlg); fields.Add(SimpleName()); fields.Add(validity); fields.Add(SimpleName()); fields.Add(Spki());
        fields.AddRange(optionals);
        return Seq(fields.ToArray());
    }
    static byte[] CertSkeleton(byte[] serial, byte[] sigAlg, byte[] validity, int? version, string outerOid, params byte[][] optionals) =>
        Seq(TbsSkeleton(serial, sigAlg, validity, version, optionals), AlgId(outerOid), Bit([1]));

    internal static byte[] CertV3(bool extensions = true, bool uniqueIds = false)
    {
        var fields = new List<byte[]>
        {
            Tlv(0xA0, Int(2)),
            Int(0x0102030405),
            AlgId("1.2.156.10197.1.501"),
            Name(Rdn(("2.5.4.6", Printable("CN")), ("2.5.4.10", Utf8("测试CA")), ("2.5.4.3", Utf8("测试根CA")))),
            Validity(),
            Name(Rdn(("2.5.4.3", Utf8("测试主体")))),
            Spki()
        };
        if (uniqueIds) { fields.Add(Tlv(0x81, [0, 0xAA, 0xBB])); fields.Add(Tlv(0x82, [0, 0xCC, 0xDD])); }
        if (extensions) fields.Add(Extensions());
        return Seq(Seq(fields.ToArray()), AlgId("1.2.156.10197.1.501"), Bit([0xDE, 0xAD, 0xBE, 0xEF]));
    }
    internal static byte[] CertV1() => Seq(
        Seq(Int(1), AlgId("1.2.840.113549.1.1.11", Null()), SimpleName(), Validity(), SimpleName(),
            Seq(AlgId("1.2.840.113549.1.1.1", Null()), Bit([0x01, 0x02]))),
        AlgId("1.2.840.113549.1.1.11", Null()), Bit([0x09, 0x08]));

    static void CertV3RoundTrip()
    {
        var c = X509Structure.ParseCertificate(CertV3());
        Eq(3, c.Tbs.Version);
        Eq(true, c.Tbs.SerialNumber.AsSpan().SequenceEqual(new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05 }));
        Eq("1.2.156.10197.1.501", c.Tbs.Signature.Algorithm);
        Eq(null, c.Tbs.Signature.Parameters);
        Eq("1.2.156.10197.1.501", c.SignatureAlgorithm.Algorithm);
        Eq(1, c.Tbs.Issuer.Rdns.Count);
        Eq(3, c.Tbs.Issuer.Rdns[0].Attributes.Count);
        Eq("2.5.4.6", c.Tbs.Issuer.Rdns[0].Attributes[0].Type);
        Eq("C", c.Tbs.Issuer.Rdns[0].Attributes[0].Name);
        Eq("CN", c.Tbs.Issuer.Rdns[0].Attributes[0].Value);
        Eq("PrintableString", c.Tbs.Issuer.Rdns[0].Attributes[0].ValueType);
        Eq("O", c.Tbs.Issuer.Rdns[0].Attributes[1].Name);
        Eq("测试CA", c.Tbs.Issuer.Rdns[0].Attributes[1].Value);
        Eq("UTF8String", c.Tbs.Issuer.Rdns[0].Attributes[1].ValueType);
        Eq("测试根CA", c.Tbs.Issuer.Rdns[0].Attributes[2].Value);
        Eq("260101000000Z", c.Tbs.Validity.NotBefore);
        Eq("utcTime", c.Tbs.Validity.NotBeforeKind);
        Eq("20360101000000Z", c.Tbs.Validity.NotAfter);
        Eq("generalTime", c.Tbs.Validity.NotAfterKind);
        Eq("测试主体", c.Tbs.Subject.Rdns[0].Attributes[0].Value);
        Eq("1.2.840.10045.2.1", c.Tbs.SubjectPublicKeyInfo.Algorithm.Algorithm);
        Eq(true, c.Tbs.SubjectPublicKeyInfo.Algorithm.Parameters is not null);
        Eq(true, c.Tbs.SubjectPublicKeyInfo.PublicKey.AsSpan().SequenceEqual(new byte[] { 0x04, 0x11, 0x22, 0x33 }));
        Eq(null, c.Tbs.IssuerUniqueId);
        Eq(null, c.Tbs.SubjectUniqueId);
        Eq(2, c.Tbs.Extensions.Count);
        Eq("2.5.29.19", c.Tbs.Extensions[0].Oid);
        Eq(true, c.Tbs.Extensions[0].Critical);
        Eq(true, c.Tbs.Extensions[0].Value.AsSpan().SequenceEqual(new byte[] { 0x30, 0x00 }));
        Eq("2.5.29.15", c.Tbs.Extensions[1].Oid);
        Eq(false, c.Tbs.Extensions[1].Critical);
        Eq(true, c.SignatureValue.AsSpan().SequenceEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF }));
    }

    static void CertV1RoundTrip()
    {
        var c = X509Structure.ParseCertificate(CertV1());
        Eq(1, c.Tbs.Version);
        Eq(0, c.Tbs.Extensions.Count);
        Eq(null, c.Tbs.IssuerUniqueId);
        Eq(null, c.Tbs.SubjectUniqueId);
        Eq("1.2.840.113549.1.1.11", c.SignatureAlgorithm.Algorithm);
        Eq(true, c.SignatureAlgorithm.Parameters is [0x05, 0x00]);
        Eq("T", c.Tbs.Subject.Rdns[0].Attributes[0].Value);
        Eq("1.2.840.113549.1.1.1", c.Tbs.SubjectPublicKeyInfo.Algorithm.Algorithm);
    }

    static byte[] CertWithAttribute(byte[] value, string oid = "2.5.4.3") =>
        Seq(Seq(Tlv(0xA0, Int(2)), Int(1), AlgId("1.2.3"), Name(Rdn((oid, value))), Validity(), Name(Rdn((oid, value))), Spki()),
            AlgId("1.2.3"), Bit([1]));

    static void DirectoryStrings()
    {
        var bmp = X509Structure.ParseCertificate(CertWithAttribute(Bmp("证书")));
        Eq("证书", bmp.Tbs.Issuer.Rdns[0].Attributes[0].Value);
        Eq("BMPString", bmp.Tbs.Issuer.Rdns[0].Attributes[0].ValueType);
        var ia5 = X509Structure.ParseCertificate(CertWithAttribute(Ia5("a@b.com"), "1.2.840.113549.1.9.1"));
        Eq("emailAddress", ia5.Tbs.Subject.Rdns[0].Attributes[0].Name);
        Eq("a@b.com", ia5.Tbs.Subject.Rdns[0].Attributes[0].Value);
        Eq("IA5String", ia5.Tbs.Subject.Rdns[0].Attributes[0].ValueType);
        var utf8 = X509Structure.ParseCertificate(CertWithAttribute(Utf8("主体")));
        Eq("主体", utf8.Tbs.Subject.Rdns[0].Attributes[0].Value);
        Refuse(() => X509Structure.ParseCertificate(CertWithAttribute(Tlv(0x14, [0x41]))));   // T61String
        Refuse(() => X509Structure.ParseCertificate(CertWithAttribute(Tlv(0x1C, [0, 0, 0, 0x41])))); // UniversalString
        Refuse(() => X509Structure.ParseCertificate(CertWithAttribute(Tlv(0x1E, [0x41]))));   // odd-length BMP
    }

    static void UniqueIds()
    {
        var c = X509Structure.ParseCertificate(CertV3(extensions: true, uniqueIds: true));
        Eq(3, c.Tbs.Version);
        Eq(true, c.Tbs.IssuerUniqueId!.AsSpan().SequenceEqual(new byte[] { 0xAA, 0xBB }));
        Eq(true, c.Tbs.SubjectUniqueId!.AsSpan().SequenceEqual(new byte[] { 0xCC, 0xDD }));
        Eq(2, c.Tbs.Extensions.Count);
        var v2 = X509Structure.ParseCertificate(CertSkeleton(Int(1), AlgId("1.2.3"), Validity(), 1, "1.2.3", Tlv(0x81, [0, 0x01]), Tlv(0x82, [0, 0x02])));
        Eq(2, v2.Tbs.Version);
        Eq(0, v2.Tbs.Extensions.Count);
        Eq(true, v2.Tbs.IssuerUniqueId!.AsSpan().SequenceEqual(new byte[] { 0x01 }));
    }

    static void AlgorithmParameters()
    {
        var c = X509Structure.ParseCertificate(CertV3());
        Eq(true, c.Tbs.SubjectPublicKeyInfo.Algorithm.Parameters!.AsSpan().SequenceEqual(Oid("1.2.156.10197.1.301")));
        var c1 = X509Structure.ParseCertificate(CertV1());
        Eq(true, c1.SignatureAlgorithm.Parameters is [0x05, 0x00]);
        var complex = X509Structure.ParseCertificate(CertSkeleton(Int(1), AlgId("1.2.3", Seq(Int(1), Int(2))), Validity(), 2, "1.2.3"));
        Eq(true, complex.Tbs.Signature.Parameters!.AsSpan().SequenceEqual(Seq(Int(1), Int(2))));
        Eq(false, complex.Tbs.Signature.Parameters is [0x05, 0x00]);
    }

    static void MalformedRefusals()
    {
        var cert = CertV3();
        Refuse(() => X509Structure.ParseCertificate(cert[..^1]));                          // truncated
        Refuse(() => X509Structure.ParseCertificate([.. cert, 0]));                        // trailing byte
        Refuse(() => X509Structure.ParseCertificate([]));                                  // empty
        Refuse(() => X509Structure.ParseCertificate(Seq(Int(1))));                         // wrong top-level arity
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Tlv(0x02, [0xFF]), AlgId("1.2.3"), Validity(), 2, "1.2.3")));            // negative serial
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Tlv(0x02, [0x00, .. Enumerable.Repeat((byte)0x7F, 20)]), AlgId("1.2.3"), Validity(), 2, "1.2.3"))); // 21-byte serial
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Tlv(0x02, [0x00, 0x01]), AlgId("1.2.3"), Validity(), 2, "1.2.3")));      // non-minimal serial
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Int(1), AlgId("1.2.3"), Validity(), 2, "1.2.3.4")));                       // algorithm mismatch
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Int(1), AlgId("1.2.3"), Validity(), null, "1.2.3", Extensions())));        // extensions on v1
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Int(1), AlgId("1.2.3"), Validity(), null, "1.2.3", Tlv(0x81, [0, 1]))));  // uniqueID on v1
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Int(1), AlgId("1.2.3"), Validity(), 3, "1.2.3")));                         // version value 3
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Int(1), AlgId("1.2.3"), Seq(Int(1), Gen("20360101000000Z")), 2, "1.2.3"))); // bad notBefore tag
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Int(1), AlgId("1.2.3"), Validity(), 2, "1.2.3", Extensions(), Tlv(0x81, [0, 1])))); // [3] before [1]
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Int(1), AlgId("1.2.3"), Validity(), 2, "1.2.3", Tlv(0xA3, Seq()))));        // empty extensions
    }

    static void Budgets()
    {
        var cert = CertV3();
        Refuse(() => X509Structure.ParseCertificate(cert, new X509Limits(MaxInputBytes: cert.Length - 1)));
        Refuse(() => X509Structure.ParseCertificate(cert, new X509Limits(MaxOpaqueBytes: 1)));
        Refuse(() => X509Structure.ParseCertificate(cert, new X509Limits(MaxNodes: 5)));
        Refuse(() => X509Structure.ParseCertificate(cert, new X509Limits(MaxStringChars: 2)));
        Refuse(() => X509Structure.ParseCertificate(cert, new X509Limits(MaxSerialBytes: 2)));
        var many = Enumerable.Range(0, 300).Select(_ => Seq(Oid("1.2.3"), Oct([1]))).ToArray();
        Refuse(() => X509Structure.ParseCertificate(CertSkeleton(Int(1), AlgId("1.2.3"), Validity(), 2, "1.2.3", Tlv(0xA3, Seq(many))), new X509Limits(MaxExtensions: 256)));
        var bigName = Name(Enumerable.Range(0, 70).Select(_ => Rdn(("2.5.4.3", Printable("T")))).ToArray());
        var bigNameCert = Seq(Seq(Tlv(0xA0, Int(2)), Int(1), AlgId("1.2.3"), bigName, Validity(), SimpleName(), Spki()), AlgId("1.2.3"), Bit([1]));
        Refuse(() => X509Structure.ParseCertificate(bigNameCert, new X509Limits(MaxRdns: 64)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "x509-cert"); Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "cert-v3.der"), CertV3());
        File.WriteAllBytes(Path.Combine(folder, "cert-v1.der"), CertV1());
        var report = X509Structure.ParseCertificate(CertV3());
        File.WriteAllText(Path.Combine(folder, "cert-v3-report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }
}