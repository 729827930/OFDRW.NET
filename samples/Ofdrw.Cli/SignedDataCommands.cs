using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class SignedDataCommands
{
    const string Scope = "GB/T 35275-2017 8.1 SignedData / 6.10 ContentInfo read-only DER structure parsing (PKCS#7/CMS-compatible); reports the envelope, digest algorithms, encapsulated content, opaque certificates/CRLs and signer infos. No signature verification, no certificate chain/trust/CRL/OCSP validation, no private key, no decryption (NOT_VERIFIED); not the OFD document signature/encryption container.";

    internal static int Run(string[] args)
    {
        if (args[0] == "inspect-signed-data" && args.Length == 2) return Inspect(args[1]);
        throw new ArgumentException("inspect-signed-data <file.der>");
    }

    private static int Inspect(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length > 1024 * 1024) throw new InvalidDataException("SignedData input exceeds 1MiB.");
        var der = new byte[input.Length];
        input.ReadExactly(der);
        var envelope = SignedDataStructure.Parse(der);
        var body = envelope.SignedData;
        var report = new
        {
            Kind = "SignedDataStructure",
            Standard = "GB/T 35275-2017 8.1 (SignedData) / 6.10 (ContentInfo)",
            Layout = "ContentInfo { contentType OID, [0] EXPLICIT SignedData { version INTEGER, digestAlgorithms SET OF AlgorithmIdentifier, contentInfo ContentInfo, [0] IMPLICIT certificates OPTIONAL, [1] IMPLICIT crls OPTIONAL, signerInfos SET OF SignerInfo } }",
            DerBytes = der.Length,
            DerSha256 = Sha(der),
            envelope.ContentType,
            envelope.ContentTypeName,
            envelope.IsGmOid,
            body.Version,
            DigestAlgorithms = body.DigestAlgorithms.Select(Algorithm).ToArray(),
            ContentInfo = new
            {
                body.ContentInfo.ContentType,
                body.ContentInfo.ContentTypeName,
                ContentBytes = body.ContentInfo.Content.Length,
                ContentSha256 = Sha(body.ContentInfo.Content),
                ContentHex = Hex(body.ContentInfo.Content)
            },
            Certificates = OpaqueReport(body.Certificates),
            Crls = OpaqueReport(body.Crls),
            SignerInfos = body.SignerInfos.Select(SignerInfo).ToArray(),
            CryptographicStatus = "NOT_VERIFIED",
            Scope
        };
        Emit(report);
        return 0;
    }

    private static object Algorithm(X509AlgorithmIdentifier a) => new
    {
        a.Algorithm,
        AlgorithmName = SignedDataStructure.OidName(a.Algorithm),
        Parameters = a.Parameters is null ? null : Hex(a.Parameters)
    };

    private static object OpaqueReport(IReadOnlyList<byte[]> items) => new
    {
        Count = items.Count,
        Items = items.Select((der, i) => new { Index = i, ByteLength = der.Length, Sha256 = Sha(der) }).ToArray()
    };

    private static object SignerInfo(SignedDataSignerInfo s) => new
    {
        s.Version,
        Issuer = Dn(s.Issuer),
        IssuerRdnCount = s.Issuer.Rdns.Count,
        SerialNumber = Hex(s.SerialNumber),
        DigestAlgorithm = Algorithm(s.DigestAlgorithm),
        DigestEncryptionAlgorithm = Algorithm(s.DigestEncryptionAlgorithm),
        EncryptedDigestBytes = s.EncryptedDigest.Length,
        EncryptedDigestSha256 = Sha(s.EncryptedDigest),
        EncryptedDigestHex = Hex(s.EncryptedDigest),
        s.HasAuthenticatedAttributes,
        s.AuthenticatedAttributeCount,
        s.HasUnauthenticatedAttributes,
        s.UnauthenticatedAttributeCount
    };

    private static string Dn(X509Name name)
    {
        var rdns = new List<string>();
        foreach (var rdn in name.Rdns)
        {
            var parts = new List<string>();
            foreach (var attr in rdn.Attributes) parts.Add((attr.Name ?? attr.Type) + "=" + attr.Value);
            rdns.Add(string.Join("+", parts));
        }
        return string.Join(",", rdns);
    }

    private static void Emit(object report)
    {
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (Encoding.UTF8.GetByteCount(json) > 4 * 1024 * 1024) throw new InvalidDataException("SignedData summary exceeds 4MiB.");
        Console.WriteLine(json);
    }

    private static string Hex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();

    private static string Sha(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}