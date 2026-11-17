using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class OfdDocumentSigningCommands
{
    private const int MaxPackageBytes = 64 * 1024 * 1024;
    private const int MaxJsonBytes = 1024 * 1024;
    private const int MaxBinaryBytes = 16 * 1024 * 1024;

    internal static int Run(string[] args)
    {
        if (args[0] == "create-ses-seal") return CreateSesSeal(args);
        if (args[0] == "sign-ofd") return SignOfd(args);
        if (args[0] == "validate-ofd-signatures") return ValidateOfd(args);
        throw new ArgumentException("create-ses-seal <spec.json> <out.der> [--k=<kHex>] | sign-ofd <input.ofd> <out.ofd> <spec.json> [--k=<kHex>] | validate-ofd-signatures <input.ofd> [docIndex] [--skip-seal]");
    }

    private static int CreateSesSeal(string[] args)
    {
        string? kHex = null;
        var positional = new List<string>();
        foreach (var a in args.Skip(1))
        {
            if (a.StartsWith("--k=", StringComparison.Ordinal)) kHex = a[4..];
            else positional.Add(a);
        }
        if (positional.Count != 2) throw new ArgumentException("create-ses-seal <spec.json> <out.der> [--k=<kHex>]");

        var specPath = Path.GetFullPath(positional[0]);
        var specDir = Path.GetDirectoryName(specPath) ?? Environment.CurrentDirectory;
        using var doc = ParseJson(specPath);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Seal spec JSON must be an object.");

        var version = GetInt(root, "Version") ?? 4;
        if (version is not (1 or 4 or 5)) throw new NotSupportedException($"Unsupported SES seal version {version}; only 1, 4, or 5 is supported.");

        var header = new SesHeader(
            GetString(root, "HeaderId") ?? "ES",
            version,
            GetString(root, "Vid") ?? "OFDRW");
        var esId = RequireString(root, "EsId");
        var propType = GetInt(root, "PropertyType") ?? 1;
        var name = RequireString(root, "Name");
        var certListType = GetInt(root, "CertListType") ?? 1;
        var createDate = RequireString(root, "CreateDate");
        var validStart = RequireString(root, "ValidStart");
        var validEnd = RequireString(root, "ValidEnd");

        var certs = ReadCertList(root, specDir, "CertPaths", "CertsBase64");
        var digests = ReadCertDigests(root);
        if (version == 1 && certs.Count == 0)
            throw new InvalidDataException("SES v1 seal requires at least one entry in CertPaths/CertsBase64.");
        if (certs.Count == 0 && digests.Count == 0)
            throw new InvalidDataException("SES seal requires at least one entry in CertPaths/CertsBase64 or CertDigests.");

        var picType = GetString(root, "PictureType") ?? "png";
        var picData = ReadBytesSpec(root, specDir, "PicturePath", "PictureBase64", MaxBinaryBytes)
            ?? throw new InvalidDataException("PicturePath or PictureBase64 is required.");
        var widthMm = GetInt(root, "WidthMm") ?? 40;
        var heightMm = GetInt(root, "HeightMm") ?? 40;
        var picture = new SesPicture(picType, picData, widthMm, heightMm);

        var extensions = ReadExtensions(root);
        var makerCert = ReadCertSpec(root, specDir, "MakerCertPath", "MakerCertBase64")
            ?? throw new InvalidDataException("MakerCertPath or MakerCertBase64 is required.");
        var makerKey = ReadPrivateKeySpec(root, specDir, "MakerPrivateKeyHex", "MakerPrivateKeyPath");
        byte[]? fixedK = kHex is not null
            ? ParseHexKey(kHex, "SM2 nonce k")
            : (GetString(root, "FixedKHex") is { } fk ? ParseHexKey(fk, "SM2 nonce FixedKHex") : null);

        byte[] der;
        if (version == 1)
        {
            var info = new SesSealInfo(
                header,
                esId,
                new SesProperty(propType, name, certs.Count, createDate, validStart, validEnd, certs),
                picture,
                extensions);
            der = OfdDocumentSigning.CreateSignedSealV1(info, makerCert, makerKey, fixedK);
        }
        else if (version == 4)
        {
            var info = new SesV4SealInfo(
                header,
                esId,
                new SesV4Property(propType, name, certListType, certs, digests, createDate, validStart, validEnd),
                picture,
                extensions);
            der = OfdDocumentSigning.CreateSignedSealV4(info, makerCert, makerKey, fixedK);
        }
        else
        {
            var info = new SesV5SealInfo(
                header,
                esId,
                new SesV5Property(propType, name, certListType, certs, digests, createDate, validStart, validEnd),
                picture,
                extensions);
            byte[]? ts = GetString(root, "TimeStampBase64") is { } tsB64 ? Convert.FromBase64String(tsB64) : null;
            der = OfdDocumentSigning.CreateSignedSealV5(info, makerCert, makerKey, ts, fixedK);
        }

        WriteNewFile(positional[1], der);
        var report = new
        {
            Kind = "SesSealCreate",
            Version = version,
            EsId = esId,
            Name = name,
            OutputFile = Path.GetFullPath(positional[1]),
            OutputBytes = der.Length,
            OutputSha256 = Sha(der),
            CertificateTrustStatus = "NOT_VERIFIED",
            Scope = "Created SM2-with-SM3 signed SESeal DER (v4 GB/T 38540-2020 or v5 GM/T 0031-2025) with caller-supplied synthetic maker private scalar and certificate."
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static int SignOfd(string[] args)
    {
        string? kHex = null;
        var positional = new List<string>();
        foreach (var a in args.Skip(1))
        {
            if (a.StartsWith("--k=", StringComparison.Ordinal)) kHex = a[4..];
            else positional.Add(a);
        }
        if (positional.Count != 3) throw new ArgumentException("sign-ofd <input.ofd> <out.ofd> <spec.json> [--k=<kHex>]");

        var specPath = Path.GetFullPath(positional[2]);
        var specDir = Path.GetDirectoryName(specPath) ?? Environment.CurrentDirectory;
        using var doc = ParseJson(specPath);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Signing spec JSON must be an object.");

        byte[]? fixedK = kHex is not null
            ? ParseHexKey(kHex, "SM2 nonce k")
            : (GetString(root, "FixedKHex") is { } fk ? ParseHexKey(fk, "SM2 nonce FixedKHex") : null);

        var mode = (GetString(root, "Mode") ?? "digital").Trim().ToLowerInvariant();
        OfdSignContainerOptions container;
        if (mode is "digital" or "gbt35275" or "gbt35275ds")
        {
            var privKey = ReadPrivateKeySpec(root, specDir, "PrivateKeyHex", "PrivateKeyPath");
            var certDer = ReadCertSpec(root, specDir, "CertificatePath", "CertificateBase64")
                ?? throw new InvalidDataException("CertificatePath or CertificateBase64 is required for digital signing.");
            var b64 = GetBool(root, "EnableFileHashBase64") ?? false;
            container = new OfdDigitalSignContainerOptions(privKey, certDer, b64, fixedK);
        }
        else if (mode is "ses" or "seal" or "sesv1" or "sesv4" or "sesv5")
        {
            var sealDer = ReadBytesSpec(root, specDir, "SealPath", "SealBase64", MaxBinaryBytes)
                ?? throw new InvalidDataException("SealPath or SealBase64 is required for SES signing.");
            var privKey = ReadPrivateKeySpec(root, specDir, "SignerPrivateKeyHex", "SignerPrivateKeyPath");
            var certDer = ReadCertSpec(root, specDir, "SignerCertificatePath", "SignerCertificateBase64")
                ?? throw new InvalidDataException("SignerCertificatePath or SignerCertificateBase64 is required for SES signing.");
            var timeInfo = GetString(root, "TimeInfo");
            byte[]? ts = GetString(root, "TimeStampBase64") is { } tsB64 ? Convert.FromBase64String(tsB64) : null;
            container = new OfdSesSignContainerOptions(sealDer, privKey, certDer, timeInfo, fixedK, ts);
        }
        else
        {
            throw new NotSupportedException($"Unsupported signing Mode '{mode}'; expected 'digital' or 'ses'.");
        }

        var annots = ReadStampAnnots(root);
        var options = new OfdDocumentSignOptions(
            Container: container,
            ProviderName: GetString(root, "ProviderName") ?? "ofdrw-sign",
            ProviderVersion: GetString(root, "ProviderVersion") ?? "2.5.0",
            ProviderCompany: GetString(root, "ProviderCompany") ?? "ofdrw.org",
            ProviderProtocolVer: GetString(root, "ProviderProtocolVer"),
            CheckMethod: GetString(root, "CheckMethod") ?? "SM3",
            SignatureMethod: GetString(root, "SignatureMethod"),
            SignatureDateTime: GetString(root, "SignatureDateTime"),
            SignatureId: GetString(root, "SignatureId"),
            ChainToPrevious: GetBool(root, "ChainToPrevious") ?? true,
            ExplicitRelativeId: GetString(root, "ExplicitRelativeId"),
            DocumentIndex: GetInt(root, "DocumentIndex") ?? 0,
            StampAnnots: annots);

        var inputBytes = ReadBounded(positional[0], "input OFD package", MaxPackageBytes);
        using var srcMs = new MemoryStream(inputBytes, writable: false);
        using var pkg = OfdPackage.Open(srcMs);
        var result = OfdDocumentSigning.Sign(pkg, options);
        WriteNewFile(positional[1], result.PackageBytes);

        var report = new
        {
            Kind = "OfdDocumentSign",
            result.SignatureId,
            result.Relative,
            SignatureType = result.SignatureType.ToString(),
            result.ContainerKind,
            result.SignaturesPart,
            result.DescriptionPart,
            result.SignedValuePart,
            result.ProtectedPartCount,
            result.OfdXmlUpdated,
            OutputFile = Path.GetFullPath(positional[1]),
            OutputBytes = result.PackageBytes.Length,
            OutputSha256 = Sha(result.PackageBytes),
            result.CertificateTrustStatus,
            Scope = "OFD document signing container (GM/T 0099-2020, GB/T 35275 SignedData or SES v4/v5) producing deterministic signed OFD package bytes; certificate trust NOT_VERIFIED."
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static int ValidateOfd(string[] args)
    {
        var verifySeal = true;
        var filtered = new List<string>();
        foreach (var a in args.Skip(1))
        {
            if (a == "--skip-seal") verifySeal = false;
            else filtered.Add(a);
        }
        var (positional, trust) = OfdCertCommands.ParseTrustFlags(filtered);
        if (positional.Count is < 1 or > 2) throw new ArgumentException("validate-ofd-signatures <input.ofd> [docIndex] [--skip-seal] [--trust-anchor=...] [--intermediate=...] [--crl=...] [--time=...]");

        var docIndex = 0;
        if (positional.Count == 2 && !int.TryParse(positional[1], out docIndex))
            throw new ArgumentException($"Invalid document index '{positional[1]}'.");

        var inputBytes = ReadBounded(positional[0], "OFD package", MaxPackageBytes);
        using var ms = new MemoryStream(inputBytes, writable: false);
        using var pkg = OfdPackage.Open(ms);
        var report = OfdDocumentSigning.Validate(pkg, docIndex, new OfdDocumentValidateOptions(VerifySealSignature: verifySeal, Trust: trust));

        var outObj = new
        {
            Kind = "OfdDocumentValidate",
            InputFile = Path.GetFullPath(positional[0]),
            InputBytes = inputBytes.Length,
            InputSha256 = Sha(inputBytes),
            report.IsSigned,
            report.AllValid,
            report.DocumentNumber,
            report.SignatureCount,
            report.MaxChainDepth,
            Signatures = report.Signatures.Select(s => new
            {
                s.Id,
                Type = s.Type.ToString(),
                s.Relative,
                s.ChainDepth,
                s.DescriptionPart,
                s.SignedValuePart,
                s.ContainerKind,
                s.CheckMethod,
                s.ReferenceCount,
                s.MatchedReferences,
                s.AllReferencesMatch,
                s.CoversOfdXml,
                s.CoversDocRoot,
                s.DigestMatches,
                s.PropertyInfoMatches,
                s.SignatureValid,
                s.SealSignatureValid,
                s.SignerSubject,
                s.Valid,
                s.Hit,
                s.MismatchedReferences
            }),
            report.CertificateTrustStatus,
            report.Scope,
            report.Message
        };
        Console.WriteLine(JsonSerializer.Serialize(outObj, new JsonSerializerOptions { WriteIndented = true }));
        return report.IsSigned && report.AllValid ? 0 : 1;
    }

    private static JsonDocument ParseJson(string path)
    {
        var bytes = ReadBounded(path, "JSON spec", MaxJsonBytes);
        return JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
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

    private static byte[]? ReadBytesSpec(JsonElement obj, string specDir, string pathProp, string base64Prop, int maxBytes)
    {
        if (GetString(obj, pathProp) is { } p) return ReadBounded(ResolveSpecPath(specDir, p), pathProp, maxBytes);
        if (GetString(obj, base64Prop) is { } b64) return Convert.FromBase64String(b64);
        return null;
    }

    private static byte[] ReadPrivateKeySpec(JsonElement obj, string specDir, string hexProp, string pathProp)
    {
        if (GetString(obj, hexProp) is { } hex) return ParseHexKey(hex, hexProp);
        if (GetString(obj, pathProp) is { } p)
        {
            var raw = ReadBounded(ResolveSpecPath(specDir, p), pathProp, 4096);
            if (raw.Length == 32) return raw;
            var text = System.Text.Encoding.UTF8.GetString(raw).Trim();
            if (text.Contains("-----BEGIN ", StringComparison.Ordinal))
                return PemLoader.LoadPrivateKeyFromPem(text).PrivateKey;
            return ParseHexKey(text, pathProp);
        }
        throw new InvalidDataException($"{hexProp} or {pathProp} is required.");
    }

    private static byte[]? ReadCertSpec(JsonElement obj, string specDir, string pathProp, string base64Prop)
    {
        if (GetString(obj, pathProp) is { } p)
            return DecodeCertFile(ReadBounded(ResolveSpecPath(specDir, p), pathProp, MaxBinaryBytes));
        if (GetString(obj, base64Prop) is { } b64)
            return Convert.FromBase64String(b64);
        return null;
    }

    private static IReadOnlyList<byte[]> ReadCertList(JsonElement obj, string specDir, string pathsProp, string base64Prop)
    {
        var list = new List<byte[]>();
        if (TryGetProp(obj, pathsProp, out var pathsEl) && pathsEl.ValueKind == JsonValueKind.Array)
            foreach (var item in pathsEl.EnumerateArray())
                if (item.GetString() is { } p)
                    list.Add(DecodeCertFile(ReadBounded(ResolveSpecPath(specDir, p), pathsProp, MaxBinaryBytes)));
        if (TryGetProp(obj, base64Prop, out var b64El) && b64El.ValueKind == JsonValueKind.Array)
            foreach (var item in b64El.EnumerateArray())
                if (item.GetString() is { } s)
                    list.Add(Convert.FromBase64String(s));
        return list;
    }

    private static byte[] DecodeCertFile(byte[] raw)
    {
        var text = System.Text.Encoding.UTF8.GetString(raw);
        if (text.Contains("-----BEGIN ", StringComparison.Ordinal))
            return PemLoader.LoadCertificatesFromPem(text)[0];
        return raw;
    }

    private static IReadOnlyList<SesCertDigest> ReadCertDigests(JsonElement obj)
    {
        var list = new List<SesCertDigest>();
        if (!TryGetProp(obj, "CertDigests", out var el) || el.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in el.EnumerateArray())
        {
            var type = RequireString(item, "Type");
            var valB64 = RequireString(item, "ValueBase64");
            list.Add(new SesCertDigest(type, Convert.FromBase64String(valB64)));
        }
        return list;
    }

    private static IReadOnlyList<SesExtData> ReadExtensions(JsonElement obj)
    {
        var list = new List<SesExtData>();
        if (!TryGetProp(obj, "Extensions", out var el) || el.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in el.EnumerateArray())
            list.Add(new SesExtData(RequireString(item, "Oid"), GetBool(item, "Critical") ?? false, Convert.FromBase64String(RequireString(item, "ValueBase64"))));
        return list;
    }

    private static IReadOnlyList<OfdStampAnnotSpec>? ReadStampAnnots(JsonElement obj)
    {
        if (!TryGetProp(obj, "StampAnnots", out var el) || el.ValueKind != JsonValueKind.Array) return null;
        var list = new List<OfdStampAnnotSpec>();
        foreach (var item in el.EnumerateArray())
        {
            var id = RequireString(item, "Id");
            var pageRef = RequireString(item, "PageRef");
            if (!TryGetProp(item, "Boundary", out var bEl) || bEl.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("StampAnnot requires Boundary object {X, Y, Width, Height}.");
            var boundary = new Box(
                GetDouble(bEl, "X"),
                GetDouble(bEl, "Y"),
                GetDouble(bEl, "Width"),
                GetDouble(bEl, "Height"));
            Box? clip = null;
            if (TryGetProp(item, "Clip", out var cEl) && cEl.ValueKind == JsonValueKind.Object)
                clip = new Box(
                    GetDouble(cEl, "X"),
                    GetDouble(cEl, "Y"),
                    GetDouble(cEl, "Width"),
                    GetDouble(cEl, "Height"));
            list.Add(new OfdStampAnnotSpec(id, pageRef, boundary, clip));
        }
        return list;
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

    private static double GetDouble(JsonElement obj, string name) =>
        TryGetProp(obj, name, out var el) && el.ValueKind == JsonValueKind.Number
            ? el.GetDouble()
            : throw new InvalidDataException($"Missing required number property '{name}'.");

    private static string RequireString(JsonElement obj, string name) =>
        GetString(obj, name) ?? throw new InvalidDataException($"Missing required string property '{name}'.");

    private static string? GetString(JsonElement obj, string name) =>
        TryGetProp(obj, name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static int? GetInt(JsonElement obj, string name) =>
        TryGetProp(obj, name, out var el) && el.ValueKind == JsonValueKind.Number ? el.GetInt32() : null;

    private static bool? GetBool(JsonElement obj, string name) =>
        TryGetProp(obj, name, out var el) && el.ValueKind is JsonValueKind.True or JsonValueKind.False ? el.GetBoolean() : null;

    private static string Sha(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
}
