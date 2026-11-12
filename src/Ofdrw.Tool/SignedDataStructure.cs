namespace Ofdrw.Tool;

/// <summary>Budgets for the read-only GB/T 35275 SignedData DER reader; every limit refuses explicitly.</summary>
public sealed record SignedDataLimits(
    int MaxInputBytes = 1024 * 1024,
    int MaxDepth = 24,
    int MaxSequenceElements = 4096,
    int MaxNodes = 100000,
    int MaxDigestAlgorithms = 16,
    int MaxCertificates = 64,
    int MaxCrls = 64,
    int MaxSignerInfos = 16,
    int MaxContentBytes = 1024 * 1024,
    int MaxEncryptedDigestBytes = 1024 * 1024,
    int MaxAttributeCount = 64);

/// <summary>Inner ContentInfo of a SignedData: the data contentType OID and the encapsulated content octets
/// (for OFD digital signatures this is the SM3 hash of the signed original). Content stays opaque bytes.</summary>
public sealed record SignedDataContentInfo(string ContentType, string? ContentTypeName, byte[] Content);

/// <summary>One SignerInfo. Issuer/serial identify the signing certificate; the digest and signature values stay
/// opaque. Authenticated/unauthenticated attributes are reported by presence and count only, never interpreted.</summary>
public sealed record SignedDataSignerInfo(
    int Version,
    X509Name Issuer,
    byte[] SerialNumber,
    X509AlgorithmIdentifier DigestAlgorithm,
    X509AlgorithmIdentifier DigestEncryptionAlgorithm,
    byte[] EncryptedDigest,
    bool HasAuthenticatedAttributes,
    int AuthenticatedAttributeCount,
    bool HasUnauthenticatedAttributes,
    int UnauthenticatedAttributeCount);

/// <summary>The SignedData body. Certificates and CRLs are kept as opaque DER blobs (length/hash reported by the
/// caller); no certificate is chain-validated and no signature is verified.</summary>
public sealed record SignedDataInfo(
    int Version,
    IReadOnlyList<X509AlgorithmIdentifier> DigestAlgorithms,
    SignedDataContentInfo ContentInfo,
    IReadOnlyList<byte[]> Certificates,
    IReadOnlyList<byte[]> Crls,
    IReadOnlyList<SignedDataSignerInfo> SignerInfos);

/// <summary>The outer ContentInfo envelope wrapping a SignedData, with its contentType OID and whether it is the
/// GM/T 35275 OID (true) or the structurally identical PKCS#7/CMS signedData OID (false).</summary>
public sealed record SignedDataEnvelope(string ContentType, string? ContentTypeName, bool IsGmOid, SignedDataInfo SignedData);

/// <summary>Bounded read-only GB/T 35275-2017 8.1 SignedData / 6.10 ContentInfo DER structure parsing, mirroring the
/// shape upstream gm reads through BouncyCastle (org.ofdrw.gm.sm2strut.SignedData/ContentInfo/SignerInfo). The
/// signed original, encryptedDigest (SM2Signature), certificates and CRLs stay opaque bytes; nothing is verified,
/// no certificate chain/trust/CRL/OCSP check is performed, no signature is validated, no private key is read,
/// decrypted, executed or fetched. Structurally identical to PKCS#7/CMS SignedData, so the standard signedData/data
/// OIDs are accepted alongside the GM OIDs for interoperability. Stricter than upstream: definite minimal DER only,
/// version must be 1, fixed field order, outer/inner contentType must be signedData/data, and every count and byte
/// budget refuses explicitly. Reuses the same-assembly DerReader walker and X509Structure Name/AlgorithmIdentifier/
/// serial/OID decoders.</summary>
public static class SignedDataStructure
{
    internal const string GmSignedData = "1.2.156.10197.6.1.4.2.2";
    internal const string GmData = "1.2.156.10197.6.1.4.2.1";
    internal const string Pkcs7SignedData = "1.2.840.113549.1.7.2";
    internal const string Pkcs7Data = "1.2.840.113549.1.7.1";

    private static readonly X509Limits Sub = new();

    public static SignedDataEnvelope Parse(byte[] der, SignedDataLimits? limits = null)
    {
        var l = limits ?? new SignedDataLimits();
        var root = DerReader.Parse(der, new DerLimits(l.MaxInputBytes, l.MaxDepth, l.MaxSequenceElements, l.MaxNodes));
        var outer = X509Structure.Sequence(root);
        if (outer.Length is not (1 or 2)) throw new InvalidDataException("ContentInfo must contain contentType and an optional [0] content.");
        var contentType = X509Structure.Oid(outer[0]);
        if (contentType is not (GmSignedData or Pkcs7SignedData)) throw new InvalidDataException("Outer ContentInfo contentType is not signedData.");
        if (outer.Length != 2) throw new InvalidDataException("SignedData ContentInfo requires the [0] EXPLICIT content.");
        var body = ParseSignedData(X509Structure.ExplicitTag(outer[1], 0xA0), l);
        return new SignedDataEnvelope(contentType, OidName(contentType), contentType == GmSignedData, body);
    }

    private static SignedDataInfo ParseSignedData(DerNode node, SignedDataLimits l)
    {
        var children = X509Structure.Sequence(node);
        if (children.Length < 4) throw new InvalidDataException("SignedData is missing version/digestAlgorithms/contentInfo/signerInfos.");
        var version = X509Structure.Integer(children[0]);
        if (version != 1) throw new InvalidDataException("SignedData version must be 1.");
        var digestAlgorithms = ParseDigestAlgorithms(children[1], l);
        var contentInfo = ParseInnerContentInfo(children[2], l);
        var index = 3;
        IReadOnlyList<byte[]> certificates = [];
        IReadOnlyList<byte[]> crls = [];
        if (index < children.Length && children[index].Tag == 0xA0) certificates = OpaqueSet(children[index++], l.MaxCertificates, "certificates");
        if (index < children.Length && children[index].Tag == 0xA1) crls = OpaqueSet(children[index++], l.MaxCrls, "crls");
        if (index >= children.Length || children[index].Tag != 0x31) throw new InvalidDataException("SignedData requires a signerInfos SET after the optional certificates/crls.");
        var signerInfos = ParseSignerInfos(children[index++], l);
        if (index != children.Length) throw new InvalidDataException("Trailing fields after SignedData signerInfos.");
        return new SignedDataInfo((int)version, digestAlgorithms, contentInfo, certificates, crls, signerInfos);
    }

    private static IReadOnlyList<X509AlgorithmIdentifier> ParseDigestAlgorithms(DerNode node, SignedDataLimits l)
    {
        if (node.Tag != 0x31 || node.Children is null) throw new InvalidDataException("SignedData digestAlgorithms must be a SET.");
        if (node.Children.Length < 1 || node.Children.Length > l.MaxDigestAlgorithms) throw new InvalidDataException("SignedData digestAlgorithms count limit exceeded.");
        var list = new List<X509AlgorithmIdentifier>();
        foreach (var child in node.Children) list.Add(X509Structure.ParseAlgorithmIdentifier(child, Sub));
        return list;
    }

    private static SignedDataContentInfo ParseInnerContentInfo(DerNode node, SignedDataLimits l)
    {
        var children = X509Structure.Sequence(node);
        if (children.Length != 2) throw new InvalidDataException("SignedData contentInfo must contain contentType and [0] EXPLICIT content.");
        var contentType = X509Structure.Oid(children[0]);
        if (contentType is not (GmData or Pkcs7Data)) throw new InvalidDataException("SignedData inner contentInfo contentType is not data.");
        var content = Octet(X509Structure.ExplicitTag(children[1], 0xA0), l.MaxContentBytes);
        return new SignedDataContentInfo(contentType, OidName(contentType), content);
    }

    private static IReadOnlyList<byte[]> OpaqueSet(DerNode node, int maxCount, string label)
    {
        if (node.Children is null) throw new InvalidDataException($"SignedData {label} must be a constructed IMPLICIT SET.");
        if (node.Children.Length > maxCount) throw new InvalidDataException($"SignedData {label} count limit exceeded.");
        var list = new List<byte[]>();
        foreach (var child in node.Children)
        {
            if (child.Tag != 0x30) throw new InvalidDataException($"SignedData {label} element must be a SEQUENCE.");
            list.Add(child.Encoded.ToArray());
        }
        return list;
    }

    private static IReadOnlyList<SignedDataSignerInfo> ParseSignerInfos(DerNode node, SignedDataLimits l)
    {
        if (node.Tag != 0x31 || node.Children is null) throw new InvalidDataException("SignedData signerInfos must be a SET.");
        if (node.Children.Length < 1 || node.Children.Length > l.MaxSignerInfos) throw new InvalidDataException("SignedData signerInfos count limit exceeded.");
        var list = new List<SignedDataSignerInfo>();
        foreach (var child in node.Children) list.Add(ParseSignerInfo(child, l));
        return list;
    }

    private static SignedDataSignerInfo ParseSignerInfo(DerNode node, SignedDataLimits l)
    {
        var children = X509Structure.Sequence(node);
        if (children.Length < 5) throw new InvalidDataException("SignerInfo is missing version/issuerAndSerialNumber/digestAlgorithm/digestEncryptionAlgorithm/encryptedDigest.");
        var version = X509Structure.Integer(children[0]);
        if (version != 1) throw new InvalidDataException("SignerInfo version must be 1.");
        var ias = X509Structure.Sequence(children[1]);
        if (ias.Length != 2) throw new InvalidDataException("IssuerAndSerialNumber must contain issuer Name and serialNumber.");
        var issuer = X509Structure.ParseName(ias[0], Sub);
        var serial = X509Structure.SerialNumber(ias[1], Sub);
        var digestAlgorithm = X509Structure.ParseAlgorithmIdentifier(children[2], Sub);
        var index = 3;
        var hasAuth = false;
        var authCount = 0;
        if (children[index].Tag == 0xA0)
        {
            hasAuth = true;
            authCount = AttributeCount(children[index++], l.MaxAttributeCount);
        }
        var digestEncryptionAlgorithm = X509Structure.ParseAlgorithmIdentifier(children[index++], Sub);
        var encryptedDigest = Octet(children[index++], l.MaxEncryptedDigestBytes);
        var hasUnauth = false;
        var unauthCount = 0;
        if (index < children.Length)
        {
            if (children[index].Tag != 0xA1) throw new InvalidDataException($"Unexpected SignerInfo field tag 0x{children[index].Tag:X2}.");
            hasUnauth = true;
            unauthCount = AttributeCount(children[index++], l.MaxAttributeCount);
        }
        if (index != children.Length) throw new InvalidDataException("Trailing fields after SignerInfo encryptedDigest/unauthenticatedAttributes.");
        return new SignedDataSignerInfo((int)version, issuer, serial, digestAlgorithm, digestEncryptionAlgorithm,
            encryptedDigest, hasAuth, authCount, hasUnauth, unauthCount);
    }

    private static int AttributeCount(DerNode node, int maxCount)
    {
        if (node.Children is null) throw new InvalidDataException("SignerInfo attributes must be a constructed IMPLICIT SET.");
        if (node.Children.Length > maxCount) throw new InvalidDataException("SignerInfo attribute count limit exceeded.");
        return node.Children.Length;
    }

    private static byte[] Octet(DerNode node, int maxBytes)
    {
        if (node.Tag != 0x04) throw new InvalidDataException("Expected DER OCTET STRING.");
        if (node.Content.Length > maxBytes) throw new InvalidDataException("SignedData opaque field byte limit exceeded.");
        return node.Content.ToArray();
    }

    public static string? OidName(string oid) => oid switch
    {
        GmSignedData => "gmSignedData",
        GmData => "gmData",
        "1.2.156.10197.6.1.4.2.3" => "gmEnvelopedData",
        "1.2.156.10197.6.1.4.2.5" => "gmEncryptedData",
        Pkcs7SignedData => "pkcs7SignedData",
        Pkcs7Data => "pkcs7Data",
        "1.2.156.10197.1.401" => "sm3",
        "1.2.156.10197.1.401.1" => "sm3NoKey",
        "1.2.156.10197.1.301" => "sm2",
        "1.2.156.10197.1.301.1" => "sm2Sign",
        "1.2.156.10197.1.301.2" => "sm2KeyExchange",
        "1.2.156.10197.1.301.3" => "sm2Encrypt",
        "1.2.156.10197.1.100" => "sm4",
        "1.2.156.10197.1.501" => "sm2SignWithSm3",
        "1.2.840.113549.1.1.1" => "rsaEncryption",
        "1.2.840.113549.1.1.11" => "sha256WithRSAEncryption",
        "2.16.840.1.101.3.4.2.1" => "sha256",
        "1.2.840.113549.1.9.3" => "contentType",
        "1.2.840.113549.1.9.4" => "messageDigest",
        "1.2.840.113549.1.9.5" => "signingTime",
        _ => null
    };
}