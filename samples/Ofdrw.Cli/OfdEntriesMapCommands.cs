using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class OfdEntriesMapCommands
{
    const string Standard = "GM/T 0099-2020 附录 C 图 C.3 (entriesmap.dat 明密文映射表文件)";
    const string Scope = "Bounded OFD entriesmap.dat plaintext/ciphertext mapping-table structure (GM/T 0099-2020 附录 C 图 C.3): EncryptEntries/EncryptEntry read+write; NOT crypto, NOT the OFD encryption container orchestration (OFDEncryptor/OFDDecryptor), NOT package integration, content encryption/decryption or integrity protection. ID/Path/EPath/DecryptSeedLoc are opaque ST_Loc container references; ID matches the Encryptions.xml EncryptInfo ID (increment 300) and DecryptSeedLoc points at decryptseed.dat (increment 299). Synthetic metadata only; no real keys, certificates or documents are read.";

    static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    internal static int Run(string[] args)
    {
        if (args[0] == "inspect-entries-map") return Inspect(args);
        if (args[0] == "build-entries-map") return Build(args);
        throw new ArgumentException("inspect-entries-map <input.xml> | build-entries-map <input.json> [out.xml]");
    }

    private static int Inspect(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("inspect-entries-map <input.xml>");
        using var input = File.OpenRead(args[1]);
        if (input.Length > 4 * 1024 * 1024) throw new InvalidDataException("OFD entriesmap input exceeds 4MiB.");
        var xml = new byte[input.Length];
        input.ReadExactly(xml);
        var record = OfdEntriesMap.Parse(xml);
        var canonical = OfdEntriesMap.ToXml(record);
        var report = new
        {
            Kind = "EntriesMap",
            Standard,
            record.Id,
            EntryCount = record.Entries.Count,
            Entries = record.Entries.Select(e => new { e.Path, e.EPath, e.DecryptSeedLoc }),
            InputBytes = xml.Length,
            InputSha256 = Sha(xml),
            CanonicalBytes = canonical.Length,
            CanonicalSha256 = Sha(canonical),
            RoundTripMatches = canonical.AsSpan().SequenceEqual(xml),
            CryptographicStatus = "STRUCTURE_ONLY",
            Scope
        };
        Emit(report);
        return 0;
    }

    private static int Build(string[] args)
    {
        if (args.Length is < 2 or > 3) throw new ArgumentException("build-entries-map <input.json> [out.xml]");
        var specText = File.ReadAllText(args[1]);
        if (specText.Length > 4 * 1024 * 1024) throw new InvalidDataException("OFD entriesmap spec exceeds 4MiB.");
        var spec = JsonSerializer.Deserialize<EntriesMapSpec>(specText, JsonOpts) ?? throw new InvalidDataException("OFD entriesmap spec must be a JSON object.");
        var record = ToRecord(spec);
        var canonical = OfdEntriesMap.ToXml(record);
        var roundTrip = OfdEntriesMap.ToXml(OfdEntriesMap.Parse(canonical)).AsSpan().SequenceEqual(canonical);
        string? outputFile = null;
        if (args.Length == 3)
        {
            using var output = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write);
            output.Write(canonical);
            outputFile = Path.GetFullPath(args[2]);
        }
        var report = new
        {
            Kind = "EntriesMapBuild",
            Standard,
            record.Id,
            EntryCount = record.Entries.Count,
            Xml = Encoding.UTF8.GetString(canonical),
            XmlBytes = canonical.Length,
            XmlSha256 = Sha(canonical),
            RoundTripMatches = roundTrip,
            OutputFile = outputFile,
            CryptographicStatus = "STRUCTURE_ONLY",
            Scope
        };
        Emit(report);
        return roundTrip ? 0 : 1;
    }

    private static EntriesMapRecord ToRecord(EntriesMapSpec spec)
    {
        if (spec.Id is null) throw new ArgumentException("OFD entriesmap requires id.");
        var entries = (spec.Entries ?? []).Select(e =>
        {
            if (e.Path is null) throw new ArgumentException("OFD entriesmap entry requires path.");
            if (e.EPath is null) throw new ArgumentException("OFD entriesmap entry requires ePath.");
            return new EntriesMapEntry(e.Path, e.EPath, e.DecryptSeedLoc);
        }).ToArray();
        return new EntriesMapRecord(spec.Id, entries);
    }

    private static void Emit(object report)
    {
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("OFD entriesmap summary exceeds 4MiB.");
        Console.WriteLine(json);
    }

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private sealed class EntriesMapSpec
    {
        public string? Id { get; set; }
        public List<EntrySpec>? Entries { get; set; }
    }

    private sealed class EntrySpec
    {
        public string? Path { get; set; }
        public string? EPath { get; set; }
        public string? DecryptSeedLoc { get; set; }
    }
}