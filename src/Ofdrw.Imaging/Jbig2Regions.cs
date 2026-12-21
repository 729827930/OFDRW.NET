namespace Ofdrw.Imaging;

/// <summary>ITU-T T.88 Table 13 bitmap combination operators.</summary>
internal enum Jbig2CombOp : byte
{
    Or = 0,
    And = 1,
    Xor = 2,
    Xnor = 3,
    Replace = 4
}

/// <summary>Bounded 1-byte-per-pixel binary bitmap (0 = white, 1 = black) used during JBIG2 decoding/encoding.</summary>
internal sealed class Jbig2Bitmap
{
    internal int Width { get; }
    internal int Height { get; }
    internal byte[] Pixels { get; }

    internal Jbig2Bitmap(int width, int height, byte defaultPixel = 0)
    {
        if (width < 0 || height < 0) throw new InvalidDataException($"Invalid JBIG2 bitmap dimensions {width}x{height}.");
        Width = width;
        Height = height;
        long total = (long)width * height;
        if (total > int.MaxValue) throw new InvalidDataException("JBIG2 bitmap exceeds addressable limit.");
        Pixels = new byte[(int)total];
        if (defaultPixel != 0) Array.Fill(Pixels, (byte)1);
    }

    internal int Get(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height) return 0;
        return Pixels[y * Width + x];
    }

    internal void Set(int x, int y, int value)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height) return;
        Pixels[y * Width + x] = (byte)(value & 1);
    }

    internal void Combine(Jbig2Bitmap src, int dstX, int dstY, Jbig2CombOp op)
    {
        var x0 = Math.Max(0, dstX);
        var y0 = Math.Max(0, dstY);
        var x1 = Math.Min(Width, dstX + src.Width);
        var y1 = Math.Min(Height, dstY + src.Height);
        if (x0 >= x1 || y0 >= y1) return;
        for (var y = y0; y < y1; y++)
        {
            var sy = y - dstY;
            var dRow = y * Width;
            var sRow = sy * src.Width;
            for (var x = x0; x < x1; x++)
            {
                var sx = x - dstX;
                int s = src.Pixels[sRow + sx];
                int d = Pixels[dRow + x];
                Pixels[dRow + x] = op switch
                {
                    Jbig2CombOp.Or => (byte)(d | s),
                    Jbig2CombOp.And => (byte)(d & s),
                    Jbig2CombOp.Xor => (byte)(d ^ s),
                    Jbig2CombOp.Xnor => (byte)((~(d ^ s)) & 1),
                    Jbig2CombOp.Replace => (byte)s,
                    _ => throw new InvalidDataException($"Unsupported JBIG2 combination operator {(int)op}.")
                };
            }
        }
    }

    internal Jbig2Bitmap Slice(int x, int y, int w, int h)
    {
        var res = new Jbig2Bitmap(w, h);
        for (var yy = 0; yy < h; yy++)
        for (var xx = 0; xx < w; xx++)
            res.Set(xx, yy, Get(x + xx, y + yy));
        return res;
    }

    internal byte[] ToRgba()
    {
        var rgba = new byte[Width * Height * 4];
        for (var i = 0; i < Pixels.Length; i++)
        {
            byte v = Pixels[i] != 0 ? (byte)0 : (byte)255; // JBIG2: 1 = black, 0 = white
            rgba[i * 4] = v;
            rgba[i * 4 + 1] = v;
            rgba[i * 4 + 2] = v;
            rgba[i * 4 + 3] = 255;
        }
        return rgba;
    }

    /// <summary>Packs 1bpp scanlines MSB-first (matching PDF DeviceGray 1bpc with default Decode [0 1]: 0=black, 1=white).</summary>
    internal byte[] ToPacked1Bpp(bool blackIs1 = false)
    {
        var rowBytes = (Width + 7) / 8;
        var outBytes = new byte[rowBytes * Height];
        for (var y = 0; y < Height; y++)
        {
            var rOff = y * rowBytes;
            var pOff = y * Width;
            for (var x = 0; x < Width; x++)
            {
                bool isBlack = Pixels[pOff + x] != 0;
                bool bit = blackIs1 ? isBlack : !isBlack;
                if (bit) outBytes[rOff + (x >> 3)] |= (byte)(0x80 >> (x & 7));
            }
        }
        return outBytes;
    }
}

/// <summary>Decoders for ITU-T T.88 Generic, Refinement, Text, Pattern, Halftone regions and Symbol Dictionaries.</summary>
internal static class Jbig2RegionDecoder
{
    private static readonly int[] TpgdonCtx = [0x9B25, 0x0795, 0x00E5, 0x0195];

    internal static void Charge(ref long work, long maxWork, long amount)
    {
        if (amount < 0 || amount > maxWork - work)
            throw new InvalidDataException("JBIG2 decoding work budget exceeded.");
        work += amount;
    }

    internal static int ContextBitsForTemplate(int template) => template switch
    {
        0 => 16,
        1 => 13,
        2 => 10,
        3 => 10,
        _ => throw new InvalidDataException($"Invalid JBIG2 generic template {template}.")
    };

    internal static Jbig2Bitmap DecodeGenericMmr(ReadOnlySpan<byte> data, int width, int height, ref long work, long maxWork)
    {
        var rgba = new byte[checked(width * height * 4)];
        var first = new int[width + 4];
        var second = new int[width + 4];
        // photo=0 (WhiteIsZero): CCITT black -> RGBA 0 (black), white -> RGBA 255 (white).
        CcittGroup4Decoder.DecodeStrip(data, width, height, photo: 0, rgba, 0, first, second, ref work, maxWork, compression: 4, requireEofb: false);
        var bmp = new Jbig2Bitmap(width, height);
        for (var i = 0; i < bmp.Pixels.Length; i++)
            bmp.Pixels[i] = rgba[i * 4] == 0 ? (byte)1 : (byte)0;
        return bmp;
    }

    internal static int GenericContext(Jbig2Bitmap bmp, int x, int y, int template, ReadOnlySpan<sbyte> atX, ReadOnlySpan<sbyte> atY) => template switch
    {
        0 => (bmp.Get(x + atX[3], y + atY[3]) << 15)
           | (bmp.Get(x - 1, y - 2) << 14)
           | (bmp.Get(x, y - 2) << 13)
           | (bmp.Get(x + 1, y - 2) << 12)
           | (bmp.Get(x + atX[2], y + atY[2]) << 11)
           | (bmp.Get(x + atX[1], y + atY[1]) << 10)
           | (bmp.Get(x - 2, y - 1) << 9)
           | (bmp.Get(x - 1, y - 1) << 8)
           | (bmp.Get(x, y - 1) << 7)
           | (bmp.Get(x + 1, y - 1) << 6)
           | (bmp.Get(x + 2, y - 1) << 5)
           | (bmp.Get(x + atX[0], y + atY[0]) << 4)
           | (bmp.Get(x - 4, y) << 3)
           | (bmp.Get(x - 3, y) << 2)
           | (bmp.Get(x - 2, y) << 1)
           | bmp.Get(x - 1, y),
        1 => (bmp.Get(x - 1, y - 2) << 12)
           | (bmp.Get(x, y - 2) << 11)
           | (bmp.Get(x + 1, y - 2) << 10)
           | (bmp.Get(x + 2, y - 2) << 9)
           | (bmp.Get(x - 2, y - 1) << 8)
           | (bmp.Get(x - 1, y - 1) << 7)
           | (bmp.Get(x, y - 1) << 6)
           | (bmp.Get(x + 1, y - 1) << 5)
           | (bmp.Get(x + 2, y - 1) << 4)
           | (bmp.Get(x + atX[0], y + atY[0]) << 3)
           | (bmp.Get(x - 3, y) << 2)
           | (bmp.Get(x - 2, y) << 1)
           | bmp.Get(x - 1, y),
        2 => (bmp.Get(x - 1, y - 2) << 9)
           | (bmp.Get(x, y - 2) << 8)
           | (bmp.Get(x + 1, y - 2) << 7)
           | (bmp.Get(x - 2, y - 1) << 6)
           | (bmp.Get(x - 1, y - 1) << 5)
           | (bmp.Get(x, y - 1) << 4)
           | (bmp.Get(x + 1, y - 1) << 3)
           | (bmp.Get(x + atX[0], y + atY[0]) << 2)
           | (bmp.Get(x - 2, y) << 1)
           | bmp.Get(x - 1, y),
        3 => (bmp.Get(x - 3, y - 1) << 9)
           | (bmp.Get(x - 2, y - 1) << 8)
           | (bmp.Get(x - 1, y - 1) << 7)
           | (bmp.Get(x, y - 1) << 6)
           | (bmp.Get(x + 1, y - 1) << 5)
           | (bmp.Get(x + atX[0], y + atY[0]) << 4)
           | (bmp.Get(x - 4, y) << 3)
           | (bmp.Get(x - 3, y) << 2)
           | (bmp.Get(x - 2, y) << 1)
           | bmp.Get(x - 1, y),
        _ => throw new InvalidDataException($"Invalid JBIG2 generic template {template}.")
    };

    internal static Jbig2Bitmap DecodeGenericArithmetic(
        MqDecoder mq,
        int width,
        int height,
        int template,
        bool tpgdon,
        ReadOnlySpan<sbyte> atX,
        ReadOnlySpan<sbyte> atY,
        byte[] gbCtx,
        ref long work,
        long maxWork,
        Jbig2Bitmap? skipMask = null)
    {
        var bmp = new Jbig2Bitmap(width, height);
        var ltp = 0;
        var tpCtx = TpgdonCtx[template];
        for (var y = 0; y < height; y++)
        {
            if (tpgdon)
            {
                Charge(ref work, maxWork, 1);
                var sltp = mq.DecodeBit(ref gbCtx[tpCtx]);
                ltp ^= sltp;
            }
            if (ltp == 1 && y > 0)
            {
                Charge(ref work, maxWork, width);
                Array.Copy(bmp.Pixels, (y - 1) * width, bmp.Pixels, y * width, width);
                continue;
            }
            for (var x = 0; x < width; x++)
            {
                if (skipMask is not null && skipMask.Get(x, y) != 0)
                {
                    bmp.Pixels[y * width + x] = 0;
                    continue;
                }
                Charge(ref work, maxWork, 1);
                var cx = GenericContext(bmp, x, y, template, atX, atY);
                var bit = mq.DecodeBit(ref gbCtx[cx]);
                bmp.Pixels[y * width + x] = (byte)bit;
            }
        }
        return bmp;
    }

    internal static int RefinementContext(
        Jbig2Bitmap cur,
        Jbig2Bitmap refBmp,
        int x,
        int y,
        int rdx,
        int rdy,
        int template,
        ReadOnlySpan<sbyte> atX,
        ReadOnlySpan<sbyte> atY)
    {
        var rx = x - rdx;
        var ry = y - rdy;
        if (template == 0)
        {
            return (cur.Get(x + atX[0], y + atY[0]) << 12)
                 | (cur.Get(x, y - 1) << 11)
                 | (cur.Get(x + 1, y - 1) << 10)
                 | (cur.Get(x - 1, y) << 9)
                 | (refBmp.Get(rx + atX[1], ry + atY[1]) << 8)
                 | (refBmp.Get(rx, ry - 1) << 7)
                 | (refBmp.Get(rx + 1, ry - 1) << 6)
                 | (refBmp.Get(rx - 1, ry) << 5)
                 | (refBmp.Get(rx, ry) << 4)
                 | (refBmp.Get(rx + 1, ry) << 3)
                 | (refBmp.Get(rx - 1, ry + 1) << 2)
                 | (refBmp.Get(rx, ry + 1) << 1)
                 | refBmp.Get(rx + 1, ry + 1);
        }
        return (cur.Get(x - 1, y - 1) << 9)
             | (cur.Get(x, y - 1) << 8)
             | (cur.Get(x + 1, y - 1) << 7)
             | (cur.Get(x - 1, y) << 6)
             | (refBmp.Get(rx, ry - 1) << 5)
             | (refBmp.Get(rx - 1, ry) << 4)
             | (refBmp.Get(rx, ry) << 3)
             | (refBmp.Get(rx + 1, ry) << 2)
             | (refBmp.Get(rx, ry + 1) << 1)
             | refBmp.Get(rx + 1, ry + 1);
    }

    internal static bool AllRef3x3Same(Jbig2Bitmap refBmp, int rx, int ry, out int val)
    {
        val = refBmp.Get(rx, ry);
        for (var dy = -1; dy <= 1; dy++)
        for (var dx = -1; dx <= 1; dx++)
            if (refBmp.Get(rx + dx, ry + dy) != val) return false;
        return true;
    }

    internal static Jbig2Bitmap DecodeRefinementArithmetic(
        MqDecoder mq,
        int width,
        int height,
        Jbig2Bitmap refBmp,
        int rdx,
        int rdy,
        int template,
        bool tpgron,
        ReadOnlySpan<sbyte> atX,
        ReadOnlySpan<sbyte> atY,
        byte[] grCtx,
        ref long work,
        long maxWork)
    {
        if (template is not (0 or 1)) throw new InvalidDataException($"Invalid JBIG2 refinement template {template}.");
        var bmp = new Jbig2Bitmap(width, height);
        var ltp = 0;
        var tpCtx = template == 0 ? 0x0010 : 0x0008;
        for (var y = 0; y < height; y++)
        {
            if (tpgron)
            {
                Charge(ref work, maxWork, 1);
                var sltp = mq.DecodeBit(ref grCtx[tpCtx]);
                ltp ^= sltp;
            }
            for (var x = 0; x < width; x++)
            {
                Charge(ref work, maxWork, 1);
                if (ltp == 1 && AllRef3x3Same(refBmp, x - rdx, y - rdy, out var predicted))
                {
                    bmp.Pixels[y * width + x] = (byte)predicted;
                    continue;
                }
                var cx = RefinementContext(bmp, refBmp, x, y, rdx, rdy, template, atX, atY);
                bmp.Pixels[y * width + x] = (byte)mq.DecodeBit(ref grCtx[cx]);
            }
        }
        return bmp;
    }

    internal static List<Jbig2Bitmap> DecodeSymbolDictionary(
        ReadOnlySpan<byte> data,
        IReadOnlyList<Jbig2Bitmap> inputSymbols,
        Jbig2DecodeLimits limits,
        ref long work)
    {
        if (data.Length < 2) throw new InvalidDataException("Truncated JBIG2 symbol dictionary header.");
        var flags = (ushort)((data[0] << 8) | data[1]);
        var sdHuff = (flags & 1) != 0;
        var sdRefAgg = (flags & 2) != 0;
        var sdTemplate = (flags >> 10) & 3;
        var sdrTemplate = (flags >> 12) & 1;
        if (sdHuff) throw new NotSupportedException("JBIG2 Huffman symbol dictionary is not supported in this profile; use arithmetic coding.");

        var pos = 2;
        int atCount = sdTemplate == 0 ? 4 : 1;
        var atX = new sbyte[4];
        var atY = new sbyte[4];
        if (pos + atCount * 2 > data.Length) throw new InvalidDataException("Truncated JBIG2 symbol dictionary AT bytes.");
        for (var i = 0; i < atCount; i++) { atX[i] = unchecked((sbyte)data[pos++]); atY[i] = unchecked((sbyte)data[pos++]); }

        var ratX = new sbyte[2];
        var ratY = new sbyte[2];
        if (sdRefAgg && sdrTemplate == 0)
        {
            if (pos + 4 > data.Length) throw new InvalidDataException("Truncated JBIG2 symbol dictionary refinement AT bytes.");
            ratX[0] = unchecked((sbyte)data[pos++]); ratY[0] = unchecked((sbyte)data[pos++]);
            ratX[1] = unchecked((sbyte)data[pos++]); ratY[1] = unchecked((sbyte)data[pos++]);
        }

        if (pos + 8 > data.Length) throw new InvalidDataException("Truncated JBIG2 symbol dictionary counts.");
        var numExSyms = ReadU32(data, pos); pos += 4;
        var numNewSyms = ReadU32(data, pos); pos += 4;
        if (numNewSyms > (uint)limits.MaxSymbols || numExSyms > (uint)limits.MaxSymbols)
            throw new InvalidDataException($"JBIG2 symbol count exceeds limit {limits.MaxSymbols}.");
        if ((long)inputSymbols.Count + numNewSyms > limits.MaxSymbols)
            throw new InvalidDataException($"Total JBIG2 symbols exceed limit {limits.MaxSymbols}.");

        var mq = new MqDecoder(data[pos..]);
        var gbCtx = new byte[1 << ContextBitsForTemplate(sdTemplate)];
        var grCtx = new byte[1 << (sdrTemplate == 0 ? 13 : 10)];
        var iadh = new byte[512];
        var iadw = new byte[512];
        var iaex = new byte[512];
        var iaai = new byte[512];
        var iardw = new byte[512];
        var iardh = new byte[512];
        var iardx = new byte[512];
        var iardy = new byte[512];

        var totalSyms = inputSymbols.Count + (int)numNewSyms;
        var idCodeLen = SymbolIdCodeLen(totalSyms);
        var iaid = new byte[1 << idCodeLen];
        var allSyms = new List<Jbig2Bitmap>(totalSyms);
        allSyms.AddRange(inputSymbols);
        var newSyms = new List<Jbig2Bitmap>((int)numNewSyms);

        int hcHeight = 0;
        while (newSyms.Count < (int)numNewSyms)
        {
            Charge(ref work, limits.MaxWork, 1);
            var dh = mq.DecodeInt(iadh);
            if (dh == int.MinValue) throw new InvalidDataException("Unexpected OOB in JBIG2 IADH.");
            hcHeight += dh;
            if (hcHeight <= 0 || hcHeight > limits.MaxHeight)
                throw new InvalidDataException($"Invalid JBIG2 symbol height class {hcHeight}.");
            int symWidth = 0;
            while (true)
            {
                Charge(ref work, limits.MaxWork, 1);
                var dw = mq.DecodeInt(iadw);
                if (dw == int.MinValue) break; // end of height class
                symWidth += dw;
                if (symWidth <= 0 || symWidth > limits.MaxWidth)
                    throw new InvalidDataException($"Invalid JBIG2 symbol width {symWidth}.");
                if ((long)symWidth * hcHeight > limits.MaxPixels)
                    throw new InvalidDataException("JBIG2 symbol exceeds pixel limit.");
                if (newSyms.Count >= (int)numNewSyms)
                    throw new InvalidDataException("JBIG2 symbol dictionary decoded more symbols than declared.");

                Jbig2Bitmap sym;
                if (!sdRefAgg)
                {
                    sym = DecodeGenericArithmetic(mq, symWidth, hcHeight, sdTemplate, tpgdon: false, atX, atY, gbCtx, ref work, limits.MaxWork);
                }
                else
                {
                    var nInst = mq.DecodeInt(iaai);
                    if (nInst == int.MinValue || nInst != 1)
                        throw new NotSupportedException($"JBIG2 SDREFAGG aggregate instance count {nInst} unsupported; only single-symbol refinement (1) is implemented.");
                    var refId = mq.DecodeIaid(iaid, idCodeLen);
                    if ((uint)refId >= (uint)allSyms.Count)
                        throw new InvalidDataException($"JBIG2 refinement symbol ID {refId} out of range ({allSyms.Count}).");
                    var rdx = mq.DecodeInt(iardx);
                    var rdy = mq.DecodeInt(iardy);
                    if (rdx == int.MinValue || rdy == int.MinValue)
                        throw new InvalidDataException("Unexpected OOB in JBIG2 symbol refinement offset.");
                    sym = DecodeRefinementArithmetic(mq, symWidth, hcHeight, allSyms[refId], rdx, rdy, sdrTemplate, tpgron: false, ratX, ratY, grCtx, ref work, limits.MaxWork);
                }
                newSyms.Add(sym);
                allSyms.Add(sym);
            }
        }

        // Exported symbol list (IAEX alternating runs of non-exported / exported counts).
        var exported = new List<Jbig2Bitmap>((int)numExSyms);
        bool exFlag = false;
        int idx = 0;
        while (idx < allSyms.Count)
        {
            Charge(ref work, limits.MaxWork, 1);
            var run = mq.DecodeInt(iaex);
            if (run == int.MinValue || run < 0 || run > allSyms.Count - idx)
                throw new InvalidDataException("Invalid JBIG2 IAEX export run length.");
            if (exFlag)
            {
                for (var k = 0; k < run; k++)
                {
                    if (exported.Count >= (int)numExSyms)
                        throw new InvalidDataException("JBIG2 exported symbol count exceeds SDNUMEXSYMS.");
                    exported.Add(allSyms[idx + k]);
                }
            }
            idx += run;
            exFlag = !exFlag;
        }
        if (exported.Count != (int)numExSyms)
            throw new InvalidDataException($"JBIG2 exported {exported.Count} symbols, expected {numExSyms}.");
        return exported;
    }

    internal static Jbig2Bitmap DecodeTextRegion(
        ReadOnlySpan<byte> data,
        int width,
        int height,
        IReadOnlyList<Jbig2Bitmap> symbols,
        Jbig2DecodeLimits limits,
        ref long work)
    {
        if (data.Length < 4) throw new InvalidDataException("Truncated JBIG2 text region header.");
        var flags = (ushort)((data[0] << 8) | data[1]);
        var sbHuff = (flags & 1) != 0;
        var sbRefine = (flags & 2) != 0;
        var logSbStrips = (flags >> 2) & 3;
        var sbStrips = 1 << logSbStrips;
        var refCorner = (flags >> 4) & 3; // 0=BL, 1=TL, 2=BR, 3=TR
        var transposed = (flags & (1 << 6)) != 0;
        var combOp = (Jbig2CombOp)((flags >> 7) & 3);
        var defPixel = (byte)((flags >> 9) & 1);
        var dsOffset = (flags >> 10) & 0x1F;
        if (dsOffset >= 16) dsOffset -= 32; // signed 5-bit
        var sbrTemplate = (flags >> 15) & 1;

        if (sbHuff) throw new NotSupportedException("JBIG2 Huffman text region is not supported in this profile; use arithmetic coding.");
        var pos = 2;
        var ratX = new sbyte[2];
        var ratY = new sbyte[2];
        if (sbRefine && sbrTemplate == 0)
        {
            if (pos + 4 > data.Length) throw new InvalidDataException("Truncated JBIG2 text region refinement AT bytes.");
            ratX[0] = unchecked((sbyte)data[pos++]); ratY[0] = unchecked((sbyte)data[pos++]);
            ratX[1] = unchecked((sbyte)data[pos++]); ratY[1] = unchecked((sbyte)data[pos++]);
        }
        if (pos + 4 > data.Length) throw new InvalidDataException("Truncated JBIG2 text region instance count.");
        var numInstances = ReadU32(data, pos); pos += 4;
        if (numInstances > (uint)limits.MaxSymbols * 16)
            throw new InvalidDataException($"JBIG2 text region instance count {numInstances} exceeds budget.");

        var bmp = new Jbig2Bitmap(width, height, defPixel);
        if (numInstances == 0) return bmp;
        if (symbols.Count == 0) throw new InvalidDataException("JBIG2 text region references empty symbol table.");

        var mq = new MqDecoder(data[pos..]);
        var idCodeLen = SymbolIdCodeLen(symbols.Count);
        var iadt = new byte[512];
        var iafs = new byte[512];
        var iads = new byte[512];
        var iait = new byte[512];
        var iaid = new byte[1 << idCodeLen];
        var iari = new byte[512];
        var iardw = new byte[512];
        var iardh = new byte[512];
        var iardx = new byte[512];
        var iardy = new byte[512];
        var grCtx = sbRefine ? new byte[1 << (sbrTemplate == 0 ? 13 : 10)] : [];

        var stripT = mq.DecodeInt(iadt);
        if (stripT == int.MinValue) throw new InvalidDataException("Unexpected OOB in initial JBIG2 IADT.");
        stripT = -stripT * sbStrips;
        int firstS = 0;
        uint instances = 0;

        while (instances < numInstances)
        {
            Charge(ref work, limits.MaxWork, 1);
            var dt = mq.DecodeInt(iadt);
            if (dt == int.MinValue) throw new InvalidDataException("Unexpected OOB in JBIG2 IADT.");
            stripT += dt * sbStrips;

            bool firstInStrip = true;
            int curS = 0;
            while (true)
            {
                if (firstInStrip)
                {
                    var fs = mq.DecodeInt(iafs);
                    if (fs == int.MinValue) break;
                    firstS += fs;
                    curS = firstS;
                    firstInStrip = false;
                }
                else
                {
                    var ds = mq.DecodeInt(iads);
                    if (ds == int.MinValue) break;
                    curS += ds + dsOffset;
                }

                int curT = sbStrips == 1 ? 0 : mq.DecodeInt(iait);
                if (curT == int.MinValue) throw new InvalidDataException("Unexpected OOB in JBIG2 IAIT.");
                int tCoord = stripT + curT;

                var symId = mq.DecodeIaid(iaid, idCodeLen);
                if ((uint)symId >= (uint)symbols.Count)
                    throw new InvalidDataException($"JBIG2 text region symbol ID {symId} out of range ({symbols.Count}).");
                var sym = symbols[symId];

                if (sbRefine)
                {
                    var ri = mq.DecodeInt(iari);
                    if (ri == 1)
                    {
                        var rdw = mq.DecodeInt(iardw);
                        var rdh = mq.DecodeInt(iardh);
                        var rdx = mq.DecodeInt(iardx);
                        var rdy = mq.DecodeInt(iardy);
                        var rw = sym.Width + rdw;
                        var rh = sym.Height + rdh;
                        if (rw <= 0 || rh <= 0 || rw > limits.MaxWidth || rh > limits.MaxHeight)
                            throw new InvalidDataException($"Invalid refined glyph size {rw}x{rh}.");
                        sym = DecodeRefinementArithmetic(mq, rw, rh, sym, (rdw >> 1) + rdx, (rdh >> 1) + rdy, sbrTemplate, tpgron: false, ratX, ratY, grCtx, ref work, limits.MaxWork);
                    }
                }

                int wi = transposed ? sym.Height : sym.Width;
                int hi = transposed ? sym.Width : sym.Height;
                if (!transposed && refCorner is 2 or 3) curS += wi - 1;
                if (transposed && refCorner is 0 or 2) curS += wi - 1;

                int x, y;
                if (!transposed)
                {
                    x = refCorner is 0 or 1 ? curS : curS - (wi - 1);
                    y = refCorner is 1 or 3 ? tCoord : tCoord - (hi - 1);
                }
                else
                {
                    y = refCorner is 1 or 3 ? curS : curS - (wi - 1);
                    x = refCorner is 0 or 1 ? tCoord : tCoord - (hi - 1);
                }
                bmp.Combine(sym, x, y, combOp);
                if (!transposed && refCorner is 0 or 1) curS += wi - 1;
                if (transposed && refCorner is 1 or 3) curS += wi - 1;

                instances++;
                if (instances >= numInstances) break;
            }
        }
        return bmp;
    }

    internal static List<Jbig2Bitmap> DecodePatternDictionary(
        ReadOnlySpan<byte> data,
        Jbig2DecodeLimits limits,
        ref long work)
    {
        if (data.Length < 7) throw new InvalidDataException("Truncated JBIG2 pattern dictionary header.");
        var flags = data[0];
        var hdmmr = (flags & 1) != 0;
        var hdTemplate = (flags >> 1) & 3;
        var hdpw = data[1];
        var hdph = data[2];
        var grayMax = ReadU32(data, 3);
        if (hdpw == 0 || hdph == 0) throw new InvalidDataException("JBIG2 pattern dimensions must be non-zero.");
        var numPatterns = (long)grayMax + 1;
        if (numPatterns > limits.MaxSymbols) throw new InvalidDataException($"JBIG2 pattern count {numPatterns} exceeds limit.");
        var totalW = checked((int)(numPatterns * hdpw));
        if (totalW > limits.MaxWidth || hdph > limits.MaxHeight || (long)totalW * hdph > limits.MaxPixels)
            throw new InvalidDataException("JBIG2 pattern dictionary collective bitmap exceeds limits.");

        Jbig2Bitmap collective;
        if (hdmmr)
        {
            collective = DecodeGenericMmr(data[7..], totalW, hdph, ref work, limits.MaxWork);
        }
        else
        {
            var atX = new sbyte[4];
            var atY = new sbyte[4];
            if (hdTemplate == 0) { atX[0] = (sbyte)-(int)hdpw; atY[0] = 0; atX[1] = -3; atY[1] = -1; atX[2] = 2; atY[2] = -2; atX[3] = -2; atY[3] = -2; }
            else { atX[0] = (sbyte)-(int)hdpw; atY[0] = 0; }
            var mq = new MqDecoder(data[7..]);
            var gbCtx = new byte[1 << ContextBitsForTemplate(hdTemplate)];
            collective = DecodeGenericArithmetic(mq, totalW, hdph, hdTemplate, tpgdon: false, atX, atY, gbCtx, ref work, limits.MaxWork);
        }

        var patterns = new List<Jbig2Bitmap>((int)numPatterns);
        for (var i = 0; i < (int)numPatterns; i++)
            patterns.Add(collective.Slice(i * hdpw, 0, hdpw, hdph));
        return patterns;
    }

    internal static Jbig2Bitmap DecodeHalftoneRegion(
        ReadOnlySpan<byte> data,
        int width,
        int height,
        IReadOnlyList<Jbig2Bitmap> patterns,
        Jbig2DecodeLimits limits,
        ref long work)
    {
        if (data.Length < 21) throw new InvalidDataException("Truncated JBIG2 halftone region header.");
        if (patterns.Count == 0) throw new InvalidDataException("JBIG2 halftone region references empty pattern dictionary.");
        var flags = data[0];
        var hmmr = (flags & 1) != 0;
        var hTemplate = (flags >> 1) & 3;
        var hCombOp = (Jbig2CombOp)((flags >> 4) & 7);
        var hDefPixel = (byte)((flags >> 7) & 1);
        var hgw = (int)ReadU32(data, 1);
        var hgh = (int)ReadU32(data, 5);
        var hgx = unchecked((int)ReadU32(data, 9));
        var hgy = unchecked((int)ReadU32(data, 13));
        var hrx = (short)((data[17] << 8) | data[18]);
        var hry = (short)((data[19] << 8) | data[20]);
        if (hgw <= 0 || hgh <= 0 || hgw > limits.MaxWidth || hgh > limits.MaxHeight || (long)hgw * hgh > limits.MaxPixels)
            throw new InvalidDataException($"JBIG2 halftone grid {hgw}x{hgh} exceeds limits.");

        var hgbpp = 1;
        while ((1 << hgbpp) < patterns.Count) hgbpp++;
        if (hgbpp > 16) throw new InvalidDataException($"JBIG2 halftone bit depth {hgbpp} out of bounds.");

        var payload = data[21..];
        var grayValues = new int[hgw * hgh];
        var planes = new Jbig2Bitmap[hgbpp];
        if (hmmr)
        {
            // Stacked MMR bit planes encoded sequentially inside payload? In our spec-compliant layout we decode single-plane
            // or concatenated planes; standard T.88 §6.6.5 specifies a single generic region height = hgh * hgbpp or sequential.
            // We support standard single-MMR stack of height hgh * hgbpp (T.88 C.5).
            var stack = DecodeGenericMmr(payload, hgw, checked(hgh * hgbpp), ref work, limits.MaxWork);
            for (var p = 0; p < hgbpp; p++) planes[p] = stack.Slice(0, p * hgh, hgw, hgh);
        }
        else
        {
            var atX = new sbyte[4];
            var atY = new sbyte[4];
            if (hTemplate == 0) { atX[0] = 3; atY[0] = -1; atX[1] = -3; atY[1] = -1; atX[2] = 2; atY[2] = -2; atX[3] = -2; atY[3] = -2; }
            else { atX[0] = 2; atY[0] = -1; }
            var mq = new MqDecoder(payload);
            var gbCtx = new byte[1 << ContextBitsForTemplate(hTemplate)];
            // Decode MSB plane first, then Gray-decode downwards (ITU-T T.88 Annex C.5).
            for (var j = hgbpp - 1; j >= 0; j--)
                planes[j] = DecodeGenericArithmetic(mq, hgw, hgh, hTemplate, tpgdon: false, atX, atY, gbCtx, ref work, limits.MaxWork);
        }

        // Convert Gray-coded bit planes to binary pattern indices (MSB plane first).
        for (var i = 0; i < grayValues.Length; i++)
        {
            int cur = planes[hgbpp - 1].Pixels[i];
            int val = cur << (hgbpp - 1);
            for (var j = hgbpp - 2; j >= 0; j--)
            {
                cur ^= planes[j].Pixels[i];
                val |= cur << j;
            }
            grayValues[i] = Math.Min(val, patterns.Count - 1);
        }

        var bmp = new Jbig2Bitmap(width, height, hDefPixel);
        var hpw = patterns[0].Width;
        var hpH = patterns[0].Height;
        for (var mg = 0; mg < hgh; mg++)
        for (var ng = 0; ng < hgw; ng++)
        {
            var x = (hgx + mg * hry + ng * hrx) >> 8;
            var y = (hgy + mg * hrx - ng * hry) >> 8;
            if (x + hpw <= 0 || x >= width || y + hpH <= 0 || y >= height) continue;
            bmp.Combine(patterns[grayValues[mg * hgw + ng]], x, y, hCombOp);
        }
        return bmp;
    }

    internal static int SymbolIdCodeLen(int count)
    {
        var len = 0;
        var v = Math.Max(1, count - 1);
        while (v > 0) { len++; v >>= 1; }
        return Math.Max(1, len);
    }

    internal static uint ReadU32(ReadOnlySpan<byte> data, int offset)
        => ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) | ((uint)data[offset + 2] << 8) | data[offset + 3];
}
