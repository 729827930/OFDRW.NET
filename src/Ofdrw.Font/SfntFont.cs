using System.Buffers.Binary;
using System.Text;

namespace Ofdrw.Font;

public sealed record FontLimits(int MaxBytes = 32 * 1024 * 1024, int MaxTables = 256, int MaxCmapGroups = 65536);
public sealed record GlyphMetrics(ushort GlyphId, ushort AdvanceWidth, short LeftSideBearing);
public sealed record MeasuredGlyph(int CodePoint, ushort GlyphId, double Advance, double LeftSideBearing);
public sealed record MeasuredRun(IReadOnlyList<MeasuredGlyph> Glyphs, double Advance);

/// <summary>Original managed SFNT reader. Outlines are unhinted; shaping is an explicitly limited separate operation.</summary>
public sealed partial class SfntFont
{
    private readonly byte[] bytes;
    private readonly Dictionary<string, (int Offset, int Length)> tables = new(StringComparer.Ordinal);
    private readonly int metricsOffset;
    private readonly int longMetrics;
    private readonly int cmapOffset;
    private readonly int cmapLength;
    private readonly int cmapCount;
    /// <summary>Owned standalone SFNT byte length, for caller aggregate cache budgets.</summary>
    public int DataLength => bytes.Length;
    public ushort UnitsPerEm { get; }
    public ushort GlyphCount { get; }
    public short Ascender { get; }
    public short Descender { get; }
    public short LineGap { get; }
    public ushort? EmbeddingFlags { get; }
    public bool CanEmbedOutlines => EmbeddingFlags is { } flags && (flags & 0x0202) == 0;
    public bool IsCff { get; }
    public int CmapFormat { get; }

    private SfntFont(ReadOnlySpan<byte> source, FontLimits limits)
    {
        if (limits.MaxBytes <= 0 || limits.MaxTables <= 0 || limits.MaxCmapGroups <= 0) throw new ArgumentOutOfRangeException(nameof(limits));
        if (source.Length > limits.MaxBytes) throw new InvalidDataException("Font byte limit exceeded.");
        if (source.Length < 12) throw new InvalidDataException("Truncated SFNT header.");
        bytes = source.ToArray();
        colourBaseGlyphs = new(ReadColourBaseGlyphs);
        variationCmap = new(() => ReadVariationCmap(limits.MaxCmapGroups));
        var signature = U32(0);
        if (signature is not (0x00010000 or 0x4f54544f)) throw new NotSupportedException("Only standalone TrueType/OpenType SFNT metrics are supported; TTC/WOFF/Type1 are not.");
        IsCff = signature == 0x4f54544f;
        var tableCount = U16(4);
        if (tableCount == 0 || tableCount > limits.MaxTables) throw new InvalidDataException("Font table count limit exceeded or empty directory.");
        Range(12, tableCount * 16, bytes.Length);
        var directoryEnd = 12 + tableCount * 16;
        for (var i = 0; i < tableCount; i++)
        {
            var record = 12 + 16 * i;
            var tag = Encoding.ASCII.GetString(bytes, record, 4);
            var offset = U32(record + 8); var length = U32(record + 12);
            if (offset > int.MaxValue || length > int.MaxValue || (long)offset + length > bytes.Length || offset < directoryEnd || offset % 4 != 0)
                throw new InvalidDataException($"Invalid SFNT table extent: {tag}.");
            if (!tables.TryAdd(tag, ((int)offset, (int)length))) throw new InvalidDataException($"Duplicate SFNT table: {tag}.");
        }
        var extents = tables.Values.Where(t => t.Length > 0).OrderBy(t => t.Offset).ToArray();
        for (var i = 1; i < extents.Length; i++)
            if ((long)extents[i - 1].Offset + extents[i - 1].Length > extents[i].Offset) throw new InvalidDataException("Overlapping SFNT tables.");
        var head = Table("head", 54); var hhea = Table("hhea", 36); var maxp = Table("maxp", 6);
        if (U32(head.Offset + 12) != 0x5f0f3cf5) throw new InvalidDataException("Invalid head magic number.");
        UnitsPerEm = U16(head.Offset + 18);
        if (UnitsPerEm is < 16 or > 16384) throw new InvalidDataException("Invalid unitsPerEm.");
        GlyphCount = U16(maxp.Offset + 4);
        if (GlyphCount == 0) throw new InvalidDataException("Font contains no glyphs.");
        Ascender = I16(hhea.Offset + 4); Descender = I16(hhea.Offset + 6); LineGap = I16(hhea.Offset + 8);
        longMetrics = U16(hhea.Offset + 34);
        if (longMetrics == 0 || longMetrics > GlyphCount) throw new InvalidDataException("Invalid numberOfHMetrics.");
        metricsOffset = Table("hmtx", longMetrics * 4 + (GlyphCount - longMetrics) * 2).Offset;
        if (tables.TryGetValue("OS/2", out var os2))
        {
            if (os2.Length < 10) throw new InvalidDataException("Truncated OS/2 embedding fields.");
            EmbeddingFlags = U16(os2.Offset + 8);
        }
        var cmap = Table("cmap", 4);
        if (U16(cmap.Offset) != 0) throw new InvalidDataException("Unsupported cmap table version.");
        var encodings = U16(cmap.Offset + 2);
        if (encodings > 1024) throw new InvalidDataException("cmap encoding record limit exceeded.");
        Range(4, encodings * 8, cmap.Length);
        var priority = -1;
        for (var i = 0; i < encodings; i++)
        {
            var record = cmap.Offset + 4 + i * 8; var platform = U16(record); var encoding = U16(record + 2);
            var relative = U32(record + 4);
            if (relative > int.MaxValue) throw new InvalidDataException("Invalid cmap subtable offset.");
            Range((int)relative, 2, cmap.Length);
            var offset = cmap.Offset + (int)relative; var format = U16(offset);
            var unicode = platform == 0 || platform == 3 && (encoding == 1 || encoding == 10);
            if (!unicode || format is not (4 or 12)) continue;
            var candidatePriority = (format == 12 ? 100 : 0) + (platform == 0 ? 10 : 0);
            if (candidatePriority <= priority) continue;
            int length;
            if (format == 12)
            {
                Range((int)relative, 16, cmap.Length);
                var declaredLength = U32(offset + 4);
                if (declaredLength > int.MaxValue) throw new InvalidDataException("Invalid cmap group table length.");
                length = (int)declaredLength;
            }
            else { Range((int)relative, 4, cmap.Length); length = U16(offset + 2); }
            Range((int)relative, length, cmap.Length);
            cmapOffset = offset; cmapLength = length; CmapFormat = format; priority = candidatePriority;
        }
        if (priority < 0)
        {
            var compatibility = SelectCompatibilityCmap(cmap, encodings);
            cmapOffset = compatibility.Offset; cmapLength = compatibility.Length; CmapFormat = compatibility.Format;
        }
        if (CmapFormat is 12 or 13)
        {
            if (cmapLength < 16 || U16(cmapOffset + 2) != 0) throw new InvalidDataException("Invalid cmap group table header.");
            if (CmapFormat == 13 && U32(cmapOffset + 8) != 0) throw new InvalidDataException("Unicode cmap language must be zero.");
            var groups = U32(cmapOffset + 12);
            if (groups > limits.MaxCmapGroups || 16L + 12L * groups > cmapLength) throw new InvalidDataException("Invalid cmap group count/extent.");
            cmapCount = (int)groups;
            uint previousEnd = 0;
            for (var i = 0; i < cmapCount; i++)
            {
                var at = cmapOffset + 16 + 12 * i; var start = U32(at); var end = U32(at + 4); var glyph = U32(at + 8);
                var lastGlyph = CmapFormat == 13 ? glyph : (long)glyph + end - start;
                if (start > end || end > 0x10ffff || i > 0 && start <= previousEnd || lastGlyph >= GlyphCount)
                    throw new InvalidDataException("Invalid/overlapping cmap group or glyph index.");
                previousEnd = end;
            }
        }
        else if (CmapFormat == 10)
        {
            if (cmapLength < 20 || U16(cmapOffset + 2) != 0 || U32(cmapOffset + 8) != 0)
                throw new InvalidDataException("Invalid Unicode cmap format 10 header.");
            var first = U32(cmapOffset + 12); var count = U32(cmapOffset + 16);
            if (count > limits.MaxCmapGroups || 20L + count * 2L != cmapLength || first > 0x10ffff || (ulong)first + count > 0x110000)
                throw new InvalidDataException("Invalid cmap format 10 range/array or entry budget exceeded.");
            cmapCount = (int)count;
            for (var i = 0; i < cmapCount; i++)
                if (U16(cmapOffset + 20 + i * 2) >= GlyphCount) throw new InvalidDataException("cmap glyph exceeds maxp.numGlyphs.");
        }
        else if (CmapFormat == 6)
        {
            if (cmapLength < 10 || U16(cmapOffset + 4) != 0) throw new InvalidDataException("Invalid Unicode cmap format 6 header.");
            var first = U16(cmapOffset + 6); cmapCount = U16(cmapOffset + 8);
            if (cmapCount > limits.MaxCmapGroups || 10L + cmapCount * 2L != cmapLength || first + cmapCount > 65536)
                throw new InvalidDataException("Invalid cmap format 6 range/array or entry budget exceeded.");
            for (var i = 0; i < cmapCount; i++)
                if (U16(cmapOffset + 10 + i * 2) >= GlyphCount) throw new InvalidDataException("cmap glyph exceeds maxp.numGlyphs.");
        }
        else
        {
            if (cmapLength < 16 || U16(cmapOffset + 6) == 0 || U16(cmapOffset + 6) % 2 != 0) throw new InvalidDataException("Invalid cmap format 4 header.");
            cmapCount = U16(cmapOffset + 6) / 2;
            if (16L + cmapCount * 8L > cmapLength) throw new InvalidDataException("Truncated cmap format 4 arrays.");
            var previousEnd = -1;
            for (var i = 0; i < cmapCount; i++)
            {
                var end = U16(cmapOffset + 14 + i * 2); var start = U16(cmapOffset + 16 + cmapCount * 2 + i * 2);
                if (start > end || start <= previousEnd) throw new InvalidDataException("Invalid/overlapping cmap format 4 segment.");
                var rangeAt = cmapOffset + 16 + cmapCount * 6 + i * 2; var range = U16(rangeAt);
                if (range != 0 && (range % 2 != 0 || rangeAt + range < cmapOffset + 16 + cmapCount * 8 ||
                    (long)rangeAt + range + (end - start) * 2 + 2 > cmapOffset + cmapLength))
                    throw new InvalidDataException("Invalid cmap idRangeOffset extent.");
                for (var code = (int)start; code <= end; code++)
                    if (MapFormat4(code, i) >= GlyphCount) throw new InvalidDataException("cmap glyph exceeds maxp.numGlyphs.");
                previousEnd = end;
            }
            if (previousEnd != ushort.MaxValue || U16(cmapOffset + 14 + cmapCount * 4) != ushort.MaxValue || U16(cmapOffset + 14 + cmapCount * 2) != 0)
                throw new InvalidDataException("cmap format 4 lacks a valid terminal segment or reservedPad.");
        }
    }

    /// <summary>Reads a bounded Unicode name record, preferring US English. Other name encodings are not guessed.</summary>
    public string? GetUnicodeName(ushort nameId)
    {
        if(!tables.TryGetValue("name",out var table))return null;
        if(table.Length<6)throw new InvalidDataException("Truncated font name table.");var format=U16(table.Offset);var count=U16(table.Offset+2);var storage=U16(table.Offset+4);
        if(format>1||count>4096||storage<6+count*12)throw new InvalidDataException("Unsupported/invalid font name directory.");Range(6,count*12,table.Length);Range(storage,0,table.Length);
        var langCount=0;
        if(format==1){Range(6+count*12,2,table.Length);langCount=U16(table.Offset+6+count*12);Range(8+count*12,langCount*4,table.Length);if(storage<8+count*12+langCount*4)throw new InvalidDataException("Font language-tag directory overlaps string storage.");}
        string? result=null;var best=-1;
        for(var i=0;i<count;i++)
        {
            var at=table.Offset+6+i*12;var platform=U16(at);var encoding=U16(at+2);var language=U16(at+4);var id=U16(at+6);var length=U16(at+8);var offset=U16(at+10);
            if(id!=nameId || !(platform==0||platform==3&&encoding is 0 or 1 or 10))continue;
            if(language>=0x8000 && (format!=1||language-0x8000>=langCount))continue;
            if(length>8192||length%2!=0)throw new InvalidDataException("Font Unicode name length limit exceeded.");Range(storage+offset,length,table.Length);var priority=language==0x409?2:platform==0?1:0;if(priority<=best)continue;
            try{result=new UnicodeEncoding(true,false,true).GetString(bytes,table.Offset+storage+offset,length);}
            catch(DecoderFallbackException e){throw new InvalidDataException("Malformed font Unicode name.",e);}best=priority;
        }
        return result;
    }

    public static SfntFont Load(ReadOnlySpan<byte> data, FontLimits? limits = null) => new(data, limits ?? new());
    public static SfntFont Load(Stream stream, FontLimits? limits = null) => Load(ReadBoundedBytes(stream, limits), limits);
    /// <summary>Reads a font with both seekable length and actual byte limits; caller retains stream ownership.</summary>
    public static byte[] ReadBoundedBytes(Stream stream, FontLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var maximum = (limits ?? new()).MaxBytes;
        if (maximum <= 0) throw new ArgumentOutOfRangeException(nameof(limits));
        if (stream.CanSeek && stream.Length - stream.Position > maximum) throw new InvalidDataException("Font byte limit exceeded.");
        using var output = new MemoryStream(); var buffer = new byte[81920];
        int read;
        while ((read = stream.Read(buffer)) != 0)
        {
            if (read > maximum - output.Length) throw new InvalidDataException("Font byte limit exceeded.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }
    public ushort GetGlyphId(int codePoint)
    {
        if (!Rune.IsValid(codePoint)) throw new ArgumentOutOfRangeException(nameof(codePoint));
        if (CmapFormat == 10)
        {
            var index = (long)codePoint - U32(cmapOffset + 12);
            return index < 0 || index >= cmapCount ? (ushort)0 : U16(cmapOffset + 20 + (int)index * 2);
        }
        if (CmapFormat == 6)
        {
            var index = codePoint - U16(cmapOffset + 6);
            return index < 0 || index >= cmapCount ? (ushort)0 : U16(cmapOffset + 10 + index * 2);
        }
        var low = 0; var high = cmapCount - 1;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            if (CmapFormat is 12 or 13)
            {
                var at = cmapOffset + 16 + middle * 12; var start = U32(at); var end = U32(at + 4);
                if (codePoint < start) high = middle - 1;
                else if (codePoint > end) low = middle + 1;
                else return (ushort)(U32(at + 8) + (CmapFormat == 13 ? 0 : codePoint - start));
            }
            else
            {
                if (codePoint > ushort.MaxValue) return 0;
                var end = U16(cmapOffset + 14 + middle * 2); var start = U16(cmapOffset + 16 + cmapCount * 2 + middle * 2);
                if (codePoint < start) high = middle - 1;
                else if (codePoint > end) low = middle + 1;
                else return MapFormat4(codePoint, middle);
            }
        }
        return 0;
    }
    private ushort MapFormat4(int code, int segment)
    {
        var delta = I16(cmapOffset + 16 + cmapCount * 4 + segment * 2);
        var rangeAt = cmapOffset + 16 + cmapCount * 6 + segment * 2; var range = U16(rangeAt);
        if (range == 0) return unchecked((ushort)(code + delta));
        var start = U16(cmapOffset + 16 + cmapCount * 2 + segment * 2);
        var glyph = U16(rangeAt + range + 2 * (code - start));
        return glyph == 0 ? (ushort)0 : unchecked((ushort)(glyph + delta));
    }
    public GlyphMetrics GetGlyphMetrics(ushort glyph)
    {
        if (glyph >= GlyphCount) throw new ArgumentOutOfRangeException(nameof(glyph));
        var advance = U16(metricsOffset + Math.Min(glyph, longMetrics - 1) * 4);
        var bearing = glyph < longMetrics ? I16(metricsOffset + glyph * 4 + 2) : I16(metricsOffset + longMetrics * 4 + (glyph - longMetrics) * 2);
        return new(glyph, advance, bearing);
    }
    public MeasuredRun Measure(string text, double size)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!double.IsFinite(size) || size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        var glyphs = new List<MeasuredGlyph>(); double total = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var metric = GetGlyphMetrics(GetGlyphId(rune.Value));
            var advance = metric.AdvanceWidth / (double)UnitsPerEm * size;
            var bearing = metric.LeftSideBearing / (double)UnitsPerEm * size;
            total += advance;
            if (!double.IsFinite(total) || !double.IsFinite(bearing)) throw new ArgumentOutOfRangeException(nameof(size), "Scaled metrics overflow.");
            glyphs.Add(new(rune.Value, metric.GlyphId, advance, bearing));
        }
        return new(glyphs.AsReadOnly(), total);
    }
    private (int Offset, int Length) Table(string tag, int minimum) => tables.TryGetValue(tag, out var table) && table.Length >= minimum
        ? table : throw new InvalidDataException($"Missing/truncated required font table: {tag}.");
    private static void Range(int offset, int length, int extent)
    {
        if (offset < 0 || length < 0 || (long)offset + length > extent) throw new InvalidDataException("Font table/subtable is truncated or out of bounds.");
    }
    private ushort U16(int offset) => BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset, 2));
    private short I16(int offset) => BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(offset, 2));
    private uint U32(int offset) => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset, 4));
}
