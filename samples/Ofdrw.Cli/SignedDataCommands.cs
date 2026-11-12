using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class SignedDataCommands
{
    const string Scope = "GB/T 35275-2017 8.1 SignedData / 6.10 ContentInfo read-only DER structure parsing (PKCS#7/CMS-compatible); reports the envelope, digest algorithms, encapsulated content, opaque certificates/CRLs and signer infos. No signature verification, no certificate chain/trust/CRL/OCSP validation, no private key, no decryption (NOT_VERIFIED); not the OFD document signature/encryption container.";

    const string BuildScope = "GB/T 35275-2017 8.1 SignedData write path mirroring upstream org.ofdrw.gm.sm2strut.builder.SignedDataBuilder.signedData/sm2Signer, wrapped in the ContentInfo envelope. Fixed GM OIDs only (sm3 digestAlgorithm, sm2Sign digestEncryptionAlgorithm, AlgorithmIdentifier with no parameters), version 1, content always attached, certificates as [0] IMPLICIT SET, one SignerInfo per signer, no CRLs and no authenticated/unauthenticated attributes; issuer Name and serialNumber copied verbatim from the certificate. Pure structure assembly: the plaintext, signature and certificate stay opaque bytes; nothing is signed, verified, hashed, encrypted or chain/trust/CRL/OCSP-checked, no private key is read (NOT_VERIFIED); not the OFD document signature container.";

    const string VerifyScope = "GB/T 35275-2017 / GM/T 0099-2020 7.2.2 digital-signature verification container mirroring upstream org.ofdrw.gm.sm2strut.GBT35275Validate.validate for the primary GBT35275DSContainer convention: the attached content is SM3(original) (or its Base64 text), and each encryptedDigest is an SM2-with-SM3 DER SEQUENCE{r,s} over that attached content. Composes the read-only SignedData parser, SM3, the managed SM2 verify primitive and X.509 parsing; the signing certificate is found by issuer Name + serialNumber among the embedded certificates and its uncompressed SM2 public key verifies the signature. Requires the GM signedData OID, attached content, SM3/sm2Sign algorithms and NO authenticated/unauthenticated attributes (PKCS#9/detached out of scope). NO certificate chain/trust/CRL/OCSP or validity-time check, NO private key read, nothing decrypted/executed/fetched. Result=true means digest+SM2 signatures are consistent only; certificate trust is NOT_VERIFIED. Not the OFD document signature container.";

    internal static int Run(string[] args)
    {
        if (args[0] == "inspect-signed-data" && args.Length == 2) return Inspect(args[1]);
        if (args[0] == "build-signed-data" && args.Length is 4 or 5) return Build(args);
        if (args[0] == "verify-signed-data" && args.Length == 3) return Verify(args[1], args[2]);
        throw new ArgumentException("inspect-signed-data <file.der> | build-signed-data <plaintextFile> <signatureFile> <certFile> [outFile.der] | verify-signed-data <originalFile> <signedValue.der>");
    }

    private static int Verify(string originalPath, string signedValuePath)
    {
        var original = ReadBounded(originalPath, "original");
        var signedValue = ReadBounded(signedValuePath, "signedValue");
        var result = SignedDataVerifier.Verify(original, signedValue);
        var report = new
        {
            Kind = "SignedDataVerify",
            Standard = "GB/T 35275-2017 / GM/T 0099-2020 7.2.2 (SignedData verification container)",
            OriginalBytes = original.Length,
            OriginalSha256 = Sha(original),
            SignedValueBytes = signedValue.Length,
            SignedValueSha256 = Sha(signedValue),
            result.Info.Result,
            result.Info.Hit,
            result.ContentType,
            result.IsGmOid,
            result.ExpectedDigest,
            result.AttachedContent,
            result.ContentMatchesDigest,
            result.ContentIsBase64Digest,
            result.SignerCount,
            Signers = result.Signers.Select(s => new
            {
                s.Index,
                s.Issuer,
                s.SerialNumber,
                s.CertificateFound,
                s.CertificateSubject,
                s.SignatureValid,
                s.Hit
            }).ToArray(),
            CertificateTrustStatus = "NOT_VERIFIED",
            Scope = VerifyScope
        };
        Emit(report);
        return result.Info.Result ? 0 : 1;
    }

    private static int Build(string[] args)
    {
        var plaintext = ReadBounded(args[1], "plaintext");
        var signature = ReadBounded(args[2], "signature");
        var certificate = ReadBounded(args[3], "certificate");
        var der = SignedDataBuilder.Build(plaintext, signature, certificate);
        var envelope = SignedDataStructure.Parse(der);
        var body = envelope.SignedData;
        var rebuilt = SignedDataBuilder.Build(body.ContentInfo.Content, body.SignerInfos[0].EncryptedDigest, body.Certificates[0]);
        var roundTrip = rebuilt.AsSpan().SequenceEqual(der);
        string? outputFile = null;
        if (args.Length == 5)
        {
            using var output = new FileStream(args[4], FileMode.CreateNew, FileAccess.Write);
            output.Write(der);
            outputFile = Path.GetFullPath(args[4]);
        }
        var report = new
        {
            Kind = "SignedDataBuild",
            Standard = "GB/T 35275-2017 8.1 (SignedData) / 6.10 (ContentInfo)",
            Layout = "ContentInfo { contentType OID, [0] EXPLICIT SignedData { version INTEGER, digestAlgorithms SET OF AlgorithmIdentifier, contentInfo ContentInfo, [0] IMPLICIT certificates, signerInfos SET OF SignerInfo } }",
            PlaintextBytes = plaintext.Length,
            PlaintextSha256 = Sha(plaintext),
            SignatureBytes = signature.Length,
            SignatureSha256 = Sha(signature),
            CertificateBytes = certificate.Length,
            CertificateSha256 = Sha(certificate),
            Der = Hex(der),
            DerBytes = der.Length,
            DerSha256 = Sha(der),
            RoundTripMatches = roundTrip,
            envelope.ContentType,
            envelope.IsGmOid,
            body.Version,
            CertificateCount = body.Certificates.Count,
            SignerCount = body.SignerInfos.Count,
            Issuer = Dn(body.SignerInfos[0].Issuer),
            SerialNumber = Hex(body.SignerInfos[0].SerialNumber),
            OutputFile = outputFile,
            CryptographicStatus = "NOT_VERIFIED",
            Scope = BuildScope
        };
        Emit(report);
        return roundTrip ? 0 : 1;
    }

    private static byte[] ReadBounded(string path, string label)
    {
        using var input = File.OpenRead(path);
        if (input.Length > 1024 * 1024) throw new InvalidDataException($"SignedData {label} input exceeds 1MiB.");
        var data = new byte[input.Length];
        input.ReadExactly(data);
        return data;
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