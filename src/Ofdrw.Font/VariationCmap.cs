namespace Ofdrw.Font;

public sealed partial class SfntFont
{
    private sealed record VariationRecord(int Selector, (int Start, int End)[] Defaults, (int Code, ushort Glyph)[] Mappings);
    private readonly Lazy<VariationRecord[]> variationCmap;

    private static bool IsVariationSelector(int value) => value is >= 0x180b and <= 0x180d or 0x180f
        or >= 0xfe00 and <= 0xfe0f or >= 0xe0100 and <= 0xe01ef;
    private static bool IsScalar(int value) => value is >= 0 and <= 0x10ffff && value is not (>= 0xd800 and <= 0xdfff);

    /// <summary>Maps an explicitly declared Unicode variation sequence. Returns zero when absent;
    /// never silently ignores the selector. Default UVS entries use the selected ordinary Unicode cmap.
    /// The optional format14 table is validated lazily, within MaxCmapGroups aggregate records.</summary>
    public ushort GetGlyphId(int baseCodePoint, int variationSelector)
    {
        if (!IsScalar(baseCodePoint) || IsVariationSelector(baseCodePoint)) throw new ArgumentOutOfRangeException(nameof(baseCodePoint));
        if (!IsVariationSelector(variationSelector)) throw new ArgumentOutOfRangeException(nameof(variationSelector));
        var records = variationCmap.Value;
        var lo = 0; var hi = records.Length - 1;
        while (lo <= hi)
        {
            var mid = lo + (hi - lo) / 2; var record = records[mid];
            if (record.Selector < variationSelector) { lo = mid + 1; continue; }
            if (record.Selector > variationSelector) { hi = mid - 1; continue; }
            var first = 0; var last = record.Mappings.Length - 1;
            while (first <= last)
            {
                var m = first + (last - first) / 2; var entry = record.Mappings[m];
                if (entry.Code < baseCodePoint) first = m + 1;
                else if (entry.Code > baseCodePoint) last = m - 1;
                else return entry.Glyph;
            }
            first = 0; last = record.Defaults.Length - 1;
            while (first <= last)
            {
                var m = first + (last - first) / 2; var range = record.Defaults[m];
                if (range.End < baseCodePoint) first = m + 1;
                else if (range.Start > baseCodePoint) last = m - 1;
                else return GetGlyphId(baseCodePoint);
            }
            return 0;
        }
        return 0;
    }

    private VariationRecord[] ReadVariationCmap(int limit)
    {
        var cmap = Table("cmap", 4); var encodings = U16(cmap.Offset + 2); var selected = -1;
        for (var i = 0; i < encodings; i++)
        {
            var at = cmap.Offset + 4 + i * 8;
            if (U16(at) != 0 || U16(at + 2) != 5) continue;
            if (selected >= 0) throw new InvalidDataException("Duplicate Unicode variation cmap encoding.");
            var relative = U32(at + 4);
            if (relative > int.MaxValue || relative < 4 + encodings * 8) throw new InvalidDataException("Invalid variation cmap offset.");
            Range((int)relative, 10, cmap.Length); selected = (int)relative;
        }
        if (selected < 0) return [];
        var offset = cmap.Offset + selected;
        if (U16(offset) != 14) throw new InvalidDataException("Unicode variation encoding requires cmap format14.");
        var length = U32(offset + 2);
        if (length > int.MaxValue || length < 10) throw new InvalidDataException("Invalid variation cmap length.");
        Range(selected, (int)length, cmap.Length);
        if (offset < (long)cmapOffset + cmapLength && cmapOffset < (long)offset + length)
            throw new InvalidDataException("Variation cmap overlaps the selected ordinary cmap.");
        var table = (Offset: offset, Length: (int)length); var remaining = limit;
        int Count(uint count)
        {
            if (count > remaining) throw new InvalidDataException("Variation cmap record limit exceeded.");
            remaining -= (int)count; return (int)count;
        }
        int Scalar24(int at)
        {
            var p = At(table, at, 3); return bytes[p] << 16 | bytes[p + 1] << 8 | bytes[p + 2];
        }
        var count = Count(Long(table, 6));
        if (count > 260) throw new InvalidDataException("Too many Unicode variation selectors.");
        At(table, 10, checked(count * 11)); var directoryEnd = 10 + count * 11;
        int Payload(uint relative)
        {
            if (relative > int.MaxValue || relative < directoryEnd) throw new InvalidDataException("Invalid variation payload offset.");
            return At(table, (int)relative, 4) - table.Offset;
        }
        var result = new VariationRecord[count]; var previousSelector = -1;
        for (var i = 0; i < count; i++)
        {
            var record = 10 + i * 11; var selector = Scalar24(record);
            if (!IsVariationSelector(selector) || selector <= previousSelector) throw new InvalidDataException("Invalid or unordered variation selector.");
            previousSelector = selector;
            (int Start, int End)[] defaults = []; (int Code, ushort Glyph)[] mappings = [];
            var defaultOffset = Long(table, record + 3); var mappingOffset = Long(table, record + 7);
            if (defaultOffset != 0)
            {
                var p = Payload(defaultOffset); var n = Count(Long(table, p)); At(table, p + 4, checked(n * 4));
                defaults = new (int, int)[n]; var previous = -1;
                for (var j = 0; j < n; j++)
                {
                    var start = Scalar24(p + 4 + j * 4); var end = start + bytes[At(table, p + 7 + j * 4, 1)];
                    if (!IsScalar(start) || !IsScalar(end) || start <= previous || start <= 0xdfff && end >= 0xd800)
                        throw new InvalidDataException("Invalid or overlapping default variation ranges.");
                    defaults[j] = (start, end); previous = end;
                }
            }
            if (mappingOffset != 0)
            {
                var p = Payload(mappingOffset); var n = Count(Long(table, p)); At(table, p + 4, checked(n * 5));
                mappings = new (int, ushort)[n]; var previous = -1; var range = 0;
                for (var j = 0; j < n; j++)
                {
                    var code = Scalar24(p + 4 + j * 5); var glyph = Word(table, p + 7 + j * 5);
                    if (!IsScalar(code) || code <= previous || glyph >= GlyphCount)
                        throw new InvalidDataException("Invalid or unordered non-default variation mapping.");
                    while (range < defaults.Length && defaults[range].End < code) range++;
                    if (range < defaults.Length && defaults[range].Start <= code) throw new InvalidDataException("Default and non-default variation sets overlap.");
                    mappings[j] = (code, (ushort)glyph); previous = code;
                }
            }
            result[i] = new(selector, defaults, mappings);
        }
        return result;
    }
}
