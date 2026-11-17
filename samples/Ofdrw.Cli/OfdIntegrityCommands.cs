using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class OfdIntegrityCommands
{
    private const int MaxPackageBytes = 64 * 1024 * 1024;
    private const int MaxJsonBytes = 1024 * 1024;
    private const int MaxBinaryBytes = 16 * 1024 * 1024;

    internal static int Run(string[] args)
    {
        if (args[0] == "protect-ofd-integrity") return Protect(args);
        if (args[0] == "verify-ofd-integrity") return Verify(args);
        throw new ArgumentException("protect-ofd-integrity <input.ofd> <out.ofd> <spec.json> [--k=<kHex>] | verify-ofd-integrity <input.ofd> [--trust-anchor=...] [--intermediate=...] [--crl=...] [--time=...]");
    }

    private static int Protect(string[] args)
    {
        string? kHex = null;
        var positional = new List<string>();
        foreach (var a in args.Skip(1))
        {
            if (a.StartsWith("--k=", StringComparison.Ordinal)) kHex = a[4..];
            else positional.Add(a);
        }
        if (positional.Count != 3)
            throw new ArgumentException("protect-ofd-integrity <input.ofd> <out.ofd> <spec.json> [--k=<kHex>]");

        var specPath = Path.GetFullPath(positional[2]);
        var specDir = Path.GetDirectoryName(specPath) ?? Environment.CurrentDirectory;
        var specBytes = ReadBounded(specPath, "JSON spec", MaxJsonBytes);
        using var doc = JsonDocument.Parse(specBytes, new JsonDocumentOptions { MaxDepth = 32 });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Integrity protection spec JSON must be an object.");

        var privKey = ReadPrivateKeySpec(root, specDir);
        var certDer = ReadBytesSpec(root, specDir, "CertificatePath", "CertificateBase64")
            ?? throw new InvalidDataException("CertificatePath or CertificateBase64 is required.");
        byte[]? fixedK = kHex is not null
            ? ParseHexKey(kHex, "SM2 nonce k")
            : (GetString(root, "FixedKHex") is { } fk ? ParseHexKey(fk, "SM2 nonce FixedKHex") : null);

        var options = new OfdIntegrityProtectOptions(
            PrivateKey: privKey,
            CertificateDer: certDer,
            SignedValueLocation: GetString(root, "SignedValueLocation") ?? OfdIntegrityProtection.DefaultSignedValueLocation,
            ManifestId: GetString(root, "ManifestId"),
            CreatorName: GetString(root, "CreatorName") ?? "ofdrw-crypto",
            Version: GetString(root, "Version") ?? "2.5.0",
            CreationDate: GetString(root, "CreationDate"),
            EnableFileHashBase64: GetBool(root, "EnableFileHashBase64") ?? false,
            FixedK: fixedK);

        var inputBytes = ReadBounded(positional[0], "input OFD package", MaxPackageBytes);
        using var srcMs = new MemoryStream(inputBytes, writable: false);
        using var pkg = OfdPackage.Open(srcMs);
        var res = OfdIntegrityProtection.Protect(pkg, options);
        WriteNewFile(positional[1], res.PackageBytes);

        var report = new
        {
            Kind = "OfdIntegrityProtect",
            res.ManifestPart,
            res.SignedValuePart,
            res.ManifestId,
            res.DeclaredFileCount,
            res.ReplacedExistingManifest,
            res.ContainerKind,
            OutputFile = Path.GetFullPath(positional[1]),
            OutputBytes = res.PackageBytes.Length,
            OutputSha256 = Sha(res.PackageBytes),
            res.CertificateTrustStatus,
            Scope = "OFD integrity protection (GM/T 0099-2020 OFDEntries.xml + GB/T 35275 SM2-with-SM3 SignedData); certificate trust NOT_VERIFIED."
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static int Verify(string[] args)
    {
        var (positional, trust) = OfdCertCommands.ParseTrustFlags(args.Skip(1));
        if (positional.Count != 1)
            throw new ArgumentException("verify-ofd-integrity <input.ofd> [--trust-anchor=...] [--intermediate=...] [--crl=...] [--time=...]");
        var inputPath = positional[0];
        var inputBytes = ReadBounded(inputPath, "OFD package", MaxPackageBytes);
        using var ms = new MemoryStream(inputBytes, writable: false);
        using var pkg = OfdPackage.Open(ms);
        var rep = OfdIntegrityProtection.Verify(pkg, trust);

        var outObj = new
        {
            Kind = "OfdIntegrityVerify",
            InputFile = Path.GetFullPath(inputPath),
            InputBytes = inputBytes.Length,
            InputSha256 = Sha(inputBytes),
            rep.HasIntegrityManifest,
            rep.SignatureValid,
            rep.DigestMatches,
            rep.CompleteMatch,
            rep.AllValid,
            rep.ManifestPart,
            rep.SignedValuePart,
            rep.ManifestId,
            rep.PackageFileCount,
            rep.DeclaredFileCount,
            rep.UnexpectedFiles,
            rep.MissingFiles,
            rep.DuplicateIds,
            rep.DuplicateLocations,
            rep.SignerSubject,
            rep.Hit,
            rep.CertificateTrustStatus,
            rep.Scope
        };
        Console.WriteLine(JsonSerializer.Serialize(outObj, new JsonSerializerOptions { WriteIndented = true }));
        return rep.HasIntegrityManifest && rep.AllValid ? 0 : 1;
    }

    private static byte[] ReadBounded(string path, string label, int maxBytes)
    {
        var full = Path.GetFullPath(path);
        var info = new FileInfo(full);
        if (!info.Exists) throw new FileNotFoundException($"Missing {label} file: {full}", full);
        if (info.Length <= 0) throw new InvalidDataException($"Empty {label} file: {full}");
        if (info.Length > maxBytes) throw new InvalidDataException($"{label} exceeds maximum size of {maxBytes} bytes.");
        return File.ReadAllBytes(full);
    }

    private static void WriteNewFile(string path, byte[] data)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var fs = new FileStream(full, FileMode.CreateNew, FileAccess.Write);
        fs.Write(data);
    }

    private static string ResolveSpecPath(string specDir, string pathValue) =>
        Path.IsPathRooted(pathValue) ? pathValue : Path.GetFullPath(Path.Combine(specDir, pathValue));

    private static byte[]? ReadBytesSpec(JsonElement obj, string specDir, string pathProp, string base64Prop)
    {
        if (GetString(obj, pathProp) is { } p) return ReadBounded(ResolveSpecPath(specDir, p), pathProp, MaxBinaryBytes);
        if (GetString(obj, base64Prop) is { } b64) return Convert.FromBase64String(b64);
        return null;
    }

    private static byte[] ReadPrivateKeySpec(JsonElement obj, string specDir)
    {
        if (GetString(obj, "PrivateKeyHex") is { } hex) return ParseHexKey(hex, "PrivateKeyHex");
        if (GetString(obj, "PrivateKeyPath") is { } p)
        {
            var raw = ReadBounded(ResolveSpecPath(specDir, p), "PrivateKeyPath", 4096);
            if (raw.Length == 32) return raw;
            return ParseHexKey(System.Text.Encoding.UTF8.GetString(raw).Trim(), "PrivateKeyPath");
        }
        throw new InvalidDataException("PrivateKeyHex or PrivateKeyPath is required.");
    }

    private static byte[] ParseHexKey(string hex, string label)
    {
        var clean = hex.Trim();
        if (clean.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) clean = clean[2..];
        var bytes = Convert.FromHexString(clean);
        if (bytes.Length != 32) throw new InvalidDataException($"{label} must decode to exactly 32 bytes.");
        return bytes;
    }

    private static bool TryGetProp(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.TryGetProperty(name, out value)) return true;
        foreach (var p in obj.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = p.Value;
                return true;
            }
        value = default;
        return false;
    }

    private static string? GetString(JsonElement obj, string name) =>
        TryGetProp(obj, name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static bool? GetBool(JsonElement obj, string name) =>
        TryGetProp(obj, name, out var el) && el.ValueKind is JsonValueKind.True or JsonValueKind.False ? el.GetBoolean() : null;

    private static string Sha(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
}
