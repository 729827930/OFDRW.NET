namespace Ofdrw.Imaging;

/// <summary>
/// ISO/IEC 15444-1 Annex F &amp; G wavelet transforms and multi-component color transforms:
/// reversible Le Gall 5/3 integer lifting, irreversible CDF 9/7 float lifting, RCT, and ICT.
/// </summary>
internal static class Jpeg2000Wavelet
{
    private const double Alpha = -1.586134342059924;
    private const double Beta = -0.052980118572961;
    private const double Gamma = 0.882911075530934;
    private const double Delta = 0.443506852043971;
    private const double K = 1.230174104914001;
    private const double InvK = 1.0 / K;

    // -------------------------------------------------------------------------
    // Reversible 5/3 integer lifting DWT (ISO/IEC 15444-1 F.3.8.2 / F.4.8.2)
    // -------------------------------------------------------------------------

    internal static void Forward53_1D(int[] line, int n)
    {
        if (n <= 1) return;
        var half = (n + 1) / 2;
        var tmp = new int[n];
        // Split into even (low) and odd (high)
        var s = new int[half];
        var d = new int[n - half];
        for (var i = 0; i < half; i++) s[i] = line[2 * i];
        for (var i = 0; i < d.Length; i++) d[i] = line[2 * i + 1];

        for (var i = 0; i < d.Length; i++)
        {
            var left = s[i];
            var right = i + 1 < half ? s[i + 1] : s[i];
            d[i] -= (left + right) >> 1;
        }
        for (var i = 0; i < half; i++)
        {
            var dl = i - 1 >= 0 ? d[i - 1] : (d.Length > 0 ? d[0] : 0);
            var dr = i < d.Length ? d[i] : (d.Length > 0 ? d[^1] : 0);
            s[i] += (dl + dr + 2) >> 2;
        }

        Array.Copy(s, 0, tmp, 0, half);
        Array.Copy(d, 0, tmp, half, d.Length);
        Array.Copy(tmp, 0, line, 0, n);
    }

    internal static void Inverse53_1D(int[] line, int n)
    {
        if (n <= 1) return;
        var half = (n + 1) / 2;
        var s = new int[half];
        var d = new int[n - half];
        Array.Copy(line, 0, s, 0, half);
        Array.Copy(line, half, d, 0, d.Length);

        for (var i = 0; i < half; i++)
        {
            var dl = i - 1 >= 0 ? d[i - 1] : (d.Length > 0 ? d[0] : 0);
            var dr = i < d.Length ? d[i] : (d.Length > 0 ? d[^1] : 0);
            s[i] -= (dl + dr + 2) >> 2;
        }
        for (var i = 0; i < d.Length; i++)
        {
            var left = s[i];
            var right = i + 1 < half ? s[i + 1] : s[i];
            d[i] += (left + right) >> 1;
        }

        for (var i = 0; i < half; i++) line[2 * i] = s[i];
        for (var i = 0; i < d.Length; i++) line[2 * i + 1] = d[i];
    }

    internal static void Forward53_2D(int[] data, int w, int h, int levels)
    {
        var curW = w;
        var curH = h;
        var rowBuf = new int[w];
        var colBuf = new int[h];
        for (var lv = 0; lv < levels; lv++)
        {
            if (curW <= 1 && curH <= 1) break;
            for (var y = 0; y < curH; y++)
            {
                Array.Copy(data, y * w, rowBuf, 0, curW);
                Forward53_1D(rowBuf, curW);
                Array.Copy(rowBuf, 0, data, y * w, curW);
            }
            for (var x = 0; x < curW; x++)
            {
                for (var y = 0; y < curH; y++) colBuf[y] = data[y * w + x];
                Forward53_1D(colBuf, curH);
                for (var y = 0; y < curH; y++) data[y * w + x] = colBuf[y];
            }
            curW = (curW + 1) / 2;
            curH = (curH + 1) / 2;
        }
    }

    internal static void Inverse53_2D(int[] data, int w, int h, int levels)
    {
        if (levels <= 0) return;
        var ws = new int[levels + 1];
        var hs = new int[levels + 1];
        ws[0] = w; hs[0] = h;
        for (var i = 1; i <= levels; i++) { ws[i] = (ws[i - 1] + 1) / 2; hs[i] = (hs[i - 1] + 1) / 2; }
        var rowBuf = new int[w];
        var colBuf = new int[h];
        for (var lv = levels - 1; lv >= 0; lv--)
        {
            var curW = ws[lv];
            var curH = hs[lv];
            if (curW <= 1 && curH <= 1) continue;
            for (var x = 0; x < curW; x++)
            {
                for (var y = 0; y < curH; y++) colBuf[y] = data[y * w + x];
                Inverse53_1D(colBuf, curH);
                for (var y = 0; y < curH; y++) data[y * w + x] = colBuf[y];
            }
            for (var y = 0; y < curH; y++)
            {
                Array.Copy(data, y * w, rowBuf, 0, curW);
                Inverse53_1D(rowBuf, curW);
                Array.Copy(rowBuf, 0, data, y * w, curW);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Irreversible 9/7 float lifting DWT (ISO/IEC 15444-1 F.3.8.1 / F.4.8.1)
    // -------------------------------------------------------------------------

    internal static void Forward97_1D(double[] line, int n)
    {
        if (n <= 1) return;
        var half = (n + 1) / 2;
        var s = new double[half];
        var d = new double[n - half];
        for (var i = 0; i < half; i++) s[i] = line[2 * i];
        for (var i = 0; i < d.Length; i++) d[i] = line[2 * i + 1];

        for (var i = 0; i < d.Length; i++)
            d[i] += Alpha * (s[i] + (i + 1 < half ? s[i + 1] : s[i]));
        for (var i = 0; i < half; i++)
            s[i] += Beta * ((i > 0 ? d[i - 1] : d[0]) + (i < d.Length ? d[i] : d[^1]));
        for (var i = 0; i < d.Length; i++)
            d[i] += Gamma * (s[i] + (i + 1 < half ? s[i + 1] : s[i]));
        for (var i = 0; i < half; i++)
            s[i] += Delta * ((i > 0 ? d[i - 1] : d[0]) + (i < d.Length ? d[i] : d[^1]));

        for (var i = 0; i < half; i++) line[i] = s[i] * InvK;
        for (var i = 0; i < d.Length; i++) line[half + i] = d[i] * K;
    }

    internal static void Inverse97_1D(double[] line, int n)
    {
        if (n <= 1) return;
        var half = (n + 1) / 2;
        var s = new double[half];
        var d = new double[n - half];
        for (var i = 0; i < half; i++) s[i] = line[i] * K;
        for (var i = 0; i < d.Length; i++) d[i] = line[half + i] * InvK;

        for (var i = 0; i < half; i++)
            s[i] -= Delta * ((i > 0 ? d[i - 1] : d[0]) + (i < d.Length ? d[i] : d[^1]));
        for (var i = 0; i < d.Length; i++)
            d[i] -= Gamma * (s[i] + (i + 1 < half ? s[i + 1] : s[i]));
        for (var i = 0; i < half; i++)
            s[i] -= Beta * ((i > 0 ? d[i - 1] : d[0]) + (i < d.Length ? d[i] : d[^1]));
        for (var i = 0; i < d.Length; i++)
            d[i] -= Alpha * (s[i] + (i + 1 < half ? s[i + 1] : s[i]));

        for (var i = 0; i < half; i++) line[2 * i] = s[i];
        for (var i = 0; i < d.Length; i++) line[2 * i + 1] = d[i];
    }

    internal static void Forward97_2D(double[] data, int w, int h, int levels)
    {
        var curW = w;
        var curH = h;
        var rowBuf = new double[w];
        var colBuf = new double[h];
        for (var lv = 0; lv < levels; lv++)
        {
            if (curW <= 1 && curH <= 1) break;
            for (var y = 0; y < curH; y++)
            {
                Array.Copy(data, y * w, rowBuf, 0, curW);
                Forward97_1D(rowBuf, curW);
                Array.Copy(rowBuf, 0, data, y * w, curW);
            }
            for (var x = 0; x < curW; x++)
            {
                for (var y = 0; y < curH; y++) colBuf[y] = data[y * w + x];
                Forward97_1D(colBuf, curH);
                for (var y = 0; y < curH; y++) data[y * w + x] = colBuf[y];
            }
            curW = (curW + 1) / 2;
            curH = (curH + 1) / 2;
        }
    }

    internal static void Inverse97_2D(double[] data, int w, int h, int levels)
    {
        if (levels <= 0) return;
        var ws = new int[levels + 1];
        var hs = new int[levels + 1];
        ws[0] = w; hs[0] = h;
        for (var i = 1; i <= levels; i++) { ws[i] = (ws[i - 1] + 1) / 2; hs[i] = (hs[i - 1] + 1) / 2; }
        var rowBuf = new double[w];
        var colBuf = new double[h];
        for (var lv = levels - 1; lv >= 0; lv--)
        {
            var curW = ws[lv];
            var curH = hs[lv];
            if (curW <= 1 && curH <= 1) continue;
            for (var x = 0; x < curW; x++)
            {
                for (var y = 0; y < curH; y++) colBuf[y] = data[y * w + x];
                Inverse97_1D(colBuf, curH);
                for (var y = 0; y < curH; y++) data[y * w + x] = colBuf[y];
            }
            for (var y = 0; y < curH; y++)
            {
                Array.Copy(data, y * w, rowBuf, 0, curW);
                Inverse97_1D(rowBuf, curW);
                Array.Copy(rowBuf, 0, data, y * w, curW);
            }
        }
    }

    // -------------------------------------------------------------------------
    // RCT / ICT color transforms (ISO/IEC 15444-1 Annex G.2 / G.3)
    // -------------------------------------------------------------------------

    internal static void ForwardRct(int[] r, int[] g, int[] b)
    {
        for (var i = 0; i < r.Length; i++)
        {
            var rv = r[i]; var gv = g[i]; var bv = b[i];
            var y0 = (rv + 2 * gv + bv) >> 2;
            var y1 = bv - gv;
            var y2 = rv - gv;
            r[i] = y0; g[i] = y1; b[i] = y2;
        }
    }

    internal static void InverseRct(int[] y0, int[] y1, int[] y2)
    {
        for (var i = 0; i < y0.Length; i++)
        {
            var g = y0[i] - ((y1[i] + y2[i]) >> 2);
            var r = y2[i] + g;
            var b = y1[i] + g;
            y0[i] = r; y1[i] = g; y2[i] = b;
        }
    }

    internal static void ForwardIct(double[] r, double[] g, double[] b)
    {
        for (var i = 0; i < r.Length; i++)
        {
            var rv = r[i]; var gv = g[i]; var bv = b[i];
            r[i] = 0.299 * rv + 0.587 * gv + 0.114 * bv;
            g[i] = -0.16875 * rv - 0.33126 * gv + 0.5 * bv;
            b[i] = 0.5 * rv - 0.41869 * gv - 0.08131 * bv;
        }
    }

    internal static void InverseIct(double[] y, double[] cb, double[] cr)
    {
        for (var i = 0; i < y.Length; i++)
        {
            var yv = y[i]; var cbv = cb[i]; var crv = cr[i];
            y[i] = yv + 1.402 * crv;
            cb[i] = yv - 0.34413 * cbv - 0.71414 * crv;
            cr[i] = yv + 1.772 * cbv;
        }
    }
}
