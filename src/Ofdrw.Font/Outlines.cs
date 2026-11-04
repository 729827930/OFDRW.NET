namespace Ofdrw.Font;

/// <summary>Unhinted design-unit outline at the hmtx glyph origin, y axis upwards. Empty glyphs have no commands.</summary>
public sealed record OutlineCommand(char Operator, IReadOnlyList<double> Values);
public sealed record GlyphOutline(IReadOnlyList<OutlineCommand> Commands, int DecodingWork = 0);

public sealed partial class SfntFont
{
    public GlyphOutline GetOutline(ushort glyph)
    {
        if (glyph >= GlyphCount) throw new ArgumentOutOfRangeException(nameof(glyph));
        if (new[]{"fvar","CFF2","SVG ","CBDT","CBLC","sbix","EBDT","EBLC","EBSC"}.Any(tables.ContainsKey)) throw new NotSupportedException("Variable/CFF2/color/SVG/bitmap font appearances are unsupported by plain outline decoding.");
        RequireMonochromeGlyph(glyph);
        var output = new OutlineBuilder();
        if (IsCff) ReadCffOutline(glyph, output);
        else
        {
            ReadGlyf(glyph, output, new HashSet<ushort>(), 0);
            if (output.Commands.Count != 0)
            {
                var format = I16(Table("head",54).Offset+50); var loca = Table("loca",0).Offset;
                var start = format==0 ? U16(loca+glyph*2)*2 : checked((int)U32(loca+glyph*4));
                var xmin = I16(Table("glyf",0).Offset+start+2); var dx = GetGlyphMetrics(glyph).LeftSideBearing-xmin;
                if (dx != 0)
                    for (var i=0;i<output.Commands.Count;i++)
                    {
                        var command=output.Commands[i];var values=command.Values.ToArray();
                        for(var j=0;j<values.Length;j+=2)values[j]+=dx;
                        output.Commands[i]=new(command.Operator,Array.AsReadOnly(values));
                    }
            }
        }
        return new(output.Commands.AsReadOnly(), checked(output.Instructions + output.Components + output.Points));
    }
    private sealed class OutlineBuilder
    {
        internal readonly List<OutlineCommand> Commands = [];
        internal int Points, Components, Instructions;
        internal void Add(char op, params double[] values)
        {
            if (Commands.Count >= 65536 || values.Any(v => !double.IsFinite(v) || Math.Abs(v) > 1e8)) throw new InvalidDataException("Glyph outline coordinate/command limit exceeded.");
            Commands.Add(new(op, Array.AsReadOnly(values)));
        }
    }
    private sealed record TtPoint(double X, double Y, bool On);
    private List<TtPoint> ReadGlyf(ushort glyph, OutlineBuilder output, HashSet<ushort> active, int depth)
    {
        RequireMonochromeGlyph(glyph); // Conservative for referenced glyf components too.
        if (depth >= 32 || !active.Add(glyph) || ++output.Components > 256) throw new InvalidDataException("Composite glyph cycle/depth/component limit exceeded.");
        try
        {
            var head = Table("head", 54); var format = I16(head.Offset + 50);
            if (format is not (0 or 1)) throw new InvalidDataException("Invalid loca format.");
            var loca = Table("loca", (GlyphCount + 1) * (format == 0 ? 2 : 4)); var glyf = Table("glyf", 0);
            uint Offset(int index) => format == 0 ? (uint)U16(loca.Offset + index * 2) * 2 : U32(loca.Offset + index * 4);
            var start = Offset(glyph); var end = Offset(glyph + 1);
            if (start > end || end > glyf.Length) throw new InvalidDataException("Invalid glyph loca extent.");
            if (start == end) return [];
            var at = checked(glyf.Offset + (int)start); var limit = checked(glyf.Offset + (int)end);
            void Need(int count) => Range(at, count, limit);
            Need(10); var contours = I16(at); at += 10;
            if (contours >= 0)
            {
                if (contours > 4096) throw new InvalidDataException("Glyph contour limit exceeded.");
                if (contours == 0 && at == limit) return [];
                Need(contours * 2 + 2); var ends = new int[contours]; var last = -1;
                for (var i = 0; i < contours; i++) { ends[i] = U16(at); at += 2; if (ends[i] <= last) throw new InvalidDataException("Invalid glyph contour endpoints."); last = ends[i]; }
                var count = last + 1;
                output.Points += count; if (output.Points > 65536) throw new InvalidDataException("Glyph point limit exceeded.");
                var instructions = U16(at); at += 2; Need(instructions); at += instructions;
                var flags = new byte[count];
                for (var i = 0; i < count; i++)
                {
                    Need(1); var flag = bytes[at++]; flags[i] = flag;
                    if ((flag & 8) == 0) continue;
                    Need(1); var repeats = bytes[at++]; if (repeats > count - i - 1) throw new InvalidDataException("Glyph repeated flag exceeds point count.");
                    for (var j = 0; j < repeats; j++) flags[++i] = flag;
                }
                var x = new int[count]; var y = new int[count];
                for (var axis = 0; axis < 2; axis++)
                {
                    var value = 0; var target = axis == 0 ? x : y; var shortBit = axis == 0 ? 2 : 4; var sameBit = axis == 0 ? 16 : 32;
                    for (var i = 0; i < count; i++)
                    {
                        var flag = flags[i]; int delta;
                        if ((flag & shortBit) != 0) { Need(1); delta = bytes[at++]; if ((flag & sameBit) == 0) delta = -delta; }
                        else if ((flag & sameBit) != 0) delta = 0;
                        else { Need(2); delta = I16(at); at += 2; }
                        value = checked(value + delta); target[i] = value;
                    }
                }
                var points = Enumerable.Range(0, count).Select(i => new TtPoint(x[i], y[i], (flags[i] & 1) != 0)).ToList();
                var first = 0;
                foreach (var stop in ends)
                {
                    var p = points.GetRange(first, stop - first + 1); first = stop + 1;
                    var startPoint = p[0].On ? p[0] : p[^1].On ? p[^1] : Mid(p[^1], p[0]);
                    output.Add('M', startPoint.X, startPoint.Y);
                    TtPoint? control = null;
                    var begin = p[0].On ? 1 : 0; var length = p.Count - (p[0].On ? 1 : p[^1].On ? 1 : 0);
                    for (var j = 0; j < length; j++)
                    {
                        var point = p[begin + j];
                        if (point.On)
                        {
                            if (control is null) output.Add('L', point.X, point.Y);
                            else { output.Add('Q', control.X, control.Y, point.X, point.Y); control = null; }
                        }
                        else { if (control is not null) { var mid = Mid(control, point); output.Add('Q', control.X, control.Y, mid.X, mid.Y); } control = point; }
                    }
                    if (control is not null) output.Add('Q', control.X, control.Y, startPoint.X, startPoint.Y);
                    output.Add('C');
                }
                return points;
            }
            var accumulated = new List<TtPoint>(); ushort flags2; var hasInstructions = false;
            do
            {
                Need(4); flags2 = U16(at); hasInstructions |= (flags2 & 256) != 0; var child = U16(at + 2); at += 4;
                if (child >= GlyphCount || (flags2 & 0x1800) == 0x1800 || new[] { 8, 64, 128 }.Count(bit => (flags2 & bit) != 0) > 1) throw new InvalidDataException("Invalid composite flags/glyph.");
                int a1, a2; var xy = (flags2 & 2) != 0;
                if ((flags2 & 1) != 0) { Need(4); a1 = xy ? I16(at) : U16(at); a2 = xy ? I16(at + 2) : U16(at + 2); at += 4; }
                else { Need(2); a1 = xy ? (sbyte)bytes[at] : bytes[at]; a2 = xy ? (sbyte)bytes[at + 1] : bytes[at + 1]; at += 2; }
                double a = 1, b = 0, c = 0, d = 1;
                double F() { Need(2); var v = I16(at) / 16384d; at += 2; return v; }
                if ((flags2 & 8) != 0) a = d = F();
                else if ((flags2 & 64) != 0) { a = F(); d = F(); }
                else if ((flags2 & 128) != 0) { a = F(); b = F(); c = F(); d = F(); }
                var commandStart = output.Commands.Count;
                var childPoints = ReadGlyf(child, output, active, depth + 1).Select(p => new TtPoint(a * p.X + c * p.Y, b * p.X + d * p.Y, p.On)).ToList();
                double dx, dy;
                if (xy) { dx = a1; dy = a2; if ((flags2 & 0x800) != 0) (dx, dy) = (a * dx + c * dy, b * dx + d * dy); if ((flags2 & 4) != 0) { dx = Math.Round(dx); dy = Math.Round(dy); } }
                else { if (a1 >= accumulated.Count || a2 >= childPoints.Count) throw new InvalidDataException("Composite attachment point out of range."); dx = accumulated[a1].X - childPoints[a2].X; dy = accumulated[a1].Y - childPoints[a2].Y; }
                for (var i = commandStart; i < output.Commands.Count; i++)
                {
                    var command = output.Commands[i]; var v = command.Values.ToArray();
                    for (var j = 0; j < v.Length; j += 2) { var px = v[j]; var py = v[j + 1]; v[j] = a * px + c * py + dx; v[j + 1] = b * px + d * py + dy; if (Math.Abs(v[j]) > 1e8 || Math.Abs(v[j+1]) > 1e8) throw new InvalidDataException("Composite coordinate limit exceeded."); }
                    output.Commands[i] = new(command.Operator, Array.AsReadOnly(v));
                }
                accumulated.AddRange(childPoints.Select(p => p with { X = p.X + dx, Y = p.Y + dy }));
            } while ((flags2 & 32) != 0);
            if (hasInstructions) { Need(2); var n = U16(at); at += 2; Need(n); }
            return accumulated;
        }
        finally { active.Remove(glyph); }
    }
    private static TtPoint Mid(TtPoint a, TtPoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2, true);
}
