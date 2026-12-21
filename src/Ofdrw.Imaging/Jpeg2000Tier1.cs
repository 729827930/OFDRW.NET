namespace Ofdrw.Imaging;

/// <summary>
/// ISO/IEC 15444-1 Annex D Tier-1 EBCOT bit-plane coder (19 contexts, stripe-oriented 4-row scan,
/// Significance Propagation / Magnitude Refinement / Cleanup passes, RLC, sign coding) and
/// Annex B.10.2 TagTree helper for Tier-2 packet headers.
/// </summary>
internal static class Jpeg2000Tier1
{
    private const int CtxZc0 = 0;   // 0..8
    private const int CtxSc0 = 9;   // 9..13
    private const int CtxMr0 = 14;  // 14..16
    private const int CtxRlc = 17;
    private const int CtxUni = 18;

    private static byte[] InitContexts()
    {
        var cx = new byte[19];
        cx[CtxUni] = MqTables.Pack(46, 0);
        cx[CtxRlc] = MqTables.Pack(3, 0);
        cx[CtxZc0] = MqTables.Pack(4, 0);
        return cx;
    }

    private static int ZcContext(int h, int v, int d, int subband)
    {
        // ISO/IEC 15444-1 Table D.1
        if (subband == 2) // HL: swap h and v
        {
            var t = h; h = v; v = t;
        }
        if (subband == 3) // HH
        {
            var hv = h + v;
            if (d == 0)
            {
                if (hv == 0) return 0;
                if (hv == 1) return 1;
                return 2;
            }
            if (d == 1)
            {
                if (hv == 0) return 3;
                if (hv == 1) return 4;
                return 5;
            }
            if (d == 2)
            {
                if (hv == 0) return 6;
                return 7;
            }
            return 8;
        }
        // LL / LH
        if (h == 2) return 8;
        if (h == 1)
        {
            if (v >= 1) return 7;
            if (d >= 1) return 6;
            return 5;
        }
        if (v == 2) return 4;
        if (v == 1) return 3;
        if (d >= 2) return 2;
        if (d == 1) return 1;
        return 0;
    }

    private static (int Ctx, int XorBit) SignContext(int hSign, int vSign)
    {
        // ISO/IEC 15444-1 Table D.2 & D.3 (hSign/vSign clamped to -1, 0, +1)
        var hc = Math.Clamp(hSign, -1, 1);
        var vc = Math.Clamp(vSign, -1, 1);
        if (hc == 0 && vc == 0) return (CtxSc0 + 0, 0);
        if (hc == 0) return (CtxSc0 + 1, vc < 0 ? 1 : 0);
        if (vc == 0) return (CtxSc0 + 2, hc < 0 ? 1 : 0);
        if (hc == vc) return (CtxSc0 + 4, hc < 0 ? 1 : 0);
        return (CtxSc0 + 3, hc < 0 ? 1 : 0);
    }

    private static void NeighborStats(
        bool[] sig, int[] sign, int w, int h, int x, int y,
        out int hCnt, out int vCnt, out int dCnt, out int hSign, out int vSign)
    {
        hCnt = vCnt = dCnt = hSign = vSign = 0;
        if (x > 0 && sig[y * w + x - 1]) { hCnt++; hSign += sign[y * w + x - 1] == 0 ? 1 : -1; }
        if (x + 1 < w && sig[y * w + x + 1]) { hCnt++; hSign += sign[y * w + x + 1] == 0 ? 1 : -1; }
        if (y > 0 && sig[(y - 1) * w + x]) { vCnt++; vSign += sign[(y - 1) * w + x] == 0 ? 1 : -1; }
        if (y + 1 < h && sig[(y + 1) * w + x]) { vCnt++; vSign += sign[(y + 1) * w + x] == 0 ? 1 : -1; }
        if (x > 0 && y > 0 && sig[(y - 1) * w + x - 1]) dCnt++;
        if (x + 1 < w && y > 0 && sig[(y - 1) * w + x + 1]) dCnt++;
        if (x > 0 && y + 1 < h && sig[(y + 1) * w + x - 1]) dCnt++;
        if (x + 1 < w && y + 1 < h && sig[(y + 1) * w + x + 1]) dCnt++;
    }

    internal static (byte[] Encoded, int ZeroBitPlanes, int CodingPasses) EncodeBlock(int[] coeffs, int w, int h, int subband)
    {
        var maxMag = 0;
        for (var i = 0; i < w * h; i++)
        {
            var m = Math.Abs(coeffs[i]);
            if (m > maxMag) maxMag = m;
        }
        if (maxMag == 0) return ([], 31, 0);

        var maxBits = 0;
        for (var t = maxMag; t > 0; t >>= 1) maxBits++;
        var zeroBitPlanes = Math.Max(0, 31 - maxBits);

        var sig = new bool[w * h];
        var refined = new bool[w * h];
        var visited = new bool[w * h];
        var sign = new int[w * h];
        var cx = InitContexts();
        var mq = new MqEncoder();
        var passes = 0;

        for (var bp = maxBits - 1; bp >= 0; bp--)
        {
            var mask = 1 << bp;
            Array.Clear(visited);

            // Pass 1: Significance Propagation (skipped on first bit-plane)
            if (bp < maxBits - 1)
            {
                passes++;
                for (var sy = 0; sy < h; sy += 4)
                {
                    var yEnd = Math.Min(sy + 4, h);
                    for (var x = 0; x < w; x++)
                    for (var y = sy; y < yEnd; y++)
                    {
                        var idx = y * w + x;
                        if (sig[idx]) continue;
                        NeighborStats(sig, sign, w, h, x, y, out var hc, out var vc, out var dc, out var hs, out var vs);
                        if (hc + vc + dc == 0) continue;
                        visited[idx] = true;
                        var bit = (Math.Abs(coeffs[idx]) & mask) != 0 ? 1 : 0;
                        mq.EncodeBit(ref cx[CtxZc0 + ZcContext(hc, vc, dc, subband)], bit);
                        if (bit == 1)
                        {
                            var sBit = coeffs[idx] < 0 ? 1 : 0;
                            var (sCtx, xorB) = SignContext(hs, vs);
                            mq.EncodeBit(ref cx[sCtx], sBit ^ xorB);
                            sig[idx] = true;
                            sign[idx] = sBit;
                        }
                    }
                }
            }

            // Pass 2: Magnitude Refinement (skipped on first bit-plane)
            if (bp < maxBits - 1)
            {
                passes++;
                for (var sy = 0; sy < h; sy += 4)
                {
                    var yEnd = Math.Min(sy + 4, h);
                    for (var x = 0; x < w; x++)
                    for (var y = sy; y < yEnd; y++)
                    {
                        var idx = y * w + x;
                        if (!sig[idx] || visited[idx]) continue;
                        NeighborStats(sig, sign, w, h, x, y, out var hc, out var vc, out var dc, out _, out _);
                        var mCtx = refined[idx] ? CtxMr0 + 2 : (hc + vc + dc > 0 ? CtxMr0 + 1 : CtxMr0);
                        var bit = (Math.Abs(coeffs[idx]) & mask) != 0 ? 1 : 0;
                        mq.EncodeBit(ref cx[mCtx], bit);
                        refined[idx] = true;
                    }
                }
            }

            // Pass 3: Cleanup
            passes++;
            for (var sy = 0; sy < h; sy += 4)
            {
                var yEnd = Math.Min(sy + 4, h);
                for (var x = 0; x < w; x++)
                {
                    var fullStripe = yEnd - sy == 4;
                    var canRlc = fullStripe;
                    if (canRlc)
                    {
                        for (var r = 0; r < 4; r++)
                        {
                            var idx = (sy + r) * w + x;
                            if (sig[idx] || visited[idx]) { canRlc = false; break; }
                            NeighborStats(sig, sign, w, h, x, sy + r, out var hc, out var vc, out var dc, out _, out _);
                            if (hc + vc + dc != 0) { canRlc = false; break; }
                        }
                    }
                    var startRow = 0;
                    if (canRlc)
                    {
                        var firstSig = -1;
                        for (var r = 0; r < 4; r++)
                        {
                            if ((Math.Abs(coeffs[(sy + r) * w + x]) & mask) != 0) { firstSig = r; break; }
                        }
                        if (firstSig < 0)
                        {
                            mq.EncodeBit(ref cx[CtxRlc], 0);
                            continue;
                        }
                        mq.EncodeBit(ref cx[CtxRlc], 1);
                        mq.EncodeBit(ref cx[CtxUni], (firstSig >> 1) & 1);
                        mq.EncodeBit(ref cx[CtxUni], firstSig & 1);
                        var idx = (sy + firstSig) * w + x;
                        var sBit = coeffs[idx] < 0 ? 1 : 0;
                        NeighborStats(sig, sign, w, h, x, sy + firstSig, out _, out _, out _, out var hs, out var vs);
                        var (sCtx, xorB) = SignContext(hs, vs);
                        mq.EncodeBit(ref cx[sCtx], sBit ^ xorB);
                        sig[idx] = true;
                        sign[idx] = sBit;
                        startRow = firstSig + 1;
                    }
                    for (var y = sy + startRow; y < yEnd; y++)
                    {
                        var idx = y * w + x;
                        if (sig[idx] || visited[idx]) continue;
                        NeighborStats(sig, sign, w, h, x, y, out var hc, out var vc, out var dc, out var hs, out var vs);
                        var bit = (Math.Abs(coeffs[idx]) & mask) != 0 ? 1 : 0;
                        mq.EncodeBit(ref cx[CtxZc0 + ZcContext(hc, vc, dc, subband)], bit);
                        if (bit == 1)
                        {
                            var sBit = coeffs[idx] < 0 ? 1 : 0;
                            var (sCtx, xorB) = SignContext(hs, vs);
                            mq.EncodeBit(ref cx[sCtx], sBit ^ xorB);
                            sig[idx] = true;
                            sign[idx] = sBit;
                        }
                    }
                }
            }
        }
        return (mq.Flush(), zeroBitPlanes, passes);
    }

    internal static int[] DecodeBlock(ReadOnlySpan<byte> encoded, int w, int h, int subband, int zeroBitPlanes, int codingPasses)
    {
        var coeffs = new int[w * h];
        if (codingPasses <= 0 || encoded.Length == 0) return coeffs;

        var maxBits = Math.Clamp(31 - zeroBitPlanes, 0, 30);
        if (maxBits == 0) return coeffs;

        var sig = new bool[w * h];
        var refined = new bool[w * h];
        var visited = new bool[w * h];
        var sign = new int[w * h];
        var mag = new int[w * h];
        var cx = InitContexts();
        var mq = new MqDecoder(encoded);
        var passIndex = 0;

        for (var bp = maxBits - 1; bp >= 0 && passIndex < codingPasses; bp--)
        {
            var mask = 1 << bp;
            Array.Clear(visited);

            // Pass 1: Significance Propagation
            if (bp < maxBits - 1 && passIndex < codingPasses)
            {
                passIndex++;
                for (var sy = 0; sy < h; sy += 4)
                {
                    var yEnd = Math.Min(sy + 4, h);
                    for (var x = 0; x < w; x++)
                    for (var y = sy; y < yEnd; y++)
                    {
                        var idx = y * w + x;
                        if (sig[idx]) continue;
                        NeighborStats(sig, sign, w, h, x, y, out var hc, out var vc, out var dc, out var hs, out var vs);
                        if (hc + vc + dc == 0) continue;
                        visited[idx] = true;
                        if (mq.DecodeBit(ref cx[CtxZc0 + ZcContext(hc, vc, dc, subband)]) == 1)
                        {
                            var (sCtx, xorB) = SignContext(hs, vs);
                            var sBit = mq.DecodeBit(ref cx[sCtx]) ^ xorB;
                            sig[idx] = true;
                            sign[idx] = sBit;
                            mag[idx] |= mask;
                        }
                    }
                }
            }

            // Pass 2: Magnitude Refinement
            if (bp < maxBits - 1 && passIndex < codingPasses)
            {
                passIndex++;
                for (var sy = 0; sy < h; sy += 4)
                {
                    var yEnd = Math.Min(sy + 4, h);
                    for (var x = 0; x < w; x++)
                    for (var y = sy; y < yEnd; y++)
                    {
                        var idx = y * w + x;
                        if (!sig[idx] || visited[idx]) continue;
                        NeighborStats(sig, sign, w, h, x, y, out var hc, out var vc, out var dc, out _, out _);
                        var mCtx = refined[idx] ? CtxMr0 + 2 : (hc + vc + dc > 0 ? CtxMr0 + 1 : CtxMr0);
                        if (mq.DecodeBit(ref cx[mCtx]) == 1) mag[idx] |= mask;
                        refined[idx] = true;
                    }
                }
            }

            // Pass 3: Cleanup
            if (passIndex < codingPasses)
            {
                passIndex++;
                for (var sy = 0; sy < h; sy += 4)
                {
                    var yEnd = Math.Min(sy + 4, h);
                    for (var x = 0; x < w; x++)
                    {
                        var fullStripe = yEnd - sy == 4;
                        var canRlc = fullStripe;
                        if (canRlc)
                        {
                            for (var r = 0; r < 4; r++)
                            {
                                var idx = (sy + r) * w + x;
                                if (sig[idx] || visited[idx]) { canRlc = false; break; }
                                NeighborStats(sig, sign, w, h, x, sy + r, out var hc, out var vc, out var dc, out _, out _);
                                if (hc + vc + dc != 0) { canRlc = false; break; }
                            }
                        }
                        var startRow = 0;
                        if (canRlc)
                        {
                            if (mq.DecodeBit(ref cx[CtxRlc]) == 0) continue;
                            var r1 = mq.DecodeBit(ref cx[CtxUni]);
                            var r0 = mq.DecodeBit(ref cx[CtxUni]);
                            var firstSig = (r1 << 1) | r0;
                            var idx = (sy + firstSig) * w + x;
                            NeighborStats(sig, sign, w, h, x, sy + firstSig, out _, out _, out _, out var hs, out var vs);
                            var (sCtx, xorB) = SignContext(hs, vs);
                            var sBit = mq.DecodeBit(ref cx[sCtx]) ^ xorB;
                            sig[idx] = true;
                            sign[idx] = sBit;
                            mag[idx] |= mask;
                            startRow = firstSig + 1;
                        }
                        for (var y = sy + startRow; y < yEnd; y++)
                        {
                            var idx = y * w + x;
                            if (sig[idx] || visited[idx]) continue;
                            NeighborStats(sig, sign, w, h, x, y, out var hc, out var vc, out var dc, out var hs, out var vs);
                            if (mq.DecodeBit(ref cx[CtxZc0 + ZcContext(hc, vc, dc, subband)]) == 1)
                            {
                                var (sCtx, xorB) = SignContext(hs, vs);
                                var sBit = mq.DecodeBit(ref cx[sCtx]) ^ xorB;
                                sig[idx] = true;
                                sign[idx] = sBit;
                                mag[idx] |= mask;
                            }
                        }
                    }
                }
            }
        }

        for (var i = 0; i < w * h; i++)
            coeffs[i] = sign[i] == 0 ? mag[i] : -mag[i];
        return coeffs;
    }

    // -------------------------------------------------------------------------
    // ISO/IEC 15444-1 Annex B.10.2 TagTree helper (for Tier-2 packet headers)
    // -------------------------------------------------------------------------

    internal sealed class TagTree
    {
        private readonly int[][] values;
        private readonly int[][] states;
        private readonly int[] widths;
        private readonly int[] heights;

        internal TagTree(int w, int h)
        {
            var lw = new List<int> { w };
            var lh = new List<int> { h };
            while (lw[^1] > 1 || lh[^1] > 1)
            {
                lw.Add((lw[^1] + 1) / 2);
                lh.Add((lh[^1] + 1) / 2);
            }
            widths = lw.ToArray();
            heights = lh.ToArray();
            values = new int[widths.Length][];
            states = new int[widths.Length][];
            for (var i = 0; i < widths.Length; i++)
            {
                values[i] = new int[widths[i] * heights[i]];
                states[i] = new int[widths[i] * heights[i]];
                Array.Fill(values[i], int.MaxValue);
            }
        }

        internal void SetValue(int x, int y, int value)
        {
            values[0][y * widths[0] + x] = value;
            for (var lv = 1; lv < values.Length; lv++)
            {
                x /= 2; y /= 2;
                var idx = y * widths[lv] + x;
                values[lv][idx] = Math.Min(values[lv][idx], value);
            }
        }

        internal void Encode(int x, int y, int threshold, Action<int> writeBit)
        {
            var top = values.Length - 1;
            var stack = new (int X, int Y)[top + 1];
            for (var lv = 0; lv <= top; lv++) { stack[lv] = (x, y); x /= 2; y /= 2; }
            var low = 0;
            for (var lv = top; lv >= 0; lv--)
            {
                var (lx, ly) = stack[lv];
                var idx = ly * widths[lv] + lx;
                if (states[lv][idx] < low) states[lv][idx] = low;
                while (states[lv][idx] < threshold)
                {
                    if (states[lv][idx] >= values[lv][idx]) { writeBit(1); break; }
                    writeBit(0);
                    states[lv][idx]++;
                }
                low = states[lv][idx];
            }
        }

        internal int Decode(int x, int y, int threshold, Func<int> readBit)
        {
            var top = values.Length - 1;
            var stack = new (int X, int Y)[top + 1];
            for (var lv = 0; lv <= top; lv++) { stack[lv] = (x, y); x /= 2; y /= 2; }
            var low = 0;
            for (var lv = top; lv >= 0; lv--)
            {
                var (lx, ly) = stack[lv];
                var idx = ly * widths[lv] + lx;
                if (states[lv][idx] < low) states[lv][idx] = low;
                while (states[lv][idx] < threshold && states[lv][idx] < values[lv][idx])
                {
                    if (readBit() == 1) { values[lv][idx] = states[lv][idx]; break; }
                    states[lv][idx]++;
                }
                low = states[lv][idx];
            }
            return values[0][stack[0].Y * widths[0] + stack[0].X];
        }
    }
}
