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
        object report = signature ? SignatureReport(SesStructure.ParseSignature(der)) : SealReport(SesStructure.ParseSeal(der));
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
}