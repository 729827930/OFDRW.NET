using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class OfdCertCommands
{
    private const int MaxFileBytes = 4 * 1024 * 1024;

    internal static int Run(string[] args)
    {
        if (args[0] == "inspect-pem" && args.Length == 2) return InspectPem(args[1]);
        if (args[0] == "create-sm2-cert") return CreateCert(args);
        if (args[0] == "create-sm2-crl") return CreateCrl(args);
        if (args[0] == "verify-cert-chain") return VerifyChainCli(args);
        if (args[0] == "export-sm2-p12") return ExportSm2P12(args);
        if (args[0] == "inspect-sm2-p12") return InspectSm2P12(args);
        throw new ArgumentException("inspect-pem <file.pem> | create-sm2-cert <spec.json> <out> [--pem] [--k=<kHex>] | create-sm2-crl <spec.json> <out> [--pem] [--k=<kHex>] | verify-cert-chain <leaf> <trustAnchor> [--intermediate=<path>] [--crl=<path>] [--time=<iso8601>] | export-sm2-p12 <key> <cert> <password> <out.p12> [--name=<alias>] [--chain=<path>] | inspect-sm2-p12 <in.p12> <password> [--out-key=<pem>] [--out-cert=<pem>]");
    }

    internal static (List<string> Positional, OfdTrustVerificationOptions? Trust) ParseTrustFlags(IEnumerable<string> args)
    {
        var positional = new List<string>();
        var anchors = new List<byte[]>();
        var intermediates = new List<byte[]>();
        var crls = new List<byte[]>();
        DateTimeOffset? evalTime = null;

        foreach (var a in args)
        {
            if (a.StartsWith("--trust-anchor=", StringComparison.Ordinal))
                anchors.AddRange(ReadCertOrCrlFile(a[15..], isCrl: false));
            else if (a.StartsWith("--intermediate=", StringComparison.Ordinal))
                intermediates.AddRange(ReadCertOrCrlFile(a[15..], isCrl: false));
            else if (a.StartsWith("--crl=", StringComparison.Ordinal))
                crls.AddRange(ReadCertOrCrlFile(a[6..], isCrl: true));
            else if (a.StartsWith("--time=", StringComparison.Ordinal))
                evalTime = DateTimeOffset.Parse(a[7..], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
            else
                positional.Add(a);
        }

        OfdTrustVerificationOptions? trust = anchors.Count > 0
            ? new OfdTrustVerificationOptions(anchors, intermediates, crls, evalTime)
            : null;
        return (positional, trust);
    }

    internal static IReadOnlyList<byte[]> ReadCertOrCrlFile(string path, bool isCrl)
    {
        var raw = ReadBounded(path, isCrl ? "CRL" : "certificate", MaxFileBytes);
        var text = Encoding.UTF8.GetString(raw);
        if (text.Contains("-----BEGIN ", StringComparison.Ordinal))
            return isCrl ? PemLoader.LoadCrlsFromPem(text) : PemLoader.LoadCertificatesFromPem(text);
        if (isCrl) _ = OfdCertificateTrust.ParseCrl(raw);
        else _ = X509Structure.ParseCertificate(raw);
        return [raw];
    }

    private static int InspectPem(string path)
    {
        var raw = ReadBounded(path, "PEM file", MaxFileBytes);
        var text = Encoding.UTF8.GetString(raw);

        var certSubjects = new List<string>();
        try
        {
            foreach (var c in PemLoader.LoadCertificatesFromPem(text))
                certSubjects.Add(OfdCertificateTrust.FormatDn(X509Structure.ParseCertificate(c).Tbs.Subject));
        }
        catch (InvalidDataException) { }

        var crlIssuers = new List<string>();
        try
        {
            foreach (var c in PemLoader.LoadCrlsFromPem(text))
                crlIssuers.Add(OfdCertificateTrust.FormatDn(OfdCertificateTrust.ParseCrl(c).Issuer));
        }
        catch (InvalidDataException) { }

        string? privFormat = null;
        bool? hasPub = null;
        try
        {
            var pk = PemLoader.LoadPrivateKeyFromPem(text);
            privFormat = pk.Format;
            hasPub = pk.PublicKey != null;
        }
        catch (InvalidDataException) { }

        string? pubKeyHex = null;
        try
        {
            pubKeyHex = Convert.ToHexStringLower(PemLoader.LoadPublicKeyFromPem(text));
        }
        catch (InvalidDataException) { }

        if (certSubjects.Count == 0 && crlIssuers.Count == 0 && privFormat is null && pubKeyHex is null)
            throw new InvalidDataException("PEM file contains no recognized certificate, CRL, public key, or private key block.");

        var report = new
        {
            Kind = "PemInspect",
            InputFile = Path.GetFullPath(path),
            CertificateCount = certSubjects.Count,
            CertificateSubjects = certSubjects,
            CrlCount = crlIssuers.Count,
            CrlIssuers = crlIssuers,
            PrivateKeyFormat = privFormat,
            PrivateKeyHasEmbeddedPublicKey = hasPub,
            PublicKeyHex = pubKeyHex
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static int CreateCert(string[] args)
    {
        var asPem = false;
        string? kHex = null;
        var pos = new List<string>();
        foreach (var a in args.Skip(1))
        {
            if (a == "--pem") asPem = true;
            else if (a.StartsWith("--k=", StringComparison.Ordinal)) kHex = a[4..];
            else pos.Add(a);
        }
        if (pos.Count != 2) throw new ArgumentException("create-sm2-cert <spec.json> <out> [--pem] [--k=<kHex>]");

        var specPath = Path.GetFullPath(pos[0]);
        var specDir = Path.GetDirectoryName(specPath) ?? Environment.CurrentDirectory;
        using var doc = JsonDocument.Parse(ReadBounded(specPath, "JSON spec", MaxFileBytes), new JsonDocumentOptions { MaxDepth = 32 });
        var root = doc.RootElement;

        var issuerKey = ReadPrivateKeySpec(root, specDir, "IssuerPrivateKeyHex", "IssuerPrivateKeyPemPath");
        var subjectPub = ReadPublicKeySpec(root, specDir);
        var issuerCert = ReadOptionalCertSpec(root, specDir, "IssuerCertPath");

        var serialHex = GetString(root, "SerialHex") ?? "01";
        var serial = Convert.FromHexString(serialHex.Trim());
        var notBefore = DateTimeOffset.Parse(GetString(root, "NotBefore") ?? "2026-01-01T00:00:00Z", CultureInfo.InvariantCulture);
        var notAfter = DateTimeOffset.Parse(GetString(root, "NotAfter") ?? "2036-01-01T00:00:00Z", CultureInfo.InvariantCulture);
        var isCa = GetBool(root, "IsCa") ?? false;
        int? pathLen = TryGetProp(root, "PathLenConstraint", out var plEl) && plEl.ValueKind == JsonValueKind.Number ? plEl.GetInt32() : null;
        int? keyUsage = TryGetProp(root, "KeyUsageBits", out var kuEl) && kuEl.ValueKind == JsonValueKind.Number ? kuEl.GetInt32() : null;

        byte[]? fixedK = kHex is not null
            ? ParseKey32(kHex, "SM2 nonce k")
            : (GetString(root, "FixedKHex") is { } fk ? ParseKey32(fk, "FixedKHex") : null);

        var certDer = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec(
                RequireString(root, "SubjectCommonName"),
                subjectPub,
                serial,
                notBefore,
                notAfter,
                isCa,
                pathLen,
                keyUsage),
            issuerKey,
            issuerCert,
            fixedK);

        var outBytes = asPem ? Encoding.UTF8.GetBytes(PemLoader.ExportCertificatePem(certDer)) : certDer;
        WriteNewFile(pos[1], outBytes);

        var parsed = X509Structure.ParseCertificate(certDer);
        var report = new
        {
            Kind = "Sm2CertCreate",
            Subject = OfdCertificateTrust.FormatDn(parsed.Tbs.Subject),
            Issuer = OfdCertificateTrust.FormatDn(parsed.Tbs.Issuer),
            IsCa = isCa,
            Format = asPem ? "PEM" : "DER",
            OutputFile = Path.GetFullPath(pos[1]),
            OutputBytes = outBytes.Length,
            DerSha256 = Convert.ToHexStringLower(SHA256.HashData(certDer))
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static int CreateCrl(string[] args)
    {
        var asPem = false;
        string? kHex = null;
        var pos = new List<string>();
        foreach (var a in args.Skip(1))
        {
            if (a == "--pem") asPem = true;
            else if (a.StartsWith("--k=", StringComparison.Ordinal)) kHex = a[4..];
            else pos.Add(a);
        }
        if (pos.Count != 2) throw new ArgumentException("create-sm2-crl <spec.json> <out> [--pem] [--k=<kHex>]");

        var specPath = Path.GetFullPath(pos[0]);
        var specDir = Path.GetDirectoryName(specPath) ?? Environment.CurrentDirectory;
        using var doc = JsonDocument.Parse(ReadBounded(specPath, "JSON spec", MaxFileBytes), new JsonDocumentOptions { MaxDepth = 32 });
        var root = doc.RootElement;

        var issuerCert = ReadOptionalCertSpec(root, specDir, "IssuerCertPath")
            ?? throw new InvalidDataException("IssuerCertPath is required.");
        var issuerKey = ReadPrivateKeySpec(root, specDir, "IssuerPrivateKeyHex", "IssuerPrivateKeyPemPath");
        var thisUpdate = DateTimeOffset.Parse(GetString(root, "ThisUpdate") ?? "2026-11-17T00:00:00Z", CultureInfo.InvariantCulture);
        DateTimeOffset? nextUpdate = GetString(root, "NextUpdate") is { } nu ? DateTimeOffset.Parse(nu, CultureInfo.InvariantCulture) : null;

        var revoked = new List<OfdRevokedEntrySpec>();
        if (TryGetProp(root, "Revoked", out var revEl) && revEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in revEl.EnumerateArray())
            {
                var serial = Convert.FromHexString(RequireString(item, "SerialHex").Trim());
                var revDate = DateTimeOffset.Parse(RequireString(item, "RevocationDate"), CultureInfo.InvariantCulture);
                revoked.Add(new OfdRevokedEntrySpec(serial, revDate));
            }
        }

        byte[]? fixedK = kHex is not null
            ? ParseKey32(kHex, "SM2 nonce k")
            : (GetString(root, "FixedKHex") is { } fk ? ParseKey32(fk, "FixedKHex") : null);

        var crlDer = OfdCertificateTrust.CreateSignedCrl(issuerCert, revoked, issuerKey, thisUpdate, nextUpdate, fixedK);
        var outBytes = asPem ? Encoding.UTF8.GetBytes(PemLoader.ExportCrlPem(crlDer)) : crlDer;
        WriteNewFile(pos[1], outBytes);

        var parsed = OfdCertificateTrust.ParseCrl(crlDer);
        var report = new
        {
            Kind = "Sm2CrlCreate",
            Issuer = OfdCertificateTrust.FormatDn(parsed.Issuer),
            RevokedCount = parsed.RevokedCertificates.Count,
            Format = asPem ? "PEM" : "DER",
            OutputFile = Path.GetFullPath(pos[1]),
            OutputBytes = outBytes.Length,
            DerSha256 = Convert.ToHexStringLower(SHA256.HashData(crlDer))
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static int VerifyChainCli(string[] args)
    {
        var (positional, _) = ParseTrustFlags(args.Skip(1));
        // Also extract --intermediate / --crl / --time cleanly with 2 positionals: leaf, trustAnchor
        var intermediates = new List<byte[]>();
        var crls = new List<byte[]>();
        DateTimeOffset? evalTime = null;
        var pos = new List<string>();
        foreach (var a in args.Skip(1))
        {
            if (a.StartsWith("--intermediate=", StringComparison.Ordinal))
                intermediates.AddRange(ReadCertOrCrlFile(a[15..], isCrl: false));
            else if (a.StartsWith("--crl=", StringComparison.Ordinal))
                crls.AddRange(ReadCertOrCrlFile(a[6..], isCrl: true));
            else if (a.StartsWith("--time=", StringComparison.Ordinal))
                evalTime = DateTimeOffset.Parse(a[7..], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
            else
                pos.Add(a);
        }
        if (pos.Count != 2) throw new ArgumentException("verify-cert-chain <leaf> <trustAnchor> [--intermediate=<path>] [--crl=<path>] [--time=<iso8601>]");

        var leaf = ReadCertOrCrlFile(pos[0], isCrl: false)[0];
        var anchors = ReadCertOrCrlFile(pos[1], isCrl: false);
        var rep = OfdCertificateTrust.VerifyChain(leaf, new OfdTrustVerificationOptions(anchors, intermediates, crls, evalTime));

        var outObj = new
        {
            Kind = "CertChainVerify",
            rep.Status,
            rep.Trusted,
            rep.TrustAnchorSubject,
            rep.ChainSubjects,
            rep.LeafNotBefore,
            rep.LeafNotAfter,
            rep.Hit
        };
        Console.WriteLine(JsonSerializer.Serialize(outObj, new JsonSerializerOptions { WriteIndented = true }));
        return rep.Trusted ? 0 : 1;
    }

    private static byte[] ReadPrivateKeySpec(JsonElement obj, string specDir, string hexProp, string pemProp)
    {
        if (GetString(obj, hexProp) is { } hex) return ParseKey32(hex, hexProp);
        if (GetString(obj, pemProp) is { } p)
        {
            var text = Encoding.UTF8.GetString(ReadBounded(ResolvePath(specDir, p), pemProp, MaxFileBytes));
            return PemLoader.LoadPrivateKeyFromPem(text).PrivateKey;
        }
        throw new InvalidDataException($"{hexProp} or {pemProp} is required.");
    }

    private static byte[] ReadPublicKeySpec(JsonElement obj, string specDir)
    {
        if (GetString(obj, "SubjectPublicKeyHex") is { } hex) return Convert.FromHexString(hex.Trim());
        if (GetString(obj, "SubjectPublicKeyPemPath") is { } p)
        {
            var text = Encoding.UTF8.GetString(ReadBounded(ResolvePath(specDir, p), "SubjectPublicKeyPemPath", MaxFileBytes));
            return PemLoader.LoadPublicKeyFromPem(text);
        }
        throw new InvalidDataException("SubjectPublicKeyHex or SubjectPublicKeyPemPath is required.");
    }

    private static byte[]? ReadOptionalCertSpec(JsonElement obj, string specDir, string pathProp)
    {
        if (GetString(obj, pathProp) is not { } p) return null;
        return ReadCertOrCrlFile(ResolvePath(specDir, p), isCrl: false)[0];
    }

    private static string ResolvePath(string dir, string p) => Path.IsPathRooted(p) ? p : Path.GetFullPath(Path.Combine(dir, p));

    private static int ExportSm2P12(string[] args)
    {
        string? name = null;
        var extra = new List<byte[]>();
        var pos = new List<string>();
        foreach (var a in args.Skip(1))
        {
            if (a.StartsWith("--name=", StringComparison.Ordinal)) name = a[7..];
            else if (a.StartsWith("--chain=", StringComparison.Ordinal)) extra.AddRange(ReadCertOrCrlFile(a[8..], isCrl: false));
            else pos.Add(a);
        }
        if (pos.Count != 4)
            throw new ArgumentException("export-sm2-p12 <privateKey.pem> <cert> <password> <out.p12> [--name=<alias>] [--chain=<path>]");

        var keyText = Encoding.UTF8.GetString(ReadBounded(pos[0], "private key", MaxFileBytes));
        var priv = PemLoader.LoadPrivateKeyFromPem(keyText).PrivateKey;
        var leafCert = ReadCertOrCrlFile(pos[1], isCrl: false)[0];
        var pfx = Pkcs12Tools.ExportSm2Pkcs12(priv, leafCert, pos[2], extra.Count > 0 ? extra : null, new Pkcs12ExportOptions(FriendlyName: name));
        WriteNewFile(pos[3], pfx);

        var rep = new
        {
            Kind = "Pkcs12Export",
            OutputFile = Path.GetFullPath(pos[3]),
            OutputBytes = pfx.Length,
            OutputSha256 = Convert.ToHexStringLower(SHA256.HashData(pfx)),
            CertificateCount = 1 + extra.Count,
            FriendlyName = name,
            LeafSubject = OfdCertificateTrust.FormatDn(X509Structure.ParseCertificate(leafCert).Tbs.Subject)
        };
        Console.WriteLine(JsonSerializer.Serialize(rep, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static int InspectSm2P12(string[] args)
    {
        string? outKey = null;
        string? outCert = null;
        var pos = new List<string>();
        foreach (var a in args.Skip(1))
        {
            if (a.StartsWith("--out-key=", StringComparison.Ordinal)) outKey = a[10..];
            else if (a.StartsWith("--out-cert=", StringComparison.Ordinal)) outCert = a[11..];
            else pos.Add(a);
        }
        if (pos.Count != 2)
            throw new ArgumentException("inspect-sm2-p12 <in.p12> <password> [--out-key=<pem>] [--out-cert=<pem>]");

        var pfx = ReadBounded(pos[0], "PKCS#12 file", MaxFileBytes);
        var loaded = Pkcs12Tools.LoadSm2Pkcs12(pfx, pos[1]);
        if (outKey != null)
            WriteNewFile(outKey, Encoding.UTF8.GetBytes(PemLoader.ExportPrivateKeyPkcs8Pem(loaded.PrivateKey)));
        if (outCert != null)
            WriteNewFile(outCert, Encoding.UTF8.GetBytes(PemLoader.ExportCertificatePem(loaded.CertificateDer)));

        var rep = new
        {
            Kind = "Pkcs12Inspect",
            InputFile = Path.GetFullPath(pos[0]),
            CertificateCount = loaded.CertificateChainDer.Count,
            LeafSubject = OfdCertificateTrust.FormatDn(X509Structure.ParseCertificate(loaded.CertificateDer).Tbs.Subject),
            ChainSubjects = loaded.CertificateChainDer.Select(c => OfdCertificateTrust.FormatDn(X509Structure.ParseCertificate(c).Tbs.Subject)).ToArray(),
            loaded.FriendlyName,
            LocalKeyIdHex = loaded.LocalKeyId is null ? null : Convert.ToHexStringLower(loaded.LocalKeyId),
            PrivateKeyPublicHex = Convert.ToHexStringLower(Sm2Signature.DerivePublicKey(loaded.PrivateKey))
        };
        Console.WriteLine(JsonSerializer.Serialize(rep, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static byte[] ReadBounded(string path, string label, int maxBytes)
    {
        var full = Path.GetFullPath(path);
        var info = new FileInfo(full);
        if (!info.Exists) throw new FileNotFoundException($"Missing {label}: {full}", full);
        if (info.Length <= 0 || info.Length > maxBytes) throw new InvalidDataException($"{label} size out of range.");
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

    private static byte[] ParseKey32(string hex, string label)
    {
        var c = hex.Trim();
        if (c.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) c = c[2..];
        var b = Convert.FromHexString(c);
        if (b.Length != 32) throw new InvalidDataException($"{label} must decode to 32 bytes.");
        return b;
    }

    private static bool TryGetProp(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.TryGetProperty(name, out value)) return true;
        foreach (var p in obj.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) { value = p.Value; return true; }
        value = default;
        return false;
    }

    private static string RequireString(JsonElement obj, string name) =>
        GetString(obj, name) ?? throw new InvalidDataException($"Missing required '{name}'.");

    private static string? GetString(JsonElement obj, string name) =>
        TryGetProp(obj, name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static bool? GetBool(JsonElement obj, string name) =>
        TryGetProp(obj, name, out var el) && el.ValueKind is JsonValueKind.True or JsonValueKind.False ? el.GetBoolean() : null;
}
