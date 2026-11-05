namespace Ofdrw.Font;

public sealed partial class SfntFont
{
    // This fallback deliberately never combines legacy kern with GPOS. Parse and
    // validate the entire admitted table, including pairs absent from this run.
    private void ApplyLegacyKerning((int Offset, int Length) table, List<ShapedGlyph> glyphs, ref int budget)
    {
        if (IsCff || !tables.ContainsKey("glyf"))
            throw new NotSupportedException("Legacy kern requires TrueType outlines; CFF uses GPOS.");
        if (Word(table, 0) != 0)
            throw new NotSupportedException("Only version-zero TrueType kern tables are supported.");
        var count = Word(table, 2);
        if (count > 32) throw new InvalidDataException("Legacy kern subtable limit exceeded.");
        var values = new Dictionary<uint, int>();
        var cursor = 4;
        var totalPairs = 0;
        for (var i = 0; i < count; i++)
        {
            At(table, cursor, 6);
            var version = Word(table, cursor);
            var length = Word(table, cursor + 2);
            var coverage = Word(table, cursor + 4);
            if (version != 0 || coverage is not (1 or 9))
                throw new NotSupportedException("Legacy kern requires horizontal format zero, optionally override; other flags and formats are unsupported.");
            if (length < 14) throw new InvalidDataException("Truncated legacy kern subtable.");
            At(table, cursor, length);
            var pairs = Word(table, cursor + 6);
            totalPairs += pairs;
            if (totalPairs > 65536) throw new InvalidDataException("Legacy kern pair limit exceeded.");
            if (length != 14 + 6 * pairs) throw new InvalidDataException("Invalid legacy kern pair extent.");
            var power = pairs == 0 ? 0 : 1;
            var selector = 0;
            while (power != 0 && power * 2 <= pairs) { power *= 2; selector++; }
            if (Word(table, cursor + 8) != power * 6 || Word(table, cursor + 10) != selector || Word(table, cursor + 12) != (pairs - power) * 6)
                throw new InvalidDataException("Invalid legacy kern search fields.");
            ChargeLegacyKerning(ref budget, 1 + pairs * 8);
            uint previous = 0;
            for (var j = 0; j < pairs; j++)
            {
                var at = cursor + 14 + j * 6;
                var left = Word(table, at);
                var right = Word(table, at + 2);
                var key = ((uint)left << 16) | (uint)right;
                if (left >= GlyphCount || right >= GlyphCount || (j > 0 && key <= previous))
                    throw new InvalidDataException("Invalid or unordered legacy kern glyph pair.");
                previous = key;
                var adjustment = (short)Word(table, at + 4);
                values[key] = coverage == 9 ? adjustment : values.GetValueOrDefault(key) + adjustment;
            }
            cursor += length;
        }
        if (cursor != table.Length) throw new InvalidDataException("Trailing legacy kern table bytes.");
        ChargeLegacyKerning(ref budget, glyphs.Count);
        for (var i = 0; i + 1 < glyphs.Count; i++)
        {
            var key = ((uint)glyphs[i].GlyphId << 16) | glyphs[i + 1].GlyphId;
            if (values.TryGetValue(key, out var adjustment))
                glyphs[i] = glyphs[i] with { Advance = glyphs[i].Advance + adjustment };
        }
    }

    private static void ChargeLegacyKerning(ref int budget, int amount)
    {
        if (amount > 1000000 - budget) throw new InvalidDataException("Shaping legacy kern work limit exceeded.");
        budget += amount;
    }
}
