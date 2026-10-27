using System.Globalization;
using System.Text;

namespace Ofdrw.Font;

public sealed partial class SfntFont
{
    private CffData? cffData;
    private void ReadCffOutline(ushort glyph, OutlineBuilder output)
    {
        CffData data;
        lock (tables) data = cffData ??= new CffData(this);
        new Type2(this, data, glyph, output).Read();
    }
    private sealed class CffData
    {
        internal readonly (int Offset, int Length)[] CharStrings, GlobalSubrs;
        internal readonly (int Offset, int Length)[][] LocalSubrs;
        internal readonly byte[] FdSelect;
        private readonly SfntFont font;
        private readonly int origin, limit;
        private int indexEntries, metadataSteps;
        private readonly Dictionary<int, ((int Offset, int Length)[] Ranges, int Next)> indices = [];
        internal CffData(SfntFont font)
        {
            this.font = font; var table = font.Table("CFF ", 4); origin = table.Offset; limit = origin + table.Length;
            if (font.bytes[origin] != 1 || font.bytes[origin + 1] != 0) throw new NotSupportedException("Only CFF 1.0 Type 2 outlines are supported.");
            var header = font.bytes[origin + 2]; if (header < 4) throw new InvalidDataException("Invalid CFF header.");
            var cursor = origin + header;
            var names = Index(ref cursor); var tops = Index(ref cursor); _ = Index(ref cursor); GlobalSubrs = Index(ref cursor);
            if (names.Length != 1 || tops.Length != 1) throw new NotSupportedException("OpenType requires one CFF font.");
            var top = Dict(tops[0]);
            if (top.TryGetValue(1206, out var type) && (type.Length != 1 || type[0] != 2)) throw new NotSupportedException("Unsupported CFF CharstringType.");
            CheckMatrix(top);
            cursor = Absolute(One(top, 17)); CharStrings = Index(ref cursor);
            if (CharStrings.Length != font.GlyphCount) throw new InvalidDataException("CFF CharStrings/maxp glyph count mismatch.");
            FdSelect = new byte[font.GlyphCount];
            if (top.ContainsKey(1230))
            {
                cursor = Absolute(One(top, 1236)); var fdArray = Index(ref cursor);
                if (fdArray.Length == 0 || fdArray.Length > 256) throw new InvalidDataException("Invalid CFF FDArray count.");
                LocalSubrs = fdArray.Select(r => { var fd = Dict(r); if (fd.ContainsKey(1207)) throw new NotSupportedException("Per-FD CFF FontMatrix is unsupported."); return Private(fd); }).ToArray();
                cursor = Absolute(One(top, 1237)); Need(cursor, 1); var format = font.bytes[cursor++];
                if (format == 0) { Need(cursor, FdSelect.Length); Array.Copy(font.bytes, cursor, FdSelect, 0, FdSelect.Length); }
                else if (format == 3)
                {
                    Need(cursor, 2); var count = font.U16(cursor); cursor += 2;
                    if (count == 0) throw new InvalidDataException("Empty CFF FDSelect ranges.");
                    Need(cursor, count * 3 + 2); var previous = 0;
                    for (var i = 0; i < count; i++)
                    {
                        var first = font.U16(cursor); var fd = font.bytes[cursor + 2]; var next = font.U16(cursor + 3);
                        if (first != previous || next <= first || next > FdSelect.Length) throw new InvalidDataException("Invalid CFF FDSelect ranges.");
                        Array.Fill(FdSelect, fd, first, next - first); previous = next; cursor += 3;
                    }
                    if (previous != FdSelect.Length) throw new InvalidDataException("Invalid CFF FDSelect sentinel.");
                }
                else throw new NotSupportedException($"Unsupported CFF FDSelect format {format}.");
                if (FdSelect.Any(fd => fd >= LocalSubrs.Length)) throw new InvalidDataException("CFF FDSelect index exceeds FDArray.");
            }
            else LocalSubrs = [Private(top)];
        }
        private void CheckMatrix(Dictionary<int, double[]> dict)
        {
            if (!dict.TryGetValue(1207, out var matrix))
            {
                if (font.UnitsPerEm != 1000) throw new NotSupportedException("Non-1000 UPM CFF requires an explicit standard FontMatrix.");
                return;
            }
            var expected = new[] { 1d / font.UnitsPerEm, 0, 0, 1d / font.UnitsPerEm, 0, 0 };
            if (matrix.Length != 6 || matrix.Where((v, i) => Math.Abs(v - expected[i]) > 1e-12).Any()) throw new NotSupportedException("Nonstandard CFF FontMatrix is unsupported.");
        }
        private (int Offset, int Length)[] Private(Dictionary<int, double[]> dict)
        {
            if (!dict.TryGetValue(18, out var value)) return [];
            if (value.Length != 2) throw new InvalidDataException("Invalid CFF Private DICT operands.");
            var length = Int(value[0]); var offset = Absolute(value[1]); Need(offset, length); var p = Dict((offset, length));
            if (!p.TryGetValue(19, out var subrs)) return [];
            if (subrs.Length != 1) throw new InvalidDataException("Invalid CFF Subrs operands.");
            var cursor = checked(offset + Int(subrs[0])); return Index(ref cursor);
        }
        private static double One(Dictionary<int, double[]> dict, int key) => dict.TryGetValue(key, out var values) && values.Length == 1 ? values[0] : throw new InvalidDataException($"Missing/invalid CFF DICT operator {key}.");
        private int Absolute(double relative) { var result = checked(origin + Int(relative)); Need(result, 0); return result; }
        internal static int Int(double value) => value >= 0 && value <= int.MaxValue && value == Math.Truncate(value) ? (int)value : throw new InvalidDataException("Invalid CFF nonnegative integer.");
        private void Need(int offset, int length) { if (offset < origin) throw new InvalidDataException("CFF offset precedes table."); Range(offset, length, limit); }
        private (int Offset, int Length)[] Index(ref int cursor)
        {
            if (indices.TryGetValue(cursor, out var cached)) { cursor = cached.Next; return cached.Ranges; }
            var indexStart = cursor;
            Need(cursor, 2); var count = font.U16(cursor); cursor += 2; if (count == 0) { indices.Add(indexStart, ([], cursor)); return []; }
            indexEntries += count; if (indexEntries > 262144) throw new InvalidDataException("CFF aggregate INDEX entry limit exceeded.");
            Need(cursor, 1); var size = font.bytes[cursor++]; if (size is < 1 or > 4) throw new InvalidDataException("Invalid CFF INDEX offSize.");
            Need(cursor, (count + 1) * size); var offsets = new int[count + 1];
            for (var i = 0; i <= count; i++)
            {
                uint v = 0; for (var j = 0; j < size; j++) v = (v << 8) | font.bytes[cursor++];
                if (v == 0 || v > int.MaxValue || i == 0 && v != 1 || i > 0 && v < offsets[i-1]) throw new InvalidDataException("Invalid CFF INDEX offset."); offsets[i] = (int)v;
            }
            Need(cursor, offsets[^1] - 1); var ranges = new (int Offset, int Length)[count];
            for (var i = 0; i < count; i++) ranges[i] = (cursor + offsets[i] - 1, offsets[i+1] - offsets[i]);
            cursor += offsets[^1] - 1; indices.Add(indexStart, (ranges, cursor)); return ranges;
        }
        private Dictionary<int, double[]> Dict((int Offset, int Length) range)
        {
            var result = new Dictionary<int, double[]>(); var stack = new List<double>(); var at = range.Offset; var end = at + range.Length; Need(at, range.Length);
            byte Byte() { if (++metadataSteps > 1000000) throw new InvalidDataException("CFF DICT work limit exceeded."); if (at >= end) throw new InvalidDataException("Truncated CFF DICT number."); return font.bytes[at++]; }
            while (at < end)
            {
                var b = Byte(); double value;
                if (b <= 21)
                {
                    var op = b == 12 ? 1200 + Byte() : b;
                    if (!result.TryAdd(op, stack.ToArray())) throw new InvalidDataException("Duplicate CFF DICT operator."); stack.Clear(); continue;
                }
                if (b == 28) value = unchecked((short)((Byte() << 8) | Byte()));
                else if (b == 29) value = unchecked((int)((uint)Byte() << 24 | (uint)Byte() << 16 | (uint)Byte() << 8 | Byte()));
                else if (b == 30)
                {
                    var number = new StringBuilder(); var done = false;
                    while (!done)
                    {
                        var pair = Byte(); foreach (var n in new[] { pair >> 4, pair & 15 })
                        { if (n == 15) { done = true; break; } number.Append(n <= 9 ? n.ToString(CultureInfo.InvariantCulture) : n switch { 10 => ".", 11 => "E", 12 => "E-", 14 => "-", _ => throw new InvalidDataException("Invalid CFF real nibble.") }); }
                        if (number.Length > 64) throw new InvalidDataException("CFF real limit exceeded.");
                    }
                    if (!double.TryParse(number.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) || !double.IsFinite(value)) throw new InvalidDataException("Invalid CFF real number.");
                }
                else if (b >= 32 && b <= 246) value = b - 139;
                else if (b >= 247 && b <= 250) value = (b - 247) * 256 + Byte() + 108;
                else if (b >= 251 && b <= 254) value = -(b - 251) * 256 - Byte() - 108;
                else throw new InvalidDataException("Invalid CFF DICT byte.");
                if (stack.Count >= 48) throw new InvalidDataException("CFF DICT stack limit exceeded."); stack.Add(value);
            }
            if (stack.Count > 0) throw new InvalidDataException("Unconsumed CFF DICT operands."); return result;
        }
    }
    private sealed class Type2(SfntFont font, CffData data, ushort glyph, OutlineBuilder output)
    {
        private readonly List<double> stack = [];
        private readonly HashSet<(int, int)> calls = [];
        private double x, y;
        private int stems;
        private bool width, open, ended;
        internal void Read() { Execute(data.CharStrings[glyph], 0, false); if (!ended) throw new InvalidDataException("CFF glyph lacks endchar."); }
        private void Close() { if (open) output.Add('C'); open = false; }
        private void Move(double dx, double dy) { Close(); x += dx; y += dy; output.Add('M', x, y); open = true; }
        private void Line(double dx, double dy) { if (!open) throw new InvalidDataException("CFF line before moveto."); x += dx; y += dy; output.Add('L', x, y); }
        private void Curve(double a, double b, double c, double d, double e, double f)
        { if (!open) throw new InvalidDataException("CFF curve before moveto."); var x1 = x+a; var y1 = y+b; var x2 = x1+c; var y2 = y1+d; x = x2+e; y = y2+f; output.Add('B', x1, y1, x2, y2, x, y); }
        private void Count(bool condition) { if (!condition) throw new InvalidDataException("Invalid Type 2 operand count."); }
        private double Pop() { Count(stack.Count > 0); var v = stack[^1]; stack.RemoveAt(stack.Count-1); return v; }
        private void Push(double v) { if (stack.Count >= 48 || !double.IsFinite(v) || Math.Abs(v) > 1e8) throw new InvalidDataException("Type 2 operand stack/number limit exceeded."); stack.Add(v); }
        private void Width(int expected) { if (!width) { if (stack.Count > expected) stack.RemoveAt(0); width = true; } Count(stack.Count == expected); }
        private void Execute((int Offset, int Length) range, int depth, bool subroutine)
        {
            if (depth >= 32 || !calls.Add(range)) throw new InvalidDataException("CFF subroutine cycle/depth limit exceeded.");
            var at = range.Offset; var end = at + range.Length;
            byte Byte() { if (at >= end) throw new InvalidDataException("Truncated Type 2 program."); return font.bytes[at++]; }
            try
            {
                while (at < end && !ended)
                {
                    if (++output.Instructions > 250000) throw new InvalidDataException("CFF instruction limit exceeded.");
                    var b = Byte();
                    if (b >= 32 || b == 28)
                    {
                        double v = b switch { 28 => unchecked((short)((Byte() << 8) | Byte())), <= 246 => b-139, <= 250 => (b-247)*256+Byte()+108, <= 254 => -(b-251)*256-Byte()-108, _ => unchecked((int)((uint)Byte()<<24 | (uint)Byte()<<16 | (uint)Byte()<<8 | Byte())) / 65536d }; Push(v); continue;
                    }
                    if (b is 10 or 29)
                    {
                        var subrs = b == 10 ? data.LocalSubrs[data.FdSelect[glyph]] : data.GlobalSubrs;
                        var n = Pop(); Count(n == Math.Truncate(n) && Math.Abs(n) < int.MaxValue / 2); var index = (int)n + (subrs.Length < 1240 ? 107 : subrs.Length < 33900 ? 1131 : 32768);
                        if (index < 0 || index >= subrs.Length) throw new InvalidDataException("CFF subroutine index out of range."); Execute(subrs[index], depth+1, true); continue;
                    }
                    if (b == 11) { if (!subroutine) throw new InvalidDataException("Type 2 return outside subroutine."); return; }
                    if (b == 12) { Escape(Byte()); continue; }
                    var s = stack;
                    switch (b)
                    {
                        case 1: case 3: case 18: case 23: case 19: case 20:
                            if (!width) { if (s.Count % 2 == 1) s.RemoveAt(0); width = true; }
                            Count(s.Count % 2 == 0); stems += s.Count/2; if (stems > 96) throw new InvalidDataException("Type 2 stem limit exceeded.");
                            if (b is 19 or 20) { var size = (stems + 7)/8; if (size > end-at) throw new InvalidDataException("Truncated Type 2 hint mask."); at += size; }
                            break;
                        case 4: Width(1); Move(0,s[0]); break;
                        case 21: Width(2); Move(s[0],s[1]); break;
                        case 22: Width(1); Move(s[0],0); break;
                        case 5: Count(s.Count >= 2 && s.Count%2==0); for(var i=0;i<s.Count;i+=2) Line(s[i],s[i+1]); break;
                        case 6: case 7: Count(s.Count>0); for(var i=0;i<s.Count;i++) { if ((i%2==0)==(b==6)) Line(s[i],0); else Line(0,s[i]); } break;
                        case 8: Count(s.Count>=6 && s.Count%6==0); for(var i=0;i<s.Count;i+=6) Curve(s[i],s[i+1],s[i+2],s[i+3],s[i+4],s[i+5]); break;
                        case 24: Count(s.Count>=8 && (s.Count-2)%6==0); for(var i=0;i<s.Count-2;i+=6) Curve(s[i],s[i+1],s[i+2],s[i+3],s[i+4],s[i+5]); Line(s[^2],s[^1]); break;
                        case 25: Count(s.Count>=8 && (s.Count-6)%2==0); for(var i=0;i<s.Count-6;i+=2) Line(s[i],s[i+1]); Curve(s[^6],s[^5],s[^4],s[^3],s[^2],s[^1]); break;
                        case 26: case 27:
                        {
                            Count(s.Count>=4 && s.Count%4 is 0 or 1); var i=s.Count%4; var extra=i==1?s[0]:0;
                            for(;i<s.Count;i+=4) { if(b==26) Curve(extra,s[i],s[i+1],s[i+2],0,s[i+3]); else Curve(s[i],extra,s[i+1],s[i+2],s[i+3],0); extra=0; } break;
                        }
                        case 30: case 31:
                        {
                            Count(s.Count>=4 && s.Count%4 is 0 or 1); var horizontal=b==31;
                            for(var i=0;i<s.Count; i+=4)
                            {
                                var last=s.Count-i==5; var extra=last?s[i+4]:0;
                                if(horizontal) Curve(s[i],0,s[i+1],s[i+2],extra,s[i+3]); else Curve(0,s[i],s[i+1],s[i+2],s[i+3],extra);
                                if(last) break; horizontal=!horizontal;
                            } break;
                        }
                        case 14:
                            if(!width && s.Count==1) s.Clear();
                            if(s.Count!=0) throw new NotSupportedException("Type 2 seac/endchar operands are unsupported."); Close(); ended=true; break;
                        default: throw new NotSupportedException($"Unsupported Type 2 operator {b}.");
                    }
                    s.Clear();
                }
                if (subroutine && !ended) throw new InvalidDataException("CFF subroutine lacks return.");
            }
            finally { calls.Remove(range); }
        }
        private void Escape(int op)
        {
            var s=stack;
            switch(op)
            {
                case 34: Count(s.Count==7); Curve(s[0],0,s[1],s[2],s[3],0); Curve(s[4],0,s[5],-s[2],s[6],0); s.Clear(); return;
                case 35: Count(s.Count==13); Curve(s[0],s[1],s[2],s[3],s[4],s[5]); Curve(s[6],s[7],s[8],s[9],s[10],s[11]); s.Clear(); return;
                case 36: Count(s.Count==9); Curve(s[0],s[1],s[2],s[3],s[4],0); Curve(s[5],0,s[6],s[7],s[8],-s[1]-s[3]-s[7]); s.Clear(); return;
                case 37:
                    Count(s.Count==11); var dx=s[0]+s[2]+s[4]+s[6]+s[8]; var dy=s[1]+s[3]+s[5]+s[7]+s[9];
                    Curve(s[0],s[1],s[2],s[3],s[4],s[5]); Curve(s[6],s[7],s[8],s[9],Math.Abs(dx)>Math.Abs(dy)?s[10]:-dx,Math.Abs(dx)>Math.Abs(dy)?-dy:s[10]); s.Clear(); return;
                case 9: Push(Math.Abs(Pop())); return;
                case 14: Push(-Pop()); return;
                case 18: _=Pop(); return;
                case 27: Count(s.Count>0); Push(s[^1]); return;
                case 28: Count(s.Count>=2); (s[^1],s[^2])=(s[^2],s[^1]); return;
                case 10: { var b=Pop(); Push(Pop()+b); return; }
                case 11: { var b=Pop(); Push(Pop()-b); return; }
                case 12: { var b=Pop(); Push(Pop()/b); return; }
                case 24: { var b=Pop(); Push(Pop()*b); return; }
                case 26: Push(Math.Sqrt(Pop())); return;
                default: throw new NotSupportedException($"Unsupported Type 2 escaped operator {op}.");
            }
        }
    }
}
