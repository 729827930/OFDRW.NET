using System.Buffers.Binary;

namespace Ofdrw.Imaging;

// Independently implemented bounded RFC1950/1951 reader. No native codec/package dependency.
// Used for exact-sized TIFF strips; preset dictionaries and concatenated/trailing streams refuse.
internal static class ZlibInflater
{
    internal sealed class Workspace
    {
        internal const int AllocationWork = 16384;
        internal readonly Huffman Literal = new(), Distance = new(), Codes = new();
        internal readonly byte[] Lengths = new byte[320], CodeLengths = new byte[19];
    }
    internal sealed class Huffman
    {
        internal readonly int[] Count = new int[16], First = new int[16], Offset = new int[16];
        internal readonly int[] Symbols = new int[288], Fast = new int[512];
        internal int Maximum, Used;
    }
    internal static void Inflate(ReadOnlySpan<byte> input, Span<byte> output, Workspace workspace, ref long work, long maximum)
    {
        var reader = new Inflater(input, output, workspace, maximum - work);
        try { reader.Run(); }
        finally { work += reader.Work; }
    }
    private ref struct Inflater
    {
        private readonly ReadOnlySpan<byte> input;
        private readonly Span<byte> output;
        private readonly Workspace workspace;
        private readonly long maximum;
        private ReadOnlySpan<byte> data;
        private uint buffer;
        private int position, available, written;
        internal long Work { get; private set; }
        internal Inflater(ReadOnlySpan<byte> input, Span<byte> output, Workspace workspace, long maximum)
        {
            this.input = input; this.output = output; this.workspace = workspace; this.maximum = maximum;
            data = []; buffer = 0; position = available = written = 0; Work = 0;
        }
        private void Charge(long count = 1)
        {
            if (count < 0 || count > maximum - Work) throw new InvalidDataException("TIFF deflate work budget exceeded.");
            Work += count;
        }
        private void Fill(int count)
        {
            while (available < count && position < data.Length)
            { Charge(); buffer |= (uint)data[position++] << available; available += 8; }
        }
        private int Read(int count)
        {
            if (count == 0) return 0;
            Charge(); Fill(count);
            if (available < count) throw new InvalidDataException("TIFF deflate bitstream is truncated.");
            var value = (int)(buffer & ((1u << count) - 1)); buffer >>= count; available -= count; return value;
        }
        private void Align()
        { var skip = available & 7; buffer >>= skip; available -= skip; }
        internal void Run()
        {
            Charge(8);
            if (input.Length < 6 || (input[0] & 15) != 8 || input[0] >> 4 > 7 || ((input[0] << 8) | input[1]) % 31 != 0)
                throw new InvalidDataException("Invalid TIFF zlib header.");
            if ((input[1] & 32) != 0) throw new NotSupportedException("TIFF zlib preset dictionaries are unsupported.");
            var window = 1 << ((input[0] >> 4) + 8); data = input[2..^4];
            bool final;
            do
            {
                final = Read(1) != 0; var kind = Read(2);
                if (kind == 0)
                {
                    Align(); var length = Read(16); var complement = Read(16);
                    if ((length ^ complement) != 65535) throw new InvalidDataException("Invalid deflate stored-block length.");
                    if (length > output.Length - written) throw new InvalidDataException("TIFF deflate has surplus decoded bytes.");
                    Charge(length);
                    for (var i = 0; i < length; i++) output[written++] = (byte)Read(8);
                    continue;
                }
                if (kind == 3) throw new InvalidDataException("Reserved deflate block type.");
                if (kind == 1) Fixed(); else Dynamic();
                while (true)
                {
                    var symbol = Decode(workspace.Literal);
                    if (symbol < 256)
                    {
                        Charge(); if (written == output.Length) throw new InvalidDataException("TIFF deflate has surplus decoded bytes.");
                        output[written++] = (byte)symbol; continue;
                    }
                    if (symbol == 256) break;
                    if (symbol > 285) throw new InvalidDataException("Reserved deflate length symbol.");
                    var li = symbol - 257; var length = LengthBase[li] + Read(LengthExtra[li]);
                    var distanceSymbol = Decode(workspace.Distance);
                    if (distanceSymbol > 29) throw new InvalidDataException("Reserved deflate distance symbol.");
                    var distance = DistanceBase[distanceSymbol] + Read(distanceSymbol < 4 ? 0 : distanceSymbol / 2 - 1);
                    if (distance > window || distance > written || length > output.Length - written)
                        throw new InvalidDataException("Deflate reference exceeds its window, history or declared output.");
                    Charge(length);
                    for (var i = 0; i < length; i++) { output[written] = output[written - distance]; written++; }
                }
            } while (!final);
            // Lookahead may hold ignored bits of the final byte, never an extra full byte.
            if (written != output.Length || position != data.Length || available >= 8)
                throw new InvalidDataException("TIFF deflate output size or compressed strip boundary disagrees.");
            Charge(output.Length); uint a = 1, b = 0;
            for (var at = 0; at < output.Length;)
            {
                var end = Math.Min(output.Length, at + 5552);
                for (; at < end; at++) { a += output[at]; b += a; }
                a %= 65521; b %= 65521;
            }
            if ((b << 16 | a) != BinaryPrimitives.ReadUInt32BigEndian(input[^4..]))
                throw new InvalidDataException("TIFF zlib Adler32 disagrees with decoded strip bytes.");
        }
        private void Fixed()
        {
            Charge(320); var lengths = workspace.Lengths;
            lengths.AsSpan(0, 144).Fill(8); lengths.AsSpan(144, 112).Fill(9);
            lengths.AsSpan(256, 24).Fill(7); lengths.AsSpan(280, 8).Fill(8);
            Build(workspace.Literal, lengths.AsSpan(0, 288), 15, false, true);
            lengths.AsSpan(0, 32).Fill(5); Build(workspace.Distance, lengths.AsSpan(0, 32), 15, false, true);
        }
        private void Dynamic()
        {
            var literalCount = Read(5) + 257; var distanceCount = Read(5) + 1; var codeCount = Read(4) + 4;
            if (literalCount > 286) throw new InvalidDataException("Reserved dynamic literal alphabet size.");
            Charge(19); Array.Clear(workspace.CodeLengths);
            for (var i = 0; i < codeCount; i++) workspace.CodeLengths[CodeOrder[i]] = (byte)Read(3);
            Build(workspace.Codes, workspace.CodeLengths, 7, false, false);
            var all = literalCount + distanceCount; var at = 0; var lengths = workspace.Lengths;
            while (at < all)
            {
                var code = Decode(workspace.Codes);
                if (code < 16) { Charge(); lengths[at++] = (byte)code; continue; }
                if (code == 16 && at == 0) throw new InvalidDataException("Deflate repeat lacks a preceding length.");
                var value = code == 16 ? lengths[at - 1] : (byte)0;
                var count = code == 16 ? Read(2) + 3 : code == 17 ? Read(3) + 3 : Read(7) + 11;
                if (count > all - at) throw new InvalidDataException("Deflate length repeat exceeds alphabet.");
                Charge(count); lengths.AsSpan(at, count).Fill(value); at += count;
            }
            if (lengths[256] == 0) throw new InvalidDataException("Deflate literal alphabet lacks end-of-block.");
            Build(workspace.Literal, lengths.AsSpan(0, literalCount), 15, false, true);
            Build(workspace.Distance, lengths.AsSpan(literalCount, distanceCount), 15, true, true);
        }
        private void Build(Huffman tree, ReadOnlySpan<byte> lengths, int maximumBits, bool allowEmpty, bool allowSingle)
        {
            Charge(560 + lengths.Length); Array.Clear(tree.Count); Array.Clear(tree.First); Array.Clear(tree.Offset); Array.Clear(tree.Fast);
            tree.Maximum = tree.Used = 0;
            foreach (var n in lengths)
            {
                if (n > maximumBits) throw new InvalidDataException("Deflate Huffman length exceeds alphabet limit.");
                if (n == 0) continue; tree.Count[n]++; tree.Used++; tree.Maximum = Math.Max(tree.Maximum, n);
            }
            if (tree.Used == 0)
            { if (!allowEmpty) throw new InvalidDataException("Empty deflate Huffman alphabet."); return; }
            var left = 1; var first = 0; var offset = 0;
            for (var length = 1; length <= maximumBits; length++)
            {
                left = (left << 1) - tree.Count[length]; if (left < 0) throw new InvalidDataException("Oversubscribed deflate Huffman alphabet.");
                first = (first + tree.Count[length - 1]) << 1; tree.First[length] = first; tree.Offset[length] = offset; offset += tree.Count[length];
            }
            if (left != 0 && !(allowSingle && tree.Used == 1 && tree.Maximum == 1))
                throw new InvalidDataException("Incomplete deflate Huffman alphabet.");
            Span<int> cursors = stackalloc int[16]; tree.Offset.AsSpan().CopyTo(cursors);
            for (var symbol = 0; symbol < lengths.Length; symbol++)
            {
                var n = lengths[symbol]; if (n == 0) continue;
                var rank = cursors[n]++; tree.Symbols[rank] = symbol;
                if (n > 9) continue;
                var code = tree.First[n] + rank - tree.Offset[n]; var reversed = 0;
                Charge(n); for (var j = 0; j < n; j++) { reversed = (reversed << 1) | (code & 1); code >>= 1; }
                var step = 1 << n;
                for (var i = reversed; i < 512; i += step) { Charge(); tree.Fast[i] = ((symbol + 1) << 4) | n; }
            }
        }
        private int Decode(Huffman tree)
        {
            Charge(); if (tree.Used == 0) throw new InvalidDataException("Deflate used an empty distance alphabet.");
            Fill(9); var entry = tree.Fast[buffer & 511]; var bits = entry & 15;
            if (bits != 0 && bits <= available) { buffer >>= bits; available -= bits; return (entry >> 4) - 1; }
            var code = 0;
            for (var length = 1; length <= tree.Maximum; length++)
            {
                code = (code << 1) | Read(1); var index = code - tree.First[length];
                if (index >= 0 && index < tree.Count[length]) return tree.Symbols[tree.Offset[length] + index];
            }
            throw new InvalidDataException("Unassigned deflate Huffman code.");
        }
    }
    private static ReadOnlySpan<byte> CodeOrder => [16,17,18,0,8,7,9,6,10,5,11,4,12,3,13,2,14,1,15];
    private static ReadOnlySpan<int> LengthBase => [3,4,5,6,7,8,9,10,11,13,15,17,19,23,27,31,35,43,51,59,67,83,99,115,131,163,195,227,258];
    private static ReadOnlySpan<byte> LengthExtra => [0,0,0,0,0,0,0,0,1,1,1,1,2,2,2,2,3,3,3,3,4,4,4,4,5,5,5,5,0];
    private static ReadOnlySpan<int> DistanceBase => [1,2,3,4,5,7,9,13,17,25,33,49,65,97,129,193,257,385,513,769,1025,1537,2049,3073,4097,6145,8193,12289,16385,24577];
}
