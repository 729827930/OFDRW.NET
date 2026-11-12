using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class SesCommands
{
    internal static int Run(string[] args)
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