using System.Buffers.Binary;
using System.Text;

/// <summary>Original MIT test asset: five simple rectangle glyphs. No external font/glyph data.</summary>
internal static class SyntheticFont
{
    public static byte[] Create(bool format12 = true, bool format4 = true, bool trailingMetrics = false, ushort embeddingFlags = 0, int supplementary = 0x1f600)
    {
        if(supplementary is<0x10000 or>0x10ffff)throw new ArgumentOutOfRangeException(nameof(supplementary));
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var head = new byte[54]; Put32(head, 0, 0x00010000); Put32(head, 12, 0x5f0f3cf5); Put16(head, 18, 1000); Put16(head, 40, 500); Put16(head, 42, 700); Put16(head, 50, 1);
        tables["head"] = head;
        var hhea = new byte[36]; Put32(hhea, 0, 0x00010000); Put16(hhea, 4, 800); Put16(hhea, 6, unchecked((ushort)-200)); Put16(hhea, 8, 200); Put16(hhea, 10, 1000); Put16(hhea, 34, trailingMetrics ? 3 : 5); tables["hhea"] = hhea;
        var maxp = new byte[32]; Put32(maxp, 0, 0x00010000); Put16(maxp, 4, 5); Put16(maxp, 6, 4); Put16(maxp, 8, 1); Put16(maxp, 14, 1); tables["maxp"] = maxp;
        var hmtx = new byte[trailingMetrics ? 16 : 20];
        var widths = new[] { 500, 600, 700, 1000, 900 }; var bearings = new[] { 0, 20, -10, 30, -20 };
        for (var glyph = 0; glyph < 5; glyph++)
            if (!trailingMetrics || glyph < 3) { Put16(hmtx, glyph * 4, widths[glyph]); Put16(hmtx, glyph * 4 + 2, unchecked((ushort)bearings[glyph])); }
            else Put16(hmtx, 12 + (glyph - 3) * 2, unchecked((ushort)bearings[glyph]));
        tables["hmtx"] = hmtx;
        var os2 = new byte[78]; Put16(os2, 2, 500); Put16(os2, 4, 400); Put16(os2, 6, 5); Put16(os2, 8, embeddingFlags); Put16(os2, 64, 65); Put16(os2, 66, 65535); Put16(os2, 68, 800); Put16(os2, 70, unchecked((ushort)-200)); Put16(os2, 74, 800); Put16(os2, 76, 200); tables["OS/2"] = os2;
        var glyphs = new byte[36 * 5]; var loca = new byte[24];
        for (var glyph = 0; glyph < 5; glyph++)
        {
            var at = glyph * 36; Put16(glyphs, at, 1); Put16(glyphs, at + 6, 500); Put16(glyphs, at + 8, 700); Put16(glyphs, at + 10, 3);
            for (var i = 0; i < 4; i++) glyphs[at + 14 + i] = 1;
            Put16(glyphs, at + 20, 500); Put16(glyphs, at + 24, unchecked((ushort)-500)); Put16(glyphs, at + 30, 700);
            Put32(loca, glyph * 4, (uint)at);
        }
        Put32(loca, 20, (uint)glyphs.Length); tables["glyf"] = glyphs; tables["loca"] = loca;
        var post = new byte[32]; Put32(post, 0, 0x00030000); tables["post"] = post;
        var names = new[] { (Id: 1, Text: "OFDRW Synthetic"), (Id: 2, Text: "Regular"), (Id: 4, Text: "OFDRW Synthetic Regular"), (Id: 6, Text: "OfdrwSynthetic-Regular") };
        var strings = names.Select(n => Encoding.BigEndianUnicode.GetBytes(n.Text)).ToArray();
        var nameTable = new byte[6 + names.Length * 12 + strings.Sum(b => b.Length)]; Put16(nameTable, 2, names.Length); Put16(nameTable, 4, 6 + names.Length * 12);
        var nameOffset = 0;
        for (var i = 0; i < names.Length; i++)
        {
            var at = 6 + i * 12; Put16(nameTable, at, 3); Put16(nameTable, at + 2, 1); Put16(nameTable, at + 4, 0x409); Put16(nameTable, at + 6, names[i].Id);
            Put16(nameTable, at + 8, strings[i].Length); Put16(nameTable, at + 10, nameOffset); strings[i].CopyTo(nameTable, 6 + names.Length * 12 + nameOffset); nameOffset += strings[i].Length;
        }
        tables["name"] = nameTable;
        var subtables = new List<(int Encoding, byte[] Bytes)>();
        if (format4)
        {
            var four = new byte[42]; Put16(four, 0, 4); Put16(four, 2, four.Length); Put16(four, 6, 6); Put16(four, 8, 4); Put16(four, 10, 1); Put16(four, 12, 2);
            foreach (var (offset, value) in new[] { (14, 66), (16, 0x4e2d), (18, 65535), (22, 65), (24, 0x4e2d), (26, 65535), (28, 65536 - 64), (32, 1), (36, 4), (40, 3) }) Put16(four, offset, value);
            subtables.Add((1, four));
        }
        if (format12)
        {
            var twelve = new byte[52]; Put16(twelve, 0, 12); Put32(twelve, 4, 52); Put32(twelve, 12, 3);
            foreach (var (at, start, end, glyph) in new[] { (16, 65, 66, 1), (28, 0x4e2d, 0x4e2d, 3), (40, supplementary, supplementary, 4) })
            { Put32(twelve, at, (uint)start); Put32(twelve, at + 4, (uint)end); Put32(twelve, at + 8, (uint)glyph); }
            subtables.Add((10, twelve));
        }
        using (var cmap = new MemoryStream())
        {
            var header = new byte[4 + subtables.Count * 8]; Put16(header, 2, subtables.Count); var offset = header.Length;
            for (var i = 0; i < subtables.Count; i++) { Put16(header, 4 + i * 8, 3); Put16(header, 6 + i * 8, subtables[i].Encoding); Put32(header, 8 + i * 8, (uint)offset); offset += subtables[i].Bytes.Length; }
            cmap.Write(header); foreach (var item in subtables) cmap.Write(item.Bytes); tables["cmap"] = cmap.ToArray();
        }
        var font = new byte[12 + tables.Count * 16 + tables.Values.Sum(b => (b.Length + 3) & ~3)]; Put32(font, 0, 0x00010000); Put16(font, 4, tables.Count);
        var power = 1; var exponent = 0; while (power * 2 <= tables.Count) { power *= 2; exponent++; } Put16(font, 6, power * 16); Put16(font, 8, exponent); Put16(font, 10, tables.Count * 16 - power * 16);
        var dataAt = 12 + tables.Count * 16; var recordAt = 12;
        foreach (var (tag, data) in tables)
        {
            Encoding.ASCII.GetBytes(tag).CopyTo(font, recordAt); Put32(font, recordAt + 4, Checksum(data)); Put32(font, recordAt + 8, (uint)dataAt); Put32(font, recordAt + 12, (uint)data.Length);
            data.CopyTo(font, dataAt); dataAt += (data.Length + 3) & ~3; recordAt += 16;
        }
        var headAt = TableOffset(font, "head"); Put32(font, headAt + 8, unchecked(0xb1b0afbau - Checksum(font)));
        return font;
    }
    public static int TableOffset(byte[] font, string name)
    {
        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4)); i++)
            if (Encoding.ASCII.GetString(font, 12 + i * 16, 4) == name) return (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(20 + i * 16));
        throw new Exception("Missing synthetic font table.");
    }
    public static void Put16(byte[] bytes, int offset, int value) => BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(offset), unchecked((ushort)value));
    public static void Put32(byte[] bytes, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset), value);
    private static uint Checksum(byte[] bytes)
    {
        uint sum = 0; for (var i = 0; i < bytes.Length; i += 4) { uint word = 0; for (var j = 0; j < 4; j++) word = (word << 8) | (i + j < bytes.Length ? bytes[i + j] : 0u); sum = unchecked(sum + word); } return sum;
    }
}
