using System.Text;

namespace Ofdrw.Tool;

/// <summary>Budgets for the read-only X.509 certificate DER reader; every limit refuses explicitly.</summary>
public sealed record X509Limits(
    int MaxInputBytes = 1024 * 1024,
    int MaxDepth = 16,
    int MaxSequenceElements = 4096,
    int MaxNodes = 100000,
    int MaxStringChars = 4096,
    int MaxOpaqueBytes = 1024 * 1024,
    int MaxExtensions = 256,
    int MaxRdns = 64,
    int MaxAttributesPerRdn = 16,
    int MaxSerialBytes = 20);

public sealed record X509AlgorithmIdentifier(string Algorithm, byte[]? Parameters);
public sealed record X509Attribute(string Type, string? Name, string Value, string ValueType);
public sealed record X509Rdn(IReadOnlyList<X509Attribute> Attributes);
public sealed record X509Name(IReadOnlyList<X509Rdn> Rdns);
public sealed record X509Validity(string NotBefore, string NotBeforeKind, string NotAfter, string NotAfterKind);
public sealed record X509PublicKeyInfo(X509AlgorithmIdentifier Algorithm, byte[] PublicKey);
public sealed record X509Extension(string Oid, bool Critical, byte[] Value);
public sealed record X509TbsCertificate(
    int Version,
    byte[] SerialNumber,
    X509AlgorithmIdentifier Signature,
    X509Name Issuer,
    X509Validity Validity,
    X509Name Subject,
    X509PublicKeyInfo SubjectPublicKeyInfo,
    byte[]? IssuerUniqueId,
    byte[]? SubjectUniqueId,
    IReadOnlyList<X509Extension> Extensions);
public sealed record X509Certificate(X509TbsCertificate Tbs, X509AlgorithmIdentifier SignatureAlgorithm, byte[] SignatureValue);

/// <summary>Bounded read-only X.509 (RFC 5280) certificate DER structure parsing, mirroring the
/// certificate shape that upstream gm reads through BouncyCastle (CertTools.asn1 / PEMLoader.loadCert).
/// The public key, signature value, algorithm parameters and extension values stay opaque bytes;
/// nothing is verified, no chain/trust/validation-time check is performed, no private key is read,
/// decrypted, executed or fetched. Stricter than upstream: definite minimal DER only, positive
/// serialNumber within a byte budget, v1/v2/v3 version constraints, DirectoryString limited to
/// Printable/UTF8/IA5/BMP, and the outer signatureAlgorithm OID must equal the TBS signature OID.</summary>
public static class X509Structure
{
    public static X509Certificate ParseCertificate(byte[] der, X509Limits? limits = null)
    {
        var l = limits ?? new X509Limits();
        var root = DerReader.Parse(der, new DerLimits(l.MaxInputBytes, l.MaxDepth, l.MaxSequenceElements, l.MaxNodes));
        var children = Sequence(root);
        if (children.Length != 3) throw new InvalidDataException("X.509 Certificate must contain tbsCertificate/signatureAlgorithm/signatureValue.");
        var tbs = ParseTbs(children[0], l);
        var outerAlgorithm = ParseAlgorithmIdentifier(children[1], l);
        var signatureValue = BitString(children[2], l);
        if (tbs.Signature.Algorithm != outerAlgorithm.Algorithm) throw new InvalidDataException("X.509 signatureAlgorithm OID does not match tbsCertificate.signature OID.");
        return new X509Certificate(tbs, outerAlgorithm, signatureValue);
    }

    /// <summary>Validate a certificate, then copy its issuer Name and serialNumber TLVs verbatim for
    /// IssuerAndSerialNumber. Re-walks rather than re-encoding the parsed Name so the original string
    /// tags (e.g. UTF8String) and minimal INTEGER are preserved byte-for-byte.</summary>
    internal static (byte[] IssuerTlv, byte[] SerialTlv) IssuerAndSerialTlv(byte[] der, X509Limits l)
    {
        ParseCertificate(der, l);
        var root = DerReader.Parse(der, new DerLimits(l.MaxInputBytes, l.MaxDepth, l.MaxSequenceElements, l.MaxNodes));
        var tbs = Sequence(Sequence(root)[0]);
        var i = tbs[0].Tag == 0xA0 ? 1 : 0;
        return (tbs[i + 2].Encoded.ToArray(), tbs[i].Encoded.ToArray());
    }

    private static X509TbsCertificate ParseTbs(DerNode node, X509Limits l)
    {
        var children = Sequence(node);
        var index = 0;
        var version = 1;
        if (children.Length > 0 && children[0].Tag == 0xA0)
        {
            var declared = Integer(ExplicitTag(children[0], 0xA0));
            if (declared is < 0 or > 2) throw new InvalidDataException("X.509 version must be v1(0), v2(1) or v3(2).");
            version = (int)declared + 1;
            index = 1;
        }
        if (children.Length - index < 6) throw new InvalidDataException("X.509 TBSCertificate is missing required fields.");
        var serial = SerialNumber(children[index++], l);
        var signature = ParseAlgorithmIdentifier(children[index++], l);
        var issuer = ParseName(children[index++], l);
        var validity = ParseValidity(children[index++], l);
        var subject = ParseName(children[index++], l);
        var publicKeyInfo = ParsePublicKeyInfo(children[index++], l);
        byte[]? issuerUniqueId = null;
        byte[]? subjectUniqueId = null;
        var extensions = new List<X509Extension>();
        var lastOptional = 0;
        while (index < children.Length)
        {
            var child = children[index++];
            switch (child.Tag)
            {
                case 0x81:
                    if (lastOptional >= 1) throw new InvalidDataException("X.509 issuerUniqueID is out of order or duplicated.");
                    if (version < 2) throw new InvalidDataException("X.509 issuerUniqueID requires version v2 or v3.");
                    issuerUniqueId = ImplicitBitString(child, l);
                    lastOptional = 1;
                    break;
                case 0x82:
                    if (lastOptional >= 2) throw new InvalidDataException("X.509 subjectUniqueID is out of order or duplicated.");
                    if (version < 2) throw new InvalidDataException("X.509 subjectUniqueID requires version v2 or v3.");
                    subjectUniqueId = ImplicitBitString(child, l);
                    lastOptional = 2;
                    break;
                case 0xA3:
                    if (lastOptional >= 3) throw new InvalidDataException("X.509 extensions field is duplicated.");
                    if (version != 3) throw new InvalidDataException("X.509 extensions require version v3.");
                    extensions = ParseExtensions(ExplicitTag(child, 0xA3), l);
                    lastOptional = 3;
                    break;
                default:
                    throw new InvalidDataException($"Unexpected X.509 TBSCertificate field tag 0x{child.Tag:X2}.");
            }
        }
        return new X509TbsCertificate(version, serial, signature, issuer, validity, subject, publicKeyInfo,
            issuerUniqueId, subjectUniqueId, extensions);
    }

    internal static byte[] SerialNumber(DerNode node, X509Limits l)
    {
        if (node.Tag != 0x02) throw new InvalidDataException("Expected DER INTEGER for X.509 serialNumber.");
        var content = node.Content;
        if (content.Length < 1 || content.Length > l.MaxSerialBytes) throw new InvalidDataException($"X.509 serialNumber must be 1..{l.MaxSerialBytes} bytes.");
        if (content.Length > 1 && content[0] == 0 && (content[1] & 0x80) == 0) throw new InvalidDataException("X.509 serialNumber is not minimally encoded.");
        if ((content[0] & 0x80) != 0) throw new InvalidDataException("X.509 serialNumber must be non-negative.");
        return content.ToArray();
    }

    internal static X509AlgorithmIdentifier ParseAlgorithmIdentifier(DerNode node, X509Limits l)
    {
        var children = Sequence(node);
        if (children.Length is not (1 or 2)) throw new InvalidDataException("X.509 AlgorithmIdentifier must contain an algorithm OID and optional parameters.");
        var algorithm = Oid(children[0]);
        byte[]? parameters = null;
        if (children.Length == 2)
        {
            var encoded = children[1].Encoded;
            if (encoded.Length > l.MaxOpaqueBytes) throw new InvalidDataException("X.509 algorithm parameters byte limit exceeded.");
            parameters = encoded.ToArray();
        }
        return new X509AlgorithmIdentifier(algorithm, parameters);
    }

    internal static X509Name ParseName(DerNode node, X509Limits l)
    {
        var rdns = Sequence(node);
        if (rdns.Length > l.MaxRdns) throw new InvalidDataException("X.509 Name RDN count limit exceeded.");
        var list = new List<X509Rdn>();
        foreach (var rdn in rdns)
        {
            if (rdn.Tag != 0x31 || rdn.Children is null) throw new InvalidDataException("X.509 RelativeDistinguishedName must be a SET.");
            if (rdn.Children.Length < 1 || rdn.Children.Length > l.MaxAttributesPerRdn) throw new InvalidDataException("X.509 RDN attribute count limit exceeded.");
            var attributes = new List<X509Attribute>();
            foreach (var atv in rdn.Children)
            {
                var fields = Sequence(atv);
                if (fields.Length != 2) throw new InvalidDataException("X.509 AttributeTypeAndValue must contain type and value.");
                var type = Oid(fields[0]);
                var (value, valueType) = DirectoryString(fields[1], l);
                attributes.Add(new X509Attribute(type, AttributeName(type), value, valueType));
            }
            list.Add(new X509Rdn(attributes));
        }
        return new X509Name(list);
    }

    private static (string Value, string ValueType) DirectoryString(DerNode node, X509Limits l)
    {
        var content = node.Content;
        return node.Tag switch
        {
            0x13 => (Printable(content, l), "PrintableString"),
            0x0C => (Utf8(content, l), "UTF8String"),
            0x16 => (Ia5(content, l), "IA5String"),
            0x1E => (Bmp(content, l), "BMPString"),
            0x14 => throw new InvalidDataException("X.509 TeletexString/T61String DirectoryString is not supported."),
            0x1C => throw new InvalidDataException("X.509 UniversalString DirectoryString is not supported."),
            _ => throw new InvalidDataException($"X.509 DirectoryString tag 0x{node.Tag:X2} is not supported.")
        };
    }

    private static X509Validity ParseValidity(DerNode node, X509Limits l)
    {
        var children = Sequence(node);
        if (children.Length != 2) throw new InvalidDataException("X.509 Validity must contain notBefore and notAfter.");
        var (notBefore, notBeforeKind) = Time(children[0]);
        var (notAfter, notAfterKind) = Time(children[1]);
        return new X509Validity(notBefore, notBeforeKind, notAfter, notAfterKind);
    }

    private static (string Value, string Kind) Time(DerNode node) => node.Tag switch
    {
        0x17 => (UtcTime(node), "utcTime"),
        0x18 => (GeneralizedTime(node), "generalTime"),
        _ => throw new InvalidDataException("X.509 Time must be UTCTime or GeneralizedTime.")
    };

    private static X509PublicKeyInfo ParsePublicKeyInfo(DerNode node, X509Limits l)
    {
        var children = Sequence(node);
        if (children.Length != 2) throw new InvalidDataException("X.509 SubjectPublicKeyInfo must contain algorithm and subjectPublicKey.");
        return new X509PublicKeyInfo(ParseAlgorithmIdentifier(children[0], l), BitString(children[1], l));
    }

    private static List<X509Extension> ParseExtensions(DerNode node, X509Limits l)
    {
        var items = Sequence(node);
        if (items.Length < 1 || items.Length > l.MaxExtensions) throw new InvalidDataException("X.509 Extensions count limit exceeded.");
        var list = new List<X509Extension>();
        foreach (var item in items)
        {
            var fields = Sequence(item);
            // ASN.1 DEFAULT FALSE: the critical BOOLEAN may be absent on the wire.
            switch (fields.Length)
            {
                case 2: list.Add(new X509Extension(Oid(fields[0]), false, OctetString(fields[1], l))); break;
                case 3: list.Add(new X509Extension(Oid(fields[0]), Boolean(fields[1]), OctetString(fields[2], l))); break;
                default: throw new InvalidDataException("X.509 Extension must contain extnID/[critical]/extnValue.");
            }
        }
        return list;
    }

    private static string? AttributeName(string oid) => oid switch
    {
        "2.5.4.3" => "CN",
        "2.5.4.6" => "C",
        "2.5.4.7" => "L",
        "2.5.4.8" => "ST",
        "2.5.4.10" => "O",
        "2.5.4.11" => "OU",
        "2.5.4.5" => "serialNumber",
        "2.5.4.4" => "SN",
        "2.5.4.42" => "GN",
        "2.5.4.9" => "street",
        "2.5.4.17" => "postalCode",
        "1.2.840.113549.1.9.1" => "emailAddress",
        "0.9.2342.19200300.100.1.25" => "DC",
        "0.9.2342.19200300.100.1.1" => "UID",
        _ => null
    };

    internal static DerNode[] Sequence(DerNode node)
    {
        if (node.Tag != 0x30 || node.Children is null) throw new InvalidDataException("Expected DER SEQUENCE.");
        return node.Children;
    }

    internal static DerNode ExplicitTag(DerNode node, byte tag)
    {
        if (node.Tag != tag || node.Children is null || node.Children.Length != 1) throw new InvalidDataException($"Expected explicit [{tag & 0x1F}] tag wrapping exactly one element.");
        return node.Children[0];
    }

    internal static long Integer(DerNode node)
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

    private static bool Boolean(DerNode node)
    {
        if (node.Tag != 0x01 || node.Content.Length != 1) throw new InvalidDataException("Expected DER BOOLEAN.");
        return node.Content[0] switch { 0 => false, 0xFF => true, _ => throw new InvalidDataException("DER BOOLEAN true must be encoded as 0xFF.") };
    }

    private static byte[] OctetString(DerNode node, X509Limits l)
    {
        if (node.Tag != 0x04) throw new InvalidDataException("Expected DER OCTET STRING.");
        if (node.Content.Length > l.MaxOpaqueBytes) throw new InvalidDataException("X.509 opaque field byte limit exceeded.");
        return node.Content.ToArray();
    }

    private static byte[] BitString(DerNode node, X509Limits l)
    {
        if (node.Tag != 0x03) throw new InvalidDataException("Expected DER BIT STRING.");
        var content = node.Content;
        if (content.Length < 1 || content[0] != 0) throw new InvalidDataException("X.509 BIT STRING must be whole bytes (unused-bits octet 0).");
        if (content.Length - 1 > l.MaxOpaqueBytes) throw new InvalidDataException("X.509 opaque field byte limit exceeded.");
        return content[1..].ToArray();
    }

    private static byte[] ImplicitBitString(DerNode node, X509Limits l)
    {
        var content = node.Content;
        if (content.Length < 1 || content[0] != 0) throw new InvalidDataException("X.509 uniqueID BIT STRING must be whole bytes (unused-bits octet 0).");
        if (content.Length - 1 > l.MaxOpaqueBytes) throw new InvalidDataException("X.509 opaque field byte limit exceeded.");
        return content[1..].ToArray();
    }

    private static string Printable(ReadOnlySpan<byte> content, X509Limits l)
    {
        if (content.Length > l.MaxStringChars) throw new InvalidDataException("X.509 PrintableString length limit exceeded.");
        foreach (var b in content)
        {
            var allowed = b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9'
                or (byte)' ' or (byte)'\'' or (byte)'(' or (byte)')' or (byte)'+' or (byte)',' or (byte)'-' or (byte)'.' or (byte)'/' or (byte)':' or (byte)'=' or (byte)'?';
            if (!allowed) throw new InvalidDataException("X.509 PrintableString contains characters outside the ASN.1 printable set.");
        }
        return Encoding.ASCII.GetString(content);
    }

    private static string Utf8(ReadOnlySpan<byte> content, X509Limits l)
    {
        if (content.Length > 4 * l.MaxStringChars) throw new InvalidDataException("X.509 UTF8String length limit exceeded.");
        var text = new UTF8Encoding(false, true).GetString(content);
        if (text.Length > l.MaxStringChars) throw new InvalidDataException("X.509 UTF8String character limit exceeded.");
        return text;
    }

    private static string Ia5(ReadOnlySpan<byte> content, X509Limits l)
    {
        if (content.Length > l.MaxStringChars) throw new InvalidDataException("X.509 IA5String length limit exceeded.");
        foreach (var b in content) if (b > 0x7F) throw new InvalidDataException("X.509 IA5String contains non-ASCII bytes.");
        return Encoding.ASCII.GetString(content);
    }

    private static string Bmp(ReadOnlySpan<byte> content, X509Limits l)
    {
        if (content.Length % 2 != 0) throw new InvalidDataException("X.509 BMPString must have an even byte length.");
        if (content.Length / 2 > l.MaxStringChars) throw new InvalidDataException("X.509 BMPString character limit exceeded.");
        return new UnicodeEncoding(true, false, true).GetString(content);
    }

    private static string UtcTime(DerNode node)
    {
        var content = node.Content;
        if (content.Length != 13 || content[12] != (byte)'Z') throw new InvalidDataException("X.509 UTCTime must be YYMMDDHHMMSSZ.");
        Span<int> parts = stackalloc int[6];
        for (var i = 0; i < 6; i++)
        {
            var hi = content[i * 2] - (byte)'0';
            var lo = content[i * 2 + 1] - (byte)'0';
            if (hi is < 0 or > 9 || lo is < 0 or > 9) throw new InvalidDataException("X.509 UTCTime contains non-digit characters.");
            parts[i] = hi * 10 + lo;
        }
        if (parts[1] is < 1 or > 12 || parts[2] is < 1 or > 31 || parts[3] > 23 || parts[4] > 59 || parts[5] > 59) throw new InvalidDataException("X.509 UTCTime field out of range.");
        return Encoding.ASCII.GetString(content);
    }

    private static string GeneralizedTime(DerNode node)
    {
        var content = node.Content;
        if (content.Length != 15 || content[14] != (byte)'Z') throw new InvalidDataException("X.509 GeneralizedTime must be YYYYMMDDHHMMSSZ.");
        for (var i = 0; i < 4; i++)
        {
            var digit = content[i] - (byte)'0';
            if (digit is < 0 or > 9) throw new InvalidDataException("X.509 GeneralizedTime contains non-digit characters.");
        }
        Span<int> parts = stackalloc int[5];
        for (var i = 0; i < 5; i++)
        {
            var hi = content[4 + i * 2] - (byte)'0';
            var lo = content[5 + i * 2] - (byte)'0';
            if (hi is < 0 or > 9 || lo is < 0 or > 9) throw new InvalidDataException("X.509 GeneralizedTime contains non-digit characters.");
            parts[i] = hi * 10 + lo;
        }
        if (parts[0] is < 1 or > 12 || parts[1] is < 1 or > 31 || parts[2] > 23 || parts[3] > 59 || parts[4] > 59) throw new InvalidDataException("X.509 GeneralizedTime field out of range.");
        return Encoding.ASCII.GetString(content);
    }

    internal static string Oid(DerNode node)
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
}