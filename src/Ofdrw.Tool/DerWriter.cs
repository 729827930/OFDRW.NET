namespace Ofdrw.Tool;

/// <summary>Minimal DER encoder counterpart to <see cref="DerReader"/>: definite minimal lengths,
/// non-negative minimally-encoded INTEGER, primitive OCTET STRING and SEQUENCE. Only the forms the
/// SM2Cipher structure needs are emitted; nothing here verifies, encrypts or fetches.</summary>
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

    internal static byte[] Sequence(params byte[][] children)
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
        return Tlv(0x30, content);
    }

    private static byte[] Tlv(byte tag, ReadOnlySpan<byte> content)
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