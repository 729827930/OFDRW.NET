using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Ofdrw.Packaging;

namespace Ofdrw.Tool;

/// <summary>Hash algorithms supported by pure .NET BCL international CMS <c>SignedData</c> signing.</summary>
public enum OfdCmsHashAlgorithm
{
    /// <summary>SHA-256 (OID <c>2.16.840.1.101.3.4.2.1</c>).</summary>
    Sha256 = 0,
    /// <summary>SHA-384 (OID <c>2.16.840.1.101.3.4.2.2</c>).</summary>
    Sha384 = 1,
    /// <summary>SHA-512 (OID <c>2.16.840.1.101.3.4.2.3</c>).</summary>
    Sha512 = 2
}

/// <summary>RSA signature padding scheme for CMS <c>SignedData</c> signatures.</summary>
public enum OfdRsaSignaturePaddingMode
{
    /// <summary>RSASSA-PKCS1-v1_5 padding.</summary>
    Pkcs1 = 0,
    /// <summary>RSASSA-PSS padding (RFC 4055, salt length equal to digest length).</summary>
    Pss = 1
}

/// <summary>Signing container options for RSA (PKCS#1 v1.5 or PSS) CMS <c>SignedData</c> OFD signatures.</summary>
/// <param name="PrivateKey">Caller-owned RSA private key instance (not disposed by the signer).</param>
/// <param name="CertificateDer">DER-encoded X.509 signing certificate matching <paramref name="PrivateKey"/>.</param>
/// <param name="HashAlgorithm">Hash algorithm used for the attached digest and signature.</param>
/// <param name="PaddingMode">RSA padding mode (PKCS#1 v1.5 or PSS).</param>
/// <param name="ExtraCertificates">Optional additional DER-encoded CA/intermediate certificates embedded in <c>SignedData</c>.</param>
public sealed record OfdRsaSignContainerOptions(
    RSA PrivateKey,
    byte[] CertificateDer,
    OfdCmsHashAlgorithm HashAlgorithm = OfdCmsHashAlgorithm.Sha256,
    OfdRsaSignaturePaddingMode PaddingMode = OfdRsaSignaturePaddingMode.Pkcs1,
    IReadOnlyList<byte[]>? ExtraCertificates = null) : OfdSignContainerOptions;

/// <summary>Signing container options for ECDSA (P-256 / P-384 / P-521) CMS <c>SignedData</c> OFD signatures.</summary>
/// <param name="PrivateKey">Caller-owned ECDSA private key instance (not disposed by the signer).</param>
/// <param name="CertificateDer">DER-encoded X.509 signing certificate matching <paramref name="PrivateKey"/>.</param>
/// <param name="HashAlgorithm">Hash algorithm used for the attached digest and signature.</param>
/// <param name="ExtraCertificates">Optional additional DER-encoded CA/intermediate certificates embedded in <c>SignedData</c>.</param>
public sealed record OfdEcdsaSignContainerOptions(
    ECDsa PrivateKey,
    byte[] CertificateDer,
    OfdCmsHashAlgorithm HashAlgorithm = OfdCmsHashAlgorithm.Sha256,
    IReadOnlyList<byte[]>? ExtraCertificates = null) : OfdSignContainerOptions;

/// <summary>Pluggable external CMS signer container (HSM/KMS/remote) that signs the attached digest bytes
/// without exposing raw RSA/ECDSA private keys to <see cref="OfdDocumentSigning"/>.</summary>
/// <param name="CertificateDer">DER-encoded X.509 signing certificate.</param>
/// <param name="SignAttachedDigest">Callback receiving the raw digest bytes and returning the DER/RSA signature bytes.</param>
/// <param name="SignatureAlgorithmOid">Signature algorithm OID (e.g. <c>1.2.840.113549.1.1.11</c>, <c>1.2.840.113549.1.1.10</c>, or <c>1.2.840.10045.4.3.2</c>).</param>
/// <param name="HashAlgorithm">Hash algorithm matching <paramref name="SignatureAlgorithmOid"/>.</param>
/// <param name="ExtraCertificates">Optional additional DER-encoded CA/intermediate certificates.</param>
/// <param name="SignatureAlgorithmParametersDer">Optional DER-encoded parameters for <c>AlgorithmIdentifier</c> (e.g. RSASSA-PSS-params).</param>
public sealed record OfdExternalCmsSignContainerOptions(
    byte[] CertificateDer,
    Func<byte[], byte[]> SignAttachedDigest,
    string SignatureAlgorithmOid,
    OfdCmsHashAlgorithm HashAlgorithm = OfdCmsHashAlgorithm.Sha256,
    IReadOnlyList<byte[]>? ExtraCertificates = null,
    byte[]? SignatureAlgorithmParametersDer = null) : OfdSignContainerOptions;

/// <summary>
/// Pure .NET BCL international CMS <c>SignedData</c> (RFC 5652 / PKCS#7) signing helpers for RSA (PKCS#1 v1.5 / PSS)
/// and ECDSA (P-256 / P-384 / P-521), plus PKCS#12 and PEM convenience loaders. Existing SM2/SES paths stay unchanged.
/// </summary>
public static class OfdInternationalSigning
{
    private const string RsaEncryptionOid = "1.2.840.113549.1.1.1";
    private const string Mgf1Oid = "1.2.840.113549.1.1.8";
    private const string RsaPssOid = "1.2.840.113549.1.1.10";
    private const string IdEcPublicKeyOid = "1.2.840.10045.2.1";
    private const string Sm2CurveOid = "1.2.156.10197.1.301";

    /// <summary>Returns the ASN.1 OID for the selected CMS hash algorithm.</summary>
    public static string DigestOid(OfdCmsHashAlgorithm hash) => hash switch
    {
        OfdCmsHashAlgorithm.Sha256 => SignedDataVerifier.Sha256,
        OfdCmsHashAlgorithm.Sha384 => SignedDataVerifier.Sha384,
        OfdCmsHashAlgorithm.Sha512 => SignedDataVerifier.Sha512,
        _ => throw new ArgumentOutOfRangeException(nameof(hash))
    };

    /// <summary>Returns the OFD <c>References/@CheckMethod</c> name for the selected hash algorithm.</summary>
    public static string CheckMethodName(OfdCmsHashAlgorithm hash) => hash switch
    {
        OfdCmsHashAlgorithm.Sha256 => "SHA-256",
        OfdCmsHashAlgorithm.Sha384 => "SHA-384",
        OfdCmsHashAlgorithm.Sha512 => "SHA-512",
        _ => throw new ArgumentOutOfRangeException(nameof(hash))
    };

    /// <summary>Returns the BCL <see cref="HashAlgorithmName"/> for the selected CMS hash algorithm.</summary>
    public static HashAlgorithmName ToHashAlgorithmName(OfdCmsHashAlgorithm hash) => hash switch
    {
        OfdCmsHashAlgorithm.Sha256 => HashAlgorithmName.SHA256,
        OfdCmsHashAlgorithm.Sha384 => HashAlgorithmName.SHA384,
        OfdCmsHashAlgorithm.Sha512 => HashAlgorithmName.SHA512,
        _ => throw new ArgumentOutOfRangeException(nameof(hash))
    };

    /// <summary>Returns the ASN.1 signature algorithm OID for RSA with the selected hash and padding mode.</summary>
    public static string RsaSignatureAlgorithmOid(OfdCmsHashAlgorithm hash, OfdRsaSignaturePaddingMode padding) =>
        padding == OfdRsaSignaturePaddingMode.Pss
            ? RsaPssOid
            : hash switch
            {
                OfdCmsHashAlgorithm.Sha256 => "1.2.840.113549.1.1.11",
                OfdCmsHashAlgorithm.Sha384 => "1.2.840.113549.1.1.12",
                OfdCmsHashAlgorithm.Sha512 => "1.2.840.113549.1.1.13",
                _ => throw new ArgumentOutOfRangeException(nameof(hash))
            };

    /// <summary>Returns the ASN.1 signature algorithm OID for ECDSA with the selected hash algorithm.</summary>
    public static string EcdsaSignatureAlgorithmOid(OfdCmsHashAlgorithm hash) => hash switch
    {
        OfdCmsHashAlgorithm.Sha256 => "1.2.840.10045.4.3.2",
        OfdCmsHashAlgorithm.Sha384 => "1.2.840.10045.4.3.3",
        OfdCmsHashAlgorithm.Sha512 => "1.2.840.10045.4.3.4",
        _ => throw new ArgumentOutOfRangeException(nameof(hash))
    };

    /// <summary>Builds RFC 4055 <c>RSASSA-PSS-params</c> DER matching .NET BCL <see cref="RSASignaturePadding.Pss"/> (saltLength == digest length).</summary>
    public static byte[] BuildRsaPssParamsDer(OfdCmsHashAlgorithm hash)
    {
        var digestOid = DigestOid(hash);
        var saltLen = hash switch
        {
            OfdCmsHashAlgorithm.Sha256 => (byte)32,
            OfdCmsHashAlgorithm.Sha384 => (byte)48,
            OfdCmsHashAlgorithm.Sha512 => (byte)64,
            _ => throw new ArgumentOutOfRangeException(nameof(hash))
        };
        var hashAlgId = DerWriter.Sequence(DerWriter.Oid(digestOid), DerWriter.Null());
        var mgf1AlgId = DerWriter.Sequence(DerWriter.Oid(Mgf1Oid), hashAlgId);
        return DerWriter.Sequence(
            DerWriter.ExplicitTag(0, hashAlgId),
            DerWriter.ExplicitTag(1, mgf1AlgId),
            DerWriter.ExplicitTag(2, DerWriter.Integer([saltLen])));
    }

    /// <summary>Signs an OFD package using an RSA or ECDSA PKCS#12 (<c>.pfx</c>/<c>.p12</c>) bundle without touching OS certificate stores.</summary>
    public static OfdDocumentSignResult SignWithPkcs12(
        byte[] ofdBytes,
        byte[] pfxBytes,
        string? password,
        OfdCmsHashAlgorithm hashAlgorithm = OfdCmsHashAlgorithm.Sha256,
        OfdRsaSignaturePaddingMode rsaPadding = OfdRsaSignaturePaddingMode.Pkcs1,
        IReadOnlyList<OfdStampAnnotSpec>? stampAnnots = null,
        OfdSignMode signMode = OfdSignMode.WholeProtected,
        string? signatureDateTime = null)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        ArgumentNullException.ThrowIfNull(pfxBytes);

#if NET9_0_OR_GREATER
        var collection = X509CertificateLoader.LoadPkcs12Collection(pfxBytes, password, X509KeyStorageFlags.EphemeralKeySet);
#else
        var collection = new X509Certificate2Collection();
        collection.Import(pfxBytes, password, X509KeyStorageFlags.EphemeralKeySet);
#endif
        try
        {
            X509Certificate2? leaf = null;
            var extras = new List<byte[]>();
            foreach (var cert in collection)
            {
                if (leaf is null && cert.HasPrivateKey) leaf = cert;
                else extras.Add(cert.RawData);
            }
            if (leaf is null)
                throw new InvalidDataException("PKCS#12 bundle contains no certificate with an associated private key.");

            var leafDer = leaf.RawData;
            using var rsa = leaf.GetRSAPrivateKey();
            if (rsa is not null)
            {
                var container = new OfdRsaSignContainerOptions(rsa, leafDer, hashAlgorithm, rsaPadding, extras);
                return SignCore(ofdBytes, container, hashAlgorithm, stampAnnots, signMode, signatureDateTime);
            }

            using var ecdsa = leaf.GetECDsaPrivateKey();
            if (ecdsa is not null)
            {
                var container = new OfdEcdsaSignContainerOptions(ecdsa, leafDer, hashAlgorithm, extras);
                return SignCore(ofdBytes, container, hashAlgorithm, stampAnnots, signMode, signatureDateTime);
            }

            throw new NotSupportedException("PKCS#12 private key must be RSA or ECDSA (for SM2 use OfdToolkit.SignWithPkcs12).");
        }
        finally
        {
            foreach (var cert in collection) cert.Dispose();
        }
    }

    /// <summary>Signs an OFD package using a PEM-encoded RSA or ECDSA private key and X.509 certificate chain.</summary>
    public static OfdDocumentSignResult SignWithPem(
        byte[] ofdBytes,
        string privateKeyPem,
        string certificatePem,
        OfdCmsHashAlgorithm hashAlgorithm = OfdCmsHashAlgorithm.Sha256,
        OfdRsaSignaturePaddingMode rsaPadding = OfdRsaSignaturePaddingMode.Pkcs1,
        IReadOnlyList<OfdStampAnnotSpec>? stampAnnots = null,
        OfdSignMode signMode = OfdSignMode.WholeProtected,
        string? signatureDateTime = null,
        string? privateKeyPassword = null)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        if (string.IsNullOrWhiteSpace(privateKeyPem)) throw new ArgumentException("Private key PEM is required.", nameof(privateKeyPem));
        if (string.IsNullOrWhiteSpace(certificatePem)) throw new ArgumentException("Certificate PEM is required.", nameof(certificatePem));

        var certs = PemLoader.LoadCertificatesFromPem(certificatePem);
        var leafDer = certs[0];
        var extras = certs.Count > 1 ? certs.Skip(1).ToArray() : null;
        var parsedLeaf = X509Structure.ParseCertificate(leafDer);
        var keyAlgOid = parsedLeaf.Tbs.SubjectPublicKeyInfo.Algorithm.Algorithm;

        if (keyAlgOid == RsaEncryptionOid)
        {
            using var rsa = RSA.Create();
            if (privateKeyPassword is not null) rsa.ImportFromEncryptedPem(privateKeyPem, privateKeyPassword);
            else rsa.ImportFromPem(privateKeyPem);
            var container = new OfdRsaSignContainerOptions(rsa, leafDer, hashAlgorithm, rsaPadding, extras);
            return SignCore(ofdBytes, container, hashAlgorithm, stampAnnots, signMode, signatureDateTime);
        }

        if (keyAlgOid == IdEcPublicKeyOid)
        {
            var curveOid = TryDecodeParamOid(parsedLeaf.Tbs.SubjectPublicKeyInfo.Algorithm.Parameters);
            if (curveOid == Sm2CurveOid)
                throw new NotSupportedException("SM2 PEM keys must use OfdToolkit.SignWithPem.");
            using var ecdsa = ECDsa.Create();
            if (privateKeyPassword is not null) ecdsa.ImportFromEncryptedPem(privateKeyPem, privateKeyPassword);
            else ecdsa.ImportFromPem(privateKeyPem);
            var container = new OfdEcdsaSignContainerOptions(ecdsa, leafDer, hashAlgorithm, extras);
            return SignCore(ofdBytes, container, hashAlgorithm, stampAnnots, signMode, signatureDateTime);
        }

        if (keyAlgOid == Sm2CurveOid)
            throw new NotSupportedException("SM2 PEM keys must use OfdToolkit.SignWithPem.");

        throw new NotSupportedException($"Unsupported certificate public key algorithm '{keyAlgOid}' for international CMS signing.");
    }

    internal static string? TryResolveSignatureMethodOid(OfdSignContainerOptions container) => container switch
    {
        OfdRsaSignContainerOptions rsa => RsaSignatureAlgorithmOid(rsa.HashAlgorithm, rsa.PaddingMode),
        OfdEcdsaSignContainerOptions ec => EcdsaSignatureAlgorithmOid(ec.HashAlgorithm),
        OfdExternalCmsSignContainerOptions ext => ext.SignatureAlgorithmOid,
        _ => null
    };

    internal static (string ContainerKind, byte[] SignedValueBytes) SignDescription(
        byte[] descriptionBytes,
        OfdSignContainerOptions container,
        OfdDocumentSigningLimits limits)
    {
        var builderLimits = new SignedDataBuilderLimits(
            MaxPlaintextBytes: (int)Math.Clamp(limits.MaxPartBytes, 1, 64L * 1024 * 1024),
            MaxCertificateBytes: (int)Math.Clamp(limits.MaxSignedValueBytes, 1, 64L * 1024 * 1024));

        if (container is OfdRsaSignContainerOptions rsaOpts)
        {
            ArgumentNullException.ThrowIfNull(rsaOpts.PrivateKey);
            ArgumentNullException.ThrowIfNull(rsaOpts.CertificateDer);
            var digestOid = DigestOid(rsaOpts.HashAlgorithm);
            var hashAlg = ToHashAlgorithmName(rsaOpts.HashAlgorithm);
            var attached = ComputeHash(rsaOpts.HashAlgorithm, descriptionBytes);
            var padding = rsaOpts.PaddingMode == OfdRsaSignaturePaddingMode.Pss
                ? RSASignaturePadding.Pss
                : RSASignaturePadding.Pkcs1;
            var sigBytes = rsaOpts.PrivateKey.SignData(attached, hashAlg, padding);
            var sigOid = RsaSignatureAlgorithmOid(rsaOpts.HashAlgorithm, rsaOpts.PaddingMode);
            var sigParams = rsaOpts.PaddingMode == OfdRsaSignaturePaddingMode.Pss
                ? BuildRsaPssParamsDer(rsaOpts.HashAlgorithm)
                : null;
            var der = BuildCmsSignedData(attached, sigBytes, rsaOpts.CertificateDer, digestOid, sigOid, sigParams, rsaOpts.ExtraCertificates, builderLimits);
            var kind = rsaOpts.PaddingMode == OfdRsaSignaturePaddingMode.Pss ? "CMS-RSA-PSS" : "CMS-RSA";
            return (kind, der);
        }

        if (container is OfdEcdsaSignContainerOptions ecOpts)
        {
            ArgumentNullException.ThrowIfNull(ecOpts.PrivateKey);
            ArgumentNullException.ThrowIfNull(ecOpts.CertificateDer);
            var digestOid = DigestOid(ecOpts.HashAlgorithm);
            var hashAlg = ToHashAlgorithmName(ecOpts.HashAlgorithm);
            var attached = ComputeHash(ecOpts.HashAlgorithm, descriptionBytes);
            var sigBytes = ecOpts.PrivateKey.SignData(attached, hashAlg, DSASignatureFormat.Rfc3279DerSequence);
            var sigOid = EcdsaSignatureAlgorithmOid(ecOpts.HashAlgorithm);
            var der = BuildCmsSignedData(attached, sigBytes, ecOpts.CertificateDer, digestOid, sigOid, null, ecOpts.ExtraCertificates, builderLimits);
            return ("CMS-ECDSA", der);
        }

        if (container is OfdExternalCmsSignContainerOptions extOpts)
        {
            ArgumentNullException.ThrowIfNull(extOpts.CertificateDer);
            ArgumentNullException.ThrowIfNull(extOpts.SignAttachedDigest);
            if (string.IsNullOrWhiteSpace(extOpts.SignatureAlgorithmOid))
                throw new ArgumentException("SignatureAlgorithmOid is required.", nameof(container));
            var digestOid = DigestOid(extOpts.HashAlgorithm);
            var attached = ComputeHash(extOpts.HashAlgorithm, descriptionBytes);
            var sigBytes = extOpts.SignAttachedDigest((byte[])attached.Clone())
                ?? throw new InvalidDataException("External CMS signer returned null signature bytes.");
            var sigParams = extOpts.SignatureAlgorithmParametersDer
                ?? (extOpts.SignatureAlgorithmOid == RsaPssOid ? BuildRsaPssParamsDer(extOpts.HashAlgorithm) : null);
            var der = BuildCmsSignedData(attached, sigBytes, extOpts.CertificateDer, digestOid, extOpts.SignatureAlgorithmOid, sigParams, extOpts.ExtraCertificates, builderLimits);
            var kind = extOpts.SignatureAlgorithmOid == RsaPssOid ? "CMS-RSA-PSS"
                : extOpts.SignatureAlgorithmOid.StartsWith("1.2.840.113549.1.1.", StringComparison.Ordinal) ? "CMS-RSA"
                : extOpts.SignatureAlgorithmOid.StartsWith("1.2.840.10045.4.", StringComparison.Ordinal) ? "CMS-ECDSA"
                : "CMS-EXTERNAL";
            return (kind, der);
        }

        throw new NotSupportedException("Unsupported international signing container options.");
    }

    internal static string ClassifyCmsContainerKind(SignedDataEnvelope env)
    {
        if (env.IsGmOid) return "GBT35275";
        var sigOid = env.SignedData.SignerInfos.Count > 0
            ? env.SignedData.SignerInfos[0].DigestEncryptionAlgorithm.Algorithm
            : "";
        if (sigOid == RsaPssOid) return "CMS-RSA-PSS";
        if (sigOid == RsaEncryptionOid || sigOid.StartsWith("1.2.840.113549.1.1.", StringComparison.Ordinal)) return "CMS-RSA";
        if (sigOid == IdEcPublicKeyOid || sigOid.StartsWith("1.2.840.10045.4.", StringComparison.Ordinal)) return "CMS-ECDSA";
        return "CMS";
    }

    internal static byte[] BuildCmsSignedData(
        byte[] attachedDigest,
        byte[] signatureBytes,
        byte[] signerCertificateDer,
        string digestOid,
        string signatureAlgorithmOid,
        byte[]? signatureAlgorithmParametersDer,
        IReadOnlyList<byte[]>? extraCertificates,
        SignedDataBuilderLimits limits)
    {
        if (attachedDigest.Length == 0 || attachedDigest.Length > limits.MaxPlaintextBytes)
            throw new InvalidDataException("CMS attached digest length out of bounds.");
        if (signatureBytes.Length == 0 || signatureBytes.Length > limits.MaxSignatureBytes)
            throw new InvalidDataException("CMS signature byte length out of bounds.");
        if (signerCertificateDer.Length == 0 || signerCertificateDer.Length > limits.MaxCertificateBytes)
            throw new InvalidDataException("CMS signer certificate byte length out of bounds.");

        var extras = extraCertificates ?? [];
        if (extras.Count > limits.MaxExtraCertificates)
            throw new InvalidDataException("CMS extra certificate count limit exceeded.");

        var x509Limits = new X509Limits(MaxInputBytes: limits.MaxCertificateBytes);
        var (issuerTlv, serialTlv) = X509Structure.IssuerAndSerialTlv(signerCertificateDer, x509Limits);

        var certTlvs = new List<byte[]>(1 + extras.Count) { signerCertificateDer };
        var totalCertBytes = signerCertificateDer.Length;
        foreach (var cert in extras)
        {
            if (cert is null || cert.Length == 0 || cert.Length > limits.MaxCertificateBytes)
                throw new InvalidDataException("CMS extra certificate byte length out of bounds.");
            totalCertBytes += cert.Length;
            if (totalCertBytes > limits.MaxTotalCertificateBytes)
                throw new InvalidDataException("CMS total certificate byte limit exceeded.");
            X509Structure.ParseCertificate(cert, x509Limits);
            certTlvs.Add(cert);
        }

        var digestAlgId = DerWriter.Sequence(DerWriter.Oid(digestOid), DerWriter.Null());
        var sigAlgId = signatureAlgorithmParametersDer is { Length: > 0 }
            ? DerWriter.Sequence(DerWriter.Oid(signatureAlgorithmOid), signatureAlgorithmParametersDer)
            : (signatureAlgorithmOid.StartsWith("1.2.840.113549.1.1.", StringComparison.Ordinal)
                ? DerWriter.Sequence(DerWriter.Oid(signatureAlgorithmOid), DerWriter.Null())
                : DerWriter.Sequence(DerWriter.Oid(signatureAlgorithmOid)));

        var contentInfo = DerWriter.Sequence(
            DerWriter.Oid(SignedDataStructure.Pkcs7Data),
            DerWriter.ExplicitTag(0, DerWriter.OctetString(attachedDigest)));

        var signerInfo = DerWriter.Sequence(
            DerWriter.Integer([1]),
            DerWriter.Sequence(issuerTlv, serialTlv),
            digestAlgId,
            sigAlgId,
            DerWriter.OctetString(signatureBytes));

        var signedData = DerWriter.Sequence(
            DerWriter.Integer([1]),
            DerWriter.Set(digestAlgId),
            contentInfo,
            DerWriter.ImplicitSet(0, certTlvs.ToArray()),
            DerWriter.Set(signerInfo));

        return DerWriter.Sequence(
            DerWriter.Oid(SignedDataStructure.Pkcs7SignedData),
            DerWriter.ExplicitTag(0, signedData));
    }

    private static OfdDocumentSignResult SignCore(
        byte[] ofdBytes,
        OfdSignContainerOptions container,
        OfdCmsHashAlgorithm hashAlgorithm,
        IReadOnlyList<OfdStampAnnotSpec>? stampAnnots,
        OfdSignMode signMode,
        string? signatureDateTime)
    {
        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        return OfdDocumentSigning.Sign(pkg, new OfdDocumentSignOptions(
            container,
            CheckMethod: CheckMethodName(hashAlgorithm),
            SignatureDateTime: signatureDateTime,
            StampAnnots: stampAnnots)
        {
            SignMode = signMode
        });
    }

    private static byte[] ComputeHash(OfdCmsHashAlgorithm hash, byte[] data) => hash switch
    {
        OfdCmsHashAlgorithm.Sha256 => SHA256.HashData(data),
        OfdCmsHashAlgorithm.Sha384 => SHA384.HashData(data),
        OfdCmsHashAlgorithm.Sha512 => SHA512.HashData(data),
        _ => throw new ArgumentOutOfRangeException(nameof(hash))
    };

    private static string? TryDecodeParamOid(byte[]? rawParam)
    {
        if (rawParam is null || rawParam.Length == 0) return null;
        try
        {
            var node = DerReader.Parse(rawParam, new DerLimits(256, 2, 4, 8));
            return node.Tag == 0x06 ? X509Structure.Oid(node) : null;
        }
        catch (InvalidDataException) { return null; }
    }
}
