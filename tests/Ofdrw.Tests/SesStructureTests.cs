using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class SesStructureTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SES v1 seal parses with opaque cert and signature", SealRoundTrip),
        ("SES v1 signature parses nested seal and TBS fields", SignatureRoundTrip),
        ("SES version detection distinguishes v1 v4 v5", VersionDetection),
        ("SES v4 and v5 parse refuses explicitly", VersionRefusal),
        ("SES malformed DER refuses", MalformedRefusals),
        ("SES extensions and default critical parse", Extensions),
        ("SES budgets refuse oversized and deep input", Budgets),
        ("SES samples and reports are deterministic", Samples)
    ];
    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException) { return; } throw new Exception("Expected bounded SES refusal"); }

    // Minimal DER writer for owned synthetic fixtures; not product code.
    internal static byte[] Tlv(byte tag, byte[] content)
    {
        var length = content.Length < 0x80 ? new[] { (byte)content.Length } : content.Length < 0x100 ? new byte[] { 0x81, (byte)content.Length } : new byte[] { 0x82, (byte)(content.Length >> 8), (byte)content.Length };
        return [tag, .. length, .. content];
    }
    internal static byte[] Seq(params byte[][] children) => Tlv(0x30, children.SelectMany(c => c).ToArray());
    internal static byte[] Int(long value)
    {
        var bytes = new List<byte>();
        var remaining = value;
        do { bytes.Insert(0, (byte)(remaining & 0xFF)); remaining >>= 8; } while (remaining != 0 && remaining != -1);
        if (value >= 0 && bytes[0] > 0x7F) bytes.Insert(0, 0);
        if (value < 0 && bytes[0] < 0x80) bytes.Insert(0, 0xFF);
        return Tlv(0x02, bytes.ToArray());
    }
    internal static byte[] Ia5(string text) => Tlv(0x16, Encoding.ASCII.GetBytes(text));
    internal static byte[] Utf8(string text) => Tlv(0x0C, Encoding.UTF8.GetBytes(text));
    internal static byte[] Utc(string text) => Tlv(0x17, Encoding.ASCII.GetBytes(text));
    internal static byte[] Oct(byte[] data) => Tlv(0x04, data);
    internal static byte[] Bit(byte[] data) => Tlv(0x03, [0, .. data]);
    internal static byte[] Bool(bool value) => Tlv(0x01, [value ? (byte)0xFF : (byte)0]);
    internal static byte[] Oid(string dotted)
    {
        var arcs = dotted.Split('.').Select(ulong.Parse).ToArray();
        var content = new List<byte>();
        void Arc(ulong value)
        {
            var group = new List<byte> { (byte)(value & 0x7F) };
            value >>= 7;
            while (value != 0) { group.Insert(0, (byte)(0x80 | (value & 0x7F))); value >>= 7; }
            content.AddRange(group);
        }
        Arc(arcs[0] * 40 + arcs[1]);
        foreach (var arc in arcs.Skip(2)) Arc(arc);
        return Tlv(0x06, content.ToArray());
    }

    internal static byte[] Header(int version = 1) => Seq(Ia5("ES"), Int(version), Ia5("OFDRW.NET"));
    internal static byte[] Property() => Seq(Int(1), Utf8("测试专用章"), Seq(Oct([1, 2, 3])), Utc("260101000000Z"), Utc("260101000000Z"), Utc("360101000000Z"));
    internal static byte[] Picture() => Seq(Ia5("GIF"), Oct([0x47, 0x49, 0x46, 0x38, 0x39, 0x61]), Int(40), Int(30));
    internal static byte[] SignInfo() => Seq(Oct([9, 8, 7]), Oid("1.2.156.10197.1.501"), Bit([0xAA, 0xBB]));
    internal static byte[] SealInfo(byte[]? extensions = null) => extensions is null ? Seq(Header(), Ia5("ES-TEST-0001"), Property(), Picture()) : Seq(Header(), Ia5("ES-TEST-0001"), Property(), Picture(), extensions);
    internal static byte[] Seal() => Seq(SealInfo(), SignInfo());
    internal static byte[] Signature() => Seq(Seq(Int(1), Seal(), Bit([1, 2, 3, 4]), Bit([5, 6, 7, 8]), Ia5("doc-1"), Oct([4, 3, 2]), Oid("1.2.156.10197.1.501")), Bit([0xCC, 0xDD]));

    static void SealRoundTrip()
    {
        var seal = SesStructure.ParseSeal(Seal());
        Eq("ES", seal.Info.Header.Id); Eq(1, seal.Info.Header.Version); Eq("OFDRW.NET", seal.Info.Header.Vid);
        Eq("ES-TEST-0001", seal.Info.EsId);
        Eq(1, seal.Info.Property.Type); Eq("测试专用章", seal.Info.Property.Name); Eq(1, seal.Info.Property.CertListCount);
        Eq("260101000000Z", seal.Info.Property.CreateDate); Eq("360101000000Z", seal.Info.Property.ValidEnd);
        Eq("GIF", seal.Info.Picture.Type); Eq(40, seal.Info.Picture.WidthMm); Eq(30, seal.Info.Picture.HeightMm);
        Eq(true, seal.Info.Picture.Data.AsSpan().SequenceEqual(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }));
        Eq(0, seal.Info.Extensions.Count);
        Eq(true, seal.SignInfo.CertDer.AsSpan().SequenceEqual(new byte[] { 9, 8, 7 }));
        Eq("1.2.156.10197.1.501", seal.SignInfo.SignatureAlgorithm);
        Eq(true, seal.SignInfo.SignData.AsSpan().SequenceEqual(new byte[] { 0xAA, 0xBB }));
    }

    static void SignatureRoundTrip()
    {
        var signature = SesStructure.ParseSignature(Signature());
        Eq(1, signature.ToSign.Version);
        Eq("ES-TEST-0001", signature.ToSign.Seal.Info.EsId);
        Eq("测试专用章", signature.ToSign.Seal.Info.Property.Name);
        Eq(true, signature.ToSign.TimeInfo.AsSpan().SequenceEqual(new byte[] { 1, 2, 3, 4 }));
        Eq(true, signature.ToSign.DataHash.AsSpan().SequenceEqual(new byte[] { 5, 6, 7, 8 }));
        Eq("doc-1", signature.ToSign.PropertyInfo);
        Eq(true, signature.ToSign.CertDer.AsSpan().SequenceEqual(new byte[] { 4, 3, 2 }));
        Eq("1.2.156.10197.1.501", signature.ToSign.SignatureAlgorithm);
        Eq(true, signature.SignatureValue.AsSpan().SequenceEqual(new byte[] { 0xCC, 0xDD }));
    }

    static void VersionDetection()
    {
        Eq(SesVersion.V1, SesStructure.DetectSealVersion(Seal()));
        Eq(SesVersion.V1, SesStructure.DetectSignatureVersion(Signature()));
        // v4-shaped seal: 4 top-level fields, header version 4.
        var v4Seal = Seq(Seq(Header(4), Ia5("ES-V4"), Property(), Picture()), Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]));
        Eq(SesVersion.V4, SesStructure.DetectSealVersion(v4Seal));
        // v5-shaped seal: 5 top-level fields.
        var v5Seal = Seq(Seq(Header(5), Ia5("ES-V5"), Property(), Picture()), Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]), Bit([3]));
        Eq(SesVersion.V5, SesStructure.DetectSealVersion(v5Seal));
        // v4-shaped signature: 4 top-level fields, embedded seal header version 4.
        var v4Tbs = Seq(Int(4), v4Seal, Bit([1]), Bit([2]), Ia5("doc"), Oct([3]), Oid("1.2.156.10197.1.501"));
        Eq(SesVersion.V4, SesStructure.DetectSignatureVersion(Seq(v4Tbs, Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]))));
        Refuse(() => SesStructure.DetectSealVersion(Seq(Ia5("x"))));
        Refuse(() => SesStructure.DetectSignatureVersion(Seq(Ia5("x"), Ia5("y"), Ia5("z"))));
    }

    static void VersionRefusal()
    {
        var v4Seal = Seq(Seq(Header(4), Ia5("ES-V4"), Property(), Picture()), Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]));
        Refuse(() => SesStructure.ParseSeal(v4Seal));
        var v5Seal = Seq(Seq(Header(5), Ia5("ES-V5"), Property(), Picture()), Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]), Bit([3]));
        Refuse(() => SesStructure.ParseSeal(v5Seal));
        var v4Tbs = Seq(Int(4), v4Seal, Bit([1]), Bit([2]), Ia5("doc"), Oct([3]), Oid("1.2.156.10197.1.501"));
        var v4Signature = Seq(v4Tbs, Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2]));
        RefuseUnsupported(() => SesStructure.ParseSignature(v4Signature), "v4");
        RefuseUnsupported(() => SesStructure.ParseSeal(v4Seal), "v4");
        RefuseUnsupported(() => SesStructure.ParseSeal(v5Seal), "v5");
    }
    static void RefuseUnsupported(Action action, string marker)
    {
        try { action(); } catch (NotSupportedException e) { Eq(true, e.Message.Contains(marker)); return; }
        throw new Exception("Expected NotSupportedException containing " + marker);
    }

    static void MalformedRefusals()
    {
        var seal = Seal();
        Refuse(() => SesStructure.ParseSeal(seal[..^1]));                       // truncated
        Refuse(() => SesStructure.ParseSeal([.. seal, 0]));                     // trailing byte
        Refuse(() => SesStructure.ParseSeal([]));                               // empty
        Refuse(() => SesStructure.ParseSeal(Tlv(0x30, [0x30, 0x80, 0, 0])));    // indefinite length
        Refuse(() => SesStructure.ParseSeal(Seq(SealInfo(), Tlv(0x04, [1]))));  // signInfo wrong tag
        var badId = Seq(Seq(Seq(Ia5("XX"), Int(1), Ia5("v")), Ia5("id"), Property(), Picture()), SignInfo());
        Refuse(() => SesStructure.ParseSeal(badId));                            // header id not ES
        var badVersion = Seq(Seq(Seq(Ia5("ES"), Int(4), Ia5("v")), Ia5("id"), Property(), Picture()), SignInfo());
        Refuse(() => SesStructure.ParseSeal(badVersion));                       // v1 shape, header version 4
        var generalized = Seq(Seq(Header(), Ia5("id"), Seq(Int(1), Utf8("n"), Seq(), Tlv(0x18, Encoding.ASCII.GetBytes("20260101000000Z")), Utc("260101000000Z"), Utc("360101000000Z")), Picture()), SignInfo());
        Refuse(() => SesStructure.ParseSeal(generalized));                      // GeneralizedTime refused
        var unusedBits = Seq(SealInfo(), Seq(Oct([1]), Oid("1.2.156.10197.1.501"), Tlv(0x03, [3, 0xAA])));
        Refuse(() => SesStructure.ParseSeal(unusedBits));                       // non-zero unused bits
        var nonAscii = Seq(Seq(Header(), Tlv(0x16, [0x80]), Property(), Picture()), SignInfo());
        Refuse(() => SesStructure.ParseSeal(nonAscii));                         // IA5 non-ASCII
        var badUtf8 = Seq(Seq(Header(), Ia5("id"), Seq(Int(1), Tlv(0x0C, [0xFF]), Seq(), Utc("260101000000Z"), Utc("260101000000Z"), Utc("360101000000Z")), Picture()), SignInfo());
        Refuse(() => SesStructure.ParseSeal(badUtf8));                          // invalid UTF-8
        var paddedInt = Seq(Seq(Header(), Ia5("id"), Seq(Tlv(0x02, [0, 1]), Utf8("n"), Seq(), Utc("260101000000Z"), Utc("260101000000Z"), Utc("360101000000Z")), Picture()), SignInfo());
        Refuse(() => SesStructure.ParseSeal(paddedInt));                        // non-minimal INTEGER
        var badTime = Seq(Seq(Header(), Ia5("id"), Seq(Int(1), Utf8("n"), Seq(), Utc("261301000000Z"), Utc("260101000000Z"), Utc("360101000000Z")), Picture()), SignInfo());
        Refuse(() => SesStructure.ParseSeal(badTime));                          // month 13
    }

    static void Extensions()
    {
        var ext = Seq(Oid("1.2.3.4"), Bool(true), Oct([1, 2]));
        var extDefault = Seq(Oid("1.2.3.5"), Oct([3]));
        var seal = SesStructure.ParseSeal(Seq(SealInfo(Seq(ext, extDefault)), SignInfo()));
        Eq(2, seal.Info.Extensions.Count);
        Eq("1.2.3.4", seal.Info.Extensions[0].Oid); Eq(true, seal.Info.Extensions[0].Critical);
        Eq("1.2.3.5", seal.Info.Extensions[1].Oid); Eq(false, seal.Info.Extensions[1].Critical);
        Eq(true, seal.Info.Extensions[1].Value.AsSpan().SequenceEqual(new byte[] { 3 }));
        var badExt = Seq(Oid("1.2.3.4"), Tlv(0x01, [0x01]), Oct([1]));
        Refuse(() => SesStructure.ParseSeal(Seq(SealInfo(Seq(badExt)), SignInfo()))); // BOOLEAN true must be 0xFF
    }

    static void Budgets()
    {
        var seal = Seal();
        Refuse(() => SesStructure.ParseSeal(seal, new SesLimits(MaxInputBytes: seal.Length - 1)));
        Refuse(() => SesStructure.ParseSeal(seal, new SesLimits(MaxNodes: 5)));
        Refuse(() => SesStructure.ParseSeal(seal, new SesLimits(MaxDepth: 2)));
        Refuse(() => SesStructure.ParseSeal(seal, new SesLimits(MaxStringChars: 2)));
        Refuse(() => SesStructure.ParseSeal(seal, new SesLimits(MaxOpaqueBytes: 1)));
        var many = Enumerable.Range(0, 300).Select(_ => Seq(Oid("1.2.3"), Oct([1]))).ToArray();
        Refuse(() => SesStructure.ParseSeal(Seq(SealInfo(Seq(many)), SignInfo()), new SesLimits(MaxExtensions: 256)));
        // Long-form length and large content still parse within budget.
        var big = SesStructure.ParseSeal(Seq(Seq(Header(), Ia5("ES-BIG"), Property(), Seq(Ia5("GIF"), Oct(new byte[300]), Int(40), Int(30))), SignInfo()));
        Eq(300, big.Info.Picture.Data.Length);
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "ses-v1"); Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "seal.dat"), Seal());
        File.WriteAllBytes(Path.Combine(folder, "signature.dat"), Signature());
        var report = SesStructure.ParseSeal(Seal());
        File.WriteAllText(Path.Combine(folder, "seal-report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }
}