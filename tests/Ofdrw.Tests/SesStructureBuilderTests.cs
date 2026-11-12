using System.Text;
using System.Text.Json;
using Ofdrw.Tool;
using static SesStructureTests;

internal static class SesStructureBuilderTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SES builder reproduces committed v4 seal byte-for-byte", KatSealV4),
        ("SES builder reproduces committed v4 signature byte-for-byte", KatSignatureV4),
        ("SES builder reproduces committed v5 seal byte-for-byte", KatSealV5),
        ("SES builder reproduces committed v5 signature byte-for-byte", KatSignatureV5),
        ("SES builder round-trips optional-field variations", Variations),
        ("SES builder preserves every parsed field", FieldEquality),
        ("SES builder structure and charset refusals", Refusals),
        ("SES builder budgets refuse oversized output", Budgets),
        ("SES builder samples and reports are deterministic", Samples)
    ];

    // The committed synthetic v4/v5 samples (samples/documents/ses-v4, ses-v5), independently built by the
    // test-local DER helpers and the Python acceptance. Certificates, signature values, dataHash, timeStamps and
    // picture data are synthetic placeholders; nothing is verified, no real seal/certificate/private key.
    const string SealV4Hex = "3081a530818e30121602455302010416094f464452572e4e4554160a45532d56342d3030303130570201010c11e6b58be8af95e4b893e794a8e7aba056340201013009040301020304020405180f32303236303130313030303030305a180f32303236303130313030303030305a180f32303336303130313030303030305a30131603474946040647494638396102012802011e040307070706082a811ccf55018375030300abcd";
    const string SignatureV4Hex = "3081fb3081dd0201043081a530818e30121602455302010416094f464452572e4e4554160a45532d56342d3030303130570201010c11e6b58be8af95e4b893e794a8e7aba056340201013009040301020304020405180f32303236303130313030303030305a180f32303236303130313030303030305a180f32303336303130313030303030305a30131603474946040647494638396102012802011e040307070706082a811ccf55018375030300abcd180f32303236303130323033303430355a030500050607081606646f632d7634a010300e300c06032a03040101ff04020102040304030206082a811ccf55018375030300ccdda005030300eeff";
    const string SealV5Hex = "3081ac30818e30121602455302010516094f464452572e4e4554160a45532d56352d3030303130570201010c11e6b58be8af95e4b893e794a8e7aba056350201013009040301020304020405180f32303236303130313030303030305a180f32303236303130313030303030305a180f32303336303130313030303030305a30131603474946040647494638396102012802011e040307070706082a811ccf55018375030300abcda0050303001122";
    const string SignatureV5Hex = "308201023081e40201053081ac30818e30121602455302010516094f464452572e4e4554160a45532d56352d3030303130570201010c11e6b58be8af95e4b893e794a8e7aba056350201013009040301020304020405180f32303236303130313030303030305a180f32303236303130313030303030305a180f32303336303130313030303030305a30131603474946040647494638396102012802011e040307070706082a811ccf55018375030300abcda0050303001122180f32303236303130323033303430355a030500050607081606646f632d7635a010300e300c06032a03040101ff04020102040304030206082a811ccf55018375030300ccdda005030300eeff";

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException) { return; } throw new Exception("Expected bounded SES builder refusal"); }
    static byte[] Hex(string hex) => Convert.FromHexString(hex);
    static string ToHex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
    static string Sha(byte[] data) => ToHex(System.Security.Cryptography.SHA256.HashData(data));
    static byte[] Gen(string text) => Tlv(0x18, Encoding.ASCII.GetBytes(text));
    static byte[] Printable(string text) => Tlv(0x13, Encoding.ASCII.GetBytes(text));

    static void KatSealV4()
    {
        var input = Hex(SealV4Hex);
        Eq(168, input.Length);
        // The test-local independent encoder reproduces the committed sample exactly.
        Eq(SealV4Hex, ToHex(SesV4StructureTests.V4Seal()));
        var built = SesStructureBuilder.BuildSealV4(SesStructure.ParseSealV4(input));
        Eq(SealV4Hex, ToHex(built));
    }

    static void KatSignatureV4()
    {
        var input = Hex(SignatureV4Hex);
        Eq(254, input.Length);
        Eq(SignatureV4Hex, ToHex(SesV4StructureTests.V4Signature()));
        var built = SesStructureBuilder.BuildSignatureV4(SesStructure.ParseSignatureV4(input));
        Eq(SignatureV4Hex, ToHex(built));
    }

    static void KatSealV5()
    {
        var input = Hex(SealV5Hex);
        Eq(175, input.Length);
        Eq(SealV5Hex, ToHex(SesV5StructureTests.V5Seal()));
        var built = SesStructureBuilder.BuildSealV5(SesStructure.ParseSealV5(input));
        Eq(SealV5Hex, ToHex(built));
    }

    static void KatSignatureV5()
    {
        var input = Hex(SignatureV5Hex);
        Eq(262, input.Length);
        Eq(SignatureV5Hex, ToHex(SesV5StructureTests.V5Signature()));
        var built = SesStructureBuilder.BuildSignatureV5(SesStructure.ParseSignatureV5(input));
        Eq(SignatureV5Hex, ToHex(built));
    }

    // Round-trip against the test-local independent DER encoder across the optional-field branches the
    // committed samples do not all cover: digest cert list, seal-level extensions, absent timestamps.
    static void Variations()
    {
        var ext = Seq(Oid("1.2.3.4"), Bool(true), Oct([1, 2]));
        // v4 seal: digest cert list (certListType 2) + sealInfo extDatas (plain SEQUENCE).
        var v4Digest = Seq(Seq(Header(4), Ia5("ES-V4-0001"), Prop(2, "测试专用章V4"), Picture(), Seq(ext)),
            Oct([7, 7, 7]), Oid("1.2.156.10197.1.501"), Bit([0xAB, 0xCD]));
        Eq(ToHex(v4Digest), ToHex(SesStructureBuilder.BuildSealV4(SesStructure.ParseSealV4(v4Digest))));
        // v5 seal: no timeStamp, digest cert list, sealInfo extDatas.
        var v5NoStamp = Seq(Seq(Header(5), Ia5("ES-V5-0001"), Prop(2, "测试专用章V5"), Picture(), Seq(ext)),
            Oct([7, 7, 7]), Oid("1.2.156.10197.1.501"), Bit([0xAB, 0xCD]));
        Eq(ToHex(v5NoStamp), ToHex(SesStructureBuilder.BuildSealV5(SesStructure.ParseSealV5(v5NoStamp))));
        // v4/v5 signatures without optional TBS extDatas / signature timeStamp (and v5 seal timeStamp).
        var v4Minimal = SesV4StructureTests.V4Signature(optionals: false);
        Eq(ToHex(v4Minimal), ToHex(SesStructureBuilder.BuildSignatureV4(SesStructure.ParseSignatureV4(v4Minimal))));
        var v5Minimal = SesV5StructureTests.V5Signature(optionals: false);
        Eq(ToHex(v5Minimal), ToHex(SesStructureBuilder.BuildSignatureV5(SesStructure.ParseSignatureV5(v5Minimal))));
        // v5 seal with timeStamp + certListType 1 (the committed shape) also round-trips.
        var v5Full = SesV5StructureTests.V5Seal();
        Eq(ToHex(v5Full), ToHex(SesStructureBuilder.BuildSealV5(SesStructure.ParseSealV5(v5Full))));
    }

    static byte[] Prop(int certListType, string name)
    {
        var certList = certListType == 1 ? Seq(Oct([1, 2, 3]), Oct([4, 5])) : Seq(Seq(Printable("SM3"), Oct([9, 9, 9])));
        return Seq(Int(1), Utf8(name), Int(certListType), certList, Gen("20260101000000Z"), Gen("20260101000000Z"), Gen("20360101000000Z"));
    }

    static void FieldEquality()
    {
        var built = SesStructureBuilder.BuildSignatureV5(SesStructure.ParseSignatureV5(Hex(SignatureV5Hex)));
        var s = SesStructure.ParseSignatureV5(built);
        Eq(5, s.ToSign.Version);
        Eq("ES", s.ToSign.Seal.Info.Header.Id); Eq(5, s.ToSign.Seal.Info.Header.Version); Eq("OFDRW.NET", s.ToSign.Seal.Info.Header.Vid);
        Eq("ES-V5-0001", s.ToSign.Seal.Info.EsId);
        Eq(1, s.ToSign.Seal.Info.Property.Type); Eq("测试专用章V5", s.ToSign.Seal.Info.Property.Name);
        Eq(1, s.ToSign.Seal.Info.Property.CertListType); Eq(2, s.ToSign.Seal.Info.Property.Certs.Count);
        Eq("20260101000000Z", s.ToSign.Seal.Info.Property.CreateDate); Eq("20360101000000Z", s.ToSign.Seal.Info.Property.ValidEnd);
        Eq("GIF", s.ToSign.Seal.Info.Picture.Type); Eq(40, s.ToSign.Seal.Info.Picture.WidthMm); Eq(30, s.ToSign.Seal.Info.Picture.HeightMm);
        Eq(true, s.ToSign.Seal.TimeStamp!.AsSpan().SequenceEqual(new byte[] { 0x11, 0x22 }));
        Eq("20260102030405Z", s.ToSign.TimeInfo);
        Eq(true, s.ToSign.DataHash.AsSpan().SequenceEqual(new byte[] { 5, 6, 7, 8 }));
        Eq("doc-v5", s.ToSign.PropertyInfo);
        Eq(1, s.ToSign.Extensions.Count); Eq("1.2.3.4", s.ToSign.Extensions[0].Oid); Eq(true, s.ToSign.Extensions[0].Critical);
        Eq(true, s.CertDer.AsSpan().SequenceEqual(new byte[] { 4, 3, 2 }));
        Eq("1.2.156.10197.1.501", s.SignatureAlgorithm);
        Eq(true, s.SignatureValue.AsSpan().SequenceEqual(new byte[] { 0xCC, 0xDD }));
        Eq(true, s.TimeStamp!.AsSpan().SequenceEqual(new byte[] { 0xEE, 0xFF }));
    }

    static void Refusals()
    {
        Refuse(() => SesStructureBuilder.BuildSealV4(null!));
        Refuse(() => SesStructureBuilder.BuildSignatureV4(null!));
        Refuse(() => SesStructureBuilder.BuildSealV5(null!));
        Refuse(() => SesStructureBuilder.BuildSignatureV5(null!));
        var seal = SesStructure.ParseSealV5(Hex(SealV5Hex));
        // Header version mismatch (v5 builder, header declares 4).
        Refuse(() => SesStructureBuilder.BuildSealV5(seal with { Info = seal.Info with { Header = seal.Info.Header with { Version = 4 } } }));
        // Header id must be "ES".
        Refuse(() => SesStructureBuilder.BuildSealV5(seal with { Info = seal.Info with { Header = seal.Info.Header with { Id = "XX" } } }));
        // certListType outside {1,2}.
        Refuse(() => SesStructureBuilder.BuildSealV5(seal with { Info = seal.Info with { Property = seal.Info.Property with { CertListType = 3 } } }));
        // Negative picture dimension.
        Refuse(() => SesStructureBuilder.BuildSealV5(seal with { Info = seal.Info with { Picture = seal.Info.Picture with { WidthMm = -1 } } }));
        // Malformed GeneralizedTime.
        Refuse(() => SesStructureBuilder.BuildSealV5(seal with { Info = seal.Info with { Property = seal.Info.Property with { CreateDate = "2026-01-01" } } }));
        // Non-ASCII IA5String (esID).
        Refuse(() => SesStructureBuilder.BuildSealV5(seal with { Info = seal.Info with { EsId = "中文" } }));
        // PrintableString outside the ASN.1 printable set (certDigest type).
        var digestSeal = SesStructure.ParseSealV5(Seq(Seq(Header(5), Ia5("id"), Prop(2, "n"), Picture()), Oct([1]), Oid("1.2.156.10197.1.501"), Bit([2])));
        Refuse(() => SesStructureBuilder.BuildSealV5(digestSeal with { Info = digestSeal.Info with { Property = digestSeal.Info.Property with { CertDigests = new SesCertDigest[] { new("SM3!", new byte[] { 1 }) } } } }));
        // TBS_Sign version mismatch.
        var sig = SesStructure.ParseSignatureV5(Hex(SignatureV5Hex));
        Refuse(() => SesStructureBuilder.BuildSignatureV5(sig with { ToSign = sig.ToSign with { Version = 4 } }));
        // A valid build still succeeds.
        Eq(175, SesStructureBuilder.BuildSealV5(seal).Length);
    }

    static void Budgets()
    {
        var seal = SesStructure.ParseSealV5(Hex(SealV5Hex));
        var der = SesStructureBuilder.BuildSealV5(seal);
        Refuse(() => SesStructureBuilder.BuildSealV5(seal, new SesBuilderLimits(MaxOutputBytes: der.Length - 1)));
        Eq(der.Length, SesStructureBuilder.BuildSealV5(seal, new SesBuilderLimits(MaxOutputBytes: der.Length)).Length);
        Refuse(() => SesStructureBuilder.BuildSealV5(seal, new SesBuilderLimits(MaxOpaqueBytes: 1)));
        Refuse(() => SesStructureBuilder.BuildSealV5(seal, new SesBuilderLimits(MaxStringChars: 2)));
        var manyCerts = seal with { Info = seal.Info with { Property = seal.Info.Property with { Certs = new byte[][] { new byte[] { 1 }, new byte[] { 2 }, new byte[] { 3 } } } } };
        Refuse(() => SesStructureBuilder.BuildSealV5(manyCerts, new SesBuilderLimits(MaxCerts: 2)));
        var sig = SesStructure.ParseSignatureV5(Hex(SignatureV5Hex));
        var manyExt = sig with { ToSign = sig.ToSign with { Extensions = new SesExtData[] { new("1.2.3", true, new byte[] { 1 }), new("1.2.4", false, new byte[] { 2 }) } } };
        Refuse(() => SesStructureBuilder.BuildSignatureV5(manyExt, new SesBuilderLimits(MaxExtensions: 1)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "ses-write"); Directory.CreateDirectory(folder);
        var sealV4 = SesStructureBuilder.BuildSealV4(SesStructure.ParseSealV4(Hex(SealV4Hex)));
        var sigV4 = SesStructureBuilder.BuildSignatureV4(SesStructure.ParseSignatureV4(Hex(SignatureV4Hex)));
        var sealV5 = SesStructureBuilder.BuildSealV5(SesStructure.ParseSealV5(Hex(SealV5Hex)));
        var sigV5 = SesStructureBuilder.BuildSignatureV5(SesStructure.ParseSignatureV5(Hex(SignatureV5Hex)));
        File.WriteAllBytes(Path.Combine(folder, "seal-v4-built.dat"), sealV4);
        File.WriteAllBytes(Path.Combine(folder, "signature-v4-built.dat"), sigV4);
        File.WriteAllBytes(Path.Combine(folder, "seal-v5-built.dat"), sealV5);
        File.WriteAllBytes(Path.Combine(folder, "signature-v5-built.dat"), sigV5);
        var model = new
        {
            Kind = "SesStructureBuilderKnownAnswer",
            Standard = "GB/T 38540-2020 (SES v4) / GM/T 0031-2025 (SES v5)",
            SealV4 = Block(sealV4, SealV4Hex),
            SignatureV4 = Block(sigV4, SignatureV4Hex),
            SealV5 = Block(sealV5, SealV5Hex),
            SignatureV5 = Block(sigV5, SignatureV5Hex),
            CryptographicStatus = "NOT_VERIFIED"
        };
        File.WriteAllText(Path.Combine(folder, "ses-write-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }

    static object Block(byte[] der, string expectedHex) => new
    {
        DerBytes = der.Length,
        DerSha256 = Sha(der),
        DerHex = ToHex(der),
        RoundTripMatches = ToHex(der) == expectedHex
    };
}