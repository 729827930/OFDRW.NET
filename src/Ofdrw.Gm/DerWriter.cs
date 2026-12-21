using System.Globalization;
using System.Text;

namespace Ofdrw.Tool;

/// <summary>Minimal DER encoder counterpart to <see cref="DerReader"/>: definite minimal lengths,
/// non-negative minimally-encoded INTEGER, primitive OCTET STRING, OBJECT IDENTIFIER, SEQUENCE, SET and
/// context tags. Only the forms the SM2Cipher and GB/T 35275 SignedData structures need are emitted;
/// nothing here verifies, encrypts or fetches.</summary>
internal static class DerWriter
{
    /// <summary>Encode an unsigned big-endian magnitude as a minimal non-negative DER INTEGER.</summary>
    internal static byte[] Integer(ReadOnlySpan<byte> magnitude)
    {
        var start = 0;
        while (start < magnitude.Length - 1 && magnitude[start] == 0) start++;
        var value = magnitude[start..];
        var pad = value.Length > 0 && (value[0] & 0x80) != 0 ? 1 : 0;
        var content = new byte[value.Length + pad];
        value.CopyTo(content.AsSpan(pad));
        return Tlv(0x02, content);
    }

    internal static byte[] OctetString(ReadOnlySpan<byte> content) => Tlv(0x04, content);

    /// <summary>Encode whole-byte data as a primitive BIT STRING with the unused-bits octet 0.</summary>
    internal static byte[] BitString(ReadOnlySpan<byte> data)
    {
        var content = new byte[data.Length + 1];
        data.CopyTo(content.AsSpan(1));
        return Tlv(0x03, content);
    }

    /// <summary>Encode a DER BOOLEAN (0xFF true, 0x00 false).</summary>
    internal static byte[] Boolean(bool value) => Tlv(0x01, [(byte)(value ? 0xFF : 0x00)]);

    /// <summary>Encode an ASCII-only IA5String; non-ASCII characters refuse.</summary>
    internal static byte[] Ia5String(string text)
    {
        var content = new byte[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] > 0x7F) throw new ArgumentException("IA5String contains non-ASCII characters.");
            content[i] = (byte)text[i];
        }
        return Tlv(0x16, content);
    }

    /// <summary>Encode a UTF8String (no BOM); invalid surrogate pairs refuse.</summary>
    internal static byte[] Utf8String(string text) => Tlv(0x0C, new UTF8Encoding(false, true).GetBytes(text));

    /// <summary>Encode a PrintableString; characters outside the ASN.1 printable set refuse.</summary>
    internal static byte[] PrintableString(string text)
    {
        var content = new byte[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            var allowed = c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9'
                or ' ' or '\'' or '(' or ')' or '+' or ',' or '-' or '.' or '/' or ':' or '=' or '?';
            if (!allowed) throw new ArgumentException("PrintableString contains characters outside the ASN.1 printable set.");
            content[i] = (byte)c;
        }
        return Tlv(0x13, content);
    }

    /// <summary>Encode a canonical YYYYMMDDHHMMSSZ GeneralizedTime; other forms refuse.</summary>
    internal static byte[] GeneralizedTime(string text)
    {
        if (text.Length != 15 || text[14] != 'Z') throw new ArgumentException("GeneralizedTime must be YYYYMMDDHHMMSSZ.");
        for (var i = 0; i < 14; i++) if (text[i] is < '0' or > '9') throw new ArgumentException("GeneralizedTime contains non-digit characters.");
        Span<int> parts = stackalloc int[5];
        for (var i = 0; i < 5; i++) parts[i] = (text[4 + i * 2] - '0') * 10 + (text[5 + i * 2] - '0');
        if (parts[0] is < 1 or > 12 || parts[1] is < 1 or > 31 || parts[2] > 23 || parts[3] > 59 || parts[4] > 59) throw new ArgumentException("GeneralizedTime field out of range.");
        return Tlv(0x18, Encoding.ASCII.GetBytes(text));
    }

    /// <summary>Encode a canonical YYMMDDHHMMSSZ UTCTime; other forms refuse.</summary>
    internal static byte[] UtcTime(string text)
    {
        if (text.Length != 13 || text[12] != 'Z') throw new ArgumentException("UTCTime must be YYMMDDHHMMSSZ.");
        for (var i = 0; i < 12; i++) if (text[i] is < '0' or > '9') throw new ArgumentException("UTCTime contains non-digit characters.");
        Span<int> parts = stackalloc int[5];
        for (var i = 0; i < 5; i++) parts[i] = (text[2 + i * 2] - '0') * 10 + (text[3 + i * 2] - '0');
        if (parts[0] is < 1 or > 12 || parts[1] is < 1 or > 31 || parts[2] > 23 || parts[3] > 59 || parts[4] > 59) throw new ArgumentException("UTCTime field out of range.");
        return Tlv(0x17, Encoding.ASCII.GetBytes(text));
    }

    internal static byte[] Sequence(params byte[][] children) => Tlv(0x30, Concat(children));

    internal static byte[] Set(params byte[][] children) => Tlv(0x31, Concat(children));

    /// <summary>Encode a dotted OID as a primitive OBJECT IDENTIFIER (base-128 arcs, first two combined).</summary>
    internal static byte[] Oid(string dotted)
    {
        var parts = dotted.Split('.');
        if (parts.Length < 2) throw new ArgumentException("OID requires at least two arcs.");
        var arcs = new ulong[parts.Length];
        for (var i = 0; i < parts.Length; i++)
            if (!ulong.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out arcs[i]))
                throw new ArgumentException("OID arc is not a non-negative integer: " + parts[i]);
        if (arcs[0] > 2) throw new ArgumentException("OID first arc must be 0..2.");
        if (arcs[0] < 2 && arcs[1] >= 40) throw new ArgumentException("OID second arc must be < 40 when the first arc is 0 or 1.");
        var content = new List<byte>();
        EncodeBase128(content, arcs[0] * 40 + arcs[1]);
        for (var i = 2; i < arcs.Length; i++) EncodeBase128(content, arcs[i]);
        return Tlv(0x06, content.ToArray());
    }

    /// <summary>[number] EXPLICIT wrapping exactly one child (constructed context tag).</summary>
    internal static byte[] ExplicitTag(int number, byte[] child) => Tlv((byte)(0xA0 | number), child);

    /// <summary>[number] IMPLICIT SET: the context tag replaces SET, children are the elements directly.</summary>
    internal static byte[] ImplicitSet(int number, params byte[][] children) => Tlv((byte)(0xA0 | number), Concat(children));

    private static byte[] Concat(byte[][] children)
    {
        var length = 0;
        foreach (var child in children) length += child.Length;
        var content = new byte[length];
        var off = 0;
        foreach (var child in children)
        {
            child.CopyTo(content, off);
            off += child.Length;
        }
        return content;
    }

    private static void EncodeBase128(List<byte> output, ulong value)
    {
        Span<byte> groups = stackalloc byte[10];
        var n = 0;
        do
        {
            groups[n++] = (byte)(value & 0x7F);
            value >>= 7;
        } while (value > 0);
        for (var i = n - 1; i >= 0; i--) output.Add((byte)(groups[i] | (i == 0 ? 0 : 0x80)));
    }

    internal static byte[] Null() => [0x05, 0x00];

    /// <summary>Encode a UCS-2 big-endian BMPString (no surrogates allowed).</summary>
    internal static byte[] BmpString(string text)
    {
        foreach (var ch in text)
            if (char.IsSurrogate(ch)) throw new ArgumentException("BMPString does not support surrogate characters.");
        return Tlv(0x1E, Encoding.BigEndianUnicode.GetBytes(text));
    }

    internal static byte[] Tlv(byte tag, ReadOnlySpan<byte> content)
    {
        var length = LengthBytes(content.Length);
        var encoded = new byte[1 + length.Length + content.Length];
        encoded[0] = tag;
        length.CopyTo(encoded, 1);
        content.CopyTo(encoded.AsSpan(1 + length.Length));
        return encoded;
    }

    private static byte[] LengthBytes(int length)
    {
        if (length < 0x80) return [(byte)length];
        Span<byte> be = stackalloc byte[4];
        var n = 0;
        for (var shift = 24; shift >= 0; shift -= 8)
        {
            var b = (byte)(length >> shift);
            if (n > 0 || b != 0) be[n++] = b;
        }
        var encoded = new byte[1 + n];
        encoded[0] = (byte)(0x80 | n);
        be[..n].CopyTo(encoded.AsSpan(1));
        return encoded;
    }
}