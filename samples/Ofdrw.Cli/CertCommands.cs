using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class CertCommands
{
    internal static int Run(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("inspect-cert <certificate.der>");
        using var input = File.OpenRead(args[1]);
        if (input.Length > 1024 * 1024) throw new InvalidDataException("X.509 input exceeds 1MiB.");
        var der = new byte[input.Length];
        input.ReadExactly(der);
        var certificate = X509Structure.ParseCertificate(der);
        var json = JsonSerializer.Serialize(CertificateReport(certificate), new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("X.509 summary exceeds 4MiB.");
        Console.WriteLine(json);
        return 0;
    }

    private static object CertificateReport(X509Certificate certificate)
    {
        var tbs = certificate.Tbs;
        return new
        {
            Kind = "Certificate",
            tbs.Version,
            SerialNumber = Convert.ToHexString(tbs.SerialNumber).ToLowerInvariant(),
            SerialNumberBytes = tbs.SerialNumber.Length,
            SignatureAlgorithm = AlgorithmReport(certificate.SignatureAlgorithm),
            Issuer = NameReport(tbs.Issuer),
            Validity = new { tbs.Validity.NotBefore, tbs.Validity.NotBeforeKind, tbs.Validity.NotAfter, tbs.Validity.NotAfterKind },
            Subject = NameReport(tbs.Subject),
            SubjectPublicKeyInfo = new
            {
                Algorithm = AlgorithmReport(tbs.SubjectPublicKeyInfo.Algorithm),
                PublicKeyBytes = tbs.SubjectPublicKeyInfo.PublicKey.Length,
                PublicKeySha256 = Sha(tbs.SubjectPublicKeyInfo.PublicKey)
            },
            IssuerUniqueId = OpaqueReport(tbs.IssuerUniqueId),
            SubjectUniqueId = OpaqueReport(tbs.SubjectUniqueId),
            Extensions = tbs.Extensions.Select(e => new { e.Oid, e.Critical, ValueBytes = e.Value.Length, ValueSha256 = Sha(e.Value) }),
            SignatureValueBytes = certificate.SignatureValue.Length,
            SignatureValueSha256 = Sha(certificate.SignatureValue),
            CryptographicStatus = "NOT_VERIFIED"
        };
    }

    private static object AlgorithmReport(X509AlgorithmIdentifier algorithm) => new
    {
        algorithm.Algorithm,
        ParametersPresent = algorithm.Parameters is not null,
        ParametersNull = algorithm.Parameters is [0x05, 0x00],
        ParametersBytes = algorithm.Parameters?.Length ?? 0,
        ParametersSha256 = algorithm.Parameters is null ? null : Sha(algorithm.Parameters)
    };

    private static object NameReport(X509Name name) =>
        name.Rdns.Select(r => new { Attributes = r.Attributes.Select(a => new { a.Type, a.Name, a.Value, a.ValueType }) });

    private static object? OpaqueReport(byte[]? data) => data is null ? null : new { Bytes = data.Length, Sha256 = Sha(data) };

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}