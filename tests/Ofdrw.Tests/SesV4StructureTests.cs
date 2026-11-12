using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class SesV4StructureTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SES v4 seal parses cert list and opaque signed value", SealV4RoundTrip),
        ("SES v4 seal parses cert digest list choice", SealV4DigestList),
        ("SES v4 signature parses TBS extensions and timestamp", SignatureV4RoundTrip),
        ("SES v4 signature without optional fields parses", SignatureV4Minimal),
        ("SES v4 parser refuses v1 and v5 explicitly", VersionRefusal),
        ("SES v4 malformed DER refuses", MalformedRefusals),
        ("SES v4 budgets refuse oversized input", Budgets),
        ("SES v4 samples and reports are deterministic", Samples)
    ];
    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException) { return; } throw new Exception("Expected bounded SES refusal"); }
    static void RefuseUnsupported(Action action, string marker)
    {
        try { action(); } catch (NotSupportedException e) { Eq(true, e.Message.Contains(marker)); return; }
        throw new Exception("Expected NotSupportedException containing " + marker);
    }

    static byte[] Gen(string text) => SesStructureTests.Tlv(0x18, Encoding.ASCII.GetBytes(text));
    static byte[] Printable(string text) => SesStructureTests.Tlv(0x13, Encoding.ASCII.GetBytes(text));
    static byte[] V4Property(int certListType = 1)
    {
        var certList = certListType == 1
            ? SesStructureTests.Seq(SesStructureTests.Oct([1, 2, 3]), SesStructureTests.Oct([4, 5]))
            : SesStructureTests.Seq(SesStructureTests.Seq(Printable("SM3"), SesStructureTests.Oct([9, 9, 9])));
        return SesStructureTests.Seq(SesStructureTests.Int(1), SesStructureTests.Utf8("测试专用章V4"), SesStructureTests.Int(certListType), certList,
            Gen("20260101000000Z"), Gen("20260101000000Z"), Gen("20360101000000Z"));
    }
    static byte[] V4SealInfo(byte[]? extensions = null, int certListType = 1) => extensions is null
        ? SesStructureTests.Seq(SesStructureTests.Header(4), SesStructureTests.Ia5("ES-V4-0001"), V4Property(certListType), SesStructureTests.Picture())
        : SesStructureTests.Seq(SesStructureTests.Header(4), SesStructureTests.Ia5("ES-V4-0001"), V4Property(certListType), SesStructureTests.Picture(), extensions);
    internal static byte[] V4Seal() => SesStructureTests.Seq(V4SealInfo(), SesStructureTests.Oct([7, 7, 7]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([0xAB, 0xCD]));
    internal static byte[] V4Signature(bool optionals = true)
    {
        var ext = SesStructureTests.Seq(SesStructureTests.Oid("1.2.3.4"), SesStructureTests.Bool(true), SesStructureTests.Oct([1, 2]));
        var tbs = optionals
            ? SesStructureTests.Seq(SesStructureTests.Int(4), V4Seal(), Gen("20260102030405Z"), SesStructureTests.Bit([5, 6, 7, 8]), SesStructureTests.Ia5("doc-v4"), SesStructureTests.Tlv(0xA0, SesStructureTests.Seq(ext)))
            : SesStructureTests.Seq(SesStructureTests.Int(4), V4Seal(), Gen("20260102030405Z"), SesStructureTests.Bit([5, 6, 7, 8]), SesStructureTests.Ia5("doc-v4"));
        return optionals
            ? SesStructureTests.Seq(tbs, SesStructureTests.Oct([4, 3, 2]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([0xCC, 0xDD]), SesStructureTests.Tlv(0xA0, SesStructureTests.Bit([0xEE, 0xFF])))
            : SesStructureTests.Seq(tbs, SesStructureTests.Oct([4, 3, 2]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([0xCC, 0xDD]));
    }

    static void SealV4RoundTrip()
    {
        var seal = SesStructure.ParseSealV4(V4Seal());
        Eq("ES", seal.Info.Header.Id); Eq(4, seal.Info.Header.Version); Eq("OFDRW.NET", seal.Info.Header.Vid);
        Eq("ES-V4-0001", seal.Info.EsId);
        Eq(1, seal.Info.Property.Type); Eq("测试专用章V4", seal.Info.Property.Name);
        Eq(1, seal.Info.Property.CertListType); Eq(2, seal.Info.Property.Certs.Count); Eq(0, seal.Info.Property.CertDigests.Count);
        Eq(true, seal.Info.Property.Certs[0].AsSpan().SequenceEqual(new byte[] { 1, 2, 3 }));
        Eq(true, seal.Info.Property.Certs[1].AsSpan().SequenceEqual(new byte[] { 4, 5 }));
        Eq("20260101000000Z", seal.Info.Property.CreateDate); Eq("20360101000000Z", seal.Info.Property.ValidEnd);
        Eq("GIF", seal.Info.Picture.Type); Eq(40, seal.Info.Picture.WidthMm); Eq(30, seal.Info.Picture.HeightMm);
        Eq(0, seal.Info.Extensions.Count);
        Eq(true, seal.CertDer.AsSpan().SequenceEqual(new byte[] { 7, 7, 7 }));
        Eq("1.2.156.10197.1.501", seal.SignatureAlgorithm);
        Eq(true, seal.SignedValue.AsSpan().SequenceEqual(new byte[] { 0xAB, 0xCD }));
        Eq(SesVersion.V4, SesStructure.DetectSealVersion(V4Seal()));
    }

    static void SealV4DigestList()
    {
        var seal = SesStructure.ParseSealV4(SesStructureTests.Seq(V4SealInfo(certListType: 2), SesStructureTests.Oct([7]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([1])));
        Eq(2, seal.Info.Property.CertListType); Eq(0, seal.Info.Property.Certs.Count); Eq(1, seal.Info.Property.CertDigests.Count);
        Eq("SM3", seal.Info.Property.CertDigests[0].Type);
        Eq(true, seal.Info.Property.CertDigests[0].Value.AsSpan().SequenceEqual(new byte[] { 9, 9, 9 }));
    }

    static void SignatureV4RoundTrip()
    {
        var signature = SesStructure.ParseSignatureV4(V4Signature());
        Eq(4, signature.ToSign.Version);
        Eq("ES-V4-0001", signature.ToSign.Seal.Info.EsId);
        Eq("测试专用章V4", signature.ToSign.Seal.Info.Property.Name);
        Eq("20260102030405Z", signature.ToSign.TimeInfo);
        Eq(true, signature.ToSign.DataHash.AsSpan().SequenceEqual(new byte[] { 5, 6, 7, 8 }));
        Eq("doc-v4", signature.ToSign.PropertyInfo);
        Eq(1, signature.ToSign.Extensions.Count);
        Eq("1.2.3.4", signature.ToSign.Extensions[0].Oid); Eq(true, signature.ToSign.Extensions[0].Critical);
        Eq(true, signature.CertDer.AsSpan().SequenceEqual(new byte[] { 4, 3, 2 }));
        Eq("1.2.156.10197.1.501", signature.SignatureAlgorithm);
        Eq(true, signature.SignatureValue.AsSpan().SequenceEqual(new byte[] { 0xCC, 0xDD }));
        Eq(true, signature.TimeStamp!.AsSpan().SequenceEqual(new byte[] { 0xEE, 0xFF }));
        Eq(SesVersion.V4, SesStructure.DetectSignatureVersion(V4Signature()));
    }

    static void SignatureV4Minimal()
    {
        var signature = SesStructure.ParseSignatureV4(V4Signature(optionals: false));
        Eq(0, signature.ToSign.Extensions.Count);
        Eq(null, signature.TimeStamp);
        Eq(SesVersion.V4, SesStructure.DetectSignatureVersion(V4Signature(optionals: false)));
    }

    static void VersionRefusal()
    {
        RefuseUnsupported(() => SesStructure.ParseSealV4(SesStructureTests.Seal()), "v1");
        RefuseUnsupported(() => SesStructure.ParseSignatureV4(SesStructureTests.Signature()), "v1");
        var v5Seal = SesStructureTests.Seq(SesStructureTests.Seq(SesStructureTests.Header(5), SesStructureTests.Ia5("ES-V5"), V4Property(), SesStructureTests.Picture()), SesStructureTests.Oct([1]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([2]), SesStructureTests.Bit([3]));
        RefuseUnsupported(() => SesStructure.ParseSealV4(v5Seal), "v5");
        // 285 v1 behavior unchanged: v4 input still refuses through the v1 parser.
        RefuseUnsupported(() => SesStructure.ParseSeal(V4Seal()), "v4");
        RefuseUnsupported(() => SesStructure.ParseSignature(V4Signature()), "v4");
    }

    static void MalformedRefusals()
    {
        var seal = V4Seal();
        Refuse(() => SesStructure.ParseSealV4(seal[..^1]));                          // truncated
        Refuse(() => SesStructure.ParseSealV4([.. seal, 0]));                        // trailing byte
        Refuse(() => SesStructure.ParseSealV4([]));                                  // empty
        var badListType = SesStructureTests.Seq(V4SealInfo(certListType: 3), SesStructureTests.Oct([1]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([2]));
        Refuse(() => SesStructure.ParseSealV4(badListType));                         // certListType 3
        var utcDates = SesStructureTests.Seq(SesStructureTests.Seq(SesStructureTests.Header(4), SesStructureTests.Ia5("id"),
            SesStructureTests.Seq(SesStructureTests.Int(1), SesStructureTests.Utf8("n"), SesStructureTests.Int(1), SesStructureTests.Seq(), SesStructureTests.Utc("260101000000Z"), Gen("20260101000000Z"), Gen("20360101000000Z")),
            SesStructureTests.Picture()), SesStructureTests.Oct([1]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([2]));
        Refuse(() => SesStructure.ParseSealV4(utcDates));                            // UTCTime in v4 date field
        var shortGen = SesStructureTests.Seq(SesStructureTests.Seq(SesStructureTests.Header(4), SesStructureTests.Ia5("id"),
            SesStructureTests.Seq(SesStructureTests.Int(1), SesStructureTests.Utf8("n"), SesStructureTests.Int(1), SesStructureTests.Seq(), Gen("20260101000000"), Gen("20260101000000Z"), Gen("20360101000000Z")),
            SesStructureTests.Picture()), SesStructureTests.Oct([1]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([2]));
        Refuse(() => SesStructure.ParseSealV4(shortGen));                            // GeneralizedTime without Z
        var badPrintable = SesStructureTests.Seq(SesStructureTests.Seq(SesStructureTests.Header(4), SesStructureTests.Ia5("id"),
            SesStructureTests.Seq(SesStructureTests.Int(1), SesStructureTests.Utf8("n"), SesStructureTests.Int(2), SesStructureTests.Seq(SesStructureTests.Seq(Printable("SM*3"), SesStructureTests.Oct([1]))), Gen("20260101000000Z"), Gen("20260101000000Z"), Gen("20360101000000Z")),
            SesStructureTests.Picture()), SesStructureTests.Oct([1]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([2]));
        Refuse(() => SesStructure.ParseSealV4(badPrintable));                        // '*' outside printable set
        var badHeader = SesStructureTests.Seq(SesStructureTests.Seq(SesStructureTests.Header(1), SesStructureTests.Ia5("id"), V4Property(), SesStructureTests.Picture()), SesStructureTests.Oct([1]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([2]));
        Refuse(() => SesStructure.ParseSealV4(badHeader));                           // v4 shape, header version 1
        var signature = V4Signature();
        Refuse(() => SesStructure.ParseSignatureV4(signature[..^1]));                // truncated signature
        var doubleTag = SesStructureTests.Seq(SesStructureTests.Seq(SesStructureTests.Int(4), V4Seal(), Gen("20260102030405Z"), SesStructureTests.Bit([1]), SesStructureTests.Ia5("doc"),
            SesStructureTests.Tlv(0xA0, SesStructureTests.Seq(SesStructureTests.Seq(), SesStructureTests.Seq()))),
            SesStructureTests.Oct([1]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([2]));
        Refuse(() => SesStructure.ParseSignatureV4(doubleTag));                      // [0] wraps two elements
        var wrongTagged = SesStructureTests.Seq(SesStructureTests.Seq(SesStructureTests.Int(4), V4Seal(), Gen("20260102030405Z"), SesStructureTests.Bit([1]), SesStructureTests.Ia5("doc")),
            SesStructureTests.Oct([1]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([2]), SesStructureTests.Tlv(0xA0, SesStructureTests.Oct([1])));
        Refuse(() => SesStructure.ParseSignatureV4(wrongTagged));                    // [0] timeStamp must be BIT STRING
        var badTbsVersion = SesStructureTests.Seq(SesStructureTests.Seq(SesStructureTests.Int(1), V4Seal(), Gen("20260102030405Z"), SesStructureTests.Bit([1]), SesStructureTests.Ia5("doc")),
            SesStructureTests.Oct([1]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([2]));
        Refuse(() => SesStructure.ParseSignatureV4(badTbsVersion));                  // TBS version 1 in v4 shape
    }

    static void Budgets()
    {
        var seal = V4Seal();
        Refuse(() => SesStructure.ParseSealV4(seal, new SesLimits(MaxInputBytes: seal.Length - 1)));
        Refuse(() => SesStructure.ParseSealV4(seal, new SesLimits(MaxOpaqueBytes: 1)));
        Refuse(() => SesStructure.ParseSealV4(seal, new SesLimits(MaxNodes: 5)));
        Refuse(() => SesStructure.ParseSealV4(seal, new SesLimits(MaxStringChars: 2)));
        var many = Enumerable.Range(0, 300).Select(_ => SesStructureTests.Seq(SesStructureTests.Oid("1.2.3"), SesStructureTests.Oct([1]))).ToArray();
        var ext = SesStructureTests.Tlv(0xA0, SesStructureTests.Seq(many));
        var signature = SesStructureTests.Seq(SesStructureTests.Seq(SesStructureTests.Int(4), V4Seal(), Gen("20260102030405Z"), SesStructureTests.Bit([1]), SesStructureTests.Ia5("doc"), ext),
            SesStructureTests.Oct([1]), SesStructureTests.Oid("1.2.156.10197.1.501"), SesStructureTests.Bit([2]));
        Refuse(() => SesStructure.ParseSignatureV4(signature, new SesLimits(MaxExtensions: 256)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "ses-v4"); Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "seal-v4.dat"), V4Seal());
        File.WriteAllBytes(Path.Combine(folder, "signature-v4.dat"), V4Signature());
        var report = SesStructure.ParseSealV4(V4Seal());
        File.WriteAllText(Path.Combine(folder, "seal-v4-report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }
}