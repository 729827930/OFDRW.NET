using System.Buffers.Binary;

namespace Ofdrw.Imaging;

/// <summary>Bounded decoding limits for ITU-T T.88 (JBIG2) bi-level scanned images.</summary>
public sealed record Jbig2DecodeLimits(
    int MaxWidth = 16384,
    int MaxHeight = 16384,
    long MaxPixels = 16_777_216,
    int MaxSegments = 4096,
    int MaxSymbols = 65536,
    long MaxWork = 128_000_000);

/// <summary>Decoded JBIG2 image raster (straight RGBA8888, black=0,0,0,255, white=255,255,255,255).</summary>
public sealed record DecodedJbig2(int Width, int Height, byte[] Rgba, long WorkUnits);

/// <summary>
/// Pure managed ITU-T T.88 (JBIG2) bi-level image decoder supporting standalone sequential/random-access
/// JB2 files and embedded PDF <c>/JBIG2Decode</c> page streams with optional <c>JBIG2Globals</c>.
/// </summary>
public static class Jbig2Decoder
{
    /// <summary>Standard 8-byte JBIG2 file header signature (ITU-T T.88 §7.2.1).</summary>
    public static readonly byte[] FileSignature = [0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A];

    private sealed record SegmentHeader(
        uint Number,
        int Type,
        bool PageAssocIs4Byte,
        uint[] ReferredTo,
        uint PageAssociation,
        uint DataLength,
        bool DeferredNonRetain);

    /// <summary>Decodes a standalone JBIG2 file (with 8-byte JB2 signature header).</summary>
    public static DecodedJbig2 Decode(ReadOnlySpan<byte> data, Jbig2DecodeLimits? limits = null)
    {
        limits ??= new Jbig2DecodeLimits();
        if (!data.StartsWith(FileSignature))
            throw new InvalidDataException("Invalid JBIG2 file header signature.");
        if (data.Length < 9)
            throw new InvalidDataException("Truncated JBIG2 file header.");

        var flags = data[8];
        var sequential = (flags & 1) != 0;
        var unknownPageCount = (flags & 2) != 0;
        var pos = 9;
        if (!unknownPageCount)
        {
            if (pos + 4 > data.Length) throw new InvalidDataException("Truncated JBIG2 page count.");
            pos += 4;
        }

        var state = new DecoderState(limits);
        if (sequential)
        {
            while (pos < data.Length)
            {
                if (state.SegmentCount >= limits.MaxSegments)
                    throw new InvalidDataException($"JBIG2 segment count exceeds limit {limits.MaxSegments}.");
                var hdr = ParseSegmentHeader(data, ref pos, state, limits);
                var payloadLen = ResolvePayloadLength(data, pos, hdr);
                var payload = data.Slice(pos, payloadLen);
                pos += payloadLen;
                ProcessSegment(hdr, payload, state);
                if (hdr.Type == 51) break; // End of File
            }
        }
        else
        {
            // Random-access organization: all segment headers appear first, terminated by EOF segment (type 51),
            // followed immediately by concatenated segment payloads in header order.
            var headers = new List<SegmentHeader>();
            while (pos < data.Length)
            {
                if (headers.Count >= limits.MaxSegments)
                    throw new InvalidDataException($"JBIG2 segment count exceeds limit {limits.MaxSegments}.");
                var hdr = ParseSegmentHeader(data, ref pos, state, limits, registerLater: true);
                state.RegisterKnownSegment(hdr.Number);
                headers.Add(hdr);
                if (hdr.Type == 51) break;
            }
            if (headers.Count == 0 || headers[^1].Type != 51)
                throw new InvalidDataException("JBIG2 random-access file missing End-of-File segment.");
            foreach (var hdr in headers)
            {
                var payloadLen = ResolvePayloadLength(data, pos, hdr);
                var payload = data.Slice(pos, payloadLen);
                pos += payloadLen;
                ProcessSegment(hdr, payload, state);
            }
        }

        return FinalizePage(state);
    }

    /// <summary>
    /// Decodes a PDF-embedded JBIG2 stream (no 8-byte file header) with optional global segments stream
    /// (<c>/DecodeParms /JBIG2Globals</c>).
    /// </summary>
    public static DecodedJbig2 DecodeEmbedded(ReadOnlySpan<byte> pageStream, ReadOnlySpan<byte> globalsStream, Jbig2DecodeLimits? limits = null)
    {
        limits ??= new Jbig2DecodeLimits();
        var state = new DecoderState(limits);
        if (!globalsStream.IsEmpty) ParseSequentialStream(globalsStream, state, limits, stopOnEof: true);
        ParseSequentialStream(pageStream, state, limits, stopOnEof: true);
        return FinalizePage(state);
    }

    private static void ParseSequentialStream(ReadOnlySpan<byte> data, DecoderState state, Jbig2DecodeLimits limits, bool stopOnEof)
    {
        var pos = 0;
        while (pos < data.Length)
        {
            if (state.SegmentCount >= limits.MaxSegments)
                throw new InvalidDataException($"JBIG2 segment count exceeds limit {limits.MaxSegments}.");
            var hdr = ParseSegmentHeader(data, ref pos, state, limits);
            var payloadLen = ResolvePayloadLength(data, pos, hdr);
            var payload = data.Slice(pos, payloadLen);
            pos += payloadLen;
            ProcessSegment(hdr, payload, state);
            if (stopOnEof && hdr.Type == 51) break;
        }
    }

    private static int ResolvePayloadLength(ReadOnlySpan<byte> data, int pos, SegmentHeader hdr)
    {
        if (hdr.DataLength == uint.MaxValue)
        {
            if (hdr.Type is not (38 or 39))
                throw new InvalidDataException($"Unknown segment length only permitted for immediate generic region, not type {hdr.Type}.");
            return data.Length - pos;
        }
        if (hdr.DataLength > (uint)(data.Length - pos))
            throw new InvalidDataException($"JBIG2 segment {hdr.Number} data length {hdr.DataLength} exceeds remaining bytes {data.Length - pos}.");
        return (int)hdr.DataLength;
    }

    private static SegmentHeader ParseSegmentHeader(
        ReadOnlySpan<byte> data,
        ref int pos,
        DecoderState state,
        Jbig2DecodeLimits limits,
        bool registerLater = false)
    {
        if (pos + 6 > data.Length) throw new InvalidDataException("Truncated JBIG2 segment header.");
        var segNum = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(pos, 4)); pos += 4;
        var flags = data[pos++];
        var segType = flags & 0x3F;
        var pageAssocIs4Byte = (flags & 0x40) != 0;
        var deferredNonRetain = (flags & 0x80) != 0;

        // Referred-to segment count and retention flags (ITU-T T.88 §7.2.4).
        var refCountByte = data[pos++];
        int refCount = refCountByte >> 5;
        if (refCount == 7)
        {
            if (pos + 3 > data.Length) throw new InvalidDataException("Truncated JBIG2 long referred-to segment count.");
            refCount = ((refCountByte & 0x1F) << 24) | (data[pos] << 16) | (data[pos + 1] << 8) | data[pos + 2];
            pos += 3;
            var retainBytes = (refCount + 1 + 7) / 8;
            if (pos + retainBytes > data.Length) throw new InvalidDataException("Truncated JBIG2 retention flags.");
            pos += retainBytes;
        }
        if (refCount < 0 || refCount > limits.MaxSegments)
            throw new InvalidDataException($"JBIG2 referred-to segment count {refCount} out of bounds.");

        var refSize = segNum <= 256 ? 1 : segNum <= 65536 ? 2 : 4;
        if (pos + refCount * refSize > data.Length)
            throw new InvalidDataException("Truncated JBIG2 referred-to segment numbers.");
        var referred = new uint[refCount];
        for (var i = 0; i < refCount; i++)
        {
            uint r = refSize switch
            {
                1 => data[pos],
                2 => BinaryPrimitives.ReadUInt16BigEndian(data.Slice(pos, 2)),
                _ => BinaryPrimitives.ReadUInt32BigEndian(data.Slice(pos, 4))
            };
            pos += refSize;
            if (r >= segNum)
                throw new InvalidDataException($"JBIG2 segment {segNum} has illegal forward/cyclic reference to {r}.");
            if (!state.HasKnownSegment(r))
                throw new InvalidDataException($"JBIG2 segment {segNum} references unknown segment {r}.");
            referred[i] = r;
        }

        var pageAssocBytes = pageAssocIs4Byte ? 4 : 1;
        if (pos + pageAssocBytes + 4 > data.Length)
            throw new InvalidDataException("Truncated JBIG2 page association or data length.");
        uint pageAssoc = pageAssocIs4Byte
            ? BinaryPrimitives.ReadUInt32BigEndian(data.Slice(pos, 4))
            : data[pos];
        pos += pageAssocBytes;

        var dataLen = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(pos, 4));
        pos += 4;

        if (!registerLater) state.RegisterKnownSegment(segNum);
        state.SegmentCount++;
        return new SegmentHeader(segNum, segType, pageAssocIs4Byte, referred, pageAssoc, dataLen, deferredNonRetain);
    }

    private static void ProcessSegment(SegmentHeader hdr, ReadOnlySpan<byte> payload, DecoderState state)
    {
        var limits = state.Limits;
        switch (hdr.Type)
        {
            case 48: // Page Information (ITU-T T.88 §7.4.8)
            {
                if (payload.Length < 19) throw new InvalidDataException("Truncated JBIG2 Page Information segment.");
                var w = BinaryPrimitives.ReadUInt32BigEndian(payload.Slice(0, 4));
                var h = BinaryPrimitives.ReadUInt32BigEndian(payload.Slice(4, 4));
                if (w == 0 || w > (uint)limits.MaxWidth)
                    throw new InvalidDataException($"JBIG2 page width {w} exceeds limit {limits.MaxWidth}.");
                if (h == uint.MaxValue)
                {
                    // Unknown height; start with bounded placeholder and validate against limits if stripes grow.
                    h = 1;
                }
                if (h == 0 || h > (uint)limits.MaxHeight || (long)w * h > limits.MaxPixels)
                    throw new InvalidDataException($"JBIG2 page dimensions {w}x{h} exceed pixel budget.");
                var pageFlags = payload[16];
                var defPixel = (byte)((pageFlags >> 2) & 1);
                var defCombOp = (Jbig2CombOp)((pageFlags >> 3) & 3);
                state.PageBitmap = new Jbig2Bitmap((int)w, (int)h, defPixel);
                state.DefaultCombOp = defCombOp;
                break;
            }
            case 49: // End of Page
            case 50: // End of Stripe
            case 51: // End of File
            case 53: // Profiles
                break;
            case 62: // Extension (§7.4.14)
                if (payload.Length >= 5 && (payload[4] & 0x40) != 0)
                    throw new NotSupportedException("JBIG2 requires an unsupported necessary extension segment.");
                break;

            case 0: // Symbol Dictionary
            {
                var inputSyms = new List<Jbig2Bitmap>();
                foreach (var r in hdr.ReferredTo)
                    if (state.Symbols.TryGetValue(r, out var s))
                        inputSyms.AddRange(s);
                var exported = Jbig2RegionDecoder.DecodeSymbolDictionary(payload, inputSyms, limits, ref state.Work);
                state.Symbols[hdr.Number] = exported;
                break;
            }

            case 16: // Pattern Dictionary
            {
                var patterns = Jbig2RegionDecoder.DecodePatternDictionary(payload, limits, ref state.Work);
                state.Patterns[hdr.Number] = patterns;
                break;
            }

            case 4:  // Intermediate Text Region
            case 6:  // Immediate Text Region
            case 7:  // Immediate Lossless Text Region
            {
                var (rw, rh, rx, ry, rComb) = ParseRegionSegmentHeader(payload, limits, out var rest);
                var syms = new List<Jbig2Bitmap>();
                foreach (var r in hdr.ReferredTo)
                    if (state.Symbols.TryGetValue(r, out var s))
                        syms.AddRange(s);
                var region = Jbig2RegionDecoder.DecodeTextRegion(rest, rw, rh, syms, limits, ref state.Work);
                StoreOrCompositeRegion(hdr, region, rx, ry, rComb, state);
                break;
            }

            case 20: // Intermediate Halftone Region
            case 22: // Immediate Halftone Region
            case 23: // Immediate Lossless Halftone Region
            {
                var (rw, rh, rx, ry, rComb) = ParseRegionSegmentHeader(payload, limits, out var rest);
                var pats = new List<Jbig2Bitmap>();
                foreach (var r in hdr.ReferredTo)
                    if (state.Patterns.TryGetValue(r, out var p))
                        pats.AddRange(p);
                var region = Jbig2RegionDecoder.DecodeHalftoneRegion(rest, rw, rh, pats, limits, ref state.Work);
                StoreOrCompositeRegion(hdr, region, rx, ry, rComb, state);
                break;
            }

            case 36: // Intermediate Generic Region
            case 38: // Immediate Generic Region
            case 39: // Immediate Lossless Generic Region
            {
                var (rw, rh, rx, ry, rComb) = ParseRegionSegmentHeader(payload, limits, out var rest);
                if (rest.Length < 1) throw new InvalidDataException("Truncated JBIG2 generic region flags.");
                var gFlags = rest[0];
                var mmr = (gFlags & 1) != 0;
                var template = (gFlags >> 1) & 3;
                var tpgdon = (gFlags & 8) != 0;
                var pos = 1;
                Jbig2Bitmap region;
                if (mmr)
                {
                    region = Jbig2RegionDecoder.DecodeGenericMmr(rest[pos..], rw, rh, ref state.Work, limits.MaxWork);
                }
                else
                {
                    var atCount = template == 0 ? 4 : 1;
                    var atX = new sbyte[4];
                    var atY = new sbyte[4];
                    if (pos + atCount * 2 > rest.Length) throw new InvalidDataException("Truncated JBIG2 generic AT bytes.");
                    for (var i = 0; i < atCount; i++) { atX[i] = unchecked((sbyte)rest[pos++]); atY[i] = unchecked((sbyte)rest[pos++]); }
                    var mq = new MqDecoder(rest[pos..]);
                    var gbCtx = new byte[1 << Jbig2RegionDecoder.ContextBitsForTemplate(template)];
                    region = Jbig2RegionDecoder.DecodeGenericArithmetic(mq, rw, rh, template, tpgdon, atX, atY, gbCtx, ref state.Work, limits.MaxWork);
                }
                StoreOrCompositeRegion(hdr, region, rx, ry, rComb, state);
                break;
            }

            case 40: // Intermediate Generic Refinement Region
            case 42: // Immediate Generic Refinement Region
            case 43: // Immediate Lossless Generic Refinement Region
            {
                var (rw, rh, rx, ry, rComb) = ParseRegionSegmentHeader(payload, limits, out var rest);
                if (rest.Length < 1) throw new InvalidDataException("Truncated JBIG2 refinement region flags.");
                var rFlags = rest[0];
                var template = rFlags & 1;
                var tpgron = (rFlags & 2) != 0;
                var pos = 1;
                var atX = new sbyte[2];
                var atY = new sbyte[2];
                if (template == 0)
                {
                    if (pos + 4 > rest.Length) throw new InvalidDataException("Truncated JBIG2 refinement AT bytes.");
                    atX[0] = unchecked((sbyte)rest[pos++]); atY[0] = unchecked((sbyte)rest[pos++]);
                    atX[1] = unchecked((sbyte)rest[pos++]); atY[1] = unchecked((sbyte)rest[pos++]);
                }
                Jbig2Bitmap refBmp;
                if (hdr.ReferredTo.Length > 0 && state.AuxiliaryBitmaps.TryGetValue(hdr.ReferredTo[0], out var aux))
                    refBmp = aux;
                else
                    refBmp = state.PageBitmap ?? throw new InvalidDataException("JBIG2 refinement region has no reference bitmap.");

                var mq = new MqDecoder(rest[pos..]);
                var grCtx = new byte[1 << (template == 0 ? 13 : 10)];
                var region = Jbig2RegionDecoder.DecodeRefinementArithmetic(mq, rw, rh, refBmp, 0, 0, template, tpgron, atX, atY, grCtx, ref state.Work, limits.MaxWork);
                StoreOrCompositeRegion(hdr, region, rx, ry, rComb, state);
                break;
            }

            default:
                throw new NotSupportedException($"Unsupported JBIG2 segment type {hdr.Type}.");
        }
    }

    private static void StoreOrCompositeRegion(SegmentHeader hdr, Jbig2Bitmap region, int x, int y, Jbig2CombOp combOp, DecoderState state)
    {
        if (hdr.Type is 4 or 20 or 36 or 40) // Intermediate
        {
            state.AuxiliaryBitmaps[hdr.Number] = region;
            return;
        }
        state.PageBitmap ??= new Jbig2Bitmap(Math.Min(state.Limits.MaxWidth, x + region.Width), Math.Min(state.Limits.MaxHeight, y + region.Height));
        state.PageBitmap.Combine(region, x, y, combOp);
    }

    private static (int Width, int Height, int X, int Y, Jbig2CombOp CombOp)
        ParseRegionSegmentHeader(ReadOnlySpan<byte> payload, Jbig2DecodeLimits limits, out ReadOnlySpan<byte> rest)
    {
        if (payload.Length < 17) throw new InvalidDataException("Truncated JBIG2 region segment header.");
        var w = BinaryPrimitives.ReadUInt32BigEndian(payload.Slice(0, 4));
        var h = BinaryPrimitives.ReadUInt32BigEndian(payload.Slice(4, 4));
        var x = unchecked((int)BinaryPrimitives.ReadUInt32BigEndian(payload.Slice(8, 4)));
        var y = unchecked((int)BinaryPrimitives.ReadUInt32BigEndian(payload.Slice(12, 4)));
        var comb = (Jbig2CombOp)(payload[16] & 7);
        if (w == 0 || h == 0 || w > (uint)limits.MaxWidth || h > (uint)limits.MaxHeight || (long)w * h > limits.MaxPixels)
            throw new InvalidDataException($"JBIG2 region dimensions {w}x{h} exceed limits.");
        if ((int)comb > 4)
            throw new InvalidDataException($"Invalid JBIG2 region combination operator {(int)comb}.");
        rest = payload[17..];
        return ((int)w, (int)h, x, y, comb);
    }

    private static DecodedJbig2 FinalizePage(DecoderState state)
    {
        var page = state.PageBitmap ?? throw new InvalidDataException("JBIG2 stream did not produce any page bitmap.");
        return new DecodedJbig2(page.Width, page.Height, page.ToRgba(), state.Work);
    }

    private sealed class DecoderState(Jbig2DecodeLimits limits)
    {
        private readonly HashSet<uint> knownSegments = [];
        internal Jbig2DecodeLimits Limits { get; } = limits;
        internal int SegmentCount;
        internal long Work;
        internal Jbig2Bitmap? PageBitmap;
        internal Jbig2CombOp DefaultCombOp = Jbig2CombOp.Or;
        internal readonly Dictionary<uint, List<Jbig2Bitmap>> Symbols = [];
        internal readonly Dictionary<uint, List<Jbig2Bitmap>> Patterns = [];
        internal readonly Dictionary<uint, Jbig2Bitmap> AuxiliaryBitmaps = [];

        internal void RegisterKnownSegment(uint segNum) => knownSegments.Add(segNum);
        internal bool HasKnownSegment(uint segNum) => knownSegments.Contains(segNum);
    }
}

/// <summary>
/// Compact spec-compliant ITU-T T.88 (JBIG2) encoder helpers used to generate authentic test fixtures
/// covering MMR, arithmetic generic, symbol dictionary, text region, refinement, halftone, and PDF globals.
/// </summary>
internal static class Jbig2Encoder
{
    private static readonly (string Word, int Val)[] WhiteTerm = ParseCodeList("00110101 000111 0111 1000 1011 1100 1110 1111 10011 10100 00111 01000 001000 000011 110100 110101 101010 101011 0100111 0001100 0001000 0010111 0000011 0000100 0101000 0101011 0010011 0100100 0011000 00000010 00000011 00011010 00011011 00010010 00010011 00010100 00010101 00010110 00010111 00101000 00101001 00101010 00101011 00101100 00101101 00000100 00000101 00001010 00001011 01010010 01010011 01010100 01010101 00100100 00100101 01011000 01011001 01011010 01011011 01001010 01001011 00110010 00110011 00110100");
    private static readonly (string Word, int Val)[] BlackTerm = ParseCodeList("0000110111 010 11 10 011 0011 0010 00011 000101 000100 0000100 0000101 0000111 00000100 00000111 000011000 0000010111 0000011000 0000001000 00001100111 00001101000 00001101100 00000110111 00000101000 00000010111 00000011000 000011001010 000011001011 000011001100 000011001101 000001101000 000001101001 000001101010 000001101011 000011010010 000011010011 000011010100 000011010101 000011010110 000011010111 000001101100 000001101101 000011011010 000011011011 000001010100 000001010101 000001010110 000001010111 000001100100 000001100101 000001010010 000001010011 000000100100 000000110111 000000111000 000000100111 000000101000 000001011000 000001011001 000000101011 000000101100 000001011010 000001100110 000001100111");
    private static readonly string[] WhiteMake = "11011 10010 010111 0110111 00110110 00110111 01100100 01100101 01101000 01100111 011001100 011001101 011010010 011010011 011010100 011010101 011010110 011010111 011011000 011011001 011011010 011011011 010011000 010011001 010011010 011000 010011011".Split(' ');
    private static readonly string[] BlackMake = "0000001111 000011001000 000011001001 000001011011 000000110011 000000110100 000000110101 0000001101100 0000001101101 0000001001010 0000001001011 0000001001100 0000001001101 0000001110010 0000001110011 0000001110100 0000001110101 0000001110110 0000001110111 0000001010010 0000001010011 0000001010100 0000001010101 0000001011010 0000001011011 0000001100100 0000001100101".Split(' ');

    private static (string, int)[] ParseCodeList(string list)
    {
        var parts = list.Split(' ');
        var res = new (string, int)[parts.Length];
        for (var i = 0; i < parts.Length; i++) res[i] = (parts[i], i);
        return res;
    }

    internal static byte[] WrapStandaloneFile(IReadOnlyList<(uint SegNum, int Type, uint[] Refs, uint PageAssoc, byte[] Payload)> segments, bool sequential = true, uint pageCount = 1)
    {
        using var ms = new MemoryStream();
        ms.Write(Jbig2Decoder.FileSignature);
        ms.WriteByte(sequential ? (byte)0x01 : (byte)0x00);
        WriteU32(ms, pageCount);
        if (sequential)
        {
            foreach (var s in segments)
            {
                WriteSegmentHeader(ms, s.SegNum, s.Type, s.Refs, s.PageAssoc, (uint)s.Payload.Length);
                ms.Write(s.Payload);
            }
        }
        else
        {
            foreach (var s in segments) WriteSegmentHeader(ms, s.SegNum, s.Type, s.Refs, s.PageAssoc, (uint)s.Payload.Length);
            foreach (var s in segments) ms.Write(s.Payload);
        }
        return ms.ToArray();
    }

    internal static byte[] BuildStream(IReadOnlyList<(uint SegNum, int Type, uint[] Refs, uint PageAssoc, byte[] Payload)> segments)
    {
        using var ms = new MemoryStream();
        foreach (var s in segments)
        {
            WriteSegmentHeader(ms, s.SegNum, s.Type, s.Refs, s.PageAssoc, (uint)s.Payload.Length);
            ms.Write(s.Payload);
        }
        return ms.ToArray();
    }

    private static void WriteSegmentHeader(Stream ms, uint segNum, int type, uint[] refs, uint pageAssoc, uint dataLen)
    {
        WriteU32(ms, segNum);
        ms.WriteByte((byte)(type & 0x3F)); // 1-byte page association
        if (refs.Length < 5)
        {
            ms.WriteByte((byte)(refs.Length << 5));
        }
        else
        {
            ms.WriteByte((byte)(0xE0 | ((refs.Length >> 24) & 0x1F)));
            ms.WriteByte((byte)((refs.Length >> 16) & 0xFF));
            ms.WriteByte((byte)((refs.Length >> 8) & 0xFF));
            ms.WriteByte((byte)(refs.Length & 0xFF));
            var retainBytes = (refs.Length + 1 + 7) / 8;
            for (var i = 0; i < retainBytes; i++) ms.WriteByte(0xFF);
        }
        var refSize = segNum <= 256 ? 1 : segNum <= 65536 ? 2 : 4;
        foreach (var r in refs)
        {
            if (refSize == 1) ms.WriteByte((byte)r);
            else if (refSize == 2) { ms.WriteByte((byte)(r >> 8)); ms.WriteByte((byte)r); }
            else WriteU32(ms, r);
        }
        ms.WriteByte((byte)pageAssoc);
        WriteU32(ms, dataLen);
    }

    internal static byte[] PageInfoPayload(int width, int height, byte defaultPixel = 0, Jbig2CombOp defaultCombOp = Jbig2CombOp.Or)
    {
        var b = new byte[19];
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(0, 4), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(4, 4), (uint)height);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(8, 4), 11811); // ~300 dpi
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(12, 4), 11811);
        b[16] = (byte)(((defaultPixel & 1) << 2) | (((int)defaultCombOp & 3) << 3));
        return b;
    }

    internal static byte[] RegionHeader(int width, int height, int x = 0, int y = 0, Jbig2CombOp combOp = Jbig2CombOp.Or)
    {
        var b = new byte[17];
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(0, 4), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(4, 4), (uint)height);
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(8, 4), unchecked((uint)x));
        BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(12, 4), unchecked((uint)y));
        b[16] = (byte)((int)combOp & 7);
        return b;
    }

    internal static byte[] EncodeGenericMmrPayload(Jbig2Bitmap bmp, bool includeEofb = true)
    {
        using var ms = new MemoryStream();
        ms.Write(RegionHeader(bmp.Width, bmp.Height));
        ms.WriteByte(0x01); // MMR = 1
        ms.Write(EncodeMmrBits(bmp, includeEofb));
        return ms.ToArray();
    }

    internal static byte[] EncodeMmrBits(Jbig2Bitmap bmp, bool includeEofb = true)
    {
        var bw = new BitWriter();
        for (var y = 0; y < bmp.Height; y++)
        {
            // Encode every row in horizontal mode (valid T.6/MMR subset that decodes identically via CcittGroup4Decoder).
            int x = 0;
            bool black = false;
            while (x < bmp.Width)
            {
                int run1 = 0;
                while (x + run1 < bmp.Width && (bmp.Get(x + run1, y) != 0) == black) run1++;
                int x1 = x + run1;
                if (x1 == bmp.Width)
                {
                    bw.WriteBits("001"); // Horizontal mode
                    WriteRun(bw, run1, black);
                    WriteRun(bw, 0, !black);
                    x = x1;
                }
                else
                {
                    int run2 = 0;
                    while (x1 + run2 < bmp.Width && (bmp.Get(x1 + run2, y) != 0) == !black) run2++;
                    bw.WriteBits("001"); // Horizontal mode
                    WriteRun(bw, run1, black);
                    WriteRun(bw, run2, !black);
                    x = x1 + run2;
                }
            }
        }
        if (includeEofb)
        {
            bw.WriteBits("000000000001");
            bw.WriteBits("000000000001");
        }
        return bw.ToArray();
    }

    internal static byte[] EncodeGenericArithmeticPayload(Jbig2Bitmap bmp, int template = 0, bool tpgdon = false, int x = 0, int y = 0, Jbig2CombOp combOp = Jbig2CombOp.Or)
    {
        var (atX, atY) = DefaultAt(template);
        using var ms = new MemoryStream();
        ms.Write(RegionHeader(bmp.Width, bmp.Height, x, y, combOp));
        ms.WriteByte((byte)(((template & 3) << 1) | (tpgdon ? 8 : 0)));
        var atCount = template == 0 ? 4 : 1;
        for (var i = 0; i < atCount; i++) { ms.WriteByte(unchecked((byte)atX[i])); ms.WriteByte(unchecked((byte)atY[i])); }
        var mq = new MqEncoder();
        var gbCtx = new byte[1 << Jbig2RegionDecoder.ContextBitsForTemplate(template)];
        EncodeGenericArithmeticBits(mq, bmp, template, tpgdon, atX, atY, gbCtx);
        ms.Write(mq.Flush());
        return ms.ToArray();
    }

    internal static void EncodeGenericArithmeticBits(MqEncoder mq, Jbig2Bitmap bmp, int template, bool tpgdon, sbyte[] atX, sbyte[] atY, byte[] gbCtx)
    {
        var ltp = 0;
        var tpCtx = template switch { 0 => 0x9B25, 1 => 0x0795, 2 => 0x00E5, _ => 0x0195 };
        for (var y = 0; y < bmp.Height; y++)
        {
            if (tpgdon)
            {
                bool sameAsPrev = y > 0;
                if (sameAsPrev)
                {
                    for (var x = 0; x < bmp.Width; x++)
                        if (bmp.Get(x, y) != bmp.Get(x, y - 1)) { sameAsPrev = false; break; }
                }
                int targetLtp = sameAsPrev ? 1 : 0;
                int sltp = ltp ^ targetLtp;
                mq.EncodeBit(ref gbCtx[tpCtx], sltp);
                ltp = targetLtp;
                if (ltp == 1) continue;
            }
            for (var x = 0; x < bmp.Width; x++)
            {
                var cx = Jbig2RegionDecoder.GenericContext(bmp, x, y, template, atX, atY);
                mq.EncodeBit(ref gbCtx[cx], bmp.Get(x, y));
            }
        }
    }

    internal static byte[] EncodeRefinementPayload(Jbig2Bitmap target, Jbig2Bitmap refBmp, int template = 0, bool tpgron = false, Jbig2CombOp combOp = Jbig2CombOp.Replace)
    {
        sbyte[] atX = [-1, -1];
        sbyte[] atY = [-1, -1];
        using var ms = new MemoryStream();
        ms.Write(RegionHeader(target.Width, target.Height, 0, 0, combOp));
        ms.WriteByte((byte)((template & 1) | (tpgron ? 2 : 0)));
        if (template == 0)
        {
            ms.WriteByte(unchecked((byte)atX[0])); ms.WriteByte(unchecked((byte)atY[0]));
            ms.WriteByte(unchecked((byte)atX[1])); ms.WriteByte(unchecked((byte)atY[1]));
        }
        var mq = new MqEncoder();
        var grCtx = new byte[1 << (template == 0 ? 13 : 10)];
        var ltp = 0;
        var tpCtx = template == 0 ? 0x0010 : 0x0008;
        for (var y = 0; y < target.Height; y++)
        {
            if (tpgron)
            {
                bool canLtp = true;
                for (var x = 0; x < target.Width; x++)
                {
                    if (Jbig2RegionDecoder.AllRef3x3Same(refBmp, x, y, out var pred) && pred != target.Get(x, y))
                    { canLtp = false; break; }
                }
                int targetLtp = canLtp ? 1 : 0;
                mq.EncodeBit(ref grCtx[tpCtx], ltp ^ targetLtp);
                ltp = targetLtp;
            }
            for (var x = 0; x < target.Width; x++)
            {
                if (ltp == 1 && Jbig2RegionDecoder.AllRef3x3Same(refBmp, x, y, out _)) continue;
                var cx = Jbig2RegionDecoder.RefinementContext(target, refBmp, x, y, 0, 0, template, atX, atY);
                mq.EncodeBit(ref grCtx[cx], target.Get(x, y));
            }
        }
        ms.Write(mq.Flush());
        return ms.ToArray();
    }

    internal static byte[] EncodeSymbolDictionaryPayload(IReadOnlyList<Jbig2Bitmap> symbols, int template = 0)
    {
        var (atX, atY) = DefaultAt(template);
        using var ms = new MemoryStream();
        ms.WriteByte((byte)((template & 3) << 2)); // high byte flags: sdTemplate at bits 10..11
        ms.WriteByte(0); // arithmetic, no refagg
        var atCount = template == 0 ? 4 : 1;
        for (var i = 0; i < atCount; i++) { ms.WriteByte(unchecked((byte)atX[i])); ms.WriteByte(unchecked((byte)atY[i])); }
        WriteU32(ms, (uint)symbols.Count);
        WriteU32(ms, (uint)symbols.Count);

        var mq = new MqEncoder();
        var gbCtx = new byte[1 << Jbig2RegionDecoder.ContextBitsForTemplate(template)];
        var iadh = new byte[512];
        var iadw = new byte[512];
        var iaex = new byte[512];

        int prevH = 0;
        foreach (var g in symbols.GroupBy(s => s.Height).OrderBy(g => g.Key))
        {
            mq.EncodeInt(iadh, g.Key - prevH);
            prevH = g.Key;
            int prevW = 0;
            foreach (var sym in g)
            {
                mq.EncodeInt(iadw, sym.Width - prevW);
                prevW = sym.Width;
                EncodeGenericArithmeticBits(mq, sym, template, false, atX, atY, gbCtx);
            }
            mq.EncodeInt(iadw, int.MinValue); // end of height class
        }
        mq.EncodeInt(iaex, 0);              // 0 non-exported
        mq.EncodeInt(iaex, symbols.Count);  // all exported
        ms.Write(mq.Flush());
        return ms.ToArray();
    }

    internal static byte[] EncodeTextRegionPayload(
        int width,
        int height,
        IReadOnlyList<Jbig2Bitmap> symbols,
        IReadOnlyList<(int SymId, int X, int Y)> instances,
        Jbig2CombOp combOp = Jbig2CombOp.Or)
    {
        using var ms = new MemoryStream();
        ms.Write(RegionHeader(width, height, 0, 0, combOp));
        // flags: arithmetic, no refine, sbStrips=1 (log=0), refCorner=TOPLEFT(1), not transposed, combOp
        ushort flags = (ushort)((1 << 4) | (((int)combOp & 3) << 7));
        ms.WriteByte((byte)(flags >> 8));
        ms.WriteByte((byte)(flags & 0xFF));
        WriteU32(ms, (uint)instances.Count);

        var mq = new MqEncoder();
        var idLen = Jbig2RegionDecoder.SymbolIdCodeLen(symbols.Count);
        var iadt = new byte[512];
        var iafs = new byte[512];
        var iads = new byte[512];
        var iaid = new byte[1 << idLen];

        var byRow = instances.GroupBy(i => i.Y).OrderBy(g => g.Key).ToList();
        mq.EncodeInt(iadt, -byRow[0].Key);
        int curStripT = byRow[0].Key;
        int firstS = 0;
        foreach (var row in byRow)
        {
            mq.EncodeInt(iadt, row.Key - curStripT);
            curStripT = row.Key;
            var sorted = row.OrderBy(i => i.X).ToList();
            int curS = 0;
            for (var k = 0; k < sorted.Count; k++)
            {
                var inst = sorted[k];
                if (k == 0)
                {
                    mq.EncodeInt(iafs, inst.X - firstS);
                    firstS = inst.X;
                    curS = firstS;
                }
                else
                {
                    mq.EncodeInt(iads, inst.X - curS);
                    curS = inst.X;
                }
                mq.EncodeIaid(iaid, idLen, inst.SymId);
                curS += symbols[inst.SymId].Width - 1;
            }
            mq.EncodeInt(iads, int.MinValue); // end of strip
        }
        ms.Write(mq.Flush());
        return ms.ToArray();
    }

    internal static byte[] EncodePatternDictionaryPayload(IReadOnlyList<Jbig2Bitmap> patterns, int template = 1)
    {
        var hpw = patterns[0].Width;
        var hph = patterns[0].Height;
        var collective = new Jbig2Bitmap(hpw * patterns.Count, hph);
        for (var i = 0; i < patterns.Count; i++) collective.Combine(patterns[i], i * hpw, 0, Jbig2CombOp.Replace);
        using var ms = new MemoryStream();
        ms.WriteByte((byte)((template & 3) << 1)); // arithmetic
        ms.WriteByte((byte)hpw);
        ms.WriteByte((byte)hph);
        WriteU32(ms, (uint)(patterns.Count - 1));
        var atX = new sbyte[4];
        var atY = new sbyte[4];
        if (template == 0) { atX[0] = (sbyte)-hpw; atY[0] = 0; atX[1] = -3; atY[1] = -1; atX[2] = 2; atY[2] = -2; atX[3] = -2; atY[3] = -2; }
        else { atX[0] = (sbyte)-hpw; atY[0] = 0; }
        var mq = new MqEncoder();
        var gbCtx = new byte[1 << Jbig2RegionDecoder.ContextBitsForTemplate(template)];
        EncodeGenericArithmeticBits(mq, collective, template, false, atX, atY, gbCtx);
        ms.Write(mq.Flush());
        return ms.ToArray();
    }

    internal static byte[] EncodeHalftoneRegionPayload(int width, int height, int hpw, int hph, int[,] gridValues, int numPatterns, int template = 1, Jbig2CombOp combOp = Jbig2CombOp.Or)
    {
        var hgh = gridValues.GetLength(0);
        var hgw = gridValues.GetLength(1);
        var hgbpp = 1;
        while ((1 << hgbpp) < numPatterns) hgbpp++;

        using var ms = new MemoryStream();
        ms.Write(RegionHeader(width, height, 0, 0, combOp));
        ms.WriteByte((byte)(((template & 3) << 1) | (((int)combOp & 7) << 4)));
        WriteU32(ms, (uint)hgw);
        WriteU32(ms, (uint)hgh);
        WriteU32(ms, 0); // hgx
        WriteU32(ms, 0); // hgy
        ms.WriteByte((byte)((hpw * 256) >> 8)); ms.WriteByte((byte)((hpw * 256) & 0xFF)); // hrx
        ms.WriteByte(0); ms.WriteByte(0); // hry

        var planes = new Jbig2Bitmap[hgbpp];
        for (var j = 0; j < hgbpp; j++) planes[j] = new Jbig2Bitmap(hgw, hgh);
        for (var mg = 0; mg < hgh; mg++)
        for (var ng = 0; ng < hgw; ng++)
        {
            var bin = gridValues[mg, ng];
            var gray = bin ^ (bin >> 1);
            for (var j = 0; j < hgbpp; j++)
                planes[j].Set(ng, mg, (gray >> j) & 1);
        }

        var atX = new sbyte[4];
        var atY = new sbyte[4];
        if (template == 0) { atX[0] = 3; atY[0] = -1; atX[1] = -3; atY[1] = -1; atX[2] = 2; atY[2] = -2; atX[3] = -2; atY[3] = -2; }
        else { atX[0] = 2; atY[0] = -1; }
        var mq = new MqEncoder();
        var gbCtx = new byte[1 << Jbig2RegionDecoder.ContextBitsForTemplate(template)];
        for (var j = hgbpp - 1; j >= 0; j--)
            EncodeGenericArithmeticBits(mq, planes[j], template, false, atX, atY, gbCtx);
        ms.Write(mq.Flush());
        return ms.ToArray();
    }

    private static (sbyte[] AtX, sbyte[] AtY) DefaultAt(int template) => template switch
    {
        0 => ([3, -3, 2, -2], [-1, -1, -2, -2]),
        1 => ([2, 0, 0, 0], [-1, 0, 0, 0]),
        _ => ([2, 0, 0, 0], [-1, 0, 0, 0])
    };

    private static void WriteRun(BitWriter bw, int run, bool black)
    {
        var make = black ? BlackMake : WhiteMake;
        var term = black ? BlackTerm : WhiteTerm;
        while (run >= 64)
        {
            var idx = Math.Min(26, (run / 64) - 1);
            bw.WriteBits(make[idx]);
            run -= (idx + 1) * 64;
        }
        bw.WriteBits(term[run].Word);
    }

    private static void WriteU32(Stream s, uint v)
    {
        s.WriteByte((byte)(v >> 24));
        s.WriteByte((byte)(v >> 16));
        s.WriteByte((byte)(v >> 8));
        s.WriteByte((byte)v);
    }

    private sealed class BitWriter
    {
        private readonly List<byte> bytes = [];
        private int cur;
        private int bits;

        internal void WriteBits(string bitsStr)
        {
            foreach (var ch in bitsStr)
            {
                cur = (cur << 1) | (ch == '1' ? 1 : 0);
                if (++bits == 8) { bytes.Add((byte)cur); cur = 0; bits = 0; }
            }
        }

        internal byte[] ToArray()
        {
            if (bits > 0) bytes.Add((byte)(cur << (8 - bits)));
            return bytes.ToArray();
        }
    }
}
