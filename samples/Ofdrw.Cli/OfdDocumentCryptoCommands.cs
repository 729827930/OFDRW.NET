using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class OfdDocumentCryptoCommands
{
    const string Standard = "GM/T 0099-2020 附录 C (OFDEncryptor / OFDDecryptor 文档加解密容器)";
    const string Scope = "Bounded OFD document encryption/decryption container orchestration (GM/T 0099-2020 附录 C): composes SM4-CBC-PKCS#7 content protection, FEK wrap/unwrap (1.1.1 password / 1.1.2 certificate), decryptseed.dat, Encryptions.xml and entriesmap.dat. Performs real content encryption/decryption and FEK unwrapping; does NOT perform X.509 certificate-chain/trust/CRL/OCSP validation, PEM/PKCS#12 file loading or integrity signature verification. CertificateTrustStatus is NOT_VERIFIED; callers supply synthetic keys/passwords only.";

    static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    internal static int Run(string[] args)
    {
        if (args[0] == "inspect-encrypted-ofd") return Inspect(args);
        if (args[0] == "encrypt-ofd") return Encrypt(args);
        if (args[0] == "decrypt-ofd") return Decrypt(args);
        throw new ArgumentException("inspect-encrypted-ofd <input.ofd> | encrypt-ofd <input.ofd> <out.ofd> <spec.json> | decrypt-ofd <input.ofd> <out.ofd> <spec.json>");
    }

    private static int Inspect(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("inspect-encrypted-ofd <input.ofd>");
        var inputBytes = ReadFileBounded(args[1], 100 * 1024 * 1024, "OFD package");
        using var package = OfdPackage.Open(args[1]);
        var inspection = OfdDocumentCrypto.Inspect(package);
        var report = new
        {
            Kind = "OfdEncryptedPackage",
            Standard,
            InputBytes = inputBytes.Length,
            InputSha256 = Sha(inputBytes),
            inspection.MaxId,
            inspection.LayerCount,
            inspection.MaxChainDepth,
            Layers = inspection.Layers.Select(layer => new
            {
                layer.Id,
                layer.Relative,
                layer.ChainDepth,
                Provider = new
                {
                    layer.Provider.Name,
                    layer.Provider.Company,
                    layer.Provider.Version,
                    layer.Provider.ProtocolVer,
                    ExtendDataHex = layer.Provider.ExtendData is null ? null : Hex(layer.Provider.ExtendData)
                },
                layer.EncryptScope,
                layer.EncryptDate,
                layer.DecryptSeedLoc,
                layer.EntriesMapLoc,
                layer.EncryptCaseId,
                layer.UserNames,
                layer.UserTypes,
                layer.EntryCount,
                layer.TotalCiphertextBytes
            }),
            inspection.CryptographicStatus,
            CertificateTrustStatus = "NOT_VERIFIED",
            Scope
        };
        Emit(report);
        return 0;
    }

    private static int Encrypt(string[] args)
    {
        if (args.Length != 4) throw new ArgumentException("encrypt-ofd <input.ofd> <out.ofd> <spec.json>");
        if (File.Exists(args[2])) throw new IOException($"Output file already exists: {Path.GetFullPath(args[2])}");
        var inputBytes = ReadFileBounded(args[1], 100 * 1024 * 1024, "input OFD");
        var specText = ReadTextBounded(args[3], 4 * 1024 * 1024, "encrypt spec");
        var spec = JsonSerializer.Deserialize<EncryptSpec>(specText, JsonOpts) ?? throw new InvalidDataException("encrypt-ofd spec must be a JSON object.");
        var options = BuildEncryptOptions(spec);

        using var package = OfdPackage.Open(args[1]);
        var result = OfdDocumentCrypto.Encrypt(package, options);

        using (var output = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write))
            output.Write(result.PackageBytes);

        var report = new
        {
            Kind = "OfdEncrypt",
            Standard,
            InputBytes = inputBytes.Length,
            InputSha256 = Sha(inputBytes),
            OutputBytes = result.PackageBytes.Length,
            OutputSha256 = Sha(result.PackageBytes),
            OutputFile = Path.GetFullPath(args[2]),
            result.EncryptInfoId,
            result.Relative,
            result.EncryptCaseId,
            result.EncryptScope,
            result.DecryptSeedLoc,
            result.EntriesMapLoc,
            result.EncryptedEntryCount,
            result.PreservedPartCount,
            result.CryptographicStatus,
            CertificateTrustStatus = "NOT_VERIFIED",
            Scope
        };
        Emit(report);
        return 0;
    }

    private static int Decrypt(string[] args)
    {
        if (args.Length != 4) throw new ArgumentException("decrypt-ofd <input.ofd> <out.ofd> <spec.json>");
        if (File.Exists(args[2])) throw new IOException($"Output file already exists: {Path.GetFullPath(args[2])}");
        var inputBytes = ReadFileBounded(args[1], 100 * 1024 * 1024, "encrypted OFD");
        var specText = ReadTextBounded(args[3], 4 * 1024 * 1024, "decrypt spec");
        var spec = JsonSerializer.Deserialize<DecryptSpec>(specText, JsonOpts) ?? throw new InvalidDataException("decrypt-ofd spec must be a JSON object.");
        var credentials = BuildCredentials(spec);

        using var package = OfdPackage.Open(args[1]);
        var result = OfdDocumentCrypto.Decrypt(package, credentials);

        using (var output = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write))
            output.Write(result.PackageBytes);

        var report = new
        {
            Kind = "OfdDecrypt",
            Standard,
            InputBytes = inputBytes.Length,
            InputSha256 = Sha(inputBytes),
            OutputBytes = result.PackageBytes.Length,
            OutputSha256 = Sha(result.PackageBytes),
            OutputFile = Path.GetFullPath(args[2]),
            result.DecryptedLayerCount,
            result.DecryptedEntryCount,
            result.RestoredParts,
            result.CertificateTrustStatus,
            Scope
        };
        Emit(report);
        return 0;
    }

    private static OfdEncryptOptions BuildEncryptOptions(EncryptSpec spec)
    {
        if (spec.Users is null || spec.Users.Count == 0)
            throw new ArgumentException("encrypt-ofd spec requires at least one user in 'users'.");
        var mode = spec.Mode?.Trim();
        if (mode is not ("password" or "cert"))
            throw new ArgumentException("encrypt-ofd spec 'mode' must be 'password' or 'cert'.");

        var recipients = new List<OfdEncryptionRecipient>(spec.Users.Count);
        foreach (var u in spec.Users)
        {
            if (u is null) throw new ArgumentException("encrypt-ofd user entry must not be null.");
            if (string.IsNullOrEmpty(u.UserName)) throw new ArgumentException("encrypt-ofd user requires 'userName'.");
            if (mode == "password")
            {
                if (string.IsNullOrEmpty(u.Password)) throw new ArgumentException("encrypt-ofd password user requires 'password'.");
                recipients.Add(new OfdPasswordRecipient(u.Password, u.UserName, u.UserType));
            }
            else
            {
                if (string.IsNullOrEmpty(u.PublicKeyHex)) throw new ArgumentException("encrypt-ofd cert user requires 'publicKeyHex'.");
                if (string.IsNullOrEmpty(u.UserCertHex)) throw new ArgumentException("encrypt-ofd cert user requires 'userCertHex'.");
                var pub = ParseHexExact(u.PublicKeyHex, 65, "publicKeyHex");
                var cert = ParseHexBounded(u.UserCertHex, 1, 1024 * 1024, "userCertHex");
                byte[]? k = u.FixedKHex is null ? null : ParseHexExact(u.FixedKHex, 32, "fixedKHex");
                recipients.Add(new OfdCertRecipient(pub, cert, u.UserName, u.UserType, k));
            }
        }

        EncryptionsProvider? provider = null;
        if (spec.Provider != null)
        {
            if (string.IsNullOrEmpty(spec.Provider.Name)) throw new ArgumentException("encrypt-ofd provider requires 'name'.");
            var extend = spec.Provider.ExtendDataHex is null ? null : ParseHexBounded(spec.Provider.ExtendDataHex, 1, 1024 * 1024, "provider.extendDataHex");
            provider = new EncryptionsProvider(spec.Provider.Name, spec.Provider.Company, spec.Provider.Version, spec.Provider.ProtocolVer, extend);
        }

        IReadOnlyList<EncryptionsParameter>? parameters = null;
        if (spec.Parameters != null)
        {
            parameters = spec.Parameters.Select(p =>
            {
                if (p is null || string.IsNullOrEmpty(p.Name)) throw new ArgumentException("encrypt-ofd parameter requires 'name'.");
                return new EncryptionsParameter(p.Name, p.Type, p.Value);
            }).ToArray();
        }

        IReadOnlyList<DecryptSeedParameter>? extendParams = null;
        if (spec.ExtendParams != null)
        {
            extendParams = spec.ExtendParams.Select(p =>
            {
                if (p is null || string.IsNullOrEmpty(p.Name)) throw new ArgumentException("encrypt-ofd extendParam requires 'name'.");
                return new DecryptSeedParameter(p.Name, p.Value);
            }).ToArray();
        }

        var fek = spec.FekHex is null ? null : ParseHexExact(spec.FekHex, OfdFekProtection.FekSize, "fekHex");
        var iv = spec.IvHex is null ? null : ParseHexExact(spec.IvHex, OfdFekProtection.IvSize, "ivHex");
        Func<string, bool>? filter = null;
        if (spec.IncludeParts != null)
        {
            var set = new HashSet<string>(spec.IncludeParts.Select(p => PackagePath.Resolve("", p)), StringComparer.Ordinal);
            filter = set.Contains;
        }

        return new OfdEncryptOptions(
            recipients,
            EncryptScope: spec.EncryptScope ?? "All",
            Provider: provider,
            Parameters: parameters,
            ExtendParams: extendParams,
            EncryptDate: spec.EncryptDate,
            CiphertextSuffix: spec.CiphertextSuffix ?? ".enc",
            DecryptSeedLoc: spec.DecryptSeedLoc,
            EntriesMapLoc: spec.EntriesMapLoc,
            FixedFek: fek,
            FixedIv: iv,
            PartFilter: filter);
    }

    private static OfdDecryptionCredential[] BuildCredentials(DecryptSpec spec)
    {
        var list = spec.Credentials;
        if (list is null || list.Count == 0)
        {
            if (spec.Mode is null) throw new ArgumentException("decrypt-ofd spec requires 'credentials' or 'mode'.");
            list = new List<CredentialSpec?> { new() { Mode = spec.Mode, Password = spec.Password, PrivateKeyHex = spec.PrivateKeyHex, UserName = spec.UserName, EncryptInfoId = spec.EncryptInfoId } };
        }
        var result = new OfdDecryptionCredential[list.Count];
        for (var i = 0; i < list.Count; i++)
        {
            var c = list[i] ?? throw new ArgumentException("decrypt-ofd credential must not be null.");
            var mode = c.Mode?.Trim();
            if (mode == "password")
            {
                if (string.IsNullOrEmpty(c.Password)) throw new ArgumentException("decrypt-ofd password credential requires 'password'.");
                result[i] = new OfdPasswordCredential(c.Password, c.UserName, c.EncryptInfoId);
            }
            else if (mode == "cert")
            {
                if (string.IsNullOrEmpty(c.PrivateKeyHex)) throw new ArgumentException("decrypt-ofd cert credential requires 'privateKeyHex'.");
                var key = ParseHexExact(c.PrivateKeyHex, 32, "privateKeyHex");
                result[i] = new OfdPrivateKeyCredential(key, c.UserName, c.EncryptInfoId);
            }
            else
            {
                throw new ArgumentException("decrypt-ofd credential 'mode' must be 'password' or 'cert'.");
            }
        }
        return result;
    }

    private static byte[] ReadFileBounded(string path, long maxBytes, string label)
    {
        using var input = File.OpenRead(path);
        if (input.Length > maxBytes) throw new InvalidDataException($"OFD {label} exceeds {maxBytes} bytes.");
        var data = new byte[input.Length];
        input.ReadExactly(data);
        return data;
    }

    private static string ReadTextBounded(string path, int maxChars, string label)
    {
        var bytes = ReadFileBounded(path, maxChars * 4L, label);
        var text = new UTF8Encoding(false, true).GetString(bytes);
        if (text.Length > maxChars) throw new InvalidDataException($"OFD {label} exceeds {maxChars} chars.");
        return text;
    }

    private static byte[] ParseHexExact(string hex, int expectedBytes, string field)
    {
        if (hex.Length != expectedBytes * 2) throw new InvalidDataException($"OFD {field} must be exactly {expectedBytes * 2} hex characters.");
        try { return Convert.FromHexString(hex); }
        catch (FormatException ex) { throw new InvalidDataException($"OFD {field} contains invalid hex.", ex); }
    }

    private static byte[] ParseHexBounded(string hex, int minBytes, int maxBytes, string field)
    {
        if (hex.Length < minBytes * 2 || hex.Length > maxBytes * 2 || hex.Length % 2 != 0)
            throw new InvalidDataException($"OFD {field} hex length outside {minBytes * 2}..{maxBytes * 2}.");
        try { return Convert.FromHexString(hex); }
        catch (FormatException ex) { throw new InvalidDataException($"OFD {field} contains invalid hex.", ex); }
    }

    private static void Emit(object report)
    {
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("OFD document crypto report exceeds 4MiB.");
        Console.WriteLine(json);
    }

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    private static string Hex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();

    private sealed class EncryptSpec
    {
        public string? Mode { get; set; }
        public string? EncryptScope { get; set; }
        public string? EncryptDate { get; set; }
        public string? CiphertextSuffix { get; set; }
        public string? DecryptSeedLoc { get; set; }
        public string? EntriesMapLoc { get; set; }
        public string? FekHex { get; set; }
        public string? IvHex { get; set; }
        public ProviderSpec? Provider { get; set; }
        public List<ParamSpec>? Parameters { get; set; }
        public List<ExtendParamSpec>? ExtendParams { get; set; }
        public List<string>? IncludeParts { get; set; }
        public List<UserSpec?>? Users { get; set; }
    }

    private sealed class UserSpec
    {
        public string? UserName { get; set; }
        public string? UserType { get; set; }
        public string? Password { get; set; }
        public string? PublicKeyHex { get; set; }
        public string? UserCertHex { get; set; }
        public string? FixedKHex { get; set; }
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

    private sealed class ExtendParamSpec
    {
        public string? Name { get; set; }
        public string? Value { get; set; }
    }

    private sealed class DecryptSpec
    {
        public string? Mode { get; set; }
        public string? Password { get; set; }
        public string? PrivateKeyHex { get; set; }
        public string? UserName { get; set; }
        public string? EncryptInfoId { get; set; }
        public List<CredentialSpec?>? Credentials { get; set; }
    }

    private sealed class CredentialSpec
    {
        public string? Mode { get; set; }
        public string? Password { get; set; }
        public string? PrivateKeyHex { get; set; }
        public string? UserName { get; set; }
        public string? EncryptInfoId { get; set; }
    }
}
