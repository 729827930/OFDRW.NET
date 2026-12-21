namespace Ofdrw.Converter;

/// <summary>Bounded ITU-T T.4 / T.6 (CCITTFaxDecode) decoder for scanned 1-bit PDF images.
/// Supports Group 4 2D (K &lt; 0), Group 3 1D (K == 0), and Group 3 2D (K &gt; 0).</summary>
internal static class PdfCcittFaxDecoder
{
    private const int EndOfLineCode = -1;
    private const int InvalidCode = int.MinValue;

    private sealed class BitNode
    {
        public BitNode? Zero;
        public BitNode? One;
        public int Value = InvalidCode;
    }

    private static readonly (string, int)[] WhiteCodes =
    [
        ("00110101", 0), ("000111", 1), ("0111", 2), ("1000", 3), ("1011", 4), ("1100", 5), ("1110", 6), ("1111", 7),
        ("10011", 8), ("10100", 9), ("00111", 10), ("01000", 11), ("001000", 12), ("000011", 13), ("110100", 14), ("110101", 15),
        ("101010", 16), ("101011", 17), ("0100111", 18), ("0001100", 19), ("0001000", 20), ("0010111", 21), ("0000011", 22), ("0000100", 23),
        ("0101000", 24), ("0101011", 25), ("0010011", 26), ("0100100", 27), ("0011000", 28), ("00000010", 29), ("00000011", 30), ("00011010", 31),
        ("00011011", 32), ("00010010", 33), ("00010011", 34), ("00010100", 35), ("00010101", 36), ("00010110", 37), ("00010111", 38), ("00101000", 39),
        ("00101001", 40), ("00101010", 41), ("00101011", 42), ("00101100", 43), ("00101101", 44), ("00000100", 45), ("00000101", 46), ("00001010", 47),
        ("00001011", 48), ("01010010", 49), ("01010011", 50), ("01010100", 51), ("01010101", 52), ("00100100", 53), ("00100101", 54), ("01011000", 55),
        ("01011001", 56), ("01011010", 57), ("01011011", 58), ("01001010", 59), ("01001011", 60), ("00110010", 61), ("00110011", 62), ("00110100", 63),
        ("11011", 64), ("10010", 128), ("010111", 192), ("0110111", 256), ("00110110", 320), ("00110111", 384), ("01100100", 448), ("01100101", 512),
        ("01101000", 576), ("01100111", 640), ("011001100", 704), ("011001101", 768), ("011010010", 832), ("011010011", 896), ("011010100", 960), ("011010101", 1024),
        ("011010110", 1088), ("011010111", 1152), ("011011000", 1216), ("011011001", 1280), ("011011010", 1344), ("011011011", 1408), ("010011000", 1472), ("010011001", 1536),
        ("010011010", 1600), ("011000", 1664), ("010011011", 1728),
        ("00000001000", 1792), ("00000001100", 1856), ("00000001101", 1920), ("000000010010", 1984), ("000000010011", 2048),
        ("000000010100", 2112), ("000000010101", 2176), ("000000010110", 2240), ("000000010111", 2304), ("000000011100", 2368),
        ("000000011101", 2432), ("000000011110", 2496), ("000000011111", 2560)
    ];

    private static readonly (string, int)[] BlackCodes =
    [
        ("0000110111", 0), ("010", 1), ("11", 2), ("10", 3), ("011", 4), ("0011", 5), ("0010", 6), ("00011", 7),
        ("000101", 8), ("000100", 9), ("0000100", 10), ("0000101", 11), ("0000111", 12), ("00000100", 13), ("00000111", 14), ("000011000", 15),
        ("0000010111", 16), ("0000011000", 17), ("0000001000", 18), ("00001100111", 19), ("00001101000", 20), ("00001101100", 21), ("00000110111", 22), ("00000101000", 23),
        ("00000010111", 24), ("00000011000", 25), ("000011001010", 26), ("000011001011", 27), ("000011001100", 28), ("000011001101", 29), ("000001101000", 30), ("000001101001", 31),
        ("000001101010", 32), ("000001101011", 33), ("000011010010", 34), ("000011010011", 35), ("000011010100", 36), ("000011010101", 37), ("000011010110", 38), ("000011010111", 39),
        ("000001101100", 40), ("000001101101", 41), ("000011011010", 42), ("000011011011", 43), ("000001010100", 44), ("000001010101", 45), ("000001010110", 46), ("000001010111", 47),
        ("000001100100", 48), ("000001100101", 49), ("000001010010", 50), ("000001010011", 51), ("000000100100", 52), ("000000110111", 53), ("000000111000", 54), ("000000100111", 55),
        ("000000101000", 56), ("000001011000", 57), ("000001011001", 58), ("000000101011", 59), ("000000101100", 60), ("000001011010", 61), ("000001100110", 62), ("000001100111", 63),
        ("0000001111", 64), ("000011001000", 128), ("000011001001", 192), ("000001011011", 256), ("000000110011", 320), ("000000110100", 384), ("000000110101", 448), ("0000001101100", 512),
        ("0000001101101", 576), ("0000001001010", 640), ("0000001001011", 704), ("0000001001100", 768), ("0000001001101", 832), ("0000001110010", 896), ("0000001110011", 960), ("0000001110100", 1024),
        ("0000001110101", 1088), ("0000001110110", 1152), ("0000001110111", 1216), ("0000001010010", 1280), ("0000001010011", 1344), ("0000001010100", 1408), ("0000001010101", 1472), ("0000001011010", 1536),
        ("0000001011011", 1600), ("0000001100100", 1664), ("0000001100101", 1728),
        ("00000001000", 1792), ("00000001100", 1856), ("00000001101", 1920), ("000000010010", 1984), ("000000010011", 2048),
        ("000000010100", 2112), ("000000010101", 2176), ("000000010110", 2240), ("000000010111", 2304), ("000000011100", 2368),
        ("000000011101", 2432), ("000000011110", 2496), ("000000011111", 2560)
    ];

    private static readonly BitNode WhiteTree = BuildRunTree(WhiteCodes);
    private static readonly BitNode BlackTree = BuildRunTree(BlackCodes);
    private static readonly BitNode ModeTree = BuildModeTree();

    private const int ModePass = 1;
    private const int ModeHoriz = 2;
    private const int ModeV0 = 3;
    private const int ModeVR1 = 4;
    private const int ModeVR2 = 5;
    private const int ModeVR3 = 6;
    private const int ModeVL1 = 7;
    private const int ModeVL2 = 8;
    private const int ModeVL3 = 9;
    private const int ModeEol = 10;

    internal static byte[] Decode(
        byte[] input,
        int columns,
        int rows,
        int k,
        bool endOfLine,
        bool encodedByteAlign,
        bool endOfBlock,
        bool blackIs1,
        long maxOutputBytes)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (columns is < 1 or > 65536) throw new InvalidDataException($"CCITTFaxDecode Columns out of bounds: {columns}.");
        if (rows is < 0 or > 65536) throw new InvalidDataException($"CCITTFaxDecode Rows out of bounds: {rows}.");
        if (maxOutputBytes < 1) throw new ArgumentOutOfRangeException(nameof(maxOutputBytes));

        var rowBytes = (columns + 7) / 8;
        var br = new BitReader(input);
        using var output = new MemoryStream(rows > 0 ? Math.Min(rows * rowBytes, 1024 * 1024) : 4096);

        var refRow = new byte[columns]; // 0 = white, 1 = black
        var curRow = new byte[columns];
        var packed = new byte[rowBytes];

        var consecutiveEols = 0;
        var rowIndex = 0;
        var rowLimit = rows > 0 ? rows : 65536;

        // For Group 3, skip an optional leading EOL.
        if (k >= 0)
        {
            if (TryReadEol(br)) consecutiveEols = 1;
        }

        while (rowIndex < rowLimit)
        {
            if (k < 0)
            {
                // Group 4 (T.6): check for EOFB (two consecutive EOLs) or end of stream.
                if (endOfBlock && PeekEofb(br)) break;
                if (br.AtEnd && rows == 0) break;
                if (encodedByteAlign) br.AlignToByte();
                Decode2DRow(br, refRow, curRow, columns);
            }
            else if (k == 0)
            {
                // Group 3 1D (T.4 MH).
                if (br.AtEnd) break;
                if (encodedByteAlign && rowIndex > 0 && !endOfLine) br.AlignToByte();
                var sawEol = Decode1DRow(br, curRow, columns);
                if (sawEol)
                {
                    if (endOfBlock)
                    {
                        var extra = 1;
                        while (extra < 6 && TryReadEol(br)) extra++;
                        if (extra >= 6) break;
                        // Consumed row-terminating EOL (and any pad EOLs).
                        if (rows == 0 && br.AtEnd) break;
                        if (encodedByteAlign) br.AlignToByte();
                    }
                    continue;
                }
                if (encodedByteAlign) br.AlignToByte();
                if (endOfLine)
                {
                    if (TryReadEol(br))
                    {
                        consecutiveEols = 1;
                        while (consecutiveEols < 6 && TryReadEol(br)) consecutiveEols++;
                        if (endOfBlock && consecutiveEols >= 6) break;
                    }
                    else if (!br.AtEnd && !endOfBlock)
                    {
                        // tolerate missing trailing EOL
                    }
                }
                consecutiveEols = 0;
            }
            else
            {
                // Group 3 2D (T.4 MR): tag bit after EOL: 1 => 1D, 0 => 2D.
                if (br.AtEnd) break;
                if (encodedByteAlign) br.AlignToByte();
                if (rowIndex > 0 || consecutiveEols == 0)
                {
                    if (TryReadEol(br))
                    {
                        consecutiveEols = 1;
                        while (consecutiveEols < 6 && TryReadEol(br)) consecutiveEols++;
                        if (endOfBlock && consecutiveEols >= 6) break;
                    }
                }
                consecutiveEols = 0;
                if (br.AtEnd) break;
                var is1D = br.ReadBit() == 1;
                if (is1D) Decode1DRow(br, curRow, columns);
                else Decode2DRow(br, refRow, curRow, columns);
            }

            if (output.Length + rowBytes > maxOutputBytes)
                throw new InvalidDataException("CCITTFaxDecode output byte limit exceeded.");

            PackRow(curRow, packed, columns, blackIs1);
            output.Write(packed, 0, rowBytes);
            Buffer.BlockCopy(curRow, 0, refRow, 0, columns);
            Array.Clear(curRow, 0, columns);
            rowIndex++;
        }

        return output.ToArray();
    }

    private static void PackRow(byte[] pixels, byte[] packed, int columns, bool blackIs1)
    {
        Array.Clear(packed, 0, packed.Length);
        // pixels[x]: 0 = white, 1 = black.
        // PDF Table 89: when BlackIs1 == false (default), bit 0 = black and bit 1 = white.
        // When BlackIs1 == true, bit 1 = black and bit 0 = white.
        for (var x = 0; x < columns; x++)
        {
            var isBlack = pixels[x] != 0;
            var bit = blackIs1 ? (isBlack ? 1 : 0) : (isBlack ? 0 : 1);
            if (bit != 0) packed[x >> 3] |= (byte)(0x80 >> (x & 7));
        }
    }

    private static bool Decode1DRow(BitReader br, byte[] curRow, int columns)
    {
        var x = 0;
        var isBlack = false; // T.4 lines always begin with a white run (may be length 0).
        while (x < columns)
        {
            var run = ReadRunLength(br, isBlack);
            if (run == EndOfLineCode)
            {
                if (x == 0 && !isBlack) return true;
                break;
            }
            if (run < 0) throw new InvalidDataException("CCITTFaxDecode invalid 1D Huffman code.");
            var end = Math.Min(columns, x + run);
            if (isBlack)
            {
                for (var i = x; i < end; i++) curRow[i] = 1;
            }
            x = end;
            isBlack = !isBlack;
        }
        return false;
    }

    private static void Decode2DRow(BitReader br, byte[] refRow, byte[] curRow, int columns)
    {
        var a0 = -1;
        var curColor = (byte)0; // 0 = white, 1 = black
        while (a0 < columns)
        {
            var mode = ReadMode(br);
            if (mode == ModeEol)
            {
                // Finish rest of row with current color? Usually row is complete.
                break;
            }
            if (mode == ModePass)
            {
                var b1 = FindB1(refRow, a0, curColor, columns);
                var b2 = FindNextChange(refRow, b1, columns);
                FillRange(curRow, Math.Max(0, a0), Math.Min(columns, b2), curColor);
                a0 = b2;
                continue;
            }
            if (mode == ModeHoriz)
            {
                var start = a0 < 0 ? 0 : a0;
                var run1 = ReadRunLength(br, curColor != 0);
                var run2 = ReadRunLength(br, curColor == 0);
                if (run1 < 0 || run2 < 0) throw new InvalidDataException("CCITTFaxDecode invalid horizontal run code.");
                var a1 = Math.Min(columns, start + run1);
                var a2 = Math.Min(columns, a1 + run2);
                FillRange(curRow, start, a1, curColor);
                FillRange(curRow, a1, a2, (byte)(curColor ^ 1));
                a0 = a2;
                continue;
            }

            var vOffset = mode switch
            {
                ModeV0 => 0,
                ModeVR1 => 1,
                ModeVR2 => 2,
                ModeVR3 => 3,
                ModeVL1 => -1,
                ModeVL2 => -2,
                ModeVL3 => -3,
                _ => throw new InvalidDataException("CCITTFaxDecode invalid 2D mode code.")
            };

            var refB1 = FindB1(refRow, a0, curColor, columns);
            var targetA1 = Math.Clamp(refB1 + vOffset, 0, columns);
            var fillStart = a0 < 0 ? 0 : a0;
            FillRange(curRow, fillStart, targetA1, curColor);
            a0 = targetA1;
            curColor ^= 1;
        }
    }

    private static void FillRange(byte[] row, int start, int end, byte color)
    {
        if (color == 0) return;
        if (start < 0) start = 0;
        if (end > row.Length) end = row.Length;
        for (var i = start; i < end; i++) row[i] = 1;
    }

    private static int FindB1(byte[] refRow, int a0, byte curColor, int columns)
    {
        // b1: first changing element on ref line to the right of a0 with color opposite to curColor.
        var opposite = (byte)(curColor ^ 1);
        var i = a0 < 0 ? 0 : a0;
        if (a0 < 0)
        {
            // Implicit white at -1; if ref[0] is already opposite (black), b1 = 0.
            if (columns > 0 && refRow[0] == opposite) return 0;
            i = 1;
        }
        else
        {
            var prev = refRow[Math.Min(a0, columns - 1)];
            if (prev == opposite)
            {
                while (i < columns && refRow[i] == opposite) i++;
            }
        }
        while (i < columns && refRow[i] != opposite) i++;
        return i;
    }

    private static int FindNextChange(byte[] refRow, int pos, int columns)
    {
        if (pos >= columns) return columns;
        var c = refRow[pos];
        var i = pos + 1;
        while (i < columns && refRow[i] == c) i++;
        return i;
    }

    private static int ReadRunLength(BitReader br, bool isBlack)
    {
        var tree = isBlack ? BlackTree : WhiteTree;
        var total = 0;
        while (true)
        {
            var val = ReadTreeValue(br, tree);
            if (val == EndOfLineCode) return EndOfLineCode;
            if (val == InvalidCode) return InvalidCode;
            total += val;
            if (val < 64) return total;
        }
    }

    private static int ReadMode(BitReader br)
    {
        var val = ReadTreeValue(br, ModeTree);
        if (val == ModeEol)
        {
            // Consume remaining EOL bits (we matched 0000000).
            var zeros = 7;
            while (!br.AtEnd && br.PeekBit() == 0 && zeros < 32) { br.ReadBit(); zeros++; }
            if (!br.AtEnd && br.PeekBit() == 1) { br.ReadBit(); return ModeEol; }
            return ModeEol;
        }
        if (val == InvalidCode) throw new InvalidDataException("CCITTFaxDecode unrecognized 2D mode code.");
        return val;
    }

    private static int ReadTreeValue(BitReader br, BitNode root)
    {
        var node = root;
        while (true)
        {
            if (br.AtEnd) return InvalidCode;
            var bit = br.ReadBit();
            node = bit == 0 ? node.Zero : node.One;
            if (node is null) return InvalidCode;
            if (node.Value != InvalidCode) return node.Value;
        }
    }

    private static bool TryReadEol(BitReader br)
    {
        var save = br.Save();
        var zeros = 0;
        while (!br.AtEnd && br.PeekBit() == 0)
        {
            br.ReadBit();
            zeros++;
            if (zeros > 32) { br.Restore(save); return false; }
        }
        if (zeros >= 11 && !br.AtEnd && br.ReadBit() == 1) return true;
        br.Restore(save);
        return false;
    }

    private static bool PeekEofb(BitReader br)
    {
        var save = br.Save();
        var ok = TryReadEol(br) && TryReadEol(br);
        br.Restore(save);
        return ok;
    }

    private sealed class BitReader(byte[] data)
    {
        private int bitPos;
        private readonly int totalBits = data.Length * 8;
        public bool AtEnd => bitPos >= totalBits;
        public int Save() => bitPos;
        public void Restore(int pos) => bitPos = pos;
        public int PeekBit() => bitPos >= totalBits ? -1 : (data[bitPos >> 3] >> (7 - (bitPos & 7))) & 1;
        public int ReadBit()
        {
            if (bitPos >= totalBits) return -1;
            var b = (data[bitPos >> 3] >> (7 - (bitPos & 7))) & 1;
            bitPos++;
            return b;
        }
        public void AlignToByte()
        {
            var rem = bitPos & 7;
            if (rem != 0) bitPos += 8 - rem;
        }
    }

    private static void InsertCode(BitNode root, string bits, int value)
    {
        var cur = root;
        foreach (var ch in bits)
        {
            if (ch == '0') cur = cur.Zero ??= new BitNode();
            else cur = cur.One ??= new BitNode();
        }
        cur.Value = value;
    }

    private static BitNode BuildRunTree((string Bits, int Value)[] codes)
    {
        var root = new BitNode();
        foreach (var (bits, value) in codes) InsertCode(root, bits, value);
        InsertCode(root, "000000000001", EndOfLineCode);
        return root;
    }

    private static BitNode BuildModeTree()
    {
        var root = new BitNode();
        InsertCode(root, "1", ModeV0);
        InsertCode(root, "011", ModeVR1);
        InsertCode(root, "000011", ModeVR2);
        InsertCode(root, "0000011", ModeVR3);
        InsertCode(root, "010", ModeVL1);
        InsertCode(root, "000010", ModeVL2);
        InsertCode(root, "0000010", ModeVL3);
        InsertCode(root, "001", ModeHoriz);
        InsertCode(root, "0001", ModePass);
        InsertCode(root, "0000000", ModeEol);
        return root;
    }

}
