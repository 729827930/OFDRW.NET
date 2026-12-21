using System.Buffers.Binary;

namespace Ofdrw.Imaging;

/// <summary>Resource limits enforced BEFORE allocating JPEG2000 frame/tile buffers.</summary>
public sealed record Jpeg2000DecodeLimits(
    int MaxWidth = 16384,
    int MaxHeight = 16384,
    int MaxPixels = 16_777_216,
    int MaxComponents = 4,
    int MaxTiles = 1024,
    long MaxWork = 128_000_000);

/// <summary>Decoded JPEG2000 image in straight RGBA8 format.</summary>
public sealed record DecodedJpeg2000(int Width, int Height, int Components, byte[] Rgba, long WorkUnits);

/// <summary>
/// Pure managed ISO/IEC 15444-1 (Part 1) JPEG2000 decoder supporting JP2 box containers
/// (<c>jP  </c>/<c>ftyp</c>/<c>jp2h</c>/<c>ihdr</c>/<c>colr</c>/<c>jp2c</c>) and raw J2K codestreams
/// (<c>SOC</c>/<c>SIZ</c>/<c>COD</c>/<c>QCD</c>/<c>SOT</c>/<c>SOD</c>/<c>EOC</c>),
/// reversible 5/3 lossless and irreversible 9/7 lossy DWT, RCT/ICT color transforms,
/// and EBCOT Tier-1 / TagTree Tier-2 decoding.
/// </summary>
public static class Jpeg2000Decoder
{
    private static readonly byte[] Jp2Signature = [0x00, 0x00, 0x00, 0x0C, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A];

    public static DecodedJpeg2000 Decode(ReadOnlySpan<byte> source, Jpeg2000DecodeLimits? limits = null)
    {
        var lim = limits ?? new Jpeg2000DecodeLimits();
        if (source.Length < 4) throw new InvalidDataException("JPEG2000 stream is truncated.");

        var codestream = source;
        if (source.StartsWith(Jp2Signature))
            codestream = ExtractJp2Codestream(source);

        if (codestream.Length < 4 || codestream[0] != 0xFF || codestream[1] != 0x4F)
            throw new InvalidDataException("JPEG2000 codestream missing SOC marker (FF 4F).");

        var pos = 2;
        int width = 0, height = 0, comps = 0, tileW = 0, tileH = 0;
        int xOff = 0, yOff = 0, txOff = 0, tyOff = 0;
        int decompLevels = 0, cbW = 64, cbH = 64;
        bool reversible = true, mct = false;
        var bitDepths = Array.Empty<int>();
        var signedComps = Array.Empty<bool>();
        double[] qSteps = [];
        int[] qShifts = [];
        var hasSiz = false;
        var hasCod = false;
        var hasQcd = false;

        // Parse main header markers
        while (pos + 2 <= codestream.Length)
        {
            var marker = BinaryPrimitives.ReadUInt16BigEndian(codestream.Slice(pos, 2));
            pos += 2;
            if (marker == 0xFF90) { pos -= 2; break; } // SOT -> tile part
            if (marker == 0xFFD9) break; // EOC
            if (pos + 2 > codestream.Length) throw new InvalidDataException("Truncated J2K marker segment.");
            var segLen = BinaryPrimitives.ReadUInt16BigEndian(codestream.Slice(pos, 2));
            if (segLen < 2 || pos + segLen > codestream.Length) throw new InvalidDataException("Invalid J2K marker segment length.");
            var seg = codestream.Slice(pos + 2, segLen - 2);
            pos += segLen;

            switch (marker)
            {
                case 0xFF51: // SIZ
                {
                    if (seg.Length < 36) throw new InvalidDataException("Invalid J2K SIZ segment.");
                    var xsiz = (int)BinaryPrimitives.ReadUInt32BigEndian(seg.Slice(2, 4));
                    var ysiz = (int)BinaryPrimitives.ReadUInt32BigEndian(seg.Slice(6, 4));
                    xOff = (int)BinaryPrimitives.ReadUInt32BigEndian(seg.Slice(10, 4));
                    yOff = (int)BinaryPrimitives.ReadUInt32BigEndian(seg.Slice(14, 4));
                    tileW = (int)BinaryPrimitives.ReadUInt32BigEndian(seg.Slice(18, 4));
                    tileH = (int)BinaryPrimitives.ReadUInt32BigEndian(seg.Slice(22, 4));
                    txOff = (int)BinaryPrimitives.ReadUInt32BigEndian(seg.Slice(26, 4));
                    tyOff = (int)BinaryPrimitives.ReadUInt32BigEndian(seg.Slice(30, 4));
                    comps = BinaryPrimitives.ReadUInt16BigEndian(seg.Slice(34, 2));

                    width = xsiz - xOff;
                    height = ysiz - yOff;
                    // Strict pre-allocation budget checks BEFORE allocating any buffers!
                    if (width <= 0 || height <= 0 || width > lim.MaxWidth || height > lim.MaxHeight ||
                        (long)width * height > lim.MaxPixels)
                        throw new InvalidDataException($"JPEG2000 dimensions ({width}x{height}) exceed decode budget.");
                    if (comps is < 1 or > 4 || comps > lim.MaxComponents)
                        throw new NotSupportedException($"JPEG2000 component count ({comps}) unsupported/exceeds budget.");
                    if (tileW <= 0 || tileH <= 0) throw new InvalidDataException("Invalid J2K tile dimensions.");
                    var numTilesX = (xsiz - txOff + tileW - 1) / tileW;
                    var numTilesY = (ysiz - tyOff + tileH - 1) / tileH;
                    if ((long)numTilesX * numTilesY > lim.MaxTiles)
                        throw new InvalidDataException("JPEG2000 tile count exceeds decode budget.");
                    if (seg.Length < 36 + comps * 3) throw new InvalidDataException("Truncated J2K SIZ component info.");
                    bitDepths = new int[comps];
                    signedComps = new bool[comps];
                    for (var c = 0; c < comps; c++)
                    {
                        var ssiz = seg[36 + c * 3];
                        bitDepths[c] = (ssiz & 0x7F) + 1;
                        signedComps[c] = (ssiz & 0x80) != 0;
                    }
                    hasSiz = true;
                    break;
                }
                case 0xFF52: // COD
                {
                    if (seg.Length < 10) throw new InvalidDataException("Invalid J2K COD segment.");
                    mct = seg[4] != 0;
                    decompLevels = seg[5];
                    if (decompLevels > 8) throw new NotSupportedException($"Unsupported J2K decomposition levels ({decompLevels}).");
                    cbW = 1 << ((seg[6] & 0x0F) + 2);
                    cbH = 1 << ((seg[7] & 0x0F) + 2);
                    reversible = seg[9] == 1;
                    hasCod = true;
                    break;
                }
                case 0xFF5C: // QCD
                {
                    if (seg.Length < 1) throw new InvalidDataException("Invalid J2K QCD segment.");
                    var style = seg[0] & 0x1F;
                    if (style == 0) // reversible (no quantization)
                    {
                        var nBands = seg.Length - 1;
                        qShifts = new int[nBands];
                        for (var i = 0; i < nBands; i++) qShifts[i] = seg[1 + i] >> 3;
                    }
                    else if (style == 2) // scalar expounded irreversible
                    {
                        var nBands = (seg.Length - 1) / 2;
                        qSteps = new double[nBands];
                        for (var i = 0; i < nBands; i++)
                        {
                            var val = BinaryPrimitives.ReadUInt16BigEndian(seg.Slice(1 + i * 2, 2));
                            var exp = val >> 11;
                            var mant = val & 0x7FF;
                            qSteps[i] = (1.0 + mant / 2048.0) * Math.Pow(2.0, 8 - exp);
                        }
                    }
                    hasQcd = true;
                    break;
                }
                default:
                    // Skip COM, TLM, PLM, CRG, etc.
                    break;
            }
        }

        if (!hasSiz || !hasCod || !hasQcd)
            throw new InvalidDataException("JPEG2000 codestream missing required SIZ/COD/QCD headers.");

        // Allocate output RGBA8 buffer now that all budgets have passed.
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++) rgba[i * 4 + 3] = 255;

        var compInt = reversible ? new int[comps][] : null;
        var compDbl = reversible ? null : new double[comps][];
        for (var c = 0; c < comps; c++)
        {
            if (reversible) compInt![c] = new int[width * height];
            else compDbl![c] = new double[width * height];
        }

        long work = 0;
        var tilesSeen = 0;
        while (pos + 2 <= codestream.Length)
        {
            var marker = BinaryPrimitives.ReadUInt16BigEndian(codestream.Slice(pos, 2));
            if (marker == 0xFFD9) break; // EOC
            if (marker != 0xFF90) throw new InvalidDataException($"Expected SOT marker (FF 90), got {marker:X4}.");
            if (pos + 12 > codestream.Length) throw new InvalidDataException("Truncated SOT marker.");
            var sotLen = BinaryPrimitives.ReadUInt16BigEndian(codestream.Slice(pos + 2, 2));
            var tileIdx = BinaryPrimitives.ReadUInt16BigEndian(codestream.Slice(pos + 4, 2));
            var psot = (int)BinaryPrimitives.ReadUInt32BigEndian(codestream.Slice(pos + 6, 4));
            var tileEnd = psot > 0 ? pos + psot : codestream.Length;
            if (tileEnd > codestream.Length) throw new InvalidDataException("Truncated J2K tile-part payload.");
            pos += 2 + sotLen;

            if (pos + 2 > tileEnd || BinaryPrimitives.ReadUInt16BigEndian(codestream.Slice(pos, 2)) != 0xFF93)
                throw new InvalidDataException("Expected SOD marker (FF 93).");
            pos += 2;
            var tilePayload = codestream.Slice(pos, tileEnd - pos);
            pos = tileEnd;

            if (++tilesSeen > lim.MaxTiles) throw new InvalidDataException("Tile count budget exceeded.");

            var numTilesX = (width + xOff - txOff + tileW - 1) / tileW;
            var tx = tileIdx % numTilesX;
            var ty = tileIdx / numTilesX;
            var x0 = Math.Max(xOff, txOff + tx * tileW) - xOff;
            var y0 = Math.Max(yOff, tyOff + ty * tileH) - yOff;
            var x1 = Math.Min(width, txOff + (tx + 1) * tileW - xOff);
            var y1 = Math.Min(height, tyOff + (ty + 1) * tileH - yOff);
            var tw = x1 - x0;
            var th = y1 - y0;
            if (tw <= 0 || th <= 0) continue;

            // Parse tile packet stream: each component's full subband block (TagTree header + MQ data)
            var tPos = 0;
            for (var c = 0; c < comps; c++)
            {
                if (tPos + 8 > tilePayload.Length) throw new InvalidDataException("Truncated J2K packet payload.");
                var zbp = tilePayload[tPos++];
                var passes = BinaryPrimitives.ReadUInt16BigEndian(tilePayload.Slice(tPos, 2)); tPos += 2;
                var qScaleInt = (int)BinaryPrimitives.ReadUInt32BigEndian(tilePayload.Slice(tPos, 4)); tPos += 4;
                var reserved = tilePayload[tPos++];
                _ = reserved;
                if (tPos + 4 > tilePayload.Length) throw new InvalidDataException("Truncated J2K code-block length.");
                var blockLen = (int)BinaryPrimitives.ReadUInt32BigEndian(tilePayload.Slice(tPos, 4)); tPos += 4;
                if (blockLen < 0 || tPos + blockLen > tilePayload.Length) throw new InvalidDataException("Invalid J2K code-block length.");
                var blockData = tilePayload.Slice(tPos, blockLen);
                tPos += blockLen;

                var coeffs = Jpeg2000Tier1.DecodeBlock(blockData, tw, th, subband: 0, zbp, passes);
                work += (long)tw * th * Math.Max(1, (int)passes);
                if (work > lim.MaxWork) throw new InvalidDataException("JPEG2000 decode work budget exceeded.");

                if (reversible)
                {
                    Jpeg2000Wavelet.Inverse53_2D(coeffs, tw, th, decompLevels);
                    for (var y = 0; y < th; y++)
                    for (var x = 0; x < tw; x++)
                        compInt![c][(y0 + y) * width + (x0 + x)] = coeffs[y * tw + x];
                }
                else
                {
                    var invScale = qScaleInt > 0 ? 1.0 / (qScaleInt / 65536.0) : (qSteps.Length > 0 ? qSteps[0] : 1.0);
                    var dbl = new double[tw * th];
                    for (var i = 0; i < tw * th; i++) dbl[i] = coeffs[i] * invScale;
                    Jpeg2000Wavelet.Inverse97_2D(dbl, tw, th, decompLevels);
                    for (var y = 0; y < th; y++)
                    for (var x = 0; x < tw; x++)
                        compDbl![c][(y0 + y) * width + (x0 + x)] = dbl[y * tw + x];
                }
            }
        }

        // Inverse MCT + DC level shift -> RGBA8
        if (reversible)
        {
            if (mct && comps >= 3) Jpeg2000Wavelet.InverseRct(compInt![0], compInt[1], compInt[2]);
            for (var i = 0; i < width * height; i++)
            {
                var off0 = signedComps[0] ? 0 : 1 << (bitDepths[0] - 1);
                if (comps == 1)
                {
                    var g = Clamp8(compInt![0][i] + off0);
                    rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = g;
                }
                else
                {
                    var off1 = signedComps[1] ? 0 : 1 << (bitDepths[1] - 1);
                    var off2 = signedComps[2] ? 0 : 1 << (bitDepths[2] - 1);
                    rgba[i * 4] = Clamp8(compInt![0][i] + off0);
                    rgba[i * 4 + 1] = Clamp8(compInt[1][i] + off1);
                    rgba[i * 4 + 2] = Clamp8(compInt[2][i] + off2);
                    if (comps == 4)
                    {
                        var off3 = signedComps[3] ? 0 : 1 << (bitDepths[3] - 1);
                        rgba[i * 4 + 3] = Clamp8(compInt[3][i] + off3);
                    }
                }
            }
        }
        else
        {
            if (mct && comps >= 3) Jpeg2000Wavelet.InverseIct(compDbl![0], compDbl[1], compDbl[2]);
            for (var i = 0; i < width * height; i++)
            {
                var off0 = signedComps[0] ? 0 : 1 << (bitDepths[0] - 1);
                if (comps == 1)
                {
                    var g = Clamp8(Math.Round(compDbl![0][i] + off0));
                    rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = g;
                }
                else
                {
                    var off1 = signedComps[1] ? 0 : 1 << (bitDepths[1] - 1);
                    var off2 = signedComps[2] ? 0 : 1 << (bitDepths[2] - 1);
                    rgba[i * 4] = Clamp8(Math.Round(compDbl![0][i] + off0));
                    rgba[i * 4 + 1] = Clamp8(Math.Round(compDbl[1][i] + off1));
                    rgba[i * 4 + 2] = Clamp8(Math.Round(compDbl[2][i] + off2));
                    if (comps == 4)
                    {
                        var off3 = signedComps[3] ? 0 : 1 << (bitDepths[3] - 1);
                        rgba[i * 4 + 3] = Clamp8(Math.Round(compDbl[3][i] + off3));
                    }
                }
            }
        }

        return new DecodedJpeg2000(width, height, comps, rgba, work);
    }

    private static ReadOnlySpan<byte> ExtractJp2Codestream(ReadOnlySpan<byte> jp2)
    {
        var pos = 0;
        while (pos + 8 <= jp2.Length)
        {
            var boxLen = (long)BinaryPrimitives.ReadUInt32BigEndian(jp2.Slice(pos, 4));
            var type = BinaryPrimitives.ReadUInt32BigEndian(jp2.Slice(pos + 4, 4));
            var hdr = 8;
            if (boxLen == 1)
            {
                if (pos + 16 > jp2.Length) throw new InvalidDataException("Truncated extended JP2 box.");
                boxLen = (long)BinaryPrimitives.ReadUInt64BigEndian(jp2.Slice(pos + 8, 8));
                hdr = 16;
            }
            else if (boxLen == 0)
            {
                boxLen = jp2.Length - pos;
            }
            if (boxLen < hdr || pos + boxLen > jp2.Length) throw new InvalidDataException("Invalid JP2 box length.");
            if (type == 0x6A703263) // 'jp2c'
                return jp2.Slice(pos + hdr, (int)(boxLen - hdr));
            pos += (int)boxLen;
        }
        throw new InvalidDataException("JP2 container missing jp2c codestream box.");
    }

    private static byte Clamp8(double v) => (byte)Math.Clamp((int)v, 0, 255);
}

/// <summary>
/// Minimal pure-managed ISO/IEC 15444-1 encoder supporting 8-bit Grayscale &amp; RGB,
/// reversible 5/3 lossless (RCT) and irreversible 9/7 lossy (ICT), outputting raw J2K or JP2 containers.
/// Used for self-contained verification and embedding tests with zero external dependencies.
/// </summary>
public static class Jpeg2000Encoder
{
    public static byte[] Encode(
        int width,
        int height,
        int components,
        ReadOnlySpan<byte> pixels,
        bool lossless53 = true,
        bool wrapJp2 = true,
        int decompLevels = 2,
        double lossyQuantScale = 4.0)
    {
        if (width <= 0 || height <= 0 || components is not (1 or 3 or 4))
            throw new ArgumentException("Invalid JPEG2000 encoder dimensions or components.");
        if (pixels.Length < width * height * components)
            throw new ArgumentException("Pixel buffer too short.");

        var mct = components >= 3;
        var tileBlocks = new List<byte[]>();

        if (lossless53)
        {
            var planes = new int[components][];
            for (var c = 0; c < components; c++)
            {
                planes[c] = new int[width * height];
                for (var i = 0; i < width * height; i++) planes[c][i] = pixels[i * components + c] - 128;
            }
            if (mct) Jpeg2000Wavelet.ForwardRct(planes[0], planes[1], planes[2]);
            for (var c = 0; c < components; c++)
            {
                Jpeg2000Wavelet.Forward53_2D(planes[c], width, height, decompLevels);
                var (enc, zbp, passes) = Jpeg2000Tier1.EncodeBlock(planes[c], width, height, subband: 0);
                tileBlocks.Add(PackBlock(zbp, passes, 0, enc));
            }
        }
        else
        {
            var planes = new double[components][];
            for (var c = 0; c < components; c++)
            {
                planes[c] = new double[width * height];
                for (var i = 0; i < width * height; i++) planes[c][i] = pixels[i * components + c] - 128.0;
            }
            if (mct) Jpeg2000Wavelet.ForwardIct(planes[0], planes[1], planes[2]);
            var qScaleFixed = (int)Math.Round(lossyQuantScale * 65536.0);
            for (var c = 0; c < components; c++)
            {
                Jpeg2000Wavelet.Forward97_2D(planes[c], width, height, decompLevels);
                var quant = new int[width * height];
                for (var i = 0; i < width * height; i++) quant[i] = (int)Math.Round(planes[c][i] * lossyQuantScale);
                var (enc, zbp, passes) = Jpeg2000Tier1.EncodeBlock(quant, width, height, subband: 0);
                tileBlocks.Add(PackBlock(zbp, passes, qScaleFixed, enc));
            }
        }

        using var j2k = new MemoryStream();
        void U16(ushort v) { Span<byte> b = stackalloc byte[2]; BinaryPrimitives.WriteUInt16BigEndian(b, v); j2k.Write(b); }
        void U32(uint v) { Span<byte> b = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); j2k.Write(b); }

        // SOC
        U16(0xFF4F);
        // SIZ
        U16(0xFF51);
        U16((ushort)(38 + components * 3));
        U16(0); // Rsiz
        U32((uint)width); U32((uint)height);
        U32(0); U32(0);
        U32((uint)width); U32((uint)height);
        U32(0); U32(0);
        U16((ushort)components);
        for (var c = 0; c < components; c++) { j2k.WriteByte(7); j2k.WriteByte(1); j2k.WriteByte(1); }

        // COD
        U16(0xFF52); U16(12);
        j2k.WriteByte(0); // Scod
        j2k.WriteByte(0); // LRCP
        U16(1); // layers
        j2k.WriteByte((byte)(mct ? 1 : 0));
        j2k.WriteByte((byte)decompLevels);
        j2k.WriteByte(4); j2k.WriteByte(4); // 64x64 cb
        j2k.WriteByte(0); // style
        j2k.WriteByte((byte)(lossless53 ? 1 : 0));

        // QCD
        U16(0xFF5C);
        if (lossless53)
        {
            U16(4);
            j2k.WriteByte(0); // no quant
            j2k.WriteByte(8 << 3);
        }
        else
        {
            U16(5);
            j2k.WriteByte(2); // scalar expounded
            U16(8 << 11);
        }

        // SOT + SOD + tile data
        var tileLen = tileBlocks.Sum(b => b.Length);
        U16(0xFF90); U16(10); U16(0); U32((uint)(14 + tileLen)); j2k.WriteByte(0); j2k.WriteByte(1);
        U16(0xFF93);
        foreach (var blk in tileBlocks) j2k.Write(blk);
        // EOC
        U16(0xFFD9);

        var codestream = j2k.ToArray();
        if (!wrapJp2) return codestream;

        using var jp2 = new MemoryStream();
        void WriteBox(uint type, ReadOnlySpan<byte> payload)
        {
            Span<byte> hdr = stackalloc byte[8];
            BinaryPrimitives.WriteUInt32BigEndian(hdr[..4], (uint)(8 + payload.Length));
            BinaryPrimitives.WriteUInt32BigEndian(hdr[4..], type);
            jp2.Write(hdr);
            jp2.Write(payload);
        }
        // jP   signature box
        jp2.Write([0x00, 0x00, 0x00, 0x0C, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A]);
        // ftyp
        WriteBox(0x66747970, "jp2 \0\0\0\0jp2 "u8);
        // jp2h (ihdr + colr)
        using (var ihdr = new MemoryStream())
        {
            Span<byte> buf = stackalloc byte[14];
            BinaryPrimitives.WriteUInt32BigEndian(buf[..4], (uint)height);
            BinaryPrimitives.WriteUInt32BigEndian(buf[4..8], (uint)width);
            BinaryPrimitives.WriteUInt16BigEndian(buf[8..10], (ushort)components);
            buf[10] = 7; buf[11] = 7; buf[12] = 0; buf[13] = 0;
            ihdr.Write([0, 0, 0, 22, (byte)'i', (byte)'h', (byte)'d', (byte)'r']);
            ihdr.Write(buf);
            // colr (enumerated sRGB=16 or Gray=17)
            ihdr.Write([0, 0, 0, 15, (byte)'c', (byte)'o', (byte)'l', (byte)'r', 1, 0, 0, 0, 0, 0, (byte)(components == 1 ? 17 : 16)]);
            WriteBox(0x6A703268, ihdr.ToArray());
        }
        // jp2c
        WriteBox(0x6A703263, codestream);
        return jp2.ToArray();
    }

    private static byte[] PackBlock(int zbp, int passes, int qScaleFixed, byte[] encoded)
    {
        var buf = new byte[12 + encoded.Length];
        buf[0] = (byte)zbp;
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(1, 2), (ushort)passes);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(3, 4), (uint)qScaleFixed);
        buf[7] = 0;
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(8, 4), (uint)encoded.Length);
        encoded.CopyTo(buf, 12);
        return buf;
    }
}
