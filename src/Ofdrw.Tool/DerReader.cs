namespace Ofdrw.Tool;

/// <summary>Budgets for the shared read-only DER TLV walker; every limit refuses explicitly.</summary>
internal sealed record DerLimits(int MaxInputBytes, int MaxDepth, int MaxSequenceElements, int MaxNodes);

/// <summary>A parsed DER tag-length-value node. Content is the value octets; Encoded is the full TLV.</summary>
internal sealed class DerNode(byte tag, byte[] data, int start, int offset, int length)
{
    internal byte Tag = tag;
    internal DerNode[]? Children;
    internal ReadOnlySpan<byte> Content => data.AsSpan(offset, length);
    internal ReadOnlySpan<byte> Encoded => data.AsSpan(start, offset + length - start);
}

/// <summary>Shared bounded DER TLV walker used by the read-only SES and X.509 structure parsers.
/// Definite minimal lengths only; no high-tag-number, indefinite or constructed-octet forms.
/// Nothing is verified, decrypted, executed or fetched.</summary>
internal static class DerReader
{
    internal static DerNode Parse(byte[] der, DerLimits limits)
    {
        if (der.Length == 0 || der.Length > limits.MaxInputBytes) throw new InvalidDataException("DER input byte limit exceeded.");
        var nodes = 0;
        var root = ReadNode(der, 0, der.Length, 0, limits, ref nodes);
        if (root.End != der.Length) throw new InvalidDataException("Trailing bytes after DER root.");
        return root.Node;
    }

    private static (DerNode Node, int End) ReadNode(byte[] der, int start, int end, int depth, DerLimits limits, ref int nodes)
    {
        if (depth > limits.MaxDepth) throw new InvalidDataException("DER depth limit exceeded.");
        if (++nodes > limits.MaxNodes) throw new InvalidDataException("DER node limit exceeded.");
        if (start >= end) throw new InvalidDataException("DER is truncated.");
        var tag = der[start];
        if ((tag & 0x1F) == 0x1F) throw new InvalidDataException("High-tag-number DER form is not supported.");
        var at = start + 1;
        if (at >= end) throw new InvalidDataException("DER length is truncated.");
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
        if (length > end - at) throw new InvalidDataException("DER content is truncated.");
        var node = new DerNode(tag, der, start, at, length);
        if ((tag & 0x20) != 0)
        {
            var children = new List<DerNode>();
            var cursor = at;
            while (cursor < at + length)
            {
                if (children.Count >= limits.MaxSequenceElements) throw new InvalidDataException("DER sequence element limit exceeded.");
                var (child, next) = ReadNode(der, cursor, at + length, depth + 1, limits, ref nodes);
                children.Add(child);
                cursor = next;
            }
            node.Children = children.ToArray();
        }
        return (node, at + length);
    }

    /// <summary>Parses BER/DER TLV data including indefinite-length constructed values (<c>0x80 ... 0x00 0x00</c>),
    /// primarily for real-world OpenSSL/Java/Windows PKCS#12 archives. Strict DER callers must continue using <see cref="Parse"/>.</summary>
    internal static DerNode ParseBer(byte[] ber, DerLimits limits)
    {
        if (ber.Length == 0 || ber.Length > limits.MaxInputBytes) throw new InvalidDataException("BER input byte limit exceeded.");
        var nodes = 0;
        var root = ReadBerNode(ber, 0, ber.Length, 0, limits, ref nodes);
        if (root.End != ber.Length) throw new InvalidDataException("Trailing bytes after BER root.");
        return root.Node;
    }

    /// <summary>Flattens a primitive or constructed BER OCTET STRING node into contiguous bytes.</summary>
    internal static byte[] FlattenOctetString(DerNode node, string label)
    {
        if (node.Tag == 0x04) return node.Content.ToArray();
        if (node.Tag == 0x24 && node.Children is not null)
        {
            using var ms = new MemoryStream();
            foreach (var child in node.Children)
                ms.Write(FlattenOctetString(child, label));
            return ms.ToArray();
        }
        throw new InvalidDataException($"Expected OCTET STRING for {label}.");
    }

    private static (DerNode Node, int End) ReadBerNode(byte[] ber, int start, int end, int depth, DerLimits limits, ref int nodes)
    {
        if (depth > limits.MaxDepth) throw new InvalidDataException("BER depth limit exceeded.");
        if (++nodes > limits.MaxNodes) throw new InvalidDataException("BER node limit exceeded.");
        if (start >= end) throw new InvalidDataException("BER is truncated.");
        var tag = ber[start];
        if ((tag & 0x1F) == 0x1F) throw new InvalidDataException("High-tag-number BER form is not supported.");
        var at = start + 1;
        if (at >= end) throw new InvalidDataException("BER length is truncated.");
        var constructed = (tag & 0x20) != 0;
        var first = ber[at++];
        if (first == 0x80)
        {
            if (!constructed) throw new InvalidDataException("Indefinite length is only legal for constructed BER tags.");
            var children = new List<DerNode>();
            var cursor = at;
            while (true)
            {
                if (cursor + 1 >= end) throw new InvalidDataException("Unterminated indefinite-length BER value.");
                if (ber[cursor] == 0x00 && ber[cursor + 1] == 0x00)
                {
                    var node = new DerNode(tag, ber, start, at, cursor - at) { Children = children.ToArray() };
                    return (node, cursor + 2);
                }
                if (children.Count >= limits.MaxSequenceElements) throw new InvalidDataException("BER sequence element limit exceeded.");
                var (child, next) = ReadBerNode(ber, cursor, end, depth + 1, limits, ref nodes);
                children.Add(child);
                cursor = next;
            }
        }
        int length;
        if (first < 0x80) length = first;
        else
        {
            var count = first & 0x7F;
            if (count > 4 || at + count > end) throw new InvalidDataException("BER long-form length is out of range.");
            length = 0;
            for (var i = 0; i < count; i++) length = (length << 8) | ber[at++];
        }
        if (length > end - at) throw new InvalidDataException("BER content is truncated.");
        var result = new DerNode(tag, ber, start, at, length);
        if (constructed)
        {
            var children = new List<DerNode>();
            var cursor = at;
            while (cursor < at + length)
            {
                if (children.Count >= limits.MaxSequenceElements) throw new InvalidDataException("BER sequence element limit exceeded.");
                var (child, next) = ReadBerNode(ber, cursor, at + length, depth + 1, limits, ref nodes);
                children.Add(child);
                cursor = next;
            }
            result.Children = children.ToArray();
        }
        return (result, at + length);
    }
}