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
}