using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class OfdDecryptSeedCommands
{
    const string Standard = "GM/T 0099-2020 附录 C.2 (decryptseed.dat 密钥描述文件)";
    const string Scope = "Bounded OFD decryptseed.dat key-description XML structure (GM/T 0099-2020 附录 C.2): DecyptSeed/UserInfo/ExtendParams/Parameter read+write and a carrier bridge to the increment-298 FEK primitive; NOT crypto, NOT the OFD encryption container (EncryptInfo/Encryptions/entriesmap.dat/OFDEncryptor/OFDDecryptor), NOT package integration, content decryption or integrity protection. Synthetic carriers only; no real keys or certificates are read.";

    static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    internal static int Run(string[] args)
    {
        if (args[0] == "inspect-decrypt-seed") return Inspect(args);
        if (args[0] == "build-decrypt-seed") return Build(args);
        throw new ArgumentException("inspect-decrypt-seed <input.dat> | build-decrypt-seed <input.json> [out.dat]");
    }

    private static int Inspect(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("inspect-decrypt-seed <input.dat>");
        using var input = File.OpenRead(args[1]);
        if (input.Length > 4 * 1024 * 1024) throw new InvalidDataException("OFD decryptseed input exceeds 4MiB.");
        var xml = new byte[input.Length];
        input.ReadExactly(xml);
        var record = OfdDecryptSeed.Parse(xml);
        var canonical = OfdDecryptSeed.ToXml(record);
        var report = new
        {
            Kind = "DecryptSeed",
            Standard,
            record.Id,
            record.EncryptCaseId,
            UserInfoCount = record.UserInfos.Count,
            UserInfos = record.UserInfos.Select(u => new
            {
                u.UserName,
                u.UserType,
                EncryptedWkBytes = u.EncryptedWk.Length,
                EncryptedWkSha256 = Sha(u.EncryptedWk),
                IvBytes = u.Iv?.Length,
                IvHex = u.Iv is null ? null : Hex(u.Iv),
                UserCertBytes = u.UserCert?.Length,
                UserCertSha256 = u.UserCert is null ? null : Sha(u.UserCert)
            }),
            ExtendParamCount = record.ExtendParams.Count,
            ExtendParams = record.ExtendParams.Select(p => new { p.Name, p.Value }),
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
        if (args.Length is < 2 or > 3) throw new ArgumentException("build-decrypt-seed <input.json> [out.dat]");
        var specText = File.ReadAllText(args[1]);
        if (specText.Length > 4 * 1024 * 1024) throw new InvalidDataException("OFD decryptseed spec exceeds 4MiB.");
        var spec = JsonSerializer.Deserialize<SeedSpec>(specText, JsonOpts) ?? throw new InvalidDataException("OFD decryptseed spec must be a JSON object.");
        var record = ToRecord(spec);
        var canonical = OfdDecryptSeed.ToXml(record);
        var roundTrip = OfdDecryptSeed.ToXml(OfdDecryptSeed.Parse(canonical)).AsSpan().SequenceEqual(canonical);
        string? outputFile = null;
        if (args.Length == 3)
        {
            using var output = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write);
            output.Write(canonical);
            outputFile = Path.GetFullPath(args[2]);
        }
        var report = new
        {
            Kind = "DecryptSeedBuild",
            Standard,
            record.Id,
            record.EncryptCaseId,
            UserInfoCount = record.UserInfos.Count,
            ExtendParamCount = record.ExtendParams.Count,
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

    private static DecryptSeedRecord ToRecord(SeedSpec spec)
    {
        if (spec.Id is null || spec.EncryptCaseId is null) throw new ArgumentException("OFD decryptseed spec requires id and encryptCaseId.");
        if (spec.UserInfos is null || spec.UserInfos.Count == 0) throw new ArgumentException("OFD decryptseed spec requires at least one userInfo.");
        var users = new List<DecryptSeedUserInfo>(spec.UserInfos.Count);
        foreach (var u in spec.UserInfos)
        {
            if (u.EncryptedWkHex is null) throw new ArgumentException("OFD decryptseed userInfo requires encryptedWkHex.");
            var wk = ParseHex(u.EncryptedWkHex, 2, 2 * 1024 * 1024, "OFD decryptseed EncryptedWK must be 1..1048576 bytes of hex.");
            var iv = u.IvHex is null ? null : ParseHex(u.IvHex, 32, 32, "OFD decryptseed IV must be 32 hex characters (16 bytes).");
            var cert = u.UserCertHex is null ? null : ParseHex(u.UserCertHex, 2, 2 * 1024 * 1024, "OFD decryptseed UserCert must be 1..1048576 bytes of hex.");
            users.Add(new DecryptSeedUserInfo(u.UserName, u.UserType, cert, wk, iv));
        }
        var parameters = (spec.ExtendParams ?? []).Select(p =>
        {
            if (p.Name is null) throw new ArgumentException("OFD decryptseed extendParam requires name.");
            return new DecryptSeedParameter(p.Name, p.Value);
        }).ToArray();
        return new DecryptSeedRecord(spec.Id, spec.EncryptCaseId, users, parameters);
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
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("OFD decryptseed summary exceeds 4MiB.");
        Console.WriteLine(json);
    }

    private static string Hex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private sealed class SeedSpec
    {
        public string? Id { get; set; }
        public string? EncryptCaseId { get; set; }
        public List<UserSpec>? UserInfos { get; set; }
        public List<ParamSpec>? ExtendParams { get; set; }
    }

    private sealed class UserSpec
    {
        public string? UserName { get; set; }
        public string? UserType { get; set; }
        public string? IvHex { get; set; }
        public string? EncryptedWkHex { get; set; }
        public string? UserCertHex { get; set; }
    }

    private sealed class ParamSpec
    {
        public string? Name { get; set; }
        public string? Value { get; set; }
    }
}