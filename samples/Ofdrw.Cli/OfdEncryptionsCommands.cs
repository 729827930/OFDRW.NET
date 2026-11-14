using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class OfdEncryptionsCommands
{
    const string Standard = "GM/T 0099-2020 附录 C.3 (Encryptions.xml 解密入口文件)";
    const string Scope = "Bounded OFD Encryptions.xml decryption-entry descriptor structure (GM/T 0099-2020 附录 C.3): Encryptions/EncryptInfo/Provider/Parameters/Parameter read+write; NOT crypto, NOT the OFD encryption container orchestration (OFDEncryptor/OFDDecryptor), NOT entriesmap.dat content, NOT package integration, content encryption/decryption or integrity protection. DecryptSeedLoc/EntriesMapLoc/ID are opaque references to decryptseed.dat (increment 299) / entriesmap.dat (increment 301). Synthetic metadata only; no real keys, certificates or documents are read.";

    static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    internal static int Run(string[] args)
    {
        if (args[0] == "inspect-encryptions") return Inspect(args);
        if (args[0] == "build-encryptions") return Build(args);
        throw new ArgumentException("inspect-encryptions <input.xml> | build-encryptions <input.json> [out.xml]");
    }

    private static int Inspect(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("inspect-encryptions <input.xml>");
        using var input = File.OpenRead(args[1]);
        if (input.Length > 4 * 1024 * 1024) throw new InvalidDataException("OFD encryptions input exceeds 4MiB.");
        var xml = new byte[input.Length];
        input.ReadExactly(xml);
        var record = OfdEncryptions.Parse(xml);
        var canonical = OfdEncryptions.ToXml(record);
        var report = new
        {
            Kind = "Encryptions",
            Standard,
            EncryptInfoCount = record.EncryptInfos.Count,
            MaxId = OfdEncryptions.MaxId(record),
            EncryptInfos = record.EncryptInfos.Select(i => new
            {
                i.Id,
                i.Relative,
                Provider = new
                {
                    i.Provider.Name,
                    i.Provider.Company,
                    i.Provider.Version,
                    i.Provider.ProtocolVer,
                    ExtendDataBytes = i.Provider.ExtendData?.Length,
                    ExtendDataSha256 = i.Provider.ExtendData is null ? null : Sha(i.Provider.ExtendData)
                },
                i.EncryptScope,
                ParameterCount = i.Parameters?.Count,
                Parameters = i.Parameters?.Select(p => new { p.Name, p.Type, p.Value }),
                i.EncryptDate,
                i.DecryptSeedLoc,
                i.EntriesMapLoc
            }),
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
        if (args.Length is < 2 or > 3) throw new ArgumentException("build-encryptions <input.json> [out.xml]");
        var specText = File.ReadAllText(args[1]);
        if (specText.Length > 4 * 1024 * 1024) throw new InvalidDataException("OFD encryptions spec exceeds 4MiB.");
        var spec = JsonSerializer.Deserialize<EncryptionsSpec>(specText, JsonOpts) ?? throw new InvalidDataException("OFD encryptions spec must be a JSON object.");
        var record = ToRecord(spec);
        var canonical = OfdEncryptions.ToXml(record);
        var roundTrip = OfdEncryptions.ToXml(OfdEncryptions.Parse(canonical)).AsSpan().SequenceEqual(canonical);
        string? outputFile = null;
        if (args.Length == 3)
        {
            using var output = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write);
            output.Write(canonical);
            outputFile = Path.GetFullPath(args[2]);
        }
        var report = new
        {
            Kind = "EncryptionsBuild",
            Standard,
            EncryptInfoCount = record.EncryptInfos.Count,
            MaxId = OfdEncryptions.MaxId(record),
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

    private static EncryptionsRecord ToRecord(EncryptionsSpec spec)
    {
        var infos = (spec.EncryptInfos ?? []).Select(i =>
        {
            if (i.Id is null) throw new ArgumentException("OFD encryptions encryptInfo requires id.");
            if (i.Provider?.Name is null) throw new ArgumentException("OFD encryptions encryptInfo requires provider.name.");
            if (i.EncryptScope is null) throw new ArgumentException("OFD encryptions encryptInfo requires encryptScope.");
            if (i.DecryptSeedLoc is null) throw new ArgumentException("OFD encryptions encryptInfo requires decryptSeedLoc.");
            if (i.EntriesMapLoc is null) throw new ArgumentException("OFD encryptions encryptInfo requires entriesMapLoc.");
            var extendData = i.Provider.ExtendDataHex is null ? null : ParseHex(i.Provider.ExtendDataHex, 2, 2 * 1024 * 1024, "OFD encryptions ExtendData must be 1..1048576 bytes of hex.");
            var provider = new EncryptionsProvider(i.Provider.Name, i.Provider.Company, i.Provider.Version, i.Provider.ProtocolVer, extendData);
            IReadOnlyList<EncryptionsParameter>? parameters = i.Parameters is null ? null : i.Parameters.Select(p =>
            {
                if (p.Name is null) throw new ArgumentException("OFD encryptions parameter requires name.");
                return new EncryptionsParameter(p.Name, p.Type, p.Value);
            }).ToArray();
            return new EncryptionsInfo(i.Id, i.Relative, provider, i.EncryptScope, parameters, i.EncryptDate, i.DecryptSeedLoc, i.EntriesMapLoc);
        }).ToArray();
        return new EncryptionsRecord(infos);
    }

    private static byte[] ParseHex(string hex, int minChars, int maxChars, string message)
    {
        if (hex.Length < minChars || hex.Length > maxChars || hex.Length % 2 != 0) throw new ArgumentException(message);
        try { return Convert.FromHexString(hex); }
        catch (FormatException e) { throw new InvalidDataException(message, e); }
    }

    private static void Emit(object report)
    {
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("OFD encryptions summary exceeds 4MiB.");
        Console.WriteLine(json);
    }

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private sealed class EncryptionsSpec
    {
        public List<InfoSpec>? EncryptInfos { get; set; }
    }

    private sealed class InfoSpec
    {
        public string? Id { get; set; }
        public string? Relative { get; set; }
        public ProviderSpec? Provider { get; set; }
        public string? EncryptScope { get; set; }
        public List<ParamSpec>? Parameters { get; set; }
        public string? EncryptDate { get; set; }
        public string? DecryptSeedLoc { get; set; }
        public string? EntriesMapLoc { get; set; }
    }

    private sealed class ProviderSpec
    {
        public string? Name { get; set; }
        public string? Company { get; set; }
        public string? Version { get; set; }
        public string? ProtocolVer { get; set; }
        public string? ExtendDataHex { get; set; }
    }

    private sealed class ParamSpec
    {
        public string? Name { get; set; }
        public string? Type { get; set; }
        public string? Value { get; set; }
    }
}