namespace Ofdrw.Imaging;

/// <summary>
/// ISO/IEC 15444-1 Annex C / ITU-T T.88 Annex E 47-state MQ adaptive binary arithmetic coder.
/// Shared by both <see cref="Jpeg2000Decoder"/> (M09) and <see cref="Jbig2Decoder"/> (M10).
/// </summary>
internal static class MqTables
{
    internal readonly record struct State(ushort Qe, byte Nmps, byte Nlps, bool Switch);

    // Exact 47-entry probability estimation state table (ISO/IEC 15444-1 Table C.2 / ITU-T T.88 Table E.1).
    internal static readonly State[] States =
    [
        new(0x5601, 1, 1, true),
        new(0x3401, 2, 6, false),
        new(0x1801, 3, 9, false),
        new(0x0AC1, 4, 12, false),
        new(0x0521, 5, 29, false),
        new(0x0221, 38, 33, false),
        new(0x5601, 7, 6, true),
        new(0x5401, 8, 14, false),
        new(0x4801, 9, 14, false),
        new(0x3801, 10, 14, false),
        new(0x3001, 11, 17, false),
        new(0x2401, 12, 18, false),
        new(0x1C01, 13, 20, false),
        new(0x1601, 29, 21, false),
        new(0x5601, 15, 14, true),
        new(0x5401, 16, 14, false),
        new(0x5101, 17, 15, false),
        new(0x4801, 18, 16, false),
        new(0x3801, 19, 17, false),
        new(0x3401, 20, 18, false),
        new(0x3001, 21, 19, false),
        new(0x2801, 22, 19, false),
        new(0x2401, 23, 20, false),
        new(0x2201, 24, 21, false),
        new(0x1C01, 25, 22, false),
        new(0x1801, 26, 23, false),
        new(0x1601, 27, 24, false),
        new(0x1401, 28, 25, false),
        new(0x1201, 29, 26, false),
        new(0x1101, 30, 27, false),
        new(0x0AC1, 31, 28, false),
        new(0x09C1, 32, 29, false),
        new(0x08A1, 33, 30, false),
        new(0x0521, 34, 31, false),
        new(0x0441, 35, 32, false),
        new(0x02A1, 36, 33, false),
        new(0x0221, 37, 34, false),
        new(0x0141, 38, 35, false),
        new(0x0111, 39, 36, false),
        new(0x0085, 40, 37, false),
        new(0x0049, 41, 38, false),
        new(0x0025, 42, 39, false),
        new(0x0015, 43, 40, false),
        new(0x0009, 44, 41, false),
        new(0x0005, 45, 42, false),
        new(0x0001, 45, 43, false),
        new(0x5601, 46, 46, false)
    ];

    internal static byte Pack(int stateIndex, int mps) => (byte)((stateIndex << 1) | (mps & 1));
    internal static int StateOf(byte cx) => cx >> 1;
    internal static int MpsOf(byte cx) => cx & 1;
}

/// <summary>MQ arithmetic decoder (ISO/IEC 15444-1 C.3 / ITU-T T.88 E.3).</summary>
internal sealed class MqDecoder
{
    private readonly byte[] data;
    private readonly int end;
    private int bp;
    private uint c;
    private uint a;
    private int ct;
    private byte curByte;

    internal MqDecoder(ReadOnlySpan<byte> source)
    {
        data = source.ToArray();
        end = data.Length;
        Init();
    }

    internal MqDecoder(byte[] source, int offset, int length)
    {
        data = source;
        bp = offset - 1;
        end = offset + length;
        InitCore();
    }

    private void Init()
    {
        bp = -1;
        InitCore();
    }

    private void InitCore()
    {
        curByte = bp >= 0 && bp < end ? data[bp] : (byte)0;
        c = (uint)(ReadByteAt(bp + 1) << 16);
        bp++;
        curByte = bp >= 0 && bp < end ? data[bp] : (byte)0;
        ByteIn();
        c <<= 7;
        ct -= 7;
        a = 0x8000;
    }

    private byte ReadByteAt(int index) => index >= 0 && index < end ? data[index] : (byte)0xFF;

    private void ByteIn()
    {
        if (curByte == 0xFF)
        {
            var next = ReadByteAt(bp + 1);
            if (next > 0x8F)
            {
                // Termination marker; keep feeding 0xFF00 conceptually.
                c += 0xFF00;
                ct = 8;
                return;
            }
            bp++;
            curByte = next;
            c += (uint)(curByte << 9);
            ct = 7;
        }
        else
        {
            bp++;
            curByte = bp < end ? data[bp] : (byte)0xFF;
            if (curByte == 0xFF)
            {
                var next = ReadByteAt(bp + 1);
                if (next > 0x8F)
                {
                    c += 0xFF00;
                    ct = 8;
                    return;
                }
            }
            c += (uint)(curByte << 8);
            ct = 8;
        }
    }

    private void RenormD()
    {
        do
        {
            if (ct == 0) ByteIn();
            a <<= 1;
            c <<= 1;
            ct--;
        } while ((a & 0x8000) == 0);
    }

    internal int DecodeBit(ref byte cx)
    {
        var stIdx = MqTables.StateOf(cx);
        var mps = MqTables.MpsOf(cx);
        var st = MqTables.States[stIdx];
        uint qe = st.Qe;

        a -= qe;
        var chigh = c >> 16;
        int d;
        if (chigh < qe)
        {
            // LPS exchange
            if (a < qe)
            {
                a = qe;
                d = mps;
                cx = MqTables.Pack(st.Nmps, mps);
            }
            else
            {
                a = qe;
                d = 1 - mps;
                var nextMps = st.Switch ? 1 - mps : mps;
                cx = MqTables.Pack(st.Nlps, nextMps);
            }
            RenormD();
        }
        else
        {
            c -= qe << 16;
            if ((a & 0x8000) == 0)
            {
                if (a < qe)
                {
                    d = 1 - mps;
                    var nextMps = st.Switch ? 1 - mps : mps;
                    cx = MqTables.Pack(st.Nlps, nextMps);
                }
                else
                {
                    d = mps;
                    cx = MqTables.Pack(st.Nmps, mps);
                }
                RenormD();
            }
            else
            {
                d = mps;
            }
        }
        return d;
    }

    /// <summary>Decodes a single bit using uniform (fixed non-adaptive state 46) context.</summary>
    internal int DecodeUniform()
    {
        byte uniform = MqTables.Pack(46, 0);
        return DecodeBit(ref uniform);
    }

    /// <summary>Decodes a signed integer per ITU-T T.88 Annex A (IAI procedures).</summary>
    internal int DecodeInt(byte[] cx)
    {
        int prev = 1;
        int ReadCtx()
        {
            var bit = DecodeBit(ref cx[prev]);
            prev = prev < 256 ? (prev << 1) | bit : ((prev << 1) | bit) & 511 | 256;
            return bit;
        }

        int s = ReadCtx();
        int v;
        if (ReadCtx() == 0) v = ReadBits(2);
        else if (ReadCtx() == 0) v = ReadBits(4) + 4;
        else if (ReadCtx() == 0) v = ReadBits(6) + 20;
        else if (ReadCtx() == 0) v = ReadBits(8) + 84;
        else if (ReadCtx() == 0) v = ReadBits(12) + 340;
        else v = ReadBits(32) + 4436;

        int ReadBits(int n)
        {
            int acc = 0;
            for (var i = 0; i < n; i++) acc = (acc << 1) | ReadCtx();
            return acc;
        }

        if (s == 1 && v == 0) return int.MinValue; // OOB
        return s == 0 ? v : -v;
    }

    /// <summary>Decodes a fixed-width symbol ID per ITU-T T.88 Annex A.3 (IAID).</summary>
    internal int DecodeIaid(byte[] cx, int codeLen)
    {
        int prev = 1;
        for (var i = 0; i < codeLen; i++)
        {
            var bit = DecodeBit(ref cx[prev]);
            prev = (prev << 1) | bit;
        }
        return prev - (1 << codeLen);
    }
}

/// <summary>MQ arithmetic encoder (ISO/IEC 15444-1 C.2 / ITU-T T.88 E.2).</summary>
internal sealed class MqEncoder
{
    private readonly List<byte> output = new(64);
    private uint a = 0x8000;
    private uint c;
    private int ct = 12;
    private int buffer = -1;

    internal void EncodeBit(ref byte cx, int d)
    {
        var stIdx = MqTables.StateOf(cx);
        var mps = MqTables.MpsOf(cx);
        var st = MqTables.States[stIdx];
        uint qe = st.Qe;

        a -= qe;
        if (d == mps)
        {
            if ((a & 0x8000) == 0)
            {
                if (a < qe) a = qe;
                else c += qe;
                cx = MqTables.Pack(st.Nmps, mps);
                RenormE();
            }
            else
            {
                c += qe;
            }
        }
        else
        {
            if (a < qe) c += qe;
            else a = qe;
            var nextMps = st.Switch ? 1 - mps : mps;
            cx = MqTables.Pack(st.Nlps, nextMps);
            RenormE();
        }
    }

    internal void EncodeUniform(int d)
    {
        byte uniform = MqTables.Pack(46, 0);
        EncodeBit(ref uniform, d & 1);
    }

    /// <summary>Encodes a signed integer per ITU-T T.88 Annex A (IAI procedures). Pass <see cref="int.MinValue"/> for OOB.</summary>
    internal void EncodeInt(byte[] cx, int value)
    {
        int prev = 1;
        void WriteCtx(int bit)
        {
            EncodeBit(ref cx[prev], bit & 1);
            prev = prev < 256 ? (prev << 1) | bit : ((prev << 1) | bit) & 511 | 256;
        }
        void WriteBits(int n, int v)
        {
            for (var i = n - 1; i >= 0; i--) WriteCtx((v >> i) & 1);
        }

        if (value == int.MinValue)
        {
            WriteCtx(1);
            WriteCtx(0);
            WriteBits(2, 0);
            return;
        }

        var s = value < 0 ? 1 : 0;
        var v = value < 0 ? -value : value;
        WriteCtx(s);
        if (v < 4) { WriteCtx(0); WriteBits(2, v); }
        else if (v < 20) { WriteCtx(1); WriteCtx(0); WriteBits(4, v - 4); }
        else if (v < 84) { WriteCtx(1); WriteCtx(1); WriteCtx(0); WriteBits(6, v - 20); }
        else if (v < 340) { WriteCtx(1); WriteCtx(1); WriteCtx(1); WriteCtx(0); WriteBits(8, v - 84); }
        else if (v < 4436) { WriteCtx(1); WriteCtx(1); WriteCtx(1); WriteCtx(1); WriteCtx(0); WriteBits(12, v - 340); }
        else { WriteCtx(1); WriteCtx(1); WriteCtx(1); WriteCtx(1); WriteCtx(1); WriteBits(32, v - 4436); }
    }

    /// <summary>Encodes a fixed-width symbol ID per ITU-T T.88 Annex A.3 (IAID).</summary>
    internal void EncodeIaid(byte[] cx, int codeLen, int symbolId)
    {
        int prev = 1;
        for (var i = codeLen - 1; i >= 0; i--)
        {
            var bit = (symbolId >> i) & 1;
            EncodeBit(ref cx[prev], bit);
            prev = (prev << 1) | bit;
        }
    }

    private void RenormE()
    {
        do
        {
            a <<= 1;
            c <<= 1;
            ct--;
            if (ct == 0) ByteOut();
        } while ((a & 0x8000) == 0);
    }

    private void ByteOut()
    {
        if (buffer == 0xFF)
        {
            output.Add((byte)buffer);
            buffer = (int)(c >> 20);
            c &= 0xFFFFF;
            ct = 7;
        }
        else if (c < 0x8000000)
        {
            if (buffer >= 0) output.Add((byte)buffer);
            buffer = (int)(c >> 19);
            c &= 0x7FFFF;
            ct = 8;
        }
        else
        {
            buffer++;
            if (buffer == 0xFF)
            {
                c &= 0x7FFFFFF;
                output.Add((byte)buffer);
                buffer = (int)(c >> 20);
                c &= 0xFFFFF;
                ct = 7;
            }
            else
            {
                if (buffer >= 0) output.Add((byte)buffer);
                buffer = (int)(c >> 19);
                c &= 0x7FFFF;
                ct = 8;
            }
        }
    }

    internal byte[] Flush()
    {
        var temp = c + a;
        c |= 0xFFFF;
        if (c >= temp) c -= 0x8000;
        c <<= ct;
        ByteOut();
        c <<= ct;
        ByteOut();
        if (buffer >= 0 && buffer != 0xFF) output.Add((byte)buffer);
        // Append standard termination guard bytes so decoder reads cleanly past end.
        output.Add(0xFF);
        output.Add(0xD9);
        return output.ToArray();
    }
}
