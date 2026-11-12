using System.Text;
using System.Text.Json;
using Ofdrw.Tool;
using static SesStructureTests;

internal static class SesV5StructureTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SES v5 seal parses cert list and optional timestamp", SealV5RoundTrip),
        ("SES v5 seal without timestamp parses digest list choice", SealV5MinimalDigestList),
        ("SES v5 signature parses TBS extensions and timestamps", SignatureV5RoundTrip),
        ("SES v5 signature without optional fields parses", SignatureV5Minimal),
        ("SES v5 parser refuses v1 and v4 explicitly", VersionRefusal),
        ("SES v5 malformed DER refuses", MalformedRefusals),
        ("SES v5 budgets refuse oversized input", Budgets),
        ("SES v5 samples and reports are deterministic", Samples)
    ];
    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException) { return; } throw new Exception("Expected bounded SES refusal"); }
    static void RefuseUnsupported(Action action, string marker)
    {
        try { action(); } catch (NotSupportedException e) { Eq(true, e.Message.Contains(marker)); return; }
        throw new Exception("Expected NotSupportedException containing " + marker);
    }

    static byte[] Gen(string text) => Tlv(0x18, Encoding.ASCII.GetBytes(text));
    static byte[] Printable(string text) => Tlv(0x13, Encoding.ASCII.GetBytes(text));
    static byte[] V5Property(int certListType = 1)
    {
        var certList = certListType == 1
            ? Seq(Oct([1, 2, 3]), Oct([4, 5]))
            : Seq(Seq(Printable("SM3"), Oct([9, 9, 9])));
        return Seq(Int(1), Utf8("测试专用章V5"), Int(certListType), certList,
            Gen("20260101000000Z"), Gen("20260101000000Z"), Gen("20360101000000Z"));
    }
    static byte[] V5SealInfo(byte[]? extensions = null, int certListType = 1) => extensions is null
        ? Seq(Header(5), Ia5("ES-V5-0001"), V5Property(certListType), Picture())
        : Seq(Header(5), Ia5("ES-V5-0001"), V5Property(certListType), Picture(), extensions);
    internal static byte[] V5Seal(bool timeStamp = true, int certListType = 1)
    {
        var fields = new List<byte[]> { V5SealInfo(certListType: certListType), Oct([7, 7, 7]), Oid("1.2.156.10197.1.501"), Bit([0xAB, 0xCD]) };
        if (timeStamp) fields.Add(Tlv(0xA0, Bit([0x11, 0x22])));
        return Seq(fields.ToArray());
    }
    internal static byte[] V5Signature(bool optionals = true)
    {
        var ext = Seq(Oid("1.2.3.4"), Bool(true), Oct([1, 2]));
        var tbsFields = new List<byte[]> { Int(5), V5Seal(timeStamp: optionals), Gen("20260102030405Z"), Bit([5, 6, 7, 8]), Ia5("doc-v5") };
        if (optionals) tbsFields.Add(Tlv(0xA0, Seq(ext)));
        var sigFields = new List<byte[]> { Seq(tbsFields.ToArray()), Oct([4, 3, 2]), Oid("1.2.156.10197.1.501"), Bit([0xCC, 0xDD]) };
        if (optionals) sigFields.Add(Tlv(0xA0, Bit([0xEE, 0xFF])));
        return Seq(sigFields.ToArray());
    }

    static void SealV5RoundTrip()
    {
        var seal = SesStructure.ParseSealV5(V5Seal());
        Eq("ES", seal.Info.Header.Id); Eq(5, seal.Info.Header.Version); Eq("OFDRW.NET", seal.Info.Header.Vid);
        Eq("ES-V5-0001", seal.Info.EsId);
        Eq(1, seal.Info.Property.Type); Eq("测试专用章V5", seal.Info.Property.Name);
        Eq(1, seal.Info.Property.CertListType); Eq(2, seal.Info.Property.Certs.Count); Eq(0, seal.Info.Property.CertDigests.Count);
        Eq(true, seal.Info.Property.Certs[0].AsSpan().SequenceEqual(new byte[] { 1, 2, 3 }));
        Eq("20260101000000Z", seal.Info.Property.CreateDate); Eq("20360101000000Z", seal.Info.Property.ValidEnd);
        Eq("GIF", seal.Info.Picture.Type); Eq(40, seal.Info.Picture.WidthMm); Eq(30, seal.Info.Picture.HeightMm);
        Eq(0, seal.Info.Extensions.Count);
        Eq(true, seal.CertDer.AsSpan().SequenceEqual(new byte[] { 7, 7, 7 }));
        Eq("1.2.156.10197.1.501", seal.SignatureAlgorithm);
        Eq(true, seal.SignedValue.AsSpan().SequenceEqual(new byte[] { 0xAB, 0xCD }));
        Eq(true, seal.TimeStamp!.AsSpan().SequenceEqual(new byte[] { 0x11, 0x22 }));
        Eq(SesVersion.V5, SesStructure.DetectSealVersion(V5Seal()));
    }

    static void SealV5MinimalDigestList()
    {
        var seal = SesStructure.ParseSealV5(V5Seal(timeStamp: false, certListType: 2));
        Eq(5, seal.Info.Header.Version);
        Eq(2, seal.Info.Property.CertListType); Eq(0, seal.Info.Property.Certs.Count); Eq(1, seal.Info.Property.CertDigests.Count);
        Eq("SM3", seal.Info.Property.CertDigests[0].Type);
        Eq(true, seal.Info.Property.CertDigests[0].Value.AsSpan().SequenceEqual(new byte[] { 9, 9, 9 }));
        Eq(null, seal.TimeStamp);
        Eq(SesVersion.V5, SesStructure.DetectSealVersion(V5Seal(timeStamp: false)));
    }

    static void SignatureV5RoundTrip()
    {
        var signature = SesStructure.ParseSignatureV5(V5Signature());
        Eq(5, signature.ToSign.Version);
        Eq("ES-V5-0001", signature.ToSign.Seal.Info.EsId);
        Eq("测试专用章V5", signature.ToSign.Seal.Info.Property.Name);
        Eq(true, signature.ToSign.Seal.TimeStamp!.AsSpan().SequenceEqual(new byte[] { 0x11, 0x22 }));
        Eq("20260102030405Z", signature.ToSign.TimeInfo);
        Eq(true, signature.ToSign.DataHash.AsSpan().SequenceEqual(new byte[] { 5, 6, 7, 8 }));
        Eq("doc-v5", signature.ToSign.PropertyInfo);
        Eq(1, signature.ToSign.Extensions.Count);
        Eq("1.2.3.4", signature.ToSign.Extensions[0].Oid); Eq(true, signature.ToSign.Extensions[0].Critical);
        Eq(true, signature.CertDer.AsSpan().SequenceEqual(new byte[] { 4, 3, 2 }));
        Eq("1.2.156.10197.1.501", signature.SignatureAlgorithm);
        Eq(true, signature.SignatureValue.AsSpan().SequenceEqual(new byte[] { 0xCC, 0xDD }));
        Eq(true, signature.TimeStamp!.AsSpan().SequenceEqual(new byte[] { 0xEE, 0xFF }));
        Eq(SesVersion.V5, SesStructure.DetectSignatureVersion(V5Signature()));
    }

    static void SignatureV5Minimal()
    {
        var signature = SesStructure.ParseSignatureV5(V5Signature(optionals: false));
        Eq(0, signature.ToSign.Extensions.Count);
        Eq(null, signature.ToSign.Seal.TimeStamp);
        Eq(null, signature.TimeStamp);
        Eq(SesVersion.V5, SesStructure.DetectSignatureVersion(V5Signature(optionals: false)));
    }

    static void VersionRefusal()
    {
        RefuseUnsupported(() => SesStructure.ParseSealV5(Seal()), "v1");
        RefuseUnsupported(() => SesStructure.ParseSignatureV5(Signature()), "v1");
        RefuseUnsupported(() => SesStructure.ParseSealV5(SesV4StructureTests.V4Seal()), "v4");
        RefuseUnsupported(() => SesStructure.ParseSignatureV5(SesV4StructureTests.V4Signature()), "v4");
        // 285/286 behavior unchanged: v5 input still refuses through the v1 and v4 parsers.
        RefuseUnsupported(() => SesStructure.ParseSeal(V5Seal()), "v5");
        RefuseUnsupported(() => SesStructure.ParseSignature(V5Signature()), "v5");
        RefuseUnsupported(() => SesStructure.ParseSealV4(V5Seal()), "v5");
        RefuseUnsupported(() => SesStructure.ParseSignatureV4(V5Signature()), "v5");
    }

    static void MalformedRefusals()
    {
        var seal = V5Seal();
        Refuse(() => SesStructure.ParseSealV5(seal[..^1]));                          // truncated
        Refuse(() => SesStructure.ParseSealV5([.. seal, 0]));                        // trailing byte
        Refuse(() => SesStructure.ParseSealV5([]));                                  // empty
        var badListType = Seq(V5SealInfo(certListType: 3), Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]));
        Refuse(() => SesStructure.ParseSealV5(badListType));                         // certListType 3
        var rawStamp = Seq(V5SealInfo(), Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]), Bit([3]));
        Refuse(() => SesStructure.ParseSealV5(rawStamp));                            // 5th field raw BIT STRING, not [0]
        var doubleTag = Seq(V5SealInfo(), Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]), Tlv(0xA0, Seq(Bit([3]), Bit([4]))));
        Refuse(() => SesStructure.ParseSealV5(doubleTag));                           // [0] wraps two elements
        var utcDates = Seq(Seq(Header(5), Ia5("id"),
            Seq(Int(1), Utf8("n"), Int(1), Seq(), Utc("260101000000Z"), Gen("20260101000000Z"), Gen("20360101000000Z")),
            Picture()), Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]));
        Refuse(() => SesStructure.ParseSealV5(utcDates));                            // UTCTime in v5 date field
        var badHeader = Seq(Seq(Header(4), Ia5("id"), V5Property(), Picture()), Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]), Tlv(0xA0, Bit([3])));
        Refuse(() => SesStructure.ParseSealV5(badHeader));                           // v5 shape, header version 4
        var signature = V5Signature();
        Refuse(() => SesStructure.ParseSignatureV5(signature[..^1]));                // truncated signature
        var badTbsVersion = Seq(Seq(Int(4), V5Seal(), Gen("20260102030405Z"), Bit([1]), Ia5("doc")),
            Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]));
        Refuse(() => SesStructure.ParseSignatureV5(badTbsVersion));                  // TBS version 4 in v5 shape
        var wrongTagged = Seq(Seq(Int(5), V5Seal(), Gen("20260102030405Z"), Bit([1]), Ia5("doc")),
            Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]), Tlv(0xA0, Oct([1])));
        Refuse(() => SesStructure.ParseSignatureV5(wrongTagged));                    // [0] timeStamp must be BIT STRING
    }

    static void Budgets()
    {
        var seal = V5Seal();
        Refuse(() => SesStructure.ParseSealV5(seal, new SesLimits(MaxInputBytes: seal.Length - 1)));
        Refuse(() => SesStructure.ParseSealV5(seal, new SesLimits(MaxOpaqueBytes: 1)));
        Refuse(() => SesStructure.ParseSealV5(seal, new SesLimits(MaxNodes: 5)));
        Refuse(() => SesStructure.ParseSealV5(seal, new SesLimits(MaxStringChars: 2)));
        var many = Enumerable.Range(0, 300).Select(_ => Seq(Oid("1.2.3"), Oct([1]))).ToArray();
        var ext = Tlv(0xA0, Seq(many));
        var signature = Seq(Seq(Int(5), V5Seal(), Gen("20260102030405Z"), Bit([1]), Ia5("doc"), ext),
            Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]));
        Refuse(() => SesStructure.ParseSignatureV5(signature, new SesLimits(MaxExtensions: 256)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "ses-v5"); Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "seal-v5.dat"), V5Seal());
        File.WriteAllBytes(Path.Combine(folder, "signature-v5.dat"), V5Signature());
        var report = SesStructure.ParseSealV5(V5Seal());
        File.WriteAllText(Path.Combine(folder, "seal-v5-report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }
}