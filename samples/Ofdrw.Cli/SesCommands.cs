using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class SesCommands
{
    const string BuildScope = "GB/T 38540-2020 (SES v4) / GM/T 0031-2025 (SES v5) seal/signature write path mirroring upstream org.ofdrw.gm.ses.v4/v5 SESeal/SES_SealInfo/TBS_Sign/SES_Signature.toASN1Primitive; the structural dual of the read-only SES v4/v5 parsers. Parses the input DER to the complete read-model records and re-encodes them: SES_SealInfo extDatas is a plain SEQUENCE, TBS_Sign extDatas and the seal/signature timeStamp are [0] EXPLICIT, property dates are GeneralizedTime, and every ExtData emits its critical BOOLEAN (3 elements). Pure structure assembly: certificates, signature values, dataHash, timeStamps and picture data stay opaque bytes copied verbatim; nothing is signed, verified, hashed, encrypted, chain/trust-checked, decrypted, executed or fetched, and no private key is read (NOT_VERIFIED). Synthetic seal data only; v1 write is out of scope (its read model is lossy). Not the full OFD document signing flow.";

    internal static int Run(string[] args)
    {
        if (args[0] == "inspect-ses") return Inspect(args);
        if (args[0] == "build-ses") return Build(args);
        throw new ArgumentException("inspect-ses <seal-or-signature.dat> [--signature] | build-ses <input.dat> [outFile.der] [--signature]");
    }

    private static int Build(string[] args)
    {
        var positional = new List<string>();
        var signature = false;
        foreach (var a in args.Skip(1))
        {
            if (a == "--signature") signature = true;
            else positional.Add(a);
        }
        if (positional.Count is < 1 or > 2) throw new ArgumentException("build-ses <input.dat> [outFile.der] [--signature]");
        using var input = File.OpenRead(positional[0]);
        if (input.Length > 8 * 1024 * 1024) throw new InvalidDataException("SES input exceeds 8MiB.");
        var der = new byte[input.Length];
        input.ReadExactly(der);
        byte[] rebuilt;
        int version;
        string structureKind;
        if (signature)
        {
            var v = SesStructure.DetectSignatureVersion(der);
            version = (int)v;
            structureKind = "Signature";
            rebuilt = v switch
            {
                SesVersion.V1 => SesStructureBuilder.BuildSignatureV1(SesStructure.ParseSignature(der)),
                SesVersion.V4 => SesStructureBuilder.BuildSignatureV4(SesStructure.ParseSignatureV4(der)),
                SesVersion.V5 => SesStructureBuilder.BuildSignatureV5(SesStructure.ParseSignatureV5(der)),
                _ => throw new NotSupportedException($"SES v{version} signature write path is not supported; only v1/v4/v5 are built.")
            };
        }
        else
        {
            var v = SesStructure.DetectSealVersion(der);
            version = (int)v;
            structureKind = "Seal";
            rebuilt = v switch
            {
                SesVersion.V1 => SesStructureBuilder.BuildSealV1(SesStructure.ParseSeal(der)),
                SesVersion.V4 => SesStructureBuilder.BuildSealV4(SesStructure.ParseSealV4(der)),
                SesVersion.V5 => SesStructureBuilder.BuildSealV5(SesStructure.ParseSealV5(der)),
                _ => throw new NotSupportedException($"SES v{version} seal write path is not supported; only v1/v4/v5 are built.")
            };
        }
        var roundTrip = rebuilt.AsSpan().SequenceEqual(der);
        string? outputFile = null;
        if (positional.Count == 2)
        {
            using var output = new FileStream(positional[1], FileMode.CreateNew, FileAccess.Write);
            output.Write(rebuilt);
            outputFile = Path.GetFullPath(positional[1]);
        }
        var report = new
        {
            Kind = "SesBuild",
            Standard = "GB/T 38540-2020 (SES v4) / GM/T 0031-2025 (SES v5)",
            StructureKind = structureKind,
            Version = version,
            InputBytes = der.Length,
            InputSha256 = Sha(der),
            Der = Convert.ToHexString(rebuilt).ToLowerInvariant(),
            DerBytes = rebuilt.Length,
            DerSha256 = Sha(rebuilt),
            RoundTripMatches = roundTrip,
            OutputFile = outputFile,
            CryptographicStatus = "NOT_VERIFIED",
            Scope = BuildScope
        };
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("SES summary exceeds 4MiB.");
        Console.WriteLine(json);
        return roundTrip ? 0 : 1;
    }

    private static int Inspect(string[] args)
    {
        if (args.Length is not (2 or 3) || (args.Length == 3 && args[2] != "--signature")) throw new ArgumentException("inspect-ses <seal-or-signature.dat> [--signature]");
        var signature = args.Length == 3;
        using var input = File.OpenRead(args[1]);
        if (input.Length > 8 * 1024 * 1024) throw new InvalidDataException("SES input exceeds8MiB.");
        var der = new byte[input.Length];
        input.ReadExactly(der);
        object report;
        if (signature)
        {
            var version = SesStructure.DetectSignatureVersion(der);
            report = version switch
            {
                SesVersion.V1 => SignatureReport(SesStructure.ParseSignature(der)),
                SesVersion.V4 => SignatureV4Report(SesStructure.ParseSignatureV4(der)),
                SesVersion.V5 => SignatureV5Report(SesStructure.ParseSignatureV5(der)),
                _ => throw new NotSupportedException($"SES v{(int)version} signature structure is recognized but not supported; only v1/v4/v5 are parsed.")
            };
        }
        else
        {
            var version = SesStructure.DetectSealVersion(der);
            report = version switch
            {
                SesVersion.V1 => SealReport(SesStructure.ParseSeal(der)),
                SesVersion.V4 => SealV4Report(SesStructure.ParseSealV4(der)),
                SesVersion.V5 => SealV5Report(SesStructure.ParseSealV5(der)),
                _ => throw new NotSupportedException($"SES v{(int)version} seal structure is recognized but not supported; only v1/v4/v5 are parsed.")
            };
        }
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("SES summary exceeds4MiB.");
        Console.WriteLine(json);
        return 0;
    }

    private static object SealReport(SesSeal seal) => new
    {
        Kind = "Seal",
        Version = seal.Info.Header.Version,
        seal.Info.Header.Id,
        seal.Info.Header.Vid,
        seal.Info.EsId,
        seal.Info.Property.Type,
        seal.Info.Property.Name,
        seal.Info.Property.CertListCount,
        seal.Info.Property.CreateDate,
        seal.Info.Property.ValidStart,
        seal.Info.Property.ValidEnd,
        Picture = new { seal.Info.Picture.Type, seal.Info.Picture.WidthMm, seal.Info.Picture.HeightMm, DataBytes = seal.Info.Picture.Data.Length, DataSha256 = Sha(seal.Info.Picture.Data) },
        Extensions = seal.Info.Extensions.Select(e => new { e.Oid, e.Critical, ValueBytes = e.Value.Length, ValueSha256 = Sha(e.Value) }),
        SignInfo = new { CertBytes = seal.SignInfo.CertDer.Length, CertSha256 = Sha(seal.SignInfo.CertDer), seal.SignInfo.SignatureAlgorithm, SignDataBytes = seal.SignInfo.SignData.Length, SignDataSha256 = Sha(seal.SignInfo.SignData) }
    };

    private static object SignatureReport(SesSignature signature) => new
    {
        Kind = "Signature",
        Version = signature.ToSign.Version,
        Seal = SealReport(signature.ToSign.Seal),
        TimeInfoBytes = signature.ToSign.TimeInfo.Length,
        TimeInfoSha256 = Sha(signature.ToSign.TimeInfo),
        DataHashBytes = signature.ToSign.DataHash.Length,
        DataHashSha256 = Sha(signature.ToSign.DataHash),
        signature.ToSign.PropertyInfo,
        CertBytes = signature.ToSign.CertDer.Length,
        CertSha256 = Sha(signature.ToSign.CertDer),
        signature.ToSign.SignatureAlgorithm,
        SignatureValueBytes = signature.SignatureValue.Length,
        SignatureValueSha256 = Sha(signature.SignatureValue)
    };

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static object SealV4Report(SesV4Seal seal) => new
    {
        Kind = "Seal",
        Version = seal.Info.Header.Version,
        seal.Info.Header.Id,
        seal.Info.Header.Vid,
        seal.Info.EsId,
        seal.Info.Property.Type,
        seal.Info.Property.Name,
        seal.Info.Property.CertListType,
        Certs = seal.Info.Property.Certs.Select(c => new { CertBytes = c.Length, CertSha256 = Sha(c) }),
        CertDigests = seal.Info.Property.CertDigests.Select(d => new { d.Type, ValueBytes = d.Value.Length, ValueSha256 = Sha(d.Value) }),
        seal.Info.Property.CreateDate,
        seal.Info.Property.ValidStart,
        seal.Info.Property.ValidEnd,
        Picture = new { seal.Info.Picture.Type, seal.Info.Picture.WidthMm, seal.Info.Picture.HeightMm, DataBytes = seal.Info.Picture.Data.Length, DataSha256 = Sha(seal.Info.Picture.Data) },
        Extensions = seal.Info.Extensions.Select(e => new { e.Oid, e.Critical, ValueBytes = e.Value.Length, ValueSha256 = Sha(e.Value) }),
        CertBytes = seal.CertDer.Length,
        CertSha256 = Sha(seal.CertDer),
        seal.SignatureAlgorithm,
        SignedValueBytes = seal.SignedValue.Length,
        SignedValueSha256 = Sha(seal.SignedValue)
    };

    private static object SignatureV4Report(SesV4Signature signature) => new
    {
        Kind = "Signature",
        Version = signature.ToSign.Version,
        Seal = SealV4Report(signature.ToSign.Seal),
        signature.ToSign.TimeInfo,
        DataHashBytes = signature.ToSign.DataHash.Length,
        DataHashSha256 = Sha(signature.ToSign.DataHash),
        signature.ToSign.PropertyInfo,
        Extensions = signature.ToSign.Extensions.Select(e => new { e.Oid, e.Critical, ValueBytes = e.Value.Length, ValueSha256 = Sha(e.Value) }),
        CertBytes = signature.CertDer.Length,
        CertSha256 = Sha(signature.CertDer),
        signature.SignatureAlgorithm,
        SignatureValueBytes = signature.SignatureValue.Length,
        SignatureValueSha256 = Sha(signature.SignatureValue),
        TimeStamp = signature.TimeStamp is null ? null : new { Bytes = signature.TimeStamp.Length, Sha256 = Sha(signature.TimeStamp) }
    };

    private static object SealV5Report(SesV5Seal seal) => new
    {
        Kind = "Seal",
        Version = seal.Info.Header.Version,
        seal.Info.Header.Id,
        seal.Info.Header.Vid,
        seal.Info.EsId,
        seal.Info.Property.Type,
        seal.Info.Property.Name,
        seal.Info.Property.CertListType,
        Certs = seal.Info.Property.Certs.Select(c => new { CertBytes = c.Length, CertSha256 = Sha(c) }),
        CertDigests = seal.Info.Property.CertDigests.Select(d => new { d.Type, ValueBytes = d.Value.Length, ValueSha256 = Sha(d.Value) }),
        seal.Info.Property.CreateDate,
        seal.Info.Property.ValidStart,
        seal.Info.Property.ValidEnd,
        Picture = new { seal.Info.Picture.Type, seal.Info.Picture.WidthMm, seal.Info.Picture.HeightMm, DataBytes = seal.Info.Picture.Data.Length, DataSha256 = Sha(seal.Info.Picture.Data) },
        Extensions = seal.Info.Extensions.Select(e => new { e.Oid, e.Critical, ValueBytes = e.Value.Length, ValueSha256 = Sha(e.Value) }),
        CertBytes = seal.CertDer.Length,
        CertSha256 = Sha(seal.CertDer),
        seal.SignatureAlgorithm,
        SignedValueBytes = seal.SignedValue.Length,
        SignedValueSha256 = Sha(seal.SignedValue),
        TimeStamp = seal.TimeStamp is null ? null : new { Bytes = seal.TimeStamp.Length, Sha256 = Sha(seal.TimeStamp) }
    };

    private static object SignatureV5Report(SesV5Signature signature) => new
    {
        Kind = "Signature",
        Version = signature.ToSign.Version,
        Seal = SealV5Report(signature.ToSign.Seal),
        signature.ToSign.TimeInfo,
        DataHashBytes = signature.ToSign.DataHash.Length,
        DataHashSha256 = Sha(signature.ToSign.DataHash),
        signature.ToSign.PropertyInfo,
        Extensions = signature.ToSign.Extensions.Select(e => new { e.Oid, e.Critical, ValueBytes = e.Value.Length, ValueSha256 = Sha(e.Value) }),
        CertBytes = signature.CertDer.Length,
        CertSha256 = Sha(signature.CertDer),
        signature.SignatureAlgorithm,
        SignatureValueBytes = signature.SignatureValue.Length,
        SignatureValueSha256 = Sha(signature.SignatureValue),
        TimeStamp = signature.TimeStamp is null ? null : new { Bytes = signature.TimeStamp.Length, Sha256 = Sha(signature.TimeStamp) }
    };
}