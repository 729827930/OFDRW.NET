namespace Ofdrw.Tool;

/// <summary>Budgets for the GB/T 35275 SignedData builder; every limit refuses explicitly.</summary>
public sealed record SignedDataBuilderLimits(
    int MaxPlaintextBytes = 1024 * 1024,
    int MaxSignatureBytes = 1024 * 1024,
    int MaxCertificateBytes = 1024 * 1024,
    int MaxSigners = 16,
    int MaxExtraCertificates = 64,
    int MaxTotalCertificateBytes = 4 * 1024 * 1024,
    int MaxTotalSignatureBytes = 1024 * 1024);

/// <summary>A signing certificate (DER) paired with its opaque signature value. For GM/T 35275 the signature is
/// an SM2Signature DER SEQUENCE { r INTEGER, s INTEGER } (GB/T 35276-2017 7.3); it is copied verbatim, never
/// produced or verified here.</summary>
public sealed record CertSig(byte[] Signature, byte[] CertificateDer);

/// <summary>Bounded GB/T 35275-2017 8.1 SignedData write path, mirroring upstream
/// org.ofdrw.gm.sm2strut.builder.SignedDataBuilder.signedData/sm2Signer and wrapping the result in the
/// ContentInfo envelope (contentType = GM signedData) exactly as the read-only <see cref="SignedDataStructure"/>
/// expects. Fixed GM OIDs only: digestAlgorithm = sm3, digestEncryptionAlgorithm = sm2Sign, both encoded as
/// AlgorithmIdentifier SEQUENCE { OID } with no parameters; version = 1; content is always attached as
/// ContentInfo { data, [0] EXPLICIT OCTET STRING(plaintext) }; certificates are emitted as [0] IMPLICIT SET with
/// the signer certificates first and any extra certificates appended; one SignerInfo per signer (never per extra
/// certificate); no CRLs and no authenticated/unauthenticated attributes. The issuer Name and serialNumber are
/// copied verbatim from each signing certificate. SET elements are emitted in insertion order, matching upstream
/// BouncyCastle DERSet (which does not auto-sort); this is a structure builder, not a canonical DER SET-OF sorter.
/// Pure structure assembly: the plaintext, signature and certificates stay opaque bytes; nothing is signed,
/// verified, hashed, encrypted, chain/trust/CRL/OCSP-checked, decrypted, executed or fetched, and no private key
/// is read. Every count and byte budget refuses explicitly. NOT_VERIFIED.</summary>
public static class SignedDataBuilder
{
    internal const string Sm3 = "1.2.156.10197.1.401";
    internal const string Sm2Sign = "1.2.156.10197.1.301.1";

    /// <summary>Single-signer convenience overload mirroring upstream signedData(plaintext, signature, certificate).</summary>
    public static byte[] Build(byte[] plaintext, byte[] signature, byte[] certificateDer, SignedDataBuilderLimits? limits = null)
        => Build(plaintext, [new CertSig(signature, certificateDer)], null, limits);

    /// <summary>Multi-signer builder mirroring upstream signedData(plaintext, certSigArr, extCertArr). Returns the
    /// full ContentInfo envelope DER. extraCertificates (e.g. CA certificates) are appended to the certificate set
    /// but produce no SignerInfo.</summary>
    public static byte[] Build(byte[] plaintext, IReadOnlyList<CertSig> signers, IReadOnlyList<byte[]>? extraCertificates = null, SignedDataBuilderLimits? limits = null)
    {
        var l = limits ?? new SignedDataBuilderLimits();
        if (plaintext is null || plaintext.Length == 0) throw new ArgumentException("SignedData plaintext must be non-empty.");
        if (plaintext.Length > l.MaxPlaintextBytes) throw new InvalidDataException("SignedData plaintext byte limit exceeded.");
        if (signers is null || signers.Count == 0) throw new ArgumentException("SignedData requires at least one signer.");
        if (signers.Count > l.MaxSigners) throw new InvalidDataException("SignedData signer count limit exceeded.");
        var extra = extraCertificates ?? [];
        if (extra.Count > l.MaxExtraCertificates) throw new InvalidDataException("SignedData extra certificate count limit exceeded.");

        var x509 = new X509Limits(MaxInputBytes: l.MaxCertificateBytes);
        var certTlvs = new List<byte[]>();
        var issuerSerials = new List<(byte[] Issuer, byte[] Serial)>();
        var totalCertBytes = 0;
        var totalSignatureBytes = 0;
        foreach (var signer in signers)
        {
            if (signer.Signature is null || signer.Signature.Length == 0) throw new ArgumentException("SignedData signature must be non-empty.");
            if (signer.Signature.Length > l.MaxSignatureBytes) throw new InvalidDataException("SignedData signature byte limit exceeded.");
            if (signer.CertificateDer is null || signer.CertificateDer.Length == 0) throw new ArgumentException("SignedData certificate must be non-empty.");
            if (signer.CertificateDer.Length > l.MaxCertificateBytes) throw new InvalidDataException("SignedData certificate byte limit exceeded.");
            totalSignatureBytes += signer.Signature.Length;
            if (totalSignatureBytes > l.MaxTotalSignatureBytes) throw new InvalidDataException("SignedData total signature byte limit exceeded.");
            totalCertBytes += signer.CertificateDer.Length;
            if (totalCertBytes > l.MaxTotalCertificateBytes) throw new InvalidDataException("SignedData total certificate byte limit exceeded.");
            issuerSerials.Add(X509Structure.IssuerAndSerialTlv(signer.CertificateDer, x509));
            certTlvs.Add(signer.CertificateDer);
        }
        foreach (var cert in extra)
        {
            if (cert is null || cert.Length == 0) throw new ArgumentException("SignedData extra certificate must be non-empty.");
            if (cert.Length > l.MaxCertificateBytes) throw new InvalidDataException("SignedData certificate byte limit exceeded.");
            totalCertBytes += cert.Length;
            if (totalCertBytes > l.MaxTotalCertificateBytes) throw new InvalidDataException("SignedData total certificate byte limit exceeded.");
            X509Structure.ParseCertificate(cert, x509);
            certTlvs.Add(cert);
        }

        var digestAlgorithms = DerWriter.Set(AlgorithmIdentifier(Sm3));
        var contentInfo = DerWriter.Sequence(DerWriter.Oid(SignedDataStructure.GmData), DerWriter.ExplicitTag(0, DerWriter.OctetString(plaintext)));
        var certificates = DerWriter.ImplicitSet(0, certTlvs.ToArray());
        var signerInfos = new byte[signers.Count][];
        for (var i = 0; i < signers.Count; i++)
        {
            var (issuer, serial) = issuerSerials[i];
            signerInfos[i] = DerWriter.Sequence(
                DerWriter.Integer([1]),
                DerWriter.Sequence(issuer, serial),
                AlgorithmIdentifier(Sm3),
                AlgorithmIdentifier(Sm2Sign),
                DerWriter.OctetString(signers[i].Signature));
        }
        var signedData = DerWriter.Sequence(
            DerWriter.Integer([1]),
            digestAlgorithms,
            contentInfo,
            certificates,
            DerWriter.Set(signerInfos));
        return DerWriter.Sequence(DerWriter.Oid(SignedDataStructure.GmSignedData), DerWriter.ExplicitTag(0, signedData));
    }

    private static byte[] AlgorithmIdentifier(string oid) => DerWriter.Sequence(DerWriter.Oid(oid));
}