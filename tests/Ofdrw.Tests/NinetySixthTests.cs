using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class NinetySixthTests
{
    internal static readonly (string Name, Action Run)[] Cases =
    [
        ("SM3 published abc and two-block vectors through actual package comparison", OfficialVectors),
        ("SM3 padding boundaries and long payload match independent OpenSSL vectors", Padding),
        ("Mixed SHA256 and SM3 same-part caches preserve order unique bytes and work", MixedAlgorithms),
        ("SM3 mismatch reports remain unauthenticated and do not change source", Mismatch),
        ("SM3 exact and one-byte-short resource reservations are enforced", Budgets),
        ("SM3 accepts only exact explicit method and canonical32byte references", Refusals),
        ("SM3 never opens SignedValue and late preflight precedes corrupt payload read", OpaqueAndLate),
        ("SM3 declaration comparison cannot bypass signed edit rendering conversion refusals", SignedBoundaries)
    ];
    private const string Abc = "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0";
    private static XElement E(string n, params object[] values) => OfdXml.Element(n, values);
    private static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}, got {actual}"); }
    private static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or IOException or NotSupportedException or ArgumentException) { return; } throw new Exception("Expected bounded refusal"); }
    private static OfdReader Open(OfdPackageBuilder builder) { var stream = new MemoryStream(); builder.Write(stream); stream.Position = 0; return OfdReader.Open(stream, leaveOpen: false); }
    private static OfdPackageBuilder Base(byte[] payload)
    {
        var document = new FixedDocumentBuilder(new("sm3-reference96"), new(0, 0, 30, 40));
        document.AddPage(); return document.BuildPackage().AddPart("payload.bin", payload);
    }
    private static OfdSignatureReferences References(string? method, string digest, string path = "/payload.bin") => OfdSignatureReferences.Parse(
        E("References", method is null ? null! : new XAttribute("CheckMethod", method),
            E("Reference", new XAttribute("FileRef", path), E("CheckValue", Convert.ToBase64String(Convert.FromHexString(digest))))));
    private static OfdPackageBuilder Declared(params (string Method, string Digest)[] entries)
    {
        using var source = Open(Base("abc"u8.ToArray())); var result = new OfdPackageBuilder();
        foreach (var part in source.Parts)
        {
            if (part == "OFD.xml") { var root = source.Root.ToXml(); root.Root!.Elements().Single().Add(E("Signatures", "Doc_0/Signs/Signatures.xml")); result.AddXml(part, root); }
            else result.AddPart(part, source.ReadPart(part));
        }
        var index = E("Signatures");
        for (var i = 0; i < entries.Length; i++)
        {
            index.Add(E("Signature", new XAttribute("ID", "s" + i), new XAttribute("Type", "Sign"), new XAttribute("BaseLoc", $"S{i}/Signature.xml")));
            result.AddXml($"Doc_0/Signs/S{i}/Signature.xml", OfdXml.Document(E("Signature",
                E("SignedInfo", E("Provider", new XAttribute("ProviderName", "UNAUTHENTICATED TEST DECLARATION")),
                    E("SignatureMethod", "NOT IMPLEMENTED"), References(entries[i].Method, entries[i].Digest).ToXml()),
                E("SignedValue", "NOT-A-SIGNATURE.txt"))));
            result.AddPart($"Doc_0/Signs/S{i}/NOT-A-SIGNATURE.txt", "NOT A SIGNATURE OR CERTIFICATE; TEST ONLY"u8);
        }
        return result.AddXml("Doc_0/Signs/Signatures.xml", OfdXml.Document(index));
    }
    private static void Check(byte[] payload, string digest)
    {
        using var reader = Open(Base(payload)); var result = ReferenceDigestComparer.CompareManifest(reader, References("SM3", digest));
        Eq(true, result.AllListedDigestsMatch); Eq("NOT_VERIFIED", result.CryptographicSignatureStatus);
        Eq(1, result.UniqueParts); Eq((long)payload.Length, result.UniqueBytes); Eq((long)payload.Length, result.ReservedWorkBytes);
        Eq(digest.ToUpperInvariant(), Convert.ToHexString(Convert.FromBase64String(result.Results.Single().ActualBase64)));
    }
    private static void OfficialVectors()
    {
        Check("abc"u8.ToArray(), Abc);
        Check(Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("abcd", 16))), "debe9ff92275b8a138604889c18e5a4d6fdb70e5387e5765293dcba39c0c5732");
    }
    private static void Padding()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sm3Vectors", "vectors.json")));
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray())
        {
            var payload = new byte[row.GetProperty("bytes").GetInt32()];
            for (var i = 0; i < payload.Length; i++) payload[i] = (byte)((i * 37 + 11) & 255);
            Check(payload, row.GetProperty("hex").GetString()!);
        }
    }
    private static void MixedAlgorithms()
    {
        var sha = Convert.ToHexString(SHA256.HashData("abc"u8));
        using var reader = Open(Declared(("SM3", Abc), ("SHA256", sha), ("SM3", Abc)));
        var result = ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader);
        Eq(true, result.AllListedDigestsMatch); Eq(3, result.ComparedReferences); Eq(1, result.UniqueParts); Eq(3L, result.UniqueBytes); Eq(9L, result.ReservedWorkBytes);
        Eq("s0", result.Results[0].SignatureId); Eq("s1", result.Results[1].SignatureId); Eq("s2", result.Results[2].SignatureId);
        Eq(false, result.Results[0].ActualBase64 == result.Results[1].ActualBase64); Eq(result.Results[0].ActualBase64, result.Results[2].ActualBase64);
        Eq(true, ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader, limits: new(MaxReferences: 3, MaxPartBytes: 3, MaxUniqueBytes: 3, MaxWorkBytes: 9)).AllListedDigestsMatch);
        Refuse(() => ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader, limits: new(MaxWorkBytes: 8)));
    }
    private static void Mismatch()
    {
        using var reader = Open(Base("abc"u8.ToArray())); var before = reader.ReadPart("payload.bin");
        var result = ReferenceDigestComparer.CompareManifest(reader, References("SM3", Convert.ToHexString(SHA256.HashData(before))));
        Eq(false, result.AllListedDigestsMatch); Eq(false, result.Results.Single().Matches); Eq("NOT_VERIFIED", result.CryptographicSignatureStatus);
        Eq(true, before.SequenceEqual(reader.ReadPart("payload.bin")));
    }
    private static void Budgets()
    {
        using var reader = Open(Base("abc"u8.ToArray())); var refs = References("SM3", Abc);
        Eq(true, ReferenceDigestComparer.CompareManifest(reader, refs, new(MaxReferences: 1, MaxPartBytes: 3, MaxUniqueBytes: 3, MaxWorkBytes: 3)).AllListedDigestsMatch);
        Refuse(() => ReferenceDigestComparer.CompareManifest(reader, refs, new(MaxPartBytes: 2)));
        Refuse(() => ReferenceDigestComparer.CompareManifest(reader, refs, new(MaxUniqueBytes: 2)));
        Refuse(() => ReferenceDigestComparer.CompareManifest(reader, refs, new(MaxWorkBytes: 2)));
    }
    private static void Refusals()
    {
        using var reader = Open(Base("abc"u8.ToArray()));
        foreach (var method in new string?[] { null, "sm3", " SM3", "SM3 ", "1.2.156.10197.1.401", "MD5" }) Refuse(() => ReferenceDigestComparer.CompareManifest(reader, References(method, Abc)));
        Refuse(() => ReferenceDigestComparer.CompareManifest(reader, References("SM3", "01")));
        foreach (var path in new[] { "/x/../payload.bin", "/missing", "/key.pem" }) Refuse(() => ReferenceDigestComparer.CompareManifest(reader, References("SM3", Abc, path)));
        var duplicate = References("SM3", Abc).ToXml(); duplicate.Add(new XElement(duplicate.Elements().Single())); Refuse(() => ReferenceDigestComparer.CompareManifest(reader, OfdSignatureReferences.Parse(duplicate)));
    }
    private static OfdReader CorruptPayload(OfdPackageBuilder builder, string marker)
    {
        using var source = Open(builder); using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true)) foreach (var part in source.Parts) { var entry = zip.CreateEntry(part, CompressionLevel.NoCompression); using var output = entry.Open(); output.Write(source.ReadPart(part)); }
        var bytes = stream.ToArray(); var offset = bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(marker)); if (offset < 0) throw new Exception("Stored marker missing"); bytes[offset] ^= 1;
        return OfdReader.Open(new MemoryStream(bytes, false), leaveOpen: false);
    }
    private static void OpaqueAndLate()
    {
        using var opaque = CorruptPayload(Declared(("SM3", Abc)), "NOT A SIGNATURE OR CERTIFICATE; TEST ONLY");
        Eq(true, ReferenceDigestComparer.CompareDeclaredSignatureReferences(opaque).AllListedDigestsMatch); Refuse(() => opaque.ReadPart("Doc_0/Signs/S0/NOT-A-SIGNATURE.txt"));
        using var late = CorruptPayload(Declared(("SM3", Abc), ("MD5", Abc)), "abc");
        try { ReferenceDigestComparer.CompareDeclaredSignatureReferences(late); } catch (NotSupportedException) { return; }
        throw new Exception("All algorithm preflight must complete before reading the corrupt first part");
    }
    private static void SignedBoundaries()
    {
        using var reader = Open(Declared(("SM3", Abc))); Eq("NOT_VERIFIED", ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader).CryptographicSignatureStatus);
        Refuse(() => new OfdEditor(reader)); Refuse(() => PdfExporter.Build(reader)); Refuse(() => PageRasterizer.Render(reader, 1, 30, 40));
    }
}
