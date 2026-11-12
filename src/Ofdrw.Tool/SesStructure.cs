using System.Text;

namespace Ofdrw.Tool;

/// <summary>SES electronic-seal structure versions recognized by the bounded reader.</summary>
public enum SesVersion { V1 = 1, V4 = 4, V5 = 5 }

/// <summary>Budgets for the read-only SES DER reader; every limit refuses explicitly.</summary>
public sealed record SesLimits(int MaxInputBytes = 8 * 1024 * 1024, int MaxDepth = 16, int MaxSequenceElements = 4096, int MaxNodes = 100000, int MaxStringChars = 4096, int MaxOpaqueBytes = 4 * 1024 * 1024, int MaxExtensions = 256);

public sealed record SesHeader(string Id, int Version, string Vid);
public sealed record SesProperty(int Type, string Name, int CertListCount, string CreateDate, string ValidStart, string ValidEnd);
public sealed record SesPicture(string Type, byte[] Data, int WidthMm, int HeightMm);
public sealed record SesExtData(string Oid, bool Critical, byte[] Value);
public sealed record SesSignInfo(byte[] CertDer, string SignatureAlgorithm, byte[] SignData);
public sealed record SesSealInfo(SesHeader Header, string EsId, SesProperty Property, SesPicture Picture, IReadOnlyList<SesExtData> Extensions);
public sealed record SesSeal(SesSealInfo Info, SesSignInfo SignInfo);
public sealed record SesTbsSign(int Version, SesSeal Seal, byte[] TimeInfo, byte[] DataHash, string PropertyInfo, byte[] CertDer, string SignatureAlgorithm);
public sealed record SesSignature(SesTbsSign ToSign, byte[] SignatureValue);

public sealed record SesCertDigest(string Type, byte[] Value);
public sealed record SesV4Property(int Type, string Name, int CertListType, IReadOnlyList<byte[]> Certs, IReadOnlyList<SesCertDigest> CertDigests, string CreateDate, string ValidStart, string ValidEnd);
public sealed record SesV4SealInfo(SesHeader Header, string EsId, SesV4Property Property, SesPicture Picture, IReadOnlyList<SesExtData> Extensions);
public sealed record SesV4Seal(SesV4SealInfo Info, byte[] CertDer, string SignatureAlgorithm, byte[] SignedValue);
public sealed record SesV4TbsSign(int Version, SesV4Seal Seal, string TimeInfo, byte[] DataHash, string PropertyInfo, IReadOnlyList<SesExtData> Extensions);
public sealed record SesV4Signature(SesV4TbsSign ToSign, byte[] CertDer, string SignatureAlgorithm, byte[] SignatureValue, byte[]? TimeStamp);

public sealed record SesV5Property(int Type, string Name, int CertListType, IReadOnlyList<byte[]> Certs, IReadOnlyList<SesCertDigest> CertDigests, string CreateDate, string ValidStart, string ValidEnd);
public sealed record SesV5SealInfo(SesHeader Header, string EsId, SesV5Property Property, SesPicture Picture, IReadOnlyList<SesExtData> Extensions);
public sealed record SesV5Seal(SesV5SealInfo Info, byte[] CertDer, string SignatureAlgorithm, byte[] SignedValue, byte[]? TimeStamp);
public sealed record SesV5TbsSign(int Version, SesV5Seal Seal, string TimeInfo, byte[] DataHash, string PropertyInfo, IReadOnlyList<SesExtData> Extensions);
public sealed record SesV5Signature(SesV5TbsSign ToSign, byte[] CertDer, string SignatureAlgorithm, byte[] SignatureValue, byte[]? TimeStamp);

/// <summary>Bounded read-only SES v1 (GM/T 0031-2014), v4 (GB/T 38540-2020) and v5
/// (GM/T 0031-2025) seal/signature DER structure parsing. Certificates, signature values,
/// timeInfo/dataHash, timestamps and picture data stay opaque bytes; nothing is verified,
/// decrypted, executed or fetched. Stricter than upstream: no non-standard seal tolerance
/// (wrong time forms, OCTET STRING timeInfo/dataHash, skipped bad extensions or unparseable
/// signInfo are refused). v5 reuses the v4 property/sealInfo shape and adds an optional
/// seal-level [0] timeStamp.</summary>
public static class SesStructure
{
    public static SesVersion DetectSealVersion(byte[] der, SesLimits? limits = null)
    {
        var root = DerReader.Parse(der, limits ?? new SesLimits());
        return SealVersion(root);
    }

    public static SesVersion DetectSignatureVersion(byte[] der, SesLimits? limits = null)
    {
        var root = DerReader.Parse(der, limits ?? new SesLimits());
        return SignatureVersion(root);
    }

    public static SesSeal ParseSeal(byte[] der, SesLimits? limits = null)
    {
        var root = DerReader.Parse(der, limits ?? new SesLimits());
        var version = SealVersion(root);
        if (version != SesVersion.V1) throw new NotSupportedException($"SES v{(int)version} seal structure is recognized but not supported; only v1 (GM/T 0031-2014) is parsed.");
        return ParseSealNode(root, limits ?? new SesLimits());
    }

    public static SesSignature ParseSignature(byte[] der, SesLimits? limits = null)
    {
        var root = DerReader.Parse(der, limits ?? new SesLimits());
        var version = SignatureVersion(root);
        if (version != SesVersion.V1) throw new NotSupportedException($"SES v{(int)version} signature structure is recognized but not supported; only v1 (GM/T 0031-2014) is parsed.");
        var tbs = Expect(root, 0, 0x30);
        var value = BitString(Expect(root, 1, 0x03), limits ?? new SesLimits());
        return new SesSignature(ParseTbsNode(tbs, limits ?? new SesLimits()), value);
    }

    public static SesV4Seal ParseSealV4(byte[] der, SesLimits? limits = null)
    {
        var root = DerReader.Parse(der, limits ?? new SesLimits());
        var version = SealVersion(root);
        if (version != SesVersion.V4) throw new NotSupportedException($"SES v{(int)version} seal structure is recognized but not supported by the v4 parser; only v4 (GB/T 38540-2020) is parsed.");
        return ParseSealV4Node(root, limits ?? new SesLimits());
    }

    public static SesV4Signature ParseSignatureV4(byte[] der, SesLimits? limits = null)
    {
        var root = DerReader.Parse(der, limits ?? new SesLimits());
        var version = SignatureVersion(root);
        if (version != SesVersion.V4) throw new NotSupportedException($"SES v{(int)version} signature structure is recognized but not supported by the v4 parser; only v4 (GB/T 38540-2020) is parsed.");
        var children = Sequence(root);
        if (children.Length is not (4 or 5)) throw new InvalidDataException("SES v4 signature must contain toSign/cert/signatureAlgID/signature and optional [0] timeStamp.");
        var tbs = ParseTbsV4Node(children[0], limits ?? new SesLimits());
        var cert = OctetString(children[1], limits ?? new SesLimits());
        var algorithm = Oid(children[2]);
        var value = BitString(children[3], limits ?? new SesLimits());
        byte[]? timeStamp = null;
        if (children.Length == 5)
        {
            var tagged = ExplicitTag0(children[4]);
            timeStamp = BitString(tagged, limits ?? new SesLimits());
        }
        return new SesV4Signature(tbs, cert, algorithm, value, timeStamp);
    }

    public static SesV5Seal ParseSealV5(byte[] der, SesLimits? limits = null)
    {
        var root = DerReader.Parse(der, limits ?? new SesLimits());
        var version = SealVersion(root);
        if (version != SesVersion.V5) throw new NotSupportedException($"SES v{(int)version} seal structure is recognized but not supported by the v5 parser; only v5 (GM/T 0031-2025) is parsed.");
        return ParseSealV5Node(root, limits ?? new SesLimits());
    }

    public static SesV5Signature ParseSignatureV5(byte[] der, SesLimits? limits = null)
    {
        var root = DerReader.Parse(der, limits ?? new SesLimits());
        var version = SignatureVersion(root);
        if (version != SesVersion.V5) throw new NotSupportedException($"SES v{(int)version} signature structure is recognized but not supported by the v5 parser; only v5 (GM/T 0031-2025) is parsed.");
        var children = Sequence(root);
        if (children.Length is not (4 or 5)) throw new InvalidDataException("SES v5 signature must contain toSign/cert/signatureAlgID/signature and optional [0] timeStamp.");
        var tbs = ParseTbsV5Node(children[0], limits ?? new SesLimits());
        var cert = OctetString(children[1], limits ?? new SesLimits());
        var algorithm = Oid(children[2]);
        var value = BitString(children[3], limits ?? new SesLimits());
        byte[]? timeStamp = null;
        if (children.Length == 5)
        {
            var tagged = ExplicitTag0(children[4]);
            timeStamp = BitString(tagged, limits ?? new SesLimits());
        }
        return new SesV5Signature(tbs, cert, algorithm, value, timeStamp);
    }

    // Upstream VersionParser arity rules: seal 2→v1, 5→v5, 4→header version (5→v5 else v4);
    // signature 2→v1, 4..5→TBS[1] embedded seal header version (5→v5 else v4).
    private static SesVersion SealVersion(DerNode root)
    {
        var children = Sequence(root);
        return children.Length switch
        {
            2 => SesVersion.V1,
            5 => SesVersion.V5,
            4 => HeaderVersion(Sequence(Sequence(children[0])[0])[1]) == 5 ? SesVersion.V5 : SesVersion.V4,
            _ => throw new InvalidDataException("Unknown SES seal structure: top-level sequence arity matches no known version.")
        };
    }

    private static SesVersion SignatureVersion(DerNode root)
    {
        var children = Sequence(root);
        if (children.Length == 2) return SesVersion.V1;
        if (children.Length is 4 or 5)
        {
            var tbs = Sequence(children[0]);
            if (tbs.Length < 2) throw new InvalidDataException("Unknown SES signature structure: TBS_Sign is too short.");
            return HeaderVersion(Sequence(Sequence(Sequence(tbs[1])[0])[0])[1]) == 5 ? SesVersion.V5 : SesVersion.V4;
        }
        throw new InvalidDataException("Unknown SES signature structure: top-level sequence arity matches no known version.");
    }

    private static int HeaderVersion(DerNode node)
    {
        var value = Integer(node);
        if (value is < 0 or > int.MaxValue) throw new InvalidDataException("SES header version is out of range.");
        return (int)value;
    }

    private static SesSeal ParseSealNode(DerNode root, SesLimits limits)
    {
        var children = Sequence(root);
        if (children.Length != 2) throw new InvalidDataException("SES v1 seal must contain esealInfo and signInfo.");
        return new SesSeal(ParseSealInfoNode(children[0], limits), ParseSignInfoNode(children[1], limits));
    }

    private static SesSealInfo ParseSealInfoNode(DerNode node, SesLimits limits)
    {
        var children = Sequence(node);
        if (children.Length is not (4 or 5)) throw new InvalidDataException("SES_SealInfo must contain header/esID/property/picture and optional extDatas.");
        var header = ParseHeader(children[0], limits, 1);
        var esId = Ia5(children[1], limits);
        var property = Sequence(children[2]);
        if (property.Length != 6) throw new InvalidDataException("SES_ESPropertyInfo must contain type/name/certList/createDate/validStart/validEnd.");
        var type = NonNegativeInt(property[0], "seal type");
        var name = Utf8(property[1], limits);
        var certCount = Sequence(property[2]).Length;
        var created = UtcTime(property[3]);
        var validStart = UtcTime(property[4]);
        var validEnd = UtcTime(property[5]);
        var picture = ParsePicture(children[3], limits);
        var extensions = children.Length == 5 ? ParseExtensions(children[4], limits) : [];
        return new SesSealInfo(header, esId,
            new SesProperty(type, name, certCount, created, validStart, validEnd), picture, extensions);
    }

    private static SesHeader ParseHeader(DerNode node, SesLimits limits, int expectedVersion)
    {
        var header = Sequence(node);
        if (header.Length != 3) throw new InvalidDataException("SES_Header must contain id/version/vid.");
        var id = Ia5(header[0], limits);
        if (id != "ES") throw new InvalidDataException("SES_Header id must be \"ES\".");
        var version = HeaderVersion(header[1]);
        if (version != expectedVersion) throw new InvalidDataException($"SES v{expectedVersion} parse requires header version {expectedVersion}; declared {version}.");
        return new SesHeader(id, version, Ia5(header[2], limits));
    }

    private static SesPicture ParsePicture(DerNode node, SesLimits limits)
    {
        var picture = Sequence(node);
        if (picture.Length != 4) throw new InvalidDataException("SES_ESPictrueInfo must contain type/data/width/height.");
        return new SesPicture(Ia5(picture[0], limits), OctetString(picture[1], limits),
            NonNegativeInt(picture[2], "picture width"), NonNegativeInt(picture[3], "picture height"));
    }

    private static IReadOnlyList<SesExtData> ParseExtensions(DerNode node, SesLimits limits)
    {
        var items = Sequence(node);
        if (items.Length > limits.MaxExtensions) throw new InvalidDataException("SES extension count limit exceeded.");
        var extensions = new List<SesExtData>();
        foreach (var item in items) extensions.Add(ParseExtData(item, limits));
        return extensions;
    }

    private static SesV4Seal ParseSealV4Node(DerNode root, SesLimits limits)
    {
        var children = Sequence(root);
        if (children.Length != 4) throw new InvalidDataException("SES v4 seal must contain esealInfo/cert/signAlgID/signedValue.");
        return new SesV4Seal(ParseSealV4InfoNode(children[0], limits), OctetString(children[1], limits), Oid(children[2]), BitString(children[3], limits));
    }

    private static SesV4SealInfo ParseSealV4InfoNode(DerNode node, SesLimits limits)
    {
        var children = Sequence(node);
        if (children.Length is not (4 or 5)) throw new InvalidDataException("SES_SealInfo must contain header/esID/property/picture and optional extDatas.");
        var header = ParseHeader(children[0], limits, 4);
        var esId = Ia5(children[1], limits);
        var property = ParsePropertyV4Node(children[2], limits);
        var picture = ParsePicture(children[3], limits);
        var extensions = children.Length == 5 ? ParseExtensions(children[4], limits) : [];
        return new SesV4SealInfo(header, esId, property, picture, extensions);
    }

    private static SesV4Property ParsePropertyV4Node(DerNode node, SesLimits limits)
    {
        var children = Sequence(node);
        if (children.Length != 7) throw new InvalidDataException("SES v4 SES_ESPropertyInfo must contain type/name/certListType/certList/createDate/validStart/validEnd.");
        var type = NonNegativeInt(children[0], "seal type");
        var name = Utf8(children[1], limits);
        var certListType = NonNegativeInt(children[2], "certListType");
        if (certListType is not (1 or 2)) throw new InvalidDataException($"SES v4 certListType must be 1 (certs) or 2 (digests); declared {certListType}.");
        var certs = new List<byte[]>();
        var digests = new List<SesCertDigest>();
        foreach (var item in Sequence(children[3]))
        {
            if (certListType == 1) certs.Add(OctetString(item, limits));
            else
            {
                var digest = Sequence(item);
                if (digest.Length != 2) throw new InvalidDataException("CertDigestObj must contain type/value.");
                digests.Add(new SesCertDigest(Printable(digest[0], limits), OctetString(digest[1], limits)));
            }
        }
        return new SesV4Property(type, name, certListType, certs, digests,
            GeneralizedTime(children[4]), GeneralizedTime(children[5]), GeneralizedTime(children[6]));
    }

    private static SesV4TbsSign ParseTbsV4Node(DerNode node, SesLimits limits)
    {
        var children = Sequence(node);
        if (children.Length is not (5 or 6)) throw new InvalidDataException("SES v4 TBS_Sign must contain version/eseal/timeInfo/dataHash/propertyInfo and optional [0] extDatas.");
        var version = HeaderVersion(children[0]);
        if (version != 4) throw new InvalidDataException($"SES v4 parse requires TBS_Sign version 4; declared {version}.");
        var seal = ParseSealV4Node(children[1], limits);
        var timeInfo = GeneralizedTime(children[2]);
        var dataHash = BitString(children[3], limits);
        var propertyInfo = Ia5(children[4], limits);
        var extensions = children.Length == 6 ? ParseExtensions(ExplicitTag0(children[5]), limits) : [];
        return new SesV4TbsSign(version, seal, timeInfo, dataHash, propertyInfo, extensions);
    }

    private static SesV5Seal ParseSealV5Node(DerNode root, SesLimits limits)
    {
        var children = Sequence(root);
        if (children.Length is not (4 or 5)) throw new InvalidDataException("SES v5 seal must contain esealInfo/cert/signAlgID/signedValue and optional [0] timeStamp.");
        var info = ParseSealV5InfoNode(children[0], limits);
        var cert = OctetString(children[1], limits);
        var algorithm = Oid(children[2]);
        var signedValue = BitString(children[3], limits);
        byte[]? timeStamp = null;
        if (children.Length == 5) timeStamp = BitString(ExplicitTag0(children[4]), limits);
        return new SesV5Seal(info, cert, algorithm, signedValue, timeStamp);
    }

    private static SesV5SealInfo ParseSealV5InfoNode(DerNode node, SesLimits limits)
    {
        var children = Sequence(node);
        if (children.Length is not (4 or 5)) throw new InvalidDataException("SES_SealInfo must contain header/esID/property/picture and optional extDatas.");
        var header = ParseHeader(children[0], limits, 5);
        var esId = Ia5(children[1], limits);
        var property = ParsePropertyV5Node(children[2], limits);
        var picture = ParsePicture(children[3], limits);
        var extensions = children.Length == 5 ? ParseExtensions(children[4], limits) : [];
        return new SesV5SealInfo(header, esId, property, picture, extensions);
    }

    private static SesV5Property ParsePropertyV5Node(DerNode node, SesLimits limits)
    {
        var children = Sequence(node);
        if (children.Length != 7) throw new InvalidDataException("SES v5 SES_ESPropertyInfo must contain type/name/certListType/certList/createDate/validStart/validEnd.");
        var type = NonNegativeInt(children[0], "seal type");
        var name = Utf8(children[1], limits);
        var certListType = NonNegativeInt(children[2], "certListType");
        if (certListType is not (1 or 2)) throw new InvalidDataException($"SES v5 certListType must be 1 (certs) or 2 (digests); declared {certListType}.");
        var certs = new List<byte[]>();
        var digests = new List<SesCertDigest>();
        foreach (var item in Sequence(children[3]))
        {
            if (certListType == 1) certs.Add(OctetString(item, limits));
            else
            {
                var digest = Sequence(item);
                if (digest.Length != 2) throw new InvalidDataException("CertDigestObj must contain type/value.");
                digests.Add(new SesCertDigest(Printable(digest[0], limits), OctetString(digest[1], limits)));
            }
        }
        return new SesV5Property(type, name, certListType, certs, digests,
            GeneralizedTime(children[4]), GeneralizedTime(children[5]), GeneralizedTime(children[6]));
    }

    private static SesV5TbsSign ParseTbsV5Node(DerNode node, SesLimits limits)
    {
        var children = Sequence(node);
        if (children.Length is not (5 or 6)) throw new InvalidDataException("SES v5 TBS_Sign must contain version/eseal/timeInfo/dataHash/propertyInfo and optional [0] extDatas.");
        var version = HeaderVersion(children[0]);
        if (version != 5) throw new InvalidDataException($"SES v5 parse requires TBS_Sign version 5; declared {version}.");
        var seal = ParseSealV5Node(children[1], limits);
        var timeInfo = GeneralizedTime(children[2]);
        var dataHash = BitString(children[3], limits);
        var propertyInfo = Ia5(children[4], limits);
        var extensions = children.Length == 6 ? ParseExtensions(ExplicitTag0(children[5]), limits) : [];
        return new SesV5TbsSign(version, seal, timeInfo, dataHash, propertyInfo, extensions);
    }

    private static DerNode ExplicitTag0(DerNode node)
    {
        if (node.Tag != 0xA0 || node.Children is null || node.Children.Length != 1) throw new InvalidDataException("Expected explicit [0] tag wrapping exactly one element.");
        return node.Children[0];
    }

    private static SesSignInfo ParseSignInfoNode(DerNode node, SesLimits limits)
    {
        var children = Sequence(node);
        if (children.Length != 3) throw new InvalidDataException("SES_SignInfo must contain cert/signatureAlgorithm/signData.");
        return new SesSignInfo(OctetString(children[0], limits), Oid(children[1]), BitString(children[2], limits));
    }

    private static SesTbsSign ParseTbsNode(DerNode node, SesLimits limits)
    {
        var children = Sequence(node);
        if (children.Length != 7) throw new InvalidDataException("TBS_Sign must contain version/eseal/timeInfo/dataHash/propertyInfo/cert/signatureAlgorithm.");
        var version = HeaderVersion(children[0]);
        if (version != 1) throw new InvalidDataException($"SES v1 parse requires TBS_Sign version 1; declared {version}.");
        return new SesTbsSign(version, ParseSealNode(children[1], limits), BitString(children[2], limits), BitString(children[3], limits),
            Ia5(children[4], limits), OctetString(children[5], limits), Oid(children[6]));
    }

    private static SesExtData ParseExtData(DerNode node, SesLimits limits)
    {
        var children = Sequence(node);
        // ASN.1 DEFAULT FALSE: the critical BOOLEAN may be absent on the wire.
        return children.Length switch
        {
            2 => new SesExtData(Oid(children[0]), false, OctetString(children[1], limits)),
            3 => new SesExtData(Oid(children[0]), Boolean(children[1]), OctetString(children[2], limits)),
            _ => throw new InvalidDataException("ExtData must contain extnID/[critical]/extnValue.")
        };
    }

    private static DerNode[] Sequence(DerNode node)
    {
        if (node.Tag != 0x30 || node.Children is null) throw new InvalidDataException("Expected DER SEQUENCE.");
        return node.Children;
    }

    private static DerNode Expect(DerNode parent, int index, byte tag)
    {
        var children = Sequence(parent);
        if (index >= children.Length) throw new InvalidDataException("SES structure is missing a required element.");
        var node = children[index];
        if (node.Tag != tag) throw new InvalidDataException($"Expected DER tag 0x{tag:X2}; found 0x{node.Tag:X2}.");
        return node;
    }

    private static long Integer(DerNode node)
    {
        if (node.Tag != 0x02) throw new InvalidDataException("Expected DER INTEGER.");
        var content = node.Content;
        if (content.Length is < 1 or > 8) throw new InvalidDataException("DER INTEGER length must be 1..8 bytes.");
        if (content.Length > 1 && content[0] == 0 && (content[1] & 0x80) == 0) throw new InvalidDataException("DER INTEGER is not minimally encoded.");
        if (content.Length > 1 && content[0] == 0xFF && (content[1] & 0x80) != 0) throw new InvalidDataException("DER INTEGER is not minimally encoded.");
        long value = (sbyte)content[0];
        for (var i = 1; i < content.Length; i++) value = (value << 8) | content[i];
        return value;
    }

    private static int NonNegativeInt(DerNode node, string field)
    {
        var value = Integer(node);
        if (value is < 0 or > int.MaxValue) throw new InvalidDataException($"SES {field} is out of range.");
        return (int)value;
    }

    private static bool Boolean(DerNode node)
    {
        if (node.Tag != 0x01 || node.Content.Length != 1) throw new InvalidDataException("Expected DER BOOLEAN.");
        return node.Content[0] switch { 0 => false, 0xFF => true, _ => throw new InvalidDataException("DER BOOLEAN true must be encoded as 0xFF.") };
    }

    private static string Ia5(DerNode node, SesLimits limits)
    {
        if (node.Tag != 0x16) throw new InvalidDataException("Expected DER IA5String.");
        var content = node.Content;
        if (content.Length > limits.MaxStringChars) throw new InvalidDataException("SES IA5String length limit exceeded.");
        foreach (var b in content) if (b > 0x7F) throw new InvalidDataException("IA5String contains non-ASCII bytes.");
        return Encoding.ASCII.GetString(content);
    }

    private static string Utf8(DerNode node, SesLimits limits)
    {
        if (node.Tag != 0x0C) throw new InvalidDataException("Expected DER UTF8String.");
        var content = node.Content;
        if (content.Length > 4 * limits.MaxStringChars) throw new InvalidDataException("SES UTF8String length limit exceeded.");
        var text = new UTF8Encoding(false, true).GetString(content);
        if (text.Length > limits.MaxStringChars) throw new InvalidDataException("SES UTF8String character limit exceeded.");
        return text;
    }

    private static string UtcTime(DerNode node)
    {
        if (node.Tag != 0x17) throw new InvalidDataException("Expected DER UTCTime; GeneralizedTime and other forms are refused.");
        var content = node.Content;
        if (content.Length != 13 || content[12] != (byte)'Z') throw new InvalidDataException("UTCTime must be YYMMDDHHMMSSZ.");
        Span<int> parts = stackalloc int[6];
        for (var i = 0; i < 6; i++)
        {
            var hi = content[i * 2] - (byte)'0';
            var lo = content[i * 2 + 1] - (byte)'0';
            if (hi is < 0 or > 9 || lo is < 0 or > 9) throw new InvalidDataException("UTCTime contains non-digit characters.");
            parts[i] = hi * 10 + lo;
        }
        if (parts[1] is < 1 or > 12 || parts[2] is < 1 or > 31 || parts[3] > 23 || parts[4] > 59 || parts[5] > 59) throw new InvalidDataException("UTCTime field out of range.");
        return Encoding.ASCII.GetString(content);
    }

    private static string GeneralizedTime(DerNode node)
    {
        if (node.Tag != 0x18) throw new InvalidDataException("Expected DER GeneralizedTime; UTCTime and other forms are refused.");
        var content = node.Content;
        if (content.Length != 15 || content[14] != (byte)'Z') throw new InvalidDataException("GeneralizedTime must be YYYYMMDDHHMMSSZ.");
        for (var i = 0; i < 4; i++)
        {
            var digit = content[i] - (byte)'0';
            if (digit is < 0 or > 9) throw new InvalidDataException("GeneralizedTime contains non-digit characters.");
        }
        Span<int> parts = stackalloc int[5];
        for (var i = 0; i < 5; i++)
        {
            var hi = content[4 + i * 2] - (byte)'0';
            var lo = content[5 + i * 2] - (byte)'0';
            if (hi is < 0 or > 9 || lo is < 0 or > 9) throw new InvalidDataException("GeneralizedTime contains non-digit characters.");
            parts[i] = hi * 10 + lo;
        }
        if (parts[0] is < 1 or > 12 || parts[1] is < 1 or > 31 || parts[2] > 23 || parts[3] > 59 || parts[4] > 59) throw new InvalidDataException("GeneralizedTime field out of range.");
        return Encoding.ASCII.GetString(content);
    }

    private static string Printable(DerNode node, SesLimits limits)
    {
        if (node.Tag != 0x13) throw new InvalidDataException("Expected DER PrintableString.");
        var content = node.Content;
        if (content.Length > limits.MaxStringChars) throw new InvalidDataException("SES PrintableString length limit exceeded.");
        foreach (var b in content)
        {
            var allowed = b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9'
                or (byte)' ' or (byte)'\'' or (byte)'(' or (byte)')' or (byte)'+' or (byte)',' or (byte)'-' or (byte)'.' or (byte)'/' or (byte)':' or (byte)'=' or (byte)'?';
            if (!allowed) throw new InvalidDataException("PrintableString contains characters outside the ASN.1 printable set.");
        }
        return Encoding.ASCII.GetString(content);
    }

    private static byte[] OctetString(DerNode node, SesLimits limits)
    {
        if (node.Tag != 0x04) throw new InvalidDataException("Expected DER OCTET STRING.");
        if (node.Content.Length > limits.MaxOpaqueBytes) throw new InvalidDataException("SES opaque field byte limit exceeded.");
        return node.Content.ToArray();
    }

    private static byte[] BitString(DerNode node, SesLimits limits)
    {
        if (node.Tag != 0x03) throw new InvalidDataException("Expected DER BIT STRING.");
        var content = node.Content;
        if (content.Length < 1 || content[0] != 0) throw new InvalidDataException("SES BIT STRING must be whole bytes (unused-bits octet 0).");
        if (content.Length - 1 > limits.MaxOpaqueBytes) throw new InvalidDataException("SES opaque field byte limit exceeded.");
        return content[1..].ToArray();
    }

    private static string Oid(DerNode node)
    {
        if (node.Tag != 0x06) throw new InvalidDataException("Expected DER OBJECT IDENTIFIER.");
        var content = node.Content;
        if (content.Length is < 1 or > 128) throw new InvalidDataException("DER OID length must be 1..128 bytes.");
        var text = new StringBuilder();
        ulong first = 0;
        var at = 0;
        while (true)
        {
            var b = content[at++];
            first = (first << 7) | (uint)(b & 0x7F);
            if (first > uint.MaxValue) throw new InvalidDataException("DER OID first subidentifier is out of range.");
            if ((b & 0x80) == 0) break;
            if (at >= content.Length) throw new InvalidDataException("DER OID is truncated.");
        }
        text.Append(first < 40 ? 0 : first < 80 ? 1 : 2).Append('.').Append(first < 40 ? first : first < 80 ? first - 40 : first - 80);
        while (at < content.Length)
        {
            ulong arc = 0;
            var digits = 0;
            while (true)
            {
                if (at >= content.Length) throw new InvalidDataException("DER OID is truncated.");
                var b = content[at++];
                if (digits == 0 && b == 0x80) throw new InvalidDataException("DER OID subidentifier is not minimally encoded.");
                arc = (arc << 7) | (uint)(b & 0x7F);
                if (arc > uint.MaxValue) throw new InvalidDataException("DER OID arc is out of range.");
                digits++;
                if ((b & 0x80) == 0) break;
            }
            text.Append('.').Append(arc);
        }
        return text.ToString();
    }

    private sealed class DerNode(byte tag, byte[] data, int offset, int length)
    {
        internal byte Tag = tag;
        internal DerNode[]? Children;
        internal ReadOnlySpan<byte> Content => data.AsSpan(offset, length);
    }

    private static class DerReader
    {
        internal static DerNode Parse(byte[] der, SesLimits limits)
        {
            if (der.Length == 0 || der.Length > limits.MaxInputBytes) throw new InvalidDataException("SES DER input byte limit exceeded.");
            var nodes = 0;
            var root = ReadNode(der, 0, der.Length, 0, limits, ref nodes);
            if (root.End != der.Length) throw new InvalidDataException("Trailing bytes after SES DER root.");
            return root.Node;
        }

        private static (DerNode Node, int End) ReadNode(byte[] der, int start, int end, int depth, SesLimits limits, ref int nodes)
        {
            if (depth > limits.MaxDepth) throw new InvalidDataException("SES DER depth limit exceeded.");
            if (++nodes > limits.MaxNodes) throw new InvalidDataException("SES DER node limit exceeded.");
            if (start >= end) throw new InvalidDataException("SES DER is truncated.");
            var tag = der[start];
            if ((tag & 0x1F) == 0x1F) throw new InvalidDataException("High-tag-number DER form is not supported.");
            var at = start + 1;
            if (at >= end) throw new InvalidDataException("SES DER length is truncated.");
            int length;
            var first = der[at++];
            if (first < 0x80) length = first;
            else
            {
                var count = first & 0x7F;
                if (count == 0) throw new InvalidDataException("Indefinite DER lengths are not supported.");
                if (count > 4 || at + count > end) throw new InvalidDataException("DER long-form length is out of range.");
                if (der[at] == 0) throw new InvalidDataException("DER long-form length is not minimally encoded.");
                length = 0;
                for (var i = 0; i < count; i++) length = (length << 8) | der[at++];
                if (length < 0x80) throw new InvalidDataException("DER long-form length is not minimally encoded.");
            }
            if (length > end - at) throw new InvalidDataException("SES DER content is truncated.");
            var node = new DerNode(tag, der, at, length);
            if ((tag & 0x20) != 0)
            {
                var children = new List<DerNode>();
                var cursor = at;
                while (cursor < at + length)
                {
                    if (children.Count >= limits.MaxSequenceElements) throw new InvalidDataException("SES DER sequence element limit exceeded.");
                    var (child, next) = ReadNode(der, cursor, at + length, depth + 1, limits, ref nodes);
                    children.Add(child);
                    cursor = next;
                }
                node.Children = children.ToArray();
            }
            return (node, at + length);
        }
    }
}