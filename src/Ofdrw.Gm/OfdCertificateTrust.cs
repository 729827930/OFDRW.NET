using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Ofdrw.Tool;

/// <summary>Budgets for bounded PEM parsing; every limit refuses explicitly.</summary>
public sealed record PemLimits(
    int MaxPemBytes = 2 * 1024 * 1024,
    int MaxBlocks = 64,
    int MaxDecodedBytes = 1024 * 1024);

/// <summary>Decoded private key scalar and optional embedded SM2 public key extracted from PEM.</summary>
public sealed record PemPrivateKeyResult(byte[] PrivateKey, byte[]? PublicKey, string Format);

/// <summary>Bounded RFC 7468 PEM loader &amp; exporter for certificates, CRLs, SPKI public keys, and
/// PKCS#8/SEC1 SM2/EC private keys. Does not touch OS certificate stores, PFX stores, or encrypted
/// PKCS#8 wrappers.</summary>
public static class PemLoader
{
    public const string IdEcPublicKey = "1.2.840.10045.2.1";
    public const string Sm2CurveOid = "1.2.156.10197.1.301";

    public static IReadOnlyList<byte[]> LoadCertificatesFromPem(string pemText, PemLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        var blocks = ParsePemBlocks(pemText, l);
        var list = new List<byte[]>();
        foreach (var (label, data) in blocks)
        {
            if (label != "CERTIFICATE") continue;
            _ = X509Structure.ParseCertificate(data);
            list.Add(data);
        }
        if (list.Count == 0) throw new InvalidDataException("PEM input contains no CERTIFICATE block.");
        return Array.AsReadOnly(list.ToArray());
    }

    public static IReadOnlyList<byte[]> LoadCrlsFromPem(string pemText, PemLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        var blocks = ParsePemBlocks(pemText, l);
        var list = new List<byte[]>();
        foreach (var (label, data) in blocks)
        {
            if (label != "X509 CRL") continue;
            _ = OfdCertificateTrust.ParseCrl(data);
            list.Add(data);
        }
        if (list.Count == 0) throw new InvalidDataException("PEM input contains no X509 CRL block.");
        return Array.AsReadOnly(list.ToArray());
    }

    public static byte[] LoadPublicKeyFromPem(string pemText, PemLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        var blocks = ParsePemBlocks(pemText, l);
        foreach (var (label, data) in blocks)
        {
            if (label != "PUBLIC KEY") continue;
            var root = DerReader.Parse(data, new DerLimits(l.MaxDecodedBytes, 8, 16, 64));
            if (root.Tag != 0x30 || root.Children is null || root.Children.Length != 2)
                throw new InvalidDataException("Malformed SubjectPublicKeyInfo DER.");
            var algSeq = root.Children[0];
            if (algSeq.Tag != 0x30 || algSeq.Children is null || algSeq.Children.Length < 1 || algSeq.Children[0].Tag != 0x06)
                throw new InvalidDataException("Malformed SPKI AlgorithmIdentifier.");
            var oid = DecodeOid(algSeq.Children[0].Content);
            if (oid is not (IdEcPublicKey or Sm2CurveOid))
                throw new NotSupportedException($"Unsupported SPKI algorithm '{oid}'; SM2/EC required.");
            if (oid == IdEcPublicKey)
            {
                if (algSeq.Children.Length < 2 || algSeq.Children[1].Tag != 0x06)
                    throw new NotSupportedException("SPKI using id-ecPublicKey must specify the explicit SM2 curve OID.");
                var curveOid = DecodeOid(algSeq.Children[1].Content);
                if (curveOid != Sm2CurveOid)
                    throw new NotSupportedException($"Unsupported EC curve '{curveOid}'; SM2 curve ({Sm2CurveOid}) required.");
            }
            else if (algSeq.Children.Length >= 2 && algSeq.Children[1].Tag == 0x06)
            {
                var curveOid = DecodeOid(algSeq.Children[1].Content);
                if (curveOid != Sm2CurveOid)
                    throw new NotSupportedException($"Unsupported EC curve '{curveOid}'; SM2 curve ({Sm2CurveOid}) required.");
            }
            var bitNode = root.Children[1];
            if (bitNode.Tag != 0x03 || bitNode.Content.Length < 2 || bitNode.Content[0] != 0x00)
                throw new InvalidDataException("Malformed SPKI public key BIT STRING.");
            var pub = bitNode.Content[1..].ToArray();
            if (pub.Length != Sm2Signature.PublicKeySize || pub[0] != 0x04)
                throw new InvalidDataException("SPKI public key must be a 65-byte uncompressed SM2 point.");
            return pub;
        }
        throw new InvalidDataException("PEM input contains no PUBLIC KEY block.");
    }

    public static PemPrivateKeyResult LoadPrivateKeyFromPem(string pemText, PemLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        var blocks = ParsePemBlocks(pemText, l);
        foreach (var (label, data) in blocks)
        {
            if (label == "ENCRYPTED PRIVATE KEY")
                throw new NotSupportedException("Encrypted PKCS#8 PEM private keys are not supported; supply unencrypted PKCS#8 or SEC1 EC key.");
            if (label == "PRIVATE KEY") return ParsePkcs8Der(data, l);
            if (label == "EC PRIVATE KEY")
            {
                var (scalar, pub) = ParseSec1EcPrivateKey(data, requireSm2CurveIfPresent: true, l);
                return new PemPrivateKeyResult(scalar, pub, "SEC1");
            }
        }
        throw new InvalidDataException("PEM input contains no supported PRIVATE KEY or EC PRIVATE KEY block.");
    }

    internal static PemPrivateKeyResult ParsePkcs8Der(byte[] data, PemLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        // PKCS#8 OneAsymmetricKey ::= SEQUENCE { version INTEGER, privateKeyAlgorithm AlgId, privateKey OCTET STRING, ... }
        var root = DerReader.Parse(data, new DerLimits(l.MaxDecodedBytes, 10, 32, 128));
        if (root.Tag != 0x30 || root.Children is null || root.Children.Length < 3)
            throw new InvalidDataException("Malformed PKCS#8 PrivateKeyInfo DER.");
        if (root.Children[1].Tag != 0x30 || root.Children[1].Children is null || root.Children[1].Children!.Length < 1)
            throw new InvalidDataException("Malformed PKCS#8 AlgorithmIdentifier.");
        var alg = root.Children[1].Children!;
        var oid = DecodeOid(alg[0].Content);
        if (oid is not (IdEcPublicKey or Sm2CurveOid))
            throw new NotSupportedException($"Unsupported private key algorithm '{oid}'; SM2/EC required.");
        if (oid == IdEcPublicKey)
        {
            if (alg.Length < 2 || alg[1].Tag != 0x06)
                throw new NotSupportedException("PKCS#8 private key using id-ecPublicKey must specify the explicit SM2 curve OID.");
            var curve = DecodeOid(alg[1].Content);
            if (curve != Sm2CurveOid)
                throw new NotSupportedException($"Unsupported EC curve '{curve}'; SM2 curve required.");
        }
        else if (alg.Length >= 2 && alg[1].Tag == 0x06)
        {
            var curve = DecodeOid(alg[1].Content);
            if (curve != Sm2CurveOid)
                throw new NotSupportedException($"Unsupported EC curve '{curve}'; SM2 curve required.");
        }
        if (root.Children[2].Tag != 0x04)
            throw new InvalidDataException("Malformed PKCS#8 privateKey OCTET STRING.");
        var (scalar, pub) = ParseSec1EcPrivateKey(root.Children[2].Content.ToArray(), requireSm2CurveIfPresent: true, l);
        return new PemPrivateKeyResult(scalar, pub, "PKCS8");
    }

    public static string ExportCertificatePem(byte[] certDer)
    {
        ArgumentNullException.ThrowIfNull(certDer);
        _ = X509Structure.ParseCertificate(certDer);
        return EncodePem("CERTIFICATE", certDer);
    }

    public static string ExportCrlPem(byte[] crlDer)
    {
        ArgumentNullException.ThrowIfNull(crlDer);
        _ = OfdCertificateTrust.ParseCrl(crlDer);
        return EncodePem("X509 CRL", crlDer);
    }

    public static string ExportPublicKeyPem(byte[] pub65)
    {
        ArgumentNullException.ThrowIfNull(pub65);
        if (pub65.Length != Sm2Signature.PublicKeySize || pub65[0] != 0x04)
            throw new ArgumentException("SM2 public key must be 65 uncompressed bytes.", nameof(pub65));
        var spki = DerWriter.Sequence(DerWriter.Sequence(DerWriter.Oid(IdEcPublicKey), DerWriter.Oid(Sm2CurveOid)), DerWriter.BitString(pub65));
        return EncodePem("PUBLIC KEY", spki);
    }

    public static string ExportPrivateKeyPkcs8Pem(byte[] privateKey32, byte[]? publicKey65 = null)
        => EncodePem("PRIVATE KEY", EncodePkcs8Der(privateKey32, publicKey65));

    internal static byte[] EncodePkcs8Der(byte[] privateKey32, byte[]? publicKey65 = null)
    {
        ArgumentNullException.ThrowIfNull(privateKey32);
        if (privateKey32.Length != Sm2Signature.FieldSize)
            throw new ArgumentException("SM2 private key must be 32 bytes.", nameof(privateKey32));
        var derivedPub = publicKey65 ?? Sm2Signature.DerivePublicKey(privateKey32);
        var ecPriv = DerWriter.Sequence(
            DerWriter.Integer([0x01]),
            DerWriter.OctetString(privateKey32),
            DerWriter.ExplicitTag(0, DerWriter.Oid(Sm2CurveOid)),
            DerWriter.ExplicitTag(1, DerWriter.BitString(derivedPub)));
        return DerWriter.Sequence(
            DerWriter.Integer([0x00]),
            DerWriter.Sequence(DerWriter.Oid(IdEcPublicKey), DerWriter.Oid(Sm2CurveOid)),
            DerWriter.OctetString(ecPriv));
    }

    private static (byte[] Scalar, byte[]? PublicKey) ParseSec1EcPrivateKey(byte[] sec1Der, bool requireSm2CurveIfPresent, PemLimits l)
    {
        var ec = DerReader.Parse(sec1Der, new DerLimits(l.MaxDecodedBytes, 8, 16, 64));
        if (ec.Tag != 0x30 || ec.Children is null || ec.Children.Length < 2)
            throw new InvalidDataException("Malformed SEC1 ECPrivateKey structure.");
        if (ec.Children[0].Tag != 0x02 || ec.Children[0].Content.Length != 1 || ec.Children[0].Content[0] != 0x01)
            throw new InvalidDataException("ECPrivateKey version must be 1.");
        if (ec.Children[1].Tag != 0x04)
            throw new InvalidDataException("ECPrivateKey missing privateKey OCTET STRING.");
        var rawScalar = ec.Children[1].Content;
        if (rawScalar.Length is < 1 or > Sm2Signature.FieldSize)
            throw new InvalidDataException("SM2 privateKey scalar must be 1..32 bytes.");
        var scalar = new byte[Sm2Signature.FieldSize];
        rawScalar.CopyTo(scalar.AsSpan(Sm2Signature.FieldSize - rawScalar.Length));
        if (scalar.All(b => b == 0))
            throw new InvalidDataException("SM2 privateKey scalar cannot be zero.");

        byte[]? pub = null;
        for (var i = 2; i < ec.Children.Length; i++)
        {
            var c = ec.Children[i];
            if (c.Tag == 0xA0 && c.Children is { Length: 1 } && c.Children[0].Tag == 0x06)
            {
                var curve = DecodeOid(c.Children[0].Content);
                if (requireSm2CurveIfPresent && curve != Sm2CurveOid)
                    throw new NotSupportedException($"Unsupported EC curve '{curve}'; SM2 curve ({Sm2CurveOid}) required.");
            }
            else if (c.Tag == 0xA1 && c.Children is { Length: 1 } && c.Children[0].Tag == 0x03)
            {
                var bit = c.Children[0].Content;
                if (bit.Length >= 2 && bit[0] == 0x00)
                {
                    var candidate = bit[1..].ToArray();
                    if (candidate.Length == Sm2Signature.PublicKeySize && candidate[0] == 0x04)
                        pub = candidate;
                }
            }
        }
        return (scalar, pub);
    }

    private static IReadOnlyList<(string Label, byte[] Data)> ParsePemBlocks(string pemText, PemLimits l)
    {
        ArgumentNullException.ThrowIfNull(pemText);
        if (pemText.Length == 0 || pemText.Length > l.MaxPemBytes)
            throw new InvalidDataException($"PEM text must be 1..{l.MaxPemBytes} characters.");
        var blocks = new List<(string Label, byte[] Data)>();
        var pos = 0;
        while (PemEncoding.TryFind(pemText.AsSpan(pos), out var fields))
        {
            if (blocks.Count >= l.MaxBlocks)
                throw new InvalidDataException($"PEM block count exceeds MaxBlocks ({l.MaxBlocks}).");
            var label = pemText.AsSpan(pos)[fields.Label].ToString();
            var b64Span = pemText.AsSpan(pos)[fields.Base64Data];
            var decodedLen = fields.DecodedDataLength;
            if (decodedLen <= 0 || decodedLen > l.MaxDecodedBytes)
                throw new InvalidDataException($"PEM decoded payload length {decodedLen} out of bounds.");
            var bytes = new byte[decodedLen];
            if (!Convert.TryFromBase64Chars(b64Span, bytes, out var written) || written != decodedLen)
                throw new InvalidDataException($"Invalid Base64 in PEM block '{label}'.");
            blocks.Add((label, bytes));
            pos += fields.Location.End.Value;
        }
        if (blocks.Count == 0) throw new InvalidDataException("Input contains no valid PEM armor block.");
        return blocks;
    }

    private static string EncodePem(string label, byte[] der) => PemEncoding.WriteString(label, der).Replace("\r\n", "\n");

    internal static string DecodeOid(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0) throw new InvalidDataException("Empty OID.");
        var sb = new StringBuilder();
        sb.Append(bytes[0] / 40).Append('.').Append(bytes[0] % 40);
        var value = 0UL;
        var has = false;
        for (var i = 1; i < bytes.Length; i++)
        {
            var b = bytes[i];
            if (!has && b == 0x80) throw new InvalidDataException("Non-minimal OID subidentifier.");
            has = true;
            value = (value << 7) | (uint)(b & 0x7F);
            if ((b & 0x80) == 0)
            {
                sb.Append('.').Append(value);
                value = 0;
                has = false;
            }
        }
        if (has) throw new InvalidDataException("Truncated OID.");
        return sb.ToString();
    }

    private static PemLimits ResolveLimits(PemLimits? limits)
    {
        var l = limits ?? new PemLimits();
        if (l.MaxPemBytes is < 64 or > 16 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits));
        if (l.MaxBlocks is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(limits));
        if (l.MaxDecodedBytes is < 32 or > 8 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits));
        return l;
    }
}

public sealed record OfdCertificateSpec(
    string SubjectCommonName,
    byte[] SubjectPublicKey,
    byte[] SerialNumber,
    DateTimeOffset NotBefore,
    DateTimeOffset NotAfter,
    bool IsCa = false,
    int? PathLenConstraint = null,
    int? KeyUsageBits = null);

public sealed record OfdRevokedEntrySpec(byte[] SerialNumber, DateTimeOffset RevocationDate);

public sealed record X509RevokedCertificate(byte[] SerialNumber, DateTimeOffset RevocationDate);

public sealed record X509Crl(
    int Version,
    X509AlgorithmIdentifier SignatureAlgorithm,
    X509Name Issuer,
    DateTimeOffset ThisUpdate,
    DateTimeOffset? NextUpdate,
    IReadOnlyList<X509RevokedCertificate> RevokedCertificates,
    byte[] SignatureValue);

public sealed record OfdTrustVerificationOptions(
    IReadOnlyList<byte[]> TrustAnchors,
    IReadOnlyList<byte[]>? IntermediateCertificates = null,
    IReadOnlyList<byte[]>? Crls = null,
    DateTimeOffset? ValidationTimeUtc = null,
    bool CheckCrlNextUpdate = false,
    int MaxChainDepth = 8);

public sealed record OfdCertificateTrustReport(
    string Status,
    bool Trusted,
    string? TrustAnchorSubject,
    IReadOnlyList<string> ChainSubjects,
    string? LeafNotBefore,
    string? LeafNotAfter,
    string Hit);

/// <summary>Bounded managed SM2-with-SM3 X.509 v3 certificate &amp; CRL builder plus offline X.509
/// certificate chain, BasicConstraints, KeyUsage, validity window and CRL revocation verifier.
/// Operates strictly on caller-supplied trust anchors and offline CRLs; never touches OS trust stores
/// or performs network AIA/OCSP/CDP fetches.</summary>
public static class OfdCertificateTrust
{
    public const string Sm2WithSm3Oid = "1.2.156.10197.1.501";
    public const string BasicConstraintsOid = "2.5.29.19";
    public const string KeyUsageOid = "2.5.29.15";
    public const int KeyUsageDigitalSignature = 0x80;
    public const int KeyUsageContentCommitment = 0x40;
    public const int KeyUsageKeyCertSign = 0x04;
    public const int KeyUsageCrlSign = 0x02;
    private static readonly HashSet<string> KnownCriticalCertExtensions = new(StringComparer.Ordinal)
    {
        BasicConstraintsOid, KeyUsageOid, "2.5.29.37", "2.5.29.14", "2.5.29.35"
    };
    private static readonly HashSet<string> KnownCriticalCrlExtensions = new(StringComparer.Ordinal)
    {
        "2.5.29.20", "2.5.29.35"
    };

    /// <summary>Build and SM2-with-SM3 sign a deterministic X.509 v3 certificate (self-signed root CA if
    /// <paramref name="issuerCertDer"/> is null, otherwise signed by the issuer certificate's Subject).</summary>
    public static byte[] CreateSignedCertificate(
        OfdCertificateSpec spec,
        byte[] issuerPrivateKey,
        byte[]? issuerCertDer = null,
        byte[]? fixedK = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(issuerPrivateKey);
        if (string.IsNullOrWhiteSpace(spec.SubjectCommonName))
            throw new ArgumentException("SubjectCommonName is required.", nameof(spec));
        if (spec.SubjectPublicKey is null || spec.SubjectPublicKey.Length != Sm2Signature.PublicKeySize || spec.SubjectPublicKey[0] != 0x04)
            throw new ArgumentException("SubjectPublicKey must be a 65-byte uncompressed SM2 point.", nameof(spec));
        if (spec.SerialNumber is null || spec.SerialNumber.Length is 0 or > 20 || (spec.SerialNumber[0] & 0x80) != 0)
            throw new ArgumentException("SerialNumber must be 1..20 positive big-endian bytes (MSB 0).", nameof(spec));
        if (spec.NotAfter <= spec.NotBefore)
            throw new ArgumentException("NotAfter must be after NotBefore.", nameof(spec));
        if (spec.PathLenConstraint is < 0)
            throw new ArgumentException("PathLenConstraint cannot be negative.", nameof(spec));

        byte[] issuerNameDer;
        if (issuerCertDer is null)
        {
            issuerNameDer = BuildCnNameDer(spec.SubjectCommonName);
        }
        else
        {
            _ = X509Structure.ParseCertificate(issuerCertDer);
            var root = DerReader.Parse(issuerCertDer, new DerLimits(1024 * 1024, 16, 4096, 100000));
            var tbsNodes = root.Children![0].Children!;
            var off = tbsNodes[0].Tag == 0xA0 ? 1 : 0;
            issuerNameDer = tbsNodes[off + 4].Encoded.ToArray(); // Issuer cert's Subject Name TLV
        }

        var subjectNameDer = BuildCnNameDer(spec.SubjectCommonName);
        var sigAlg = DerWriter.Sequence(DerWriter.Oid(Sm2WithSm3Oid));
        var validity = DerWriter.Sequence(EncodeTime(spec.NotBefore), EncodeTime(spec.NotAfter));
        var spki = DerWriter.Sequence(
            DerWriter.Sequence(DerWriter.Oid(PemLoader.IdEcPublicKey), DerWriter.Oid(PemLoader.Sm2CurveOid)),
            DerWriter.BitString(spec.SubjectPublicKey));

        var exts = new List<byte[]>();
        var bcChildren = new List<byte[]>();
        if (spec.IsCa)
        {
            bcChildren.Add(DerWriter.Boolean(true));
            if (spec.PathLenConstraint is { } pl)
                bcChildren.Add(EncodeSmallNonNegativeInt(pl));
        }
        exts.Add(BuildExtension(BasicConstraintsOid, critical: true, DerWriter.Sequence(bcChildren.ToArray())));

        if (spec.KeyUsageBits is { } ku)
            exts.Add(BuildExtension(KeyUsageOid, critical: true, EncodeKeyUsageBitString(ku)));

        var tbsCert = DerWriter.Sequence(
            DerWriter.ExplicitTag(0, DerWriter.Integer([0x02])), // v3
            DerWriter.Integer(spec.SerialNumber),
            sigAlg,
            issuerNameDer,
            validity,
            subjectNameDer,
            spki,
            DerWriter.ExplicitTag(3, DerWriter.Sequence(exts.ToArray())));

        var sigRaw = fixedK is null
            ? Sm2Signature.Sign(issuerPrivateKey, tbsCert, Sm2Signature.DefaultUserId)
            : Sm2Signature.SignWithFixedK(issuerPrivateKey, tbsCert, Sm2Signature.DefaultUserId, fixedK);
        var sigDer = DerWriter.Sequence(
            DerWriter.Integer(sigRaw.AsSpan(0, Sm2Signature.FieldSize)),
            DerWriter.Integer(sigRaw.AsSpan(Sm2Signature.FieldSize)));
        return DerWriter.Sequence(tbsCert, sigAlg, DerWriter.BitString(sigDer));
    }

    /// <summary>Build and SM2-with-SM3 sign a deterministic RFC 5280 v2 X.509 CRL.</summary>
    public static byte[] CreateSignedCrl(
        byte[] issuerCertDer,
        IReadOnlyList<OfdRevokedEntrySpec> revoked,
        byte[] issuerPrivateKey,
        DateTimeOffset thisUpdate,
        DateTimeOffset? nextUpdate = null,
        byte[]? fixedK = null)
    {
        ArgumentNullException.ThrowIfNull(issuerCertDer);
        ArgumentNullException.ThrowIfNull(revoked);
        ArgumentNullException.ThrowIfNull(issuerPrivateKey);
        _ = X509Structure.ParseCertificate(issuerCertDer);
        var root = DerReader.Parse(issuerCertDer, new DerLimits(1024 * 1024, 16, 4096, 100000));
        var tbsNodes = root.Children![0].Children!;
        var off = tbsNodes[0].Tag == 0xA0 ? 1 : 0;
        var issuerNameDer = tbsNodes[off + 4].Encoded.ToArray(); // Issuer's Subject Name

        var sigAlg = DerWriter.Sequence(DerWriter.Oid(Sm2WithSm3Oid));
        var children = new List<byte[]>
        {
            DerWriter.Integer([0x01]), // v2 CRL
            sigAlg,
            issuerNameDer,
            EncodeTime(thisUpdate)
        };
        if (nextUpdate is { } nu) children.Add(EncodeTime(nu));
        if (revoked.Count > 0)
        {
            var revokedSeqs = revoked.Select(r =>
            {
                if (r.SerialNumber is null || r.SerialNumber.Length is 0 or > 20 || (r.SerialNumber[0] & 0x80) != 0)
                    throw new ArgumentException("Revoked serial must be 1..20 positive bytes.");
                return DerWriter.Sequence(DerWriter.Integer(r.SerialNumber), EncodeTime(r.RevocationDate));
            }).ToArray();
            children.Add(DerWriter.Sequence(revokedSeqs));
        }

        var tbsCrl = DerWriter.Sequence(children.ToArray());
        var sigRaw = fixedK is null
            ? Sm2Signature.Sign(issuerPrivateKey, tbsCrl, Sm2Signature.DefaultUserId)
            : Sm2Signature.SignWithFixedK(issuerPrivateKey, tbsCrl, Sm2Signature.DefaultUserId, fixedK);
        var sigDer = DerWriter.Sequence(
            DerWriter.Integer(sigRaw.AsSpan(0, Sm2Signature.FieldSize)),
            DerWriter.Integer(sigRaw.AsSpan(Sm2Signature.FieldSize)));
        return DerWriter.Sequence(tbsCrl, sigAlg, DerWriter.BitString(sigDer));
    }

    public static X509Crl ParseCrl(byte[] crlDer, X509Limits? limits = null)
    {
        var (_, crl) = ParseCrlInternal(crlDer, limits ?? new X509Limits());
        return crl;
    }

    /// <summary>Verify a leaf X.509 certificate against caller-supplied trust anchors, optional
    /// intermediate certificates, validity timestamp, BasicConstraints/KeyUsage, and offline CRLs.</summary>
    public static OfdCertificateTrustReport VerifyChain(
        byte[] leafCertDer,
        OfdTrustVerificationOptions? options = null,
        X509Limits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(leafCertDer);
        var l = limits ?? new X509Limits();
        var (leafTbs, leafCert) = ParseCertWithRawTbs(leafCertDer, l);
        var leafSubject = FormatDn(leafCert.Tbs.Subject);
        var leafNotBefore = leafCert.Tbs.Validity.NotBefore;
        var leafNotAfter = leafCert.Tbs.Validity.NotAfter;

        if (options is null || options.TrustAnchors.Count == 0)
        {
            return new OfdCertificateTrustReport(
                "NOT_VERIFIED",
                false,
                null,
                [leafSubject],
                leafNotBefore,
                leafNotAfter,
                "No trust anchors supplied; certificate trust was not evaluated.");
        }

        if (options.MaxChainDepth is < 1 or > 16)
            throw new ArgumentOutOfRangeException(nameof(options), "MaxChainDepth must be 1..16.");

        var evalTime = options.ValidationTimeUtc ?? DateTimeOffset.UtcNow;
        var timeCheck = CheckValidity(leafCert.Tbs.Validity, evalTime);
        if (timeCheck != "OK")
        {
            return new OfdCertificateTrustReport(
                timeCheck,
                false,
                null,
                [leafSubject],
                leafNotBefore,
                leafNotAfter,
                $"Leaf certificate validity failed at {evalTime:O}: {timeCheck}.");
        }
        if (!ValidateCriticalCertExtensions(leafCert, out var leafCritErr))
            return new OfdCertificateTrustReport("INVALID_CHAIN", false, null, [leafSubject], leafNotBefore, leafNotAfter, leafCritErr);
        var leafBc = leafCert.Tbs.Extensions.FirstOrDefault(e => e.Oid == BasicConstraintsOid);
        var leafIsCa = false;
        if (leafBc != null)
        {
            var bcNode = DerReader.Parse(leafBc.Value, new DerLimits(1024, 4, 8, 16));
            leafIsCa = bcNode.Tag == 0x30 && bcNode.Children is { Length: > 0 } && bcNode.Children[0].Tag == 0x01 && bcNode.Children[0].Content.Length == 1 && bcNode.Children[0].Content[0] != 0x00;
        }
        var leafKu = leafCert.Tbs.Extensions.FirstOrDefault(e => e.Oid == KeyUsageOid);
        if (!leafIsCa && leafKu != null && !HasKeyUsageBit(leafKu.Value, KeyUsageDigitalSignature) && !HasKeyUsageBit(leafKu.Value, KeyUsageContentCommitment))
            return new OfdCertificateTrustReport("INVALID_CHAIN", false, null, [leafSubject], leafNotBefore, leafNotAfter, $"Leaf certificate '{leafSubject}' KeyUsage lacks digitalSignature/contentCommitment.");

        var anchors = new List<(byte[] Der, byte[] RawTbs, X509Certificate Cert)>();
        foreach (var a in options.TrustAnchors)
        {
            var (tbs, parsed) = ParseCertWithRawTbs(a, l);
            anchors.Add((a, tbs, parsed));
        }

        var intermediates = new List<(byte[] Der, byte[] RawTbs, X509Certificate Cert)>();
        if (options.IntermediateCertificates != null)
        {
            foreach (var ic in options.IntermediateCertificates)
            {
                var (tbs, parsed) = ParseCertWithRawTbs(ic, l);
                intermediates.Add((ic, tbs, parsed));
            }
        }

        var parsedCrls = new List<(byte[] RawTbs, X509Crl Crl)>();
        if (options.Crls != null)
        {
            foreach (var c in options.Crls)
                parsedCrls.Add(ParseCrlInternal(c, l));
        }

        // Fast-check direct trust anchor match (self-signed leaf or leaf directly in trustAnchors)
        foreach (var anchor in anchors)
        {
            if (CertBytesOrIdentityMatch(leafCertDer, leafCert, anchor.Der, anchor.Cert))
            {
                if (!VerifySignatureByParent(leafTbs, leafCert, anchor.Cert, out var sigErr))
                    return new OfdCertificateTrustReport("INVALID_CHAIN", false, FormatDn(anchor.Cert.Tbs.Subject), [leafSubject], leafNotBefore, leafNotAfter, sigErr);
                var revHit = CheckRevocation(leafCert, anchor.Cert, parsedCrls, evalTime, options.CheckCrlNextUpdate);
                if (revHit != null)
                    return new OfdCertificateTrustReport(revHit.Value.Status, false, FormatDn(anchor.Cert.Tbs.Subject), [leafSubject], leafNotBefore, leafNotAfter, revHit.Value.Hit);
                return new OfdCertificateTrustReport("VERIFIED", true, FormatDn(anchor.Cert.Tbs.Subject), [leafSubject], leafNotBefore, leafNotAfter, "");
            }
        }

        // Depth-bounded DFS chain resolution: leaf -> intermediates[0..k] -> trustAnchor
        string? bestFailureStatus = null;
        string? bestFailureHit = null;

        bool TryResolve(
            byte[] curRawTbs,
            X509Certificate curCert,
            int depthFromLeaf,
            HashSet<string> visitedThumbprints,
            List<(byte[] RawTbs, X509Certificate Cert)> chainAboveLeaf,
            out (string AnchorSubject, List<string> ChainSubjects)? verified,
            out (string Status, string Hit)? revOrInvalid)
        {
            verified = null;
            revOrInvalid = null;

            // Check trust anchors first
            foreach (var anchor in anchors)
            {
                if (!NameMatches(curCert.Tbs.Issuer, anchor.Cert.Tbs.Subject)) continue;
                var anchorValidity = CheckValidity(anchor.Cert.Tbs.Validity, evalTime);
                if (anchorValidity != "OK")
                {
                    bestFailureStatus ??= anchorValidity;
                    bestFailureHit ??= $"Trust anchor '{FormatDn(anchor.Cert.Tbs.Subject)}' validity check failed: {anchorValidity}.";
                    continue;
                }
                if (!ValidateCaConstraints(anchor.Cert, intermediatesBetween: depthFromLeaf, isSelfSignedRoot: true, out var caErr))
                {
                    bestFailureStatus ??= "INVALID_CHAIN";
                    bestFailureHit ??= caErr;
                    continue;
                }
                if (!VerifySignatureByParent(curRawTbs, curCert, anchor.Cert, out var sigErr))
                {
                    bestFailureStatus ??= "INVALID_CHAIN";
                    bestFailureHit ??= sigErr;
                    continue;
                }
                var revCheck = CheckRevocation(curCert, anchor.Cert, parsedCrls, evalTime, options.CheckCrlNextUpdate);
                if (revCheck != null)
                {
                    revOrInvalid = revCheck;
                    return false;
                }
                // Check self-signature on self-signed root if Issuer == Subject
                if (NameMatches(anchor.Cert.Tbs.Issuer, anchor.Cert.Tbs.Subject)
                    && !VerifySignatureByParent(anchor.RawTbs, anchor.Cert, anchor.Cert, out var rootErr))
                {
                    bestFailureStatus ??= "INVALID_CHAIN";
                    bestFailureHit ??= rootErr;
                    continue;
                }

                var names = new List<string> { leafSubject };
                foreach (var ch in chainAboveLeaf) names.Add(FormatDn(ch.Cert.Tbs.Subject));
                names.Add(FormatDn(anchor.Cert.Tbs.Subject));
                verified = (FormatDn(anchor.Cert.Tbs.Subject), names);
                return true;
            }

            if (depthFromLeaf >= options.MaxChainDepth) return false;

            foreach (var inter in intermediates)
            {
                if (!NameMatches(curCert.Tbs.Issuer, inter.Cert.Tbs.Subject)) continue;
                var fp = Convert.ToHexString(SHA256.HashData(inter.Der)).ToLowerInvariant();
                if (!visitedThumbprints.Add(fp)) continue;

                var interValidity = CheckValidity(inter.Cert.Tbs.Validity, evalTime);
                if (interValidity != "OK")
                {
                    bestFailureStatus ??= interValidity;
                    bestFailureHit ??= $"Intermediate CA '{FormatDn(inter.Cert.Tbs.Subject)}' validity check failed: {interValidity}.";
                    visitedThumbprints.Remove(fp);
                    continue;
                }
                if (!ValidateCaConstraints(inter.Cert, intermediatesBetween: depthFromLeaf, isSelfSignedRoot: false, out var caErr))
                {
                    bestFailureStatus ??= "INVALID_CHAIN";
                    bestFailureHit ??= caErr;
                    visitedThumbprints.Remove(fp);
                    continue;
                }
                if (!VerifySignatureByParent(curRawTbs, curCert, inter.Cert, out var sigErr))
                {
                    bestFailureStatus ??= "INVALID_CHAIN";
                    bestFailureHit ??= sigErr;
                    visitedThumbprints.Remove(fp);
                    continue;
                }
                var revCheck = CheckRevocation(curCert, inter.Cert, parsedCrls, evalTime, options.CheckCrlNextUpdate);
                if (revCheck != null)
                {
                    revOrInvalid = revCheck;
                    visitedThumbprints.Remove(fp);
                    return false;
                }

                chainAboveLeaf.Add((inter.RawTbs, inter.Cert));
                if (TryResolve(inter.RawTbs, inter.Cert, depthFromLeaf + 1, visitedThumbprints, chainAboveLeaf, out verified, out revOrInvalid))
                    return true;
                chainAboveLeaf.RemoveAt(chainAboveLeaf.Count - 1);
                visitedThumbprints.Remove(fp);
                if (revOrInvalid != null) return false;
            }

            return false;
        }

        var leafFp = Convert.ToHexString(SHA256.HashData(leafCertDer)).ToLowerInvariant();
        var visited = new HashSet<string>(StringComparer.Ordinal) { leafFp };
        if (TryResolve(leafTbs, leafCert, 0, visited, [], out var okChain, out var terminalErr))
        {
            return new OfdCertificateTrustReport(
                "VERIFIED",
                true,
                okChain!.Value.AnchorSubject,
                Array.AsReadOnly(okChain.Value.ChainSubjects.ToArray()),
                leafNotBefore,
                leafNotAfter,
                "");
        }

        if (terminalErr != null)
        {
            return new OfdCertificateTrustReport(
                terminalErr.Value.Status,
                false,
                null,
                [leafSubject],
                leafNotBefore,
                leafNotAfter,
                terminalErr.Value.Hit);
        }

        return new OfdCertificateTrustReport(
            bestFailureStatus ?? "UNTRUSTED",
            false,
            null,
            [leafSubject],
            leafNotBefore,
            leafNotAfter,
            bestFailureHit ?? $"Certificate '{leafSubject}' (issuer '{FormatDn(leafCert.Tbs.Issuer)}') does not chain to any supplied trust anchor.");
    }

    internal static DateTimeOffset ParseValidityTime(string text, string kind)
    {
        if (kind is "utcTime" or "UTCTime")
        {
            if (text.Length != 13 || text[12] != 'Z')
                throw new InvalidDataException($"Invalid UTCTime '{text}'.");
            if (!int.TryParse(text[..2], NumberStyles.None, CultureInfo.InvariantCulture, out var yy))
                throw new InvalidDataException($"Invalid UTCTime year '{text}'.");
            var fullYear = yy >= 50 ? 1900 + yy : 2000 + yy;
            return ParseDigitsTimestamp(fullYear, text[2..12], text);
        }
        if (kind is "generalTime" or "GeneralizedTime")
        {
            if (text.Length != 15 || text[14] != 'Z')
                throw new InvalidDataException($"Invalid GeneralizedTime '{text}'.");
            if (!int.TryParse(text[..4], NumberStyles.None, CultureInfo.InvariantCulture, out var yyyy))
                throw new InvalidDataException($"Invalid GeneralizedTime year '{text}'.");
            return ParseDigitsTimestamp(yyyy, text[4..14], text);
        }
        throw new InvalidDataException($"Unsupported ASN.1 time kind '{kind}'.");
    }

    private static DateTimeOffset ParseDigitsTimestamp(int year, string mmddhhmmss, string raw)
    {
        if (mmddhhmmss.Length != 10 || mmddhhmmss.Any(c => c is < '0' or > '9'))
            throw new InvalidDataException($"Malformed timestamp '{raw}'.");
        var m = int.Parse(mmddhhmmss[0..2], CultureInfo.InvariantCulture);
        var d = int.Parse(mmddhhmmss[2..4], CultureInfo.InvariantCulture);
        var hh = int.Parse(mmddhhmmss[4..6], CultureInfo.InvariantCulture);
        var mi = int.Parse(mmddhhmmss[6..8], CultureInfo.InvariantCulture);
        var ss = int.Parse(mmddhhmmss[8..10], CultureInfo.InvariantCulture);
        try { return new DateTimeOffset(year, m, d, hh, mi, ss, TimeSpan.Zero); }
        catch (ArgumentOutOfRangeException ex) { throw new InvalidDataException($"Invalid calendar timestamp '{raw}'.", ex); }
    }

    private static string CheckValidity(X509Validity v, DateTimeOffset at)
    {
        var nb = ParseValidityTime(v.NotBefore, v.NotBeforeKind);
        var na = ParseValidityTime(v.NotAfter, v.NotAfterKind);
        if (at < nb) return "NOT_YET_VALID";
        if (at > na) return "EXPIRED";
        return "OK";
    }

    private static (byte[] RawTbs, X509Certificate Cert) ParseCertWithRawTbs(byte[] der, X509Limits l)
    {
        var parsed = X509Structure.ParseCertificate(der, l);
        var root = DerReader.Parse(der, new DerLimits(l.MaxInputBytes, l.MaxDepth, l.MaxSequenceElements, l.MaxNodes));
        return (root.Children![0].Encoded.ToArray(), parsed);
    }

    private static (byte[] RawTbs, X509Crl Crl) ParseCrlInternal(byte[] der, X509Limits l)
    {
        var root = DerReader.Parse(der, new DerLimits(l.MaxInputBytes, l.MaxDepth, l.MaxSequenceElements, l.MaxNodes));
        if (root.Tag != 0x30 || root.Children is null || root.Children.Length != 3)
            throw new InvalidDataException("X.509 CertificateList must contain tbsCertList, signatureAlgorithm, signatureValue.");
        var tbsNode = root.Children[0];
        if (tbsNode.Tag != 0x30 || tbsNode.Children is null || tbsNode.Children.Length < 4)
            throw new InvalidDataException("Malformed TBSCertList.");

        var kids = tbsNode.Children;
        var idx = 0;
        var version = 1;
        if (kids[idx].Tag == 0x02)
        {
            if (kids[idx].Content.Length != 1 || kids[idx].Content[0] != 0x01)
                throw new InvalidDataException("Unsupported CRL version.");
            version = 2;
            idx++;
        }
        if (kids.Length - idx < 3) throw new InvalidDataException("TBSCertList missing required fields.");
        var tbsAlg = ReadAlgId(kids[idx++]);
        var issuer = ReadName(kids[idx++]);
        var thisUpdate = ReadAsn1Time(kids[idx++]);
        DateTimeOffset? nextUpdate = null;
        if (idx < kids.Length && kids[idx].Tag is 0x17 or 0x18)
            nextUpdate = ReadAsn1Time(kids[idx++]);

        var revoked = new List<X509RevokedCertificate>();
        if (idx < kids.Length && kids[idx].Tag == 0x30)
        {
            foreach (var entry in kids[idx].Children ?? Array.Empty<DerNode>())
            {
                if (entry.Tag != 0x30 || entry.Children is null || entry.Children.Length < 2 || entry.Children[0].Tag != 0x02)
                    throw new InvalidDataException("Malformed revokedCertificates entry in CRL.");
                revoked.Add(new X509RevokedCertificate(entry.Children[0].Content.ToArray(), ReadAsn1Time(entry.Children[1])));
            }
            idx++;
        }

        if (idx < kids.Length && kids[idx].Tag == 0xA0)
        {
            var extSeq = kids[idx].Children is { Length: 1 } && kids[idx].Children![0].Tag == 0x30
                ? kids[idx].Children![0].Children ?? Array.Empty<DerNode>()
                : throw new InvalidDataException("Malformed CRL extensions wrapper.");
            foreach (var ext in extSeq)
            {
                if (ext.Tag != 0x30 || ext.Children is null || ext.Children.Length is < 2 or > 3 || ext.Children[0].Tag != 0x06)
                    throw new InvalidDataException("Malformed CRL extension entry.");
                var extOid = DecodeOidSpan(ext.Children[0].Content);
                var isCritical = ext.Children.Length == 3 && ext.Children[1].Tag == 0x01 && ext.Children[1].Content.Length == 1 && ext.Children[1].Content[0] != 0x00;
                if (isCritical && !KnownCriticalCrlExtensions.Contains(extOid))
                    throw new NotSupportedException($"Unsupported critical CRL extension '{extOid}'.");
            }
            idx++;
        }

        var outerAlg = ReadAlgId(root.Children[1]);
        if (tbsAlg.Algorithm != outerAlg.Algorithm)
            throw new InvalidDataException("CRL outer signatureAlgorithm does not match TBSCertList signature.");
        if (root.Children[2].Tag != 0x03 || root.Children[2].Content.Length < 2 || root.Children[2].Content[0] != 0x00)
            throw new InvalidDataException("Malformed CRL signatureValue BIT STRING.");
        var sigBytes = root.Children[2].Content[1..].ToArray();

        return (tbsNode.Encoded.ToArray(), new X509Crl(version, outerAlg, issuer, thisUpdate, nextUpdate, Array.AsReadOnly(revoked.ToArray()), sigBytes));
    }

    private static (string Status, string Hit)? CheckRevocation(
        X509Certificate cert,
        X509Certificate issuerCert,
        IReadOnlyList<(byte[] RawTbs, X509Crl Crl)> crls,
        DateTimeOffset evalTime,
        bool checkNextUpdate)
    {
        foreach (var (rawTbs, crl) in crls)
        {
            if (!NameMatches(crl.Issuer, issuerCert.Tbs.Subject)) continue;
            var issuerKu = issuerCert.Tbs.Extensions.FirstOrDefault(e => e.Oid == KeyUsageOid);
            if (issuerKu != null && !HasKeyUsageBit(issuerKu.Value, KeyUsageCrlSign))
                return ("INVALID_CHAIN", $"CRL issuer '{FormatDn(issuerCert.Tbs.Subject)}' KeyUsage lacks cRLSign bit.");
            if (!VerifyRawSignature(rawTbs, crl.SignatureAlgorithm.Algorithm, crl.SignatureValue, issuerCert, out var crlErr, crl.SignatureAlgorithm.Parameters))
                return ("INVALID_CHAIN", $"CRL signature from '{FormatDn(issuerCert.Tbs.Subject)}' failed verification: {crlErr}");
            if (evalTime < crl.ThisUpdate)
                return ("INVALID_CHAIN", $"CRL from '{FormatDn(issuerCert.Tbs.Subject)}' is not yet valid (ThisUpdate {crl.ThisUpdate:O}).");
            if (checkNextUpdate && crl.NextUpdate is { } nu && evalTime > nu)
                return ("INVALID_CHAIN", $"CRL from '{FormatDn(issuerCert.Tbs.Subject)}' is expired (NextUpdate {nu:O}).");
            foreach (var entry in crl.RevokedCertificates)
            {
                if (SerialsEqual(entry.SerialNumber, cert.Tbs.SerialNumber) && entry.RevocationDate <= evalTime)
                    return ("REVOKED", $"Certificate serial {Convert.ToHexString(cert.Tbs.SerialNumber).ToLowerInvariant()} was revoked by '{FormatDn(issuerCert.Tbs.Subject)}' at {entry.RevocationDate:O}.");
            }
        }
        return null;
    }

    private static bool ValidateCriticalCertExtensions(X509Certificate cert, out string error)
    {
        error = "";
        foreach (var ext in cert.Tbs.Extensions)
        {
            if (ext.Critical && !KnownCriticalCertExtensions.Contains(ext.Oid))
            {
                error = $"Certificate '{FormatDn(cert.Tbs.Subject)}' contains unsupported critical extension '{ext.Oid}'.";
                return false;
            }
        }
        return true;
    }

    private static bool ValidateCaConstraints(X509Certificate caCert, int intermediatesBetween, bool isSelfSignedRoot, out string error)
    {
        error = "";
        if (!ValidateCriticalCertExtensions(caCert, out error)) return false;
        var bcExt = caCert.Tbs.Extensions.FirstOrDefault(e => e.Oid == BasicConstraintsOid);
        if (bcExt != null)
        {
            var bc = DerReader.Parse(bcExt.Value, new DerLimits(1024, 4, 8, 16));
            if (bc.Tag != 0x30) { error = "Malformed BasicConstraints extension."; return false; }
            var kids = bc.Children ?? Array.Empty<DerNode>();
            var isCa = kids.Length > 0 && kids[0].Tag == 0x01 && kids[0].Content.Length == 1 && kids[0].Content[0] != 0x00;
            if (!isCa) { error = $"Issuer '{FormatDn(caCert.Tbs.Subject)}' BasicConstraints cA is false."; return false; }
            if (kids.Length > 1 && kids[1].Tag == 0x02)
            {
                var pathLen = DecodeSmallInt(kids[1].Content);
                if (intermediatesBetween > pathLen)
                {
                    error = $"Issuer '{FormatDn(caCert.Tbs.Subject)}' pathLenConstraint ({pathLen}) exceeded ({intermediatesBetween} intermediates below).";
                    return false;
                }
            }
        }
        else if (caCert.Tbs.Version == 3 && !isSelfSignedRoot)
        {
            error = $"Intermediate v3 CA '{FormatDn(caCert.Tbs.Subject)}' is missing required BasicConstraints extension.";
            return false;
        }

        var kuExt = caCert.Tbs.Extensions.FirstOrDefault(e => e.Oid == KeyUsageOid);
        if (kuExt != null && !HasKeyUsageBit(kuExt.Value, KeyUsageKeyCertSign))
        {
            error = $"Issuer '{FormatDn(caCert.Tbs.Subject)}' KeyUsage lacks keyCertSign bit.";
            return false;
        }
        return true;
    }

    private static bool HasKeyUsageBit(byte[] kuExtValue, int mask)
    {
        var node = DerReader.Parse(kuExtValue, new DerLimits(256, 4, 4, 8));
        if (node.Tag != 0x03 || node.Content.Length < 2) return false;
        return (node.Content[1] & mask) == mask;
    }

    private static bool VerifySignatureByParent(byte[] childRawTbs, X509Certificate child, X509Certificate parent, out string error)
        => VerifyRawSignature(childRawTbs, child.SignatureAlgorithm.Algorithm, child.SignatureValue, parent, out error, child.SignatureAlgorithm.Parameters);

    private static bool VerifyRawSignature(byte[] rawTbs, string sigAlgOid, byte[] sigDer, X509Certificate issuerCert, out string error, byte[]? sigAlgParameters = null)
    {
        error = "";
        var spki = issuerCert.Tbs.SubjectPublicKeyInfo;
        if (sigAlgOid == Sm2WithSm3Oid)
        {
            if (spki.Algorithm.Algorithm is not (PemLoader.IdEcPublicKey or PemLoader.Sm2CurveOid))
            {
                error = "Issuer certificate public key is not an SM2/EC key.";
                return false;
            }
            var pub = spki.PublicKey;
            if (pub.Length != Sm2Signature.PublicKeySize || pub[0] != 0x04)
            {
                error = "Issuer SM2 public key must be a 65-byte uncompressed point.";
                return false;
            }
            if (!SignedDataVerifier.TryParseSignature(sigDer, out var rawSig))
            {
                error = "Malformed SM2 DER signature in certificate/CRL.";
                return false;
            }
            try
            {
                if (!Sm2Signature.Verify(pub, rawTbs, rawSig, Sm2Signature.DefaultUserId) &&
                    !Sm2Signature.Verify(pub, rawTbs, rawSig, ReadOnlySpan<byte>.Empty))
                {
                    error = $"SM2 signature verification failed under issuer '{FormatDn(issuerCert.Tbs.Subject)}'.";
                    return false;
                }
                return true;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidDataException)
            {
                error = ex.Message;
                return false;
            }
        }

        if (sigAlgOid == RsaPssOid)
        {
            var pssHash = TryExtractRsaPssHashAlgorithm(sigAlgParameters) ?? HashAlgorithmName.SHA256;
            return VerifyNonSm2WithSpki(spki, rawTbs, sigDer, isRsa: true, pssHash, out error, useRsaPss: true);
        }

        // Pure .NET BCL RSA PKCS#1 v1.5 and ECDSA certificate/CRL verification.
        var hashInfo = MapNonSm2SignatureAlgorithm(sigAlgOid);
        if (hashInfo is null)
        {
            error = $"Unsupported certificate/CRL signatureAlgorithm '{sigAlgOid}'.";
            return false;
        }
        return VerifyNonSm2WithSpki(spki, rawTbs, sigDer, hashInfo.Value.IsRsa, hashInfo.Value.Hash, out error);
    }

    internal const string RsaPssOid = "1.2.840.113549.1.1.10";

    internal static HashAlgorithmName? TryExtractRsaPssHashAlgorithm(byte[]? parametersDer)
    {
        if (parametersDer is null || parametersDer.Length == 0) return null;
        try
        {
            var root = DerReader.Parse(parametersDer, new DerLimits(1024, 6, 16, 64));
            if (root.Tag != 0x30 || root.Children is null) return null;
            foreach (var child in root.Children)
            {
                if (child.Tag != 0xA0 || child.Children is not { Length: 1 }) continue;
                var algSeq = child.Children[0];
                if (algSeq.Tag != 0x30 || algSeq.Children is not { Length: >= 1 } || algSeq.Children[0].Tag != 0x06) continue;
                return DecodeOidSpan(algSeq.Children[0].Content) switch
                {
                    "1.3.14.3.2.26" => HashAlgorithmName.SHA1,
                    "2.16.840.1.101.3.4.2.1" => HashAlgorithmName.SHA256,
                    "2.16.840.1.101.3.4.2.2" => HashAlgorithmName.SHA384,
                    "2.16.840.1.101.3.4.2.3" => HashAlgorithmName.SHA512,
                    _ => null
                };
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException) { }
        return null;
    }

    internal static (bool IsRsa, HashAlgorithmName Hash)? MapNonSm2SignatureAlgorithm(string oid) => oid switch
    {
        "1.2.840.113549.1.1.5" => (true, HashAlgorithmName.SHA1),
        "1.2.840.113549.1.1.11" => (true, HashAlgorithmName.SHA256),
        "1.2.840.113549.1.1.12" => (true, HashAlgorithmName.SHA384),
        "1.2.840.113549.1.1.13" => (true, HashAlgorithmName.SHA512),
        "1.2.840.10045.4.1" => (false, HashAlgorithmName.SHA1),
        "1.2.840.10045.4.3.2" => (false, HashAlgorithmName.SHA256),
        "1.2.840.10045.4.3.3" => (false, HashAlgorithmName.SHA384),
        "1.2.840.10045.4.3.4" => (false, HashAlgorithmName.SHA512),
        _ => null
    };

    internal static bool VerifyMultiAlgSignature(
        byte[] certDer,
        X509Certificate parsedCert,
        byte[] message,
        byte[] signatureBytes,
        string digestOid,
        string sigAlgOid,
        bool allowEmptySm2UserId,
        out string error,
        byte[]? sigAlgParameters = null)
    {
        error = "";
        var spki = parsedCert.Tbs.SubjectPublicKeyInfo;
        var spkiDer = ExtractSpkiDer(certDer);

        // SM2 family
        if (sigAlgOid is SignedDataVerifier.Sm2Sign or SignedDataVerifier.Sm2SignWithSm3 ||
            (spki.Algorithm.Algorithm == PemLoader.Sm2CurveOid) ||
            (spki.Algorithm.Algorithm == PemLoader.IdEcPublicKey && spki.Algorithm.Parameters is { Length: > 0 } p &&
             TryDecodeOidParam(p) == PemLoader.Sm2CurveOid))
        {
            var pub = spki.PublicKey;
            if (pub.Length != Sm2Signature.PublicKeySize || pub[0] != 0x04)
            {
                error = "Signer SM2 public key must be a 65-byte uncompressed point.";
                return false;
            }
            if (!SignedDataVerifier.TryParseSignature(signatureBytes, out var rawSig))
            {
                error = "签名值不一致";
                return false;
            }
            try
            {
                var ok = Sm2Signature.Verify(pub, message, rawSig, Sm2Signature.DefaultUserId)
                    || (allowEmptySm2UserId && Sm2Signature.Verify(pub, message, rawSig, ReadOnlySpan<byte>.Empty));
                if (!ok) error = "签名值不一致";
                return ok;
            }
            catch (Exception e) when (e is ArgumentException or InvalidDataException)
            {
                error = "签名值不一致";
                return false;
            }
        }

        // Determine hash algorithm from signature OID, RSA-PSS params, or digest OID
        var useRsaPss = sigAlgOid == RsaPssOid;
        var mapped = MapNonSm2SignatureAlgorithm(sigAlgOid);
        var hashAlg = (useRsaPss ? TryExtractRsaPssHashAlgorithm(sigAlgParameters) : null)
            ?? mapped?.Hash
            ?? digestOid switch
            {
                "1.3.14.3.2.26" => HashAlgorithmName.SHA1,
                "2.16.840.1.101.3.4.2.1" => HashAlgorithmName.SHA256,
                "2.16.840.1.101.3.4.2.2" => HashAlgorithmName.SHA384,
                "2.16.840.1.101.3.4.2.3" => HashAlgorithmName.SHA512,
                _ => default
            };
        if (string.IsNullOrEmpty(hashAlg.Name))
        {
            error = $"Unsupported digest algorithm '{digestOid}'.";
            return false;
        }

        var isRsa = spki.Algorithm.Algorithm == "1.2.840.113549.1.1.1" || useRsaPss || mapped is { IsRsa: true };
        try
        {
            if (isRsa)
            {
                using var rsa = RSA.Create();
                rsa.ImportSubjectPublicKeyInfo(spkiDer, out _);
                var padding = useRsaPss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1;
                var ok = rsa.VerifyData(message, signatureBytes, hashAlg, padding);
                if (!ok) error = "签名值不一致";
                return ok;
            }
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(spkiDer, out _);
            var ecOk = ecdsa.VerifyData(message, signatureBytes, hashAlg, DSASignatureFormat.Rfc3279DerSequence);
            if (!ecOk) error = "签名值不一致";
            return ecOk;
        }
        catch (CryptographicException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool VerifyNonSm2WithSpki(X509PublicKeyInfo spki, byte[] rawTbs, byte[] sigDer, bool isRsa, HashAlgorithmName hash, out string error, bool useRsaPss = false)
    {
        error = "";
        try
        {
            // Rebuild minimal SubjectPublicKeyInfo DER from parsed algorithm + raw bitstring bytes.
            var algBytes = spki.Algorithm.Parameters is { Length: > 0 } rp
                ? DerWriter.Sequence(DerWriter.Oid(spki.Algorithm.Algorithm), rp)
                : (isRsa ? DerWriter.Sequence(DerWriter.Oid(spki.Algorithm.Algorithm), DerWriter.Null())
                         : DerWriter.Sequence(DerWriter.Oid(spki.Algorithm.Algorithm)));
            var spkiDer = DerWriter.Sequence(algBytes, DerWriter.BitString(spki.PublicKey));
            if (isRsa)
            {
                using var rsa = RSA.Create();
                rsa.ImportSubjectPublicKeyInfo(spkiDer, out _);
                var padding = useRsaPss ? RSASignaturePadding.Pss : RSASignaturePadding.Pkcs1;
                if (rsa.VerifyData(rawTbs, sigDer, hash, padding)) return true;
                error = useRsaPss ? "RSA-PSS signature verification failed." : "RSA signature verification failed.";
                return false;
            }
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(spkiDer, out _);
            if (ecdsa.VerifyData(rawTbs, sigDer, hash, DSASignatureFormat.Rfc3279DerSequence)) return true;
            error = "ECDSA signature verification failed.";
            return false;
        }
        catch (CryptographicException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    internal static byte[] ExtractSpkiDer(byte[] certDer)
    {
        var root = DerReader.Parse(certDer, new DerLimits(1024 * 1024, 16, 4096, 100000));
        var tbsNodes = root.Children![0].Children!;
        var off = tbsNodes[0].Tag == 0xA0 ? 1 : 0;
        return tbsNodes[off + 5].Encoded.ToArray();
    }

    private static string? TryDecodeOidParam(byte[] rawParam)
    {
        try
        {
            var n = DerReader.Parse(rawParam, new DerLimits(256, 2, 4, 8));
            return n.Tag == 0x06 ? DecodeOidSpan(n.Content) : null;
        }
        catch (InvalidDataException) { return null; }
    }

    private static bool CertBytesOrIdentityMatch(byte[] aDer, X509Certificate a, byte[] bDer, X509Certificate b)
        => aDer.AsSpan().SequenceEqual(bDer) ||
           (NameMatches(a.Tbs.Subject, b.Tbs.Subject) && SerialsEqual(a.Tbs.SerialNumber, b.Tbs.SerialNumber) && a.Tbs.SubjectPublicKeyInfo.PublicKey.AsSpan().SequenceEqual(b.Tbs.SubjectPublicKeyInfo.PublicKey));

    private static bool SerialsEqual(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        var ai = 0; while (ai < a.Length - 1 && a[ai] == 0) ai++;
        var bi = 0; while (bi < b.Length - 1 && b[bi] == 0) bi++;
        return a[ai..].SequenceEqual(b[bi..]);
    }

    private static bool NameMatches(X509Name a, X509Name b)
    {
        if (a.Rdns.Count != b.Rdns.Count) return false;
        for (var i = 0; i < a.Rdns.Count; i++)
        {
            var ra = a.Rdns[i].Attributes;
            var rb = b.Rdns[i].Attributes;
            if (ra.Count != rb.Count) return false;
            for (var j = 0; j < ra.Count; j++)
            {
                if (ra[j].Type != rb[j].Type) return false;
                if (!string.Equals(ra[j].Value.Trim(), rb[j].Value.Trim(), StringComparison.OrdinalIgnoreCase))
                    return false;
            }
        }
        return true;
    }

    public static string FormatDn(X509Name name) =>
        string.Join(",", name.Rdns.Select(r => string.Join("+", r.Attributes.Select(a => (a.Name ?? a.Type) + "=" + a.Value))));

    private static byte[] BuildCnNameDer(string cn)
    {
        var str = IsPrintable(cn) ? DerWriter.PrintableString(cn) : DerWriter.Utf8String(cn);
        return DerWriter.Sequence(DerWriter.Set(DerWriter.Sequence(DerWriter.Oid("2.5.4.3"), str)));
    }

    private static bool IsPrintable(string s) => s.All(c =>
        c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9'
            or ' ' or '\'' or '(' or ')' or '+' or ',' or '-' or '.' or '/' or ':' or '=' or '?');

    private static byte[] BuildExtension(string oid, bool critical, byte[] valueDer) =>
        critical
            ? DerWriter.Sequence(DerWriter.Oid(oid), DerWriter.Boolean(true), DerWriter.OctetString(valueDer))
            : DerWriter.Sequence(DerWriter.Oid(oid), DerWriter.OctetString(valueDer));

    private static byte[] EncodeKeyUsageBitString(int bits)
    {
        var b = (byte)(bits & 0xFF);
        var unused = 0;
        if (b != 0)
            for (var i = 0; i < 8; i++)
                if (((b >> i) & 1) == 0) unused++;
                else break;
        return [0x03, 0x02, (byte)unused, b];
    }

    private static byte[] EncodeSmallNonNegativeInt(int value)
    {
        if (value == 0) return DerWriter.Integer([0x00]);
        var bytes = BitConverter.GetBytes(value);
        if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
        return DerWriter.Integer(bytes);
    }

    private static int DecodeSmallInt(ReadOnlySpan<byte> content)
    {
        if (content.Length is 0 or > 4 || (content[0] & 0x80) != 0)
            throw new InvalidDataException("Invalid small non-negative integer in extension.");
        var v = 0;
        foreach (var b in content) v = (v << 8) | b;
        return v;
    }

    private static byte[] EncodeTime(DateTimeOffset dt)
    {
        var utc = dt.ToUniversalTime();
        if (utc.Year is >= 1950 and <= 2049)
        {
            var body = Encoding.ASCII.GetBytes(utc.ToString("yyMMddHHmmss'Z'", CultureInfo.InvariantCulture));
            return [0x17, (byte)body.Length, .. body];
        }
        return DerWriter.GeneralizedTime(utc.ToString("yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture));
    }

    private static X509AlgorithmIdentifier ReadAlgId(DerNode node)
    {
        if (node.Tag != 0x30 || node.Children is null || node.Children.Length is < 1 or > 2 || node.Children[0].Tag != 0x06)
            throw new InvalidDataException("Malformed AlgorithmIdentifier in CRL.");
        var oid = DecodeOidSpan(node.Children[0].Content);
        var param = node.Children.Length == 2 ? node.Children[1].Encoded.ToArray() : null;
        return new X509AlgorithmIdentifier(oid, param);
    }

    private static X509Name ReadName(DerNode node)
    {
        if (node.Tag != 0x30 || node.Children is null)
            throw new InvalidDataException("Malformed Name in CRL.");
        var rdns = new List<X509Rdn>();
        foreach (var rdn in node.Children)
        {
            if (rdn.Tag != 0x31 || rdn.Children is null) throw new InvalidDataException("Malformed RDN in CRL.");
            var attrs = new List<X509Attribute>();
            foreach (var atv in rdn.Children)
            {
                if (atv.Tag != 0x30 || atv.Children is null || atv.Children.Length != 2 || atv.Children[0].Tag != 0x06)
                    throw new InvalidDataException("Malformed AttributeTypeAndValue in CRL.");
                var oid = DecodeOidSpan(atv.Children[0].Content);
                var valNode = atv.Children[1];
                var val = valNode.Tag switch
                {
                    0x1E => valNode.Content.Length % 2 == 0
                        ? Encoding.BigEndianUnicode.GetString(valNode.Content)
                        : throw new InvalidDataException("Malformed BMPString in CRL Name."),
                    0x13 or 0x16 => Encoding.ASCII.GetString(valNode.Content),
                    0x0C => new UTF8Encoding(false, true).GetString(valNode.Content),
                    _ => Encoding.UTF8.GetString(valNode.Content)
                };
                var attrName = oid switch
                {
                    "2.5.4.3" => "CN",
                    "2.5.4.6" => "C",
                    "2.5.4.7" => "L",
                    "2.5.4.8" => "ST",
                    "2.5.4.10" => "O",
                    "2.5.4.11" => "OU",
                    _ => null
                };
                attrs.Add(new X509Attribute(oid, attrName, val, "DirectoryString"));
            }
            rdns.Add(new X509Rdn(Array.AsReadOnly(attrs.ToArray())));
        }
        return new X509Name(Array.AsReadOnly(rdns.ToArray()));
    }

    private static DateTimeOffset ReadAsn1Time(DerNode node)
    {
        var text = Encoding.ASCII.GetString(node.Content);
        return node.Tag switch
        {
            0x17 => ParseValidityTime(text, "UTCTime"),
            0x18 => ParseValidityTime(text, "GeneralizedTime"),
            _ => throw new InvalidDataException($"Expected UTCTime or GeneralizedTime in CRL, found tag 0x{node.Tag:X2}.")
        };
    }

    private static string DecodeOidSpan(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0) throw new InvalidDataException("Empty OID encoding.");
        var i = 0;
        var first = 0UL;
        if (bytes[i] == 0x80) throw new InvalidDataException("Non-minimal OID subidentifier.");
        while (true)
        {
            if (i >= bytes.Length) throw new InvalidDataException("Truncated OID encoding.");
            var b = bytes[i++];
            if (first > (ulong.MaxValue >> 7)) throw new InvalidDataException("OID subidentifier overflow.");
            first = (first << 7) | (uint)(b & 0x7F);
            if ((b & 0x80) == 0) break;
        }
        var arc1 = first < 40 ? 0UL : first < 80 ? 1UL : 2UL;
        var arc2 = first < 80 ? first - arc1 * 40 : first - 80;
        var sb = new StringBuilder();
        sb.Append(arc1).Append('.').Append(arc2);
        while (i < bytes.Length)
        {
            if (bytes[i] == 0x80) throw new InvalidDataException("Non-minimal OID subidentifier.");
            var value = 0UL;
            while (true)
            {
                if (i >= bytes.Length) throw new InvalidDataException("Truncated OID encoding.");
                var b = bytes[i++];
                if (value > (ulong.MaxValue >> 7)) throw new InvalidDataException("OID subidentifier overflow.");
                value = (value << 7) | (uint)(b & 0x7F);
                if ((b & 0x80) == 0) break;
            }
            sb.Append('.').Append(value);
        }
        return sb.ToString();
    }
}
