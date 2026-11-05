namespace Ofdrw.Font;

public sealed partial class SfntFont
{
    // Called only when the existing format4/12 selection found no candidate.
    // Inspect a selected compatibility table's body only after choosing it;
    // a malformed lower-priority body must not hide a supported higher table.
    private (int Offset, int Length, int Format) SelectCompatibilityCmap((int Offset, int Length) cmap, int encodings)
    {
        var selected = -1; var selectedFormat = 0; var priority = -1;
        for (var i = 0; i < encodings; i++)
        {
            var at = cmap.Offset + 4 + i * 8;
            var platform = U16(at); var encoding = U16(at + 2); var relative = U32(at + 4);
            // Every directory offset was already bounded by the original scan.
            var offset = cmap.Offset + (int)relative; var format = U16(offset);
            var supported = format == 6 && (platform == 0 && encoding <= 3 || platform == 3 && encoding == 1)
                || format == 13 && platform == 0 && encoding == 6
                || format == 10 && platform == 0 && encoding == 4;
            if (!supported) continue;
            var rank = format == 10 ? 0 : (format == 6 ? 20 : 0) + (platform == 0 ? 10 : 0);
            if (rank <= priority) continue;
            selected = offset; selectedFormat = format; priority = rank;
        }
        if (selected < 0) throw new NotSupportedException("No supported Unicode cmap format 4, 6, 10, 12 or 13 was found.");
        var start = selected - cmap.Offset; int length;
        if (start < 4 + encodings * 8) throw new InvalidDataException("Compatibility cmap overlaps its encoding directory.");
        if (selectedFormat is 10 or 13)
        {
            Range(start, selectedFormat == 10 ? 20 : 16, cmap.Length); var declared = U32(selected + 4);
            if (declared > int.MaxValue) throw new InvalidDataException("Invalid compatibility cmap length.");
            length = (int)declared;
        }
        else { Range(start, 10, cmap.Length); length = U16(selected + 2); }
        Range(start, length, cmap.Length);
        return (selected, length, selectedFormat);
    }
}
