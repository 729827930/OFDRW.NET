namespace Ofdrw.Tool;

/// <summary>Budgets for the SES v4/v5 structure builder; every limit refuses explicitly.</summary>
public sealed record SesBuilderLimits(
    int MaxOutputBytes = 8 * 1024 * 1024,
    int MaxOpaqueBytes = 4 * 1024 * 1024,
    int MaxStringChars = 4096,
    int MaxExtensions = 256,
    int MaxCerts = 4096);

/// <summary>Bounded SES v4 (GB/T 38540-2020) and v5 (GM/T 0031-2025) seal/signature write path, the structural
/// dual of the read-only <see cref="SesStructure"/> v4/v5 parsers and mirroring upstream
/// org.ofdrw.gm.ses.v4/v5 SESeal/SES_SealInfo/TBS_Sign/SES_Signature.toASN1Primitive. Takes the complete read-model
/// records and re-encodes them to DER: SES_SealInfo extDatas is a plain SEQUENCE, TBS_Sign extDatas and the
/// seal/signature timeStamp are [0] EXPLICIT, property dates are GeneralizedTime, and every ExtData emits its
/// critical BOOLEAN (3 elements) exactly as upstream does. v4 seals have no seal-level timeStamp; v5 seals may.
/// Pure structure assembly: certificates, signature values, dataHash, timeStamps and picture data stay opaque
/// bytes copied verbatim; nothing is signed, verified, hashed, encrypted, chain/trust-checked, decrypted, executed
/// or fetched, and no private key is read. Synthetic seal data only. Two normalizations are inherent to the read
/// model: an empty Extensions list is emitted as absent, and a 2-element critical-absent ExtData normalizes to
/// 3 elements; the committed v4/v5 samples avoid both edges so Build(Parse(sample)) is byte-exact. Every count and
/// byte budget refuses explicitly. NOT_VERIFIED; not the full OFD document signing flow.</summary>
public static class SesStructureBuilder
{
    /// <summary>Re-encode a parsed v1 seal (esealInfo/signInfo, GM/T 0031-2014) to DER.</summary>
    public static byte[] BuildSealV1(SesSeal seal, SesBuilderLimits? limits = null)
    {
        var l = limits ?? new SesBuilderLimits();
        if (seal is null) throw new ArgumentException("SES seal must not be null.");
        return Bounded(SealV1(seal, l), l);
    }

    /// <summary>Re-encode a parsed v1 signature (toSign/signature, GM/T 0031-2014) to DER.</summary>
    public static byte[] BuildSignatureV1(SesSignature signature, SesBuilderLimits? limits = null)
    {
        var l = limits ?? new SesBuilderLimits();
        if (signature is null) throw new ArgumentException("SES signature must not be null.");
        return Bounded(DerWriter.Sequence(
            TbsV1(signature.ToSign, l),
            Bits(signature.SignatureValue, l, "signature value")), l);
    }

    /// <summary>Re-encode a parsed v4 seal (esealInfo/cert/signAlgID/signedValue) to DER.</summary>
    public static byte[] BuildSealV4(SesV4Seal seal, SesBuilderLimits? limits = null)
    {
        var l = limits ?? new SesBuilderLimits();
        if (seal is null) throw new ArgumentException("SES seal must not be null.");
        return Bounded(SealV4(seal, l), l);
    }

    /// <summary>Re-encode a parsed v4 signature (toSign/cert/signatureAlgID/signature/[0] timeStamp) to DER.</summary>
    public static byte[] BuildSignatureV4(SesV4Signature signature, SesBuilderLimits? limits = null)
    {
        var l = limits ?? new SesBuilderLimits();
        if (signature is null) throw new ArgumentException("SES signature must not be null.");
        var children = new List<byte[]>
        {
            TbsV4(signature.ToSign, l),
            Octet(signature.CertDer, l, "signature certificate"),
            DerWriter.Oid(signature.SignatureAlgorithm),
            Bits(signature.SignatureValue, l, "signature value")
        };
        if (signature.TimeStamp is not null) children.Add(DerWriter.ExplicitTag(0, Bits(signature.TimeStamp, l, "signature timeStamp")));
        return Bounded(DerWriter.Sequence(children.ToArray()), l);
    }

    /// <summary>Re-encode a parsed v5 seal (esealInfo/cert/signAlgID/signedValue/[0] timeStamp) to DER.</summary>
    public static byte[] BuildSealV5(SesV5Seal seal, SesBuilderLimits? limits = null)
    {
        var l = limits ?? new SesBuilderLimits();
        if (seal is null) throw new ArgumentException("SES seal must not be null.");
        return Bounded(SealV5(seal, l), l);
    }

    /// <summary>Re-encode a parsed v5 signature (toSign/cert/signatureAlgID/signature/[0] timeStamp) to DER.</summary>
    public static byte[] BuildSignatureV5(SesV5Signature signature, SesBuilderLimits? limits = null)
    {
        var l = limits ?? new SesBuilderLimits();
        if (signature is null) throw new ArgumentException("SES signature must not be null.");
        var children = new List<byte[]>
        {
            TbsV5(signature.ToSign, l),
            Octet(signature.CertDer, l, "signature certificate"),
            DerWriter.Oid(signature.SignatureAlgorithm),
            Bits(signature.SignatureValue, l, "signature value")
        };
        if (signature.TimeStamp is not null) children.Add(DerWriter.ExplicitTag(0, Bits(signature.TimeStamp, l, "signature timeStamp")));
        return Bounded(DerWriter.Sequence(children.ToArray()), l);
    }

    private static byte[] SealV1(SesSeal seal, SesBuilderLimits l)
    {
        if (seal.Info is null) throw new ArgumentException("SES v1 seal Info must not be null.");
        if (seal.SignInfo is null) throw new ArgumentException("SES v1 seal SignInfo must not be null.");
        return DerWriter.Sequence(
            SealInfoV1(seal.Info, l),
            DerWriter.Sequence(
                Octet(seal.SignInfo.CertDer, l, "seal certificate"),
                DerWriter.Oid(seal.SignInfo.SignatureAlgorithm),
                Bits(seal.SignInfo.SignData, l, "seal signData")));
    }

    private static byte[] SealV4(SesV4Seal seal, SesBuilderLimits l) => DerWriter.Sequence(
        SealInfoV4(seal.Info, l),
        Octet(seal.CertDer, l, "seal certificate"),
        DerWriter.Oid(seal.SignatureAlgorithm),
        Bits(seal.SignedValue, l, "seal signedValue"));

    private static byte[] SealV5(SesV5Seal seal, SesBuilderLimits l)
    {
        var children = new List<byte[]>
        {
            SealInfoV5(seal.Info, l),
            Octet(seal.CertDer, l, "seal certificate"),
            DerWriter.Oid(seal.SignatureAlgorithm),
            Bits(seal.SignedValue, l, "seal signedValue")
        };
        if (seal.TimeStamp is not null) children.Add(DerWriter.ExplicitTag(0, Bits(seal.TimeStamp, l, "seal timeStamp")));
        return DerWriter.Sequence(children.ToArray());
    }

    internal static byte[] SealInfoV1(SesSealInfo info, SesBuilderLimits l)
    {
        var p = info.Property;
        var certs = p.Certs ?? (p.CertListCount == 0
            ? Array.Empty<byte[]>()
            : throw new ArgumentException("SES v1 seal property must include Certs matching CertListCount."));
        if (certs.Count != p.CertListCount)
            throw new InvalidDataException($"SES v1 CertListCount ({p.CertListCount}) does not match Certs.Count ({certs.Count}).");
        if (certs.Count > l.MaxCerts) throw new InvalidDataException("SES certList count limit exceeded.");
        var certItems = new byte[certs.Count][];
        for (var i = 0; i < certs.Count; i++) certItems[i] = Octet(certs[i], l, "certList certificate");

        var propDer = DerWriter.Sequence(
            Int(p.Type, "seal type"),
            Utf8(p.Name, l, "seal name"),
            DerWriter.Sequence(certItems),
            DerWriter.UtcTime(p.CreateDate),
            DerWriter.UtcTime(p.ValidStart),
            DerWriter.UtcTime(p.ValidEnd));

        var children = new List<byte[]>
        {
            Header(info.Header, 1, l),
            Ia5(info.EsId, l, "esID"),
            propDer,
            Picture(info.Picture, l)
        };
        if (info.Extensions.Count > 0) children.Add(Extensions(info.Extensions, l));
        return DerWriter.Sequence(children.ToArray());
    }

    internal static byte[] SealInfoV4(SesV4SealInfo info, SesBuilderLimits l)
    {
        var p = info.Property;
        var children = new List<byte[]>
        {
            Header(info.Header, 4, l),
            Ia5(info.EsId, l, "esID"),
            Property(p.Type, p.Name, p.CertListType, p.Certs, p.CertDigests, p.CreateDate, p.ValidStart, p.ValidEnd, l),
            Picture(info.Picture, l)
        };
        if (info.Extensions.Count > 0) children.Add(Extensions(info.Extensions, l));
        return DerWriter.Sequence(children.ToArray());
    }

    internal static byte[] SealInfoV5(SesV5SealInfo info, SesBuilderLimits l)
    {
        var p = info.Property;
        var children = new List<byte[]>
        {
            Header(info.Header, 5, l),
            Ia5(info.EsId, l, "esID"),
            Property(p.Type, p.Name, p.CertListType, p.Certs, p.CertDigests, p.CreateDate, p.ValidStart, p.ValidEnd, l),
            Picture(info.Picture, l)
        };
        if (info.Extensions.Count > 0) children.Add(Extensions(info.Extensions, l));
        return DerWriter.Sequence(children.ToArray());
    }

    internal static byte[] TbsV1(SesTbsSign tbs, SesBuilderLimits l)
    {
        if (tbs.Version != 1) throw new InvalidDataException($"SES v1 build requires TBS_Sign version 1; declared {tbs.Version}.");
        return DerWriter.Sequence(
            Int(tbs.Version, "TBS_Sign version"),
            SealV1(tbs.Seal, l),
            Bits(tbs.TimeInfo, l, "timeInfo"),
            Bits(tbs.DataHash, l, "dataHash"),
            Ia5(tbs.PropertyInfo, l, "propertyInfo"),
            Octet(tbs.CertDer, l, "signer certificate"),
            DerWriter.Oid(tbs.SignatureAlgorithm));
    }

    internal static byte[] TbsV4(SesV4TbsSign tbs, SesBuilderLimits l)
    {
        if (tbs.Version != 4) throw new InvalidDataException($"SES v4 build requires TBS_Sign version 4; declared {tbs.Version}.");
        var children = new List<byte[]>
        {
            Int(tbs.Version, "TBS_Sign version"),
            SealV4(tbs.Seal, l),
            DerWriter.GeneralizedTime(tbs.TimeInfo),
            Bits(tbs.DataHash, l, "dataHash"),
            Ia5(tbs.PropertyInfo, l, "propertyInfo")
        };
        if (tbs.Extensions.Count > 0) children.Add(DerWriter.ExplicitTag(0, Extensions(tbs.Extensions, l)));
        return DerWriter.Sequence(children.ToArray());
    }

    internal static byte[] TbsV5(SesV5TbsSign tbs, SesBuilderLimits l)
    {
        if (tbs.Version != 5) throw new InvalidDataException($"SES v5 build requires TBS_Sign version 5; declared {tbs.Version}.");
        var children = new List<byte[]>
        {
            Int(tbs.Version, "TBS_Sign version"),
            SealV5(tbs.Seal, l),
            DerWriter.GeneralizedTime(tbs.TimeInfo),
            Bits(tbs.DataHash, l, "dataHash"),
            Ia5(tbs.PropertyInfo, l, "propertyInfo")
        };
        if (tbs.Extensions.Count > 0) children.Add(DerWriter.ExplicitTag(0, Extensions(tbs.Extensions, l)));
        return DerWriter.Sequence(children.ToArray());
    }

    private static byte[] Header(SesHeader header, int expectedVersion, SesBuilderLimits l)
    {
        if (header.Id != "ES") throw new InvalidDataException("SES_Header id must be \"ES\".");
        if (header.Version != expectedVersion) throw new InvalidDataException($"SES v{expectedVersion} build requires header version {expectedVersion}; declared {header.Version}.");
        return DerWriter.Sequence(Ia5(header.Id, l, "header id"), Int(header.Version, "header version"), Ia5(header.Vid, l, "header vid"));
    }

    private static byte[] Property(int type, string name, int certListType, IReadOnlyList<byte[]> certs, IReadOnlyList<SesCertDigest> digests,
        string createDate, string validStart, string validEnd, SesBuilderLimits l) => DerWriter.Sequence(
        Int(type, "seal type"),
        Utf8(name, l, "seal name"),
        Int(certListType, "certListType"),
        CertList(certListType, certs, digests, l),
        DerWriter.GeneralizedTime(createDate),
        DerWriter.GeneralizedTime(validStart),
        DerWriter.GeneralizedTime(validEnd));

    private static byte[] CertList(int certListType, IReadOnlyList<byte[]> certs, IReadOnlyList<SesCertDigest> digests, SesBuilderLimits l)
    {
        if (certListType is not (1 or 2)) throw new InvalidDataException($"SES certListType must be 1 (certs) or 2 (digests); declared {certListType}.");
        if (certListType == 1)
        {
            if (certs.Count > l.MaxCerts) throw new InvalidDataException("SES certList count limit exceeded.");
            var items = new byte[certs.Count][];
            for (var i = 0; i < certs.Count; i++) items[i] = Octet(certs[i], l, "certList certificate");
            return DerWriter.Sequence(items);
        }
        if (digests.Count > l.MaxCerts) throw new InvalidDataException("SES certList count limit exceeded.");
        var digestItems = new byte[digests.Count][];
        for (var i = 0; i < digests.Count; i++)
            digestItems[i] = DerWriter.Sequence(Printable(digests[i].Type, l, "certDigest type"), Octet(digests[i].Value, l, "certDigest value"));
        return DerWriter.Sequence(digestItems);
    }

    private static byte[] Picture(SesPicture picture, SesBuilderLimits l) => DerWriter.Sequence(
        Ia5(picture.Type, l, "picture type"),
        Octet(picture.Data, l, "picture data"),
        Int(picture.WidthMm, "picture width"),
        Int(picture.HeightMm, "picture height"));

    private static byte[] Extensions(IReadOnlyList<SesExtData> extensions, SesBuilderLimits l)
    {
        if (extensions.Count > l.MaxExtensions) throw new InvalidDataException("SES extension count limit exceeded.");
        var items = new byte[extensions.Count][];
        for (var i = 0; i < extensions.Count; i++)
        {
            var e = extensions[i];
            items[i] = DerWriter.Sequence(DerWriter.Oid(e.Oid), DerWriter.Boolean(e.Critical), Octet(e.Value, l, "extension value"));
        }
        return DerWriter.Sequence(items);
    }

    private static byte[] Int(int value, string field)
    {
        if (value < 0) throw new InvalidDataException($"SES {field} must be non-negative.");
        Span<byte> be = stackalloc byte[4];
        be[0] = (byte)(value >> 24);
        be[1] = (byte)(value >> 16);
        be[2] = (byte)(value >> 8);
        be[3] = (byte)value;
        return DerWriter.Integer(be);
    }

    private static byte[] Octet(byte[] data, SesBuilderLimits l, string field)
    {
        if (data is null) throw new ArgumentException($"SES {field} must not be null.");
        if (data.Length > l.MaxOpaqueBytes) throw new InvalidDataException($"SES {field} byte limit exceeded.");
        return DerWriter.OctetString(data);
    }

    private static byte[] Bits(byte[] data, SesBuilderLimits l, string field)
    {
        if (data is null) throw new ArgumentException($"SES {field} must not be null.");
        if (data.Length > l.MaxOpaqueBytes) throw new InvalidDataException($"SES {field} byte limit exceeded.");
        return DerWriter.BitString(data);
    }

    private static byte[] Ia5(string text, SesBuilderLimits l, string field)
    {
        if (text is null) throw new ArgumentException($"SES {field} must not be null.");
        if (text.Length > l.MaxStringChars) throw new InvalidDataException($"SES {field} length limit exceeded.");
        return DerWriter.Ia5String(text);
    }

    private static byte[] Utf8(string text, SesBuilderLimits l, string field)
    {
        if (text is null) throw new ArgumentException($"SES {field} must not be null.");
        if (text.Length > l.MaxStringChars) throw new InvalidDataException($"SES {field} character limit exceeded.");
        return DerWriter.Utf8String(text);
    }

    private static byte[] Printable(string text, SesBuilderLimits l, string field)
    {
        if (text is null) throw new ArgumentException($"SES {field} must not be null.");
        if (text.Length > l.MaxStringChars) throw new InvalidDataException($"SES {field} length limit exceeded.");
        return DerWriter.PrintableString(text);
    }

    private static byte[] Bounded(byte[] der, SesBuilderLimits l)
    {
        if (der.Length > l.MaxOutputBytes) throw new InvalidDataException("SES output byte limit exceeded.");
        return der;
    }
}