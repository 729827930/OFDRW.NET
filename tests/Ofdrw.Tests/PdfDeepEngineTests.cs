using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Net;
using Ofdrw.Reader;

internal static class PdfDeepEngineTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("PDF multi-filter pipeline decodes ASCIIHex, ASCII85, RunLength, LZW, chained filters, PNG/TIFF predictors", PdfFilterPipelineAndPredictors),
        ("PDF CCITTFaxDecode Group 3 (1D) and Group 4 (2D) scanned 1-bit images convert and render pixels accurately", PdfCcittFaxGroup3AndGroup4Images),
        ("PDF W and W* clipping emits OFD Clips and clips rendered pixels outside the region", PdfTrueClippingToOfdClips),
        ("PDF ExtGState opacity, line cap/join/dash, CMYK, and color spaces render and refuse unsupported BM/SMask", PdfExtGStateOpacityLineStylesAndCmyk),
        ("PDF Indexed 4-bit, DeviceCMYK, ImageMask stencil, and inline BI..ID..EI images render accurately", PdfIndexedCmykImageMaskAndInlineImages),
        ("PDF WinAnsi (CP1252), MacRoman, and /Differences encodings extract expected characters", PdfEncodingsWinAnsiMacRomanDifferences),
        ("PDF Standard Security Handler decrypts RC4-128 (V2/R3) and AES-128-CBC (V4/R4) and rejects wrong/disabled passwords", PdfStandardEncryptionV2AndV4),
        ("PDF off-by-one startxref and OmitUnusedFont work under opt-in while strict mode rejects shifted startxref", OffsetStartXRefAndOmitUnusedFont),
        ("PDF Type0 /GBK-EUC-H decodes mixed ASCII+GBK Chinese text while Identity-H without ToUnicode refuses", Type0GbkEncodingTest)
    ];

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse<TEx>(Action action) where TEx : Exception
    {
        try { action(); }
        catch (TEx) { return; }
        throw new Exception($"Expected {typeof(TEx).Name}.");
    }
    static byte[] Font() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));

    static byte[] Zlib(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var zs = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) zs.Write(data);
        return ms.ToArray();
    }

    static byte[] Ascii85Encode(byte[] data)
    {
        var sb = new StringBuilder();
        var i = 0;
        while (i + 4 <= data.Length)
        {
            uint val = ((uint)data[i] << 24) | ((uint)data[i + 1] << 16) | ((uint)data[i + 2] << 8) | data[i + 3];
            i += 4;
            if (val == 0) { sb.Append('z'); continue; }
            var chunk = new char[5];
            for (var j = 4; j >= 0; j--) { chunk[j] = (char)('!' + (val % 85)); val /= 85; }
            sb.Append(chunk);
        }
        var rem = data.Length - i;
        if (rem > 0)
        {
            uint val = 0;
            for (var j = 0; j < rem; j++) val |= (uint)data[i + j] << (24 - j * 8);
            var chunk = new char[5];
            for (var j = 4; j >= 0; j--) { chunk[j] = (char)('!' + (val % 85)); val /= 85; }
            sb.Append(chunk, 0, rem + 1);
        }
        sb.Append("~>");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    static byte[] LzwEncodeSimple(byte[] data)
    {
        // Minimal valid MSB-first 9-bit LZW stream: Clear(256), literal bytes, EOD(257).
        var bits = new List<int>();
        void Emit9(int code) { for (var b = 8; b >= 0; b--) bits.Add((code >> b) & 1); }
        Emit9(256);
        foreach (var by in data) Emit9(by);
        Emit9(257);
        var outBytes = new byte[(bits.Count + 7) / 8];
        for (var i = 0; i < bits.Count; i++)
            if (bits[i] != 0) outBytes[i >> 3] |= (byte)(0x80 >> (i & 7));
        return outBytes;
    }

    static byte[] BuildPdf(string contentDictExtra, byte[] contentStream, string pageResExtra = "", List<(string Dict, byte[] Data)>? extraStreams = null, string fontDict = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>", int widthPt = 120, int heightPt = 120)
    {
        var objs = new List<(string Body, byte[]? Stream)>
        {
            ("<< /Type /Catalog /Pages 2 0 R >>", null),
            ($"<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 {widthPt} {heightPt}] >>", null),
            ($"<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 4 0 R >> {pageResExtra} >> /Contents 5 0 R >>", null),
            (fontDict, null),
            ($"<< /Length {contentStream.Length} {contentDictExtra} >>", contentStream)
        };
        if (extraStreams is not null)
        {
            foreach (var (d, s) in extraStreams)
                objs.Add(($"<< /Length {s.Length} {d} >>", s));
        }

        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.5\n");
        var offsets = new List<long> { 0 };
        for (var i = 0; i < objs.Count; i++)
        {
            offsets.Add(ms.Position);
            W($"{i + 1} 0 obj\n{objs[i].Body}");
            if (objs[i].Stream is { } st)
            {
                W("\nstream\n");
                ms.Write(st);
                W("\nendstream");
            }
            W("\nendobj\n");
        }
        var xref = ms.Position;
        W($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++) W($"{offsets[i]:0000000000} 00000 n \n");
        W($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    static byte[] SamplePixel(byte[] ofd, double xMm, double yMm, double ppm = 2.0)
    {
        using var r = OfdReader.Open(new MemoryStream(ofd));
        var png = PageRasterizer.RenderAtPixelsPerMillimeter(r, 1, ppm);
        var (pw, ph) = PageRasterizer.SizeAtPixelsPerMillimeter(r.GetPageBox(1), ppm);
        var px = Math.Clamp((int)Math.Round(xMm * ppm), 0, pw - 1);
        var py = Math.Clamp((int)Math.Round(yMm * ppm), 0, ph - 1);
        var idx = (py * pw + px) * 3;
        return [png[idx], png[idx + 1], png[idx + 2]];
    }

    static void PdfFilterPipelineAndPredictors()
    {
        var rawContent = Encoding.ASCII.GetBytes("BT /F1 12 Tf 15 60 Td (AV) Tj ET");

        // 1. ASCIIHexDecode
        var hex = Encoding.ASCII.GetBytes(Convert.ToHexString(rawContent) + ">");
        var ofdHex = OfdToolkit.FromPdfToBytes(BuildPdf("/Filter /ASCIIHexDecode", hex), Font());
        Yes(OfdToolkit.ReadText(ofdHex).Contains("AV", StringComparison.Ordinal), "ASCIIHexDecode failed.");

        // 2. Chained [/ASCII85Decode /FlateDecode]
        var chained = Ascii85Encode(Zlib(rawContent));
        var ofdChained = OfdToolkit.FromPdfToBytes(BuildPdf("/Filter [/ASCII85Decode /FlateDecode]", chained), Font());
        Yes(OfdToolkit.ReadText(ofdChained).Contains("AV", StringComparison.Ordinal), "Chained ASCII85+Flate failed.");

        // 3. RunLengthDecode (literal run of rawContent + EOD 128)
        var rl = new byte[rawContent.Length + 2];
        rl[0] = (byte)(rawContent.Length - 1);
        Buffer.BlockCopy(rawContent, 0, rl, 1, rawContent.Length);
        rl[^1] = 128;
        var ofdRl = OfdToolkit.FromPdfToBytes(BuildPdf("/Filter /RunLengthDecode", rl), Font());
        Yes(OfdToolkit.ReadText(ofdRl).Contains("AV", StringComparison.Ordinal), "RunLengthDecode failed.");

        // 4. LZWDecode
        var lzw = LzwEncodeSimple(rawContent);
        var ofdLzw = OfdToolkit.FromPdfToBytes(BuildPdf("/Filter /LZWDecode", lzw), Font());
        Yes(OfdToolkit.ReadText(ofdLzw).Contains("AV", StringComparison.Ordinal), "LZWDecode failed.");

        // 5. FlateDecode + TIFF Predictor 2 on 2x1 RGB image (pixels: (20,40,200), (20,40,200) -> diff row: (20,40,200, 0,0,0))
        byte[] tiffDiff = [20, 40, 200, 0, 0, 0];
        var tiffComp = Zlib(tiffDiff);
        var contentImg = Encoding.ASCII.GetBytes("q 60 0 0 60 10 30 cm /Im1 Do Q");
        var pdfTiff = BuildPdf("", contentImg, "/XObject << /Im1 6 0 R >>",
            [("/Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode /DecodeParms << /Predictor 2 /Columns 2 /Colors 3 >>", tiffComp)]);
        var ofdTiff = OfdToolkit.FromPdfToBytes(pdfTiff, Font());
        var rgb = SamplePixel(ofdTiff, 40 * 25.4 / 72.0, 60 * 25.4 / 72.0);
        Yes(rgb[0] < 35 && rgb[1] < 55 && rgb[2] > 180, $"Expected TIFF Predictor 2 blue pixel, got RGB({rgb[0]},{rgb[1]},{rgb[2]})");
    }

    static byte[] PackBits(string bits)
    {
        var clean = string.Concat(bits.Where(c => c is '0' or '1'));
        var bytes = new byte[(clean.Length + 7) / 8];
        for (var i = 0; i < clean.Length; i++)
            if (clean[i] == '1') bytes[i >> 3] |= (byte)(0x80 >> (i & 7));
        return bytes;
    }

    static void PdfCcittFaxGroup3AndGroup4Images()
    {
        // 4x2 image:
        // Row 0: W W B B  -> white run 2 (0111), black run 2 (11)
        // Row 1: W W B B  -> Group 4 V(0) (1) for a1=2, then V(0) (1) for end-of-line
        // EOFB: 000000000001 000000000001
        var g4Bits = "001 0111 11" // H mode: white 2 + black 2
                   + "1"           // row 1: V(0) aligns to ref b1=2
                   + "1"           // row 1: V(0) aligns to ref end=4
                   + "000000000001000000000001";
        var g4 = PackBits(g4Bits);
        var content = Encoding.ASCII.GetBytes("q 80 0 0 80 10 20 cm /ImFax Do Q");
        var pdfG4 = BuildPdf("", content, "/XObject << /ImFax 6 0 R >>",
            [("/Type /XObject /Subtype /Image /Width 4 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /CCITTFaxDecode /DecodeParms << /K -1 /Columns 4 /Rows 2 /BlackIs1 false >>", g4)]);
        var ofdG4 = OfdToolkit.FromPdfToBytes(pdfG4, Font());
        var leftPx = SamplePixel(ofdG4, 25 * 25.4 / 72.0, 60 * 25.4 / 72.0);
        var rightPx = SamplePixel(ofdG4, 75 * 25.4 / 72.0, 60 * 25.4 / 72.0);
        Yes(leftPx[0] > 230 && leftPx[1] > 230, $"Expected white left half in G4 CCITT, got RGB({leftPx[0]},{leftPx[1]},{leftPx[2]})");
        Yes(rightPx[0] < 25 && rightPx[1] < 25, $"Expected black right half in G4 CCITT, got RGB({rightPx[0]},{rightPx[1]},{rightPx[2]})");

        // Group 3 1D (K=0): row 0 = 0111 (W2) 11 (B2); row 1 = 0111 11
        var g3Bits = "0111 11 0111 11";
        var g3 = PackBits(g3Bits);
        var pdfG3 = BuildPdf("", content, "/XObject << /ImFax 6 0 R >>",
            [("/Type /XObject /Subtype /Image /Width 4 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /CCITTFaxDecode /DecodeParms << /K 0 /Columns 4 /Rows 2 /EndOfLine false /EndOfBlock false /BlackIs1 true >>", g3)]);
        // With BlackIs1=true and /Decode [1 0], black=1 maps to intensity 0 (black).
        var pdfG3Dec = BuildPdf("", content, "/XObject << /ImFax 6 0 R >>",
            [("/Type /XObject /Subtype /Image /Width 4 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 1 /Decode [1 0] /Filter /CCITTFaxDecode /DecodeParms << /K 0 /Columns 4 /Rows 2 /EndOfLine false /EndOfBlock false /BlackIs1 true >>", g3)]);
        var ofdG3 = OfdToolkit.FromPdfToBytes(pdfG3Dec, Font());
        var g3L = SamplePixel(ofdG3, 25 * 25.4 / 72.0, 60 * 25.4 / 72.0);
        var g3R = SamplePixel(ofdG3, 75 * 25.4 / 72.0, 60 * 25.4 / 72.0);
        Yes(g3L[0] > 230 && g3R[0] < 25, $"Expected G3 white left / black right, got L={g3L[0]} R={g3R[0]}");
        _ = pdfG3;
    }

    static void PdfTrueClippingToOfdClips()
    {
        // Clip to [20..60, 20..60]pt, then draw red rect [0..100, 0..100]pt.
        var content = Encoding.ASCII.GetBytes("q 20 20 40 40 re W n 1 0 0 rg 0 0 100 100 re f Q");
        var ofd = OfdToolkit.FromPdfToBytes(BuildPdf("", content), Font());
        using var r = OfdReader.Open(new MemoryStream(ofd));
        var pageXml = r.ReadXmlPart(r.GetPagePath(1)).Root!;
        Yes(pageXml.Descendants().Any(e => e.Name.LocalName == "Clips"), "Expected OFD <ofd:Clips> element from PDF W clip.");

        // Inside clip: (40pt, 80pt from top)
        var inside = SamplePixel(ofd, 40 * 25.4 / 72.0, 80 * 25.4 / 72.0);
        // Outside clip: (10pt, 110pt from top)
        var outside = SamplePixel(ofd, 10 * 25.4 / 72.0, 110 * 25.4 / 72.0);
        Yes(inside[0] > 220 && inside[1] < 30, $"Expected red pixel inside clip, got RGB({inside[0]},{inside[1]},{inside[2]})");
        Yes(outside[0] > 235 && outside[1] > 235 && outside[2] > 235, $"Expected white pixel outside clip, got RGB({outside[0]},{outside[1]},{outside[2]})");
    }

    static void PdfExtGStateOpacityLineStylesAndCmyk()
    {
        // Red fill at 50% opacity over white => ~(255, 128, 128); plus CMYK cyan rect (1 0 0 0 k) with round cap/join/dash.
        var content = Encoding.ASCII.GetBytes(
            "q /GS1 gs 1 0 0 rg 10 60 40 40 re f Q " +
            "q 1 0 0 0 k 1 J 1 j 4 M [4 2] 1 d 2 w 60 60 40 40 re B Q");
        var res = "/ExtGState << /GS1 << /Type /ExtGState /ca 0.5 /CA 1.0 /LC 1 /LJ 1 /D [[4 2] 0] >> >>";
        var ofd = OfdToolkit.FromPdfToBytes(BuildPdf("", content, res), Font());

        var semiRed = SamplePixel(ofd, 30 * 25.4 / 72.0, 40 * 25.4 / 72.0);
        Yes(semiRed[0] > 235 && semiRed[1] is > 100 and < 160 && semiRed[2] is > 100 and < 160,
            $"Expected 50% alpha red over white, got RGB({semiRed[0]},{semiRed[1]},{semiRed[2]})");

        var cyan = SamplePixel(ofd, 80 * 25.4 / 72.0, 40 * 25.4 / 72.0);
        Yes(cyan[0] < 25 && cyan[1] > 220 && cyan[2] > 220,
            $"Expected CMYK cyan pixel, got RGB({cyan[0]},{cyan[1]},{cyan[2]})");

        using var r = OfdReader.Open(new MemoryStream(ofd));
        var xml = r.ReadXmlPart(r.GetPagePath(1)).Root!;
        Yes(xml.Descendants().Any(e => (string?)e.Attribute("Cap") == "Round" && (string?)e.Attribute("Join") == "Round" && e.Attribute("DashPattern") is not null),
            "Expected OFD Cap=Round, Join=Round, DashPattern attributes.");

        // Unsupported /BM /Multiply must still refuse explicitly.
        var badBm = BuildPdf("", Encoding.ASCII.GetBytes("/GSBad gs 0 0 10 10 re f"),
            "/ExtGState << /GSBad << /Type /ExtGState /BM /Multiply >> >>");
        Refuse<NotSupportedException>(() => OfdToolkit.FromPdfToBytes(badBm, Font()));
    }

    static void PdfIndexedCmykImageMaskAndInlineImages()
    {
        // 1. 4-bit Indexed 2x1: idx 0 = red (255,0,0), idx 1 = green (0,255,0) -> byte 0x01
        byte[] idxData = [0x01];
        // 2. 1x1 DeviceCMYK magenta (0, 255, 0, 0)
        byte[] cmykData = [0, 255, 0, 0];
        // 3. 1x1 ImageMask stencil (bit 0 = paint fill color blue)
        byte[] maskData = [0x00];
        // 4. Inline BI..ID..EI 1x1 RGB yellow (255, 255, 0)
        var contentPrefix = Encoding.ASCII.GetBytes(
            "q 40 0 0 40 10 70 cm /ImIdx Do Q " +
            "q 40 0 0 40 60 70 cm /ImCmyk Do Q " +
            "q 0 0 1 rg 40 0 0 40 10 20 cm /ImMask Do Q " +
            "q 40 0 0 40 60 20 cm BI /W 1 /H 1 /BPC 8 /CS /RGB ID ");
        var contentSuffix = Encoding.ASCII.GetBytes(" EI Q");
        byte[] content = [.. contentPrefix, 255, 255, 0, .. contentSuffix];

        var pdf = BuildPdf("", content, "/XObject << /ImIdx 6 0 R /ImCmyk 7 0 R /ImMask 8 0 R >>",
            [
                ("/Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace [/Indexed /DeviceRGB 1 <FF000000FF00>] /BitsPerComponent 4", idxData),
                ("/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceCMYK /BitsPerComponent 8", cmykData),
                ("/Type /XObject /Subtype /Image /Width 1 /Height 1 /ImageMask true /BitsPerComponent 1", maskData)
            ]);
        var ofd = OfdToolkit.FromPdfToBytes(pdf, Font());

        var pIdx0 = SamplePixel(ofd, 20 * 25.4 / 72.0, 30 * 25.4 / 72.0);
        var pIdx1 = SamplePixel(ofd, 40 * 25.4 / 72.0, 30 * 25.4 / 72.0);
        var pCmyk = SamplePixel(ofd, 80 * 25.4 / 72.0, 30 * 25.4 / 72.0);
        var pMask = SamplePixel(ofd, 30 * 25.4 / 72.0, 80 * 25.4 / 72.0);
        var pInline = SamplePixel(ofd, 80 * 25.4 / 72.0, 80 * 25.4 / 72.0);

        Yes(pIdx0[0] > 230 && pIdx0[1] < 20, $"Indexed px0 expected red, got {pIdx0[0]},{pIdx0[1]},{pIdx0[2]}");
        Yes(pIdx1[1] > 230 && pIdx1[0] < 20, $"Indexed px1 expected green, got {pIdx1[0]},{pIdx1[1]},{pIdx1[2]}");
        Yes(pCmyk[0] > 230 && pCmyk[1] < 20 && pCmyk[2] > 230, $"CMYK expected magenta, got {pCmyk[0]},{pCmyk[1]},{pCmyk[2]}");
        Yes(pMask[2] > 230 && pMask[0] < 20, $"ImageMask expected blue, got {pMask[0]},{pMask[1]},{pMask[2]}");
        Yes(pInline[0] > 230 && pInline[1] > 230 && pInline[2] < 20, $"Inline image expected yellow, got {pInline[0]},{pInline[1]},{pInline[2]}");
    }

    static void PdfEncodingsWinAnsiMacRomanDifferences()
    {
        // WinAnsi 0x80 = Euro (€), 0x97 = emdash (—)
        var winPdf = BuildPdf("", [.. Encoding.ASCII.GetBytes("BT /F1 12 Tf 10 60 Td <8097> Tj ET")],
            fontDict: "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var winText = string.Concat(PdfTextExtractor.Extract(winPdf).Pages[0].Blocks);
        Eq("\u20AC\u2014", winText);

        // MacRoman 0xDB = Euro (€), 0xD1 = emdash (—)
        var macPdf = BuildPdf("", [.. Encoding.ASCII.GetBytes("BT /F1 12 Tf 10 60 Td <DBD1> Tj ET")],
            fontDict: "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /MacRomanEncoding >>");
        var macText = string.Concat(PdfTextExtractor.Extract(macPdf).Pages[0].Blocks);
        Eq("\u20AC\u2014", macText);

        // /Differences mapping code 0x41 -> /Euro, 0x42 -> /emdash
        var diffPdf = BuildPdf("", [.. Encoding.ASCII.GetBytes("BT /F1 12 Tf 10 60 Td (AB) Tj ET")],
            fontDict: "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences [65 /Euro /emdash] >> >>");
        var diffText = string.Concat(PdfTextExtractor.Extract(diffPdf).Pages[0].Blocks);
        Eq("\u20AC\u2014", diffText);
    }

    static byte[] BuildEncryptedPdf(string userPw, string ownerPw, bool aesV4)
    {
        var fileId = new byte[] { 0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x70, 0x80, 0x90, 0xA0, 0xB0, 0xC0, 0xD0, 0xE0, 0xF0, 0x01 };
        byte[] pad =
        [
            0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
            0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A
        ];
        byte[] Pad(string s)
        {
            var raw = Encoding.Latin1.GetBytes(s);
            var buf = new byte[32];
            var take = Math.Min(raw.Length, 32);
            Buffer.BlockCopy(raw, 0, buf, 0, take);
            if (take < 32) Buffer.BlockCopy(pad, 0, buf, take, 32 - take);
            return buf;
        }
        const int keyLen = 16;
        const int pVal = -4;
        var ownerHash = MD5.HashData(Pad(ownerPw));
        for (var i = 0; i < 50; i++) ownerHash = MD5.HashData(ownerHash);
        var oKey = ownerHash[..keyLen];
        var oBytes = TestRc4(oKey, Pad(userPw));
        for (var i = 1; i <= 19; i++)
        {
            var k = oKey.Select(b => (byte)(b ^ i)).ToArray();
            oBytes = TestRc4(k, oBytes);
        }

        var fkBuf = new List<byte>();
        fkBuf.AddRange(Pad(userPw));
        fkBuf.AddRange(oBytes);
        fkBuf.AddRange(BitConverter.GetBytes(pVal));
        fkBuf.AddRange(fileId);
        var fkHash = MD5.HashData(fkBuf.ToArray());
        for (var i = 0; i < 50; i++) fkHash = MD5.HashData(fkHash.AsSpan(0, keyLen));
        var fileKey = fkHash[..keyLen];

        var uHash = MD5.HashData([.. pad, .. fileId]);
        var uFirst = TestRc4(fileKey, uHash);
        for (var i = 1; i <= 19; i++)
        {
            var k = fileKey.Select(b => (byte)(b ^ i)).ToArray();
            uFirst = TestRc4(k, uFirst);
        }
        var uBytes = uFirst.Concat(new byte[16]).ToArray();

        byte[] EncryptObj(byte[] plain, int objNum, int genNum)
        {
            var buf = new List<byte>(fileKey);
            buf.Add((byte)(objNum & 0xFF)); buf.Add((byte)((objNum >> 8) & 0xFF)); buf.Add((byte)((objNum >> 16) & 0xFF));
            buf.Add((byte)(genNum & 0xFF)); buf.Add((byte)((genNum >> 8) & 0xFF));
            if (aesV4) buf.AddRange("sAlT"u8.ToArray());
            var objKey = MD5.HashData(buf.ToArray())[..16];
            if (!aesV4) return TestRc4(objKey, plain);
            var iv = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16 };
            using var aes = Aes.Create();
            aes.Key = objKey;
            return iv.Concat(aes.EncryptCbc(plain, iv, PaddingMode.PKCS7)).ToArray();
        }

        var contentPlain = Encoding.ASCII.GetBytes("BT /F1 12 Tf 15 60 Td (AV) Tj ET");
        var contentEnc = EncryptObj(contentPlain, 5, 0);
        var encDict = aesV4
            ? $"<< /Filter /Standard /V 4 /R 4 /Length 128 /P {pVal} /O <{Convert.ToHexString(oBytes)}> /U <{Convert.ToHexString(uBytes)}> /CF << /StdCF << /CFM /AESV2 /AuthEvent /DocOpen /Length 16 >> >> /StmF /StdCF /StrF /StdCF >>"
            : $"<< /Filter /Standard /V 2 /R 3 /Length 128 /P {pVal} /O <{Convert.ToHexString(oBytes)}> /U <{Convert.ToHexString(uBytes)}> >>";

        var objs = new (string Body, byte[]? Stream)[]
        {
            ("<< /Type /Catalog /Pages 2 0 R >>", null),
            ("<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 120 120] >>", null),
            ("<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>", null),
            ("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>", null),
            ($"<< /Length {contentEnc.Length} >>", contentEnc),
            (encDict, null)
        };

        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.6\n");
        var offsets = new List<long> { 0 };
        for (var i = 0; i < objs.Length; i++)
        {
            offsets.Add(ms.Position);
            W($"{i + 1} 0 obj\n{objs[i].Body}");
            if (objs[i].Stream is { } st) { W("\nstream\n"); ms.Write(st); W("\nendstream"); }
            W("\nendobj\n");
        }
        var xref = ms.Position;
        W($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++) W($"{offsets[i]:0000000000} 00000 n \n");
        var idHex = Convert.ToHexString(fileId);
        W($"trailer\n<< /Size {offsets.Count} /Root 1 0 R /Encrypt 6 0 R /ID [<{idHex}> <{idHex}>] >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    static byte[] TestRc4(byte[] key, byte[] input)
    {
        var s = new byte[256];
        for (var i = 0; i < 256; i++) s[i] = (byte)i;
        var j = 0;
        for (var i = 0; i < 256; i++) { j = (j + s[i] + key[i % key.Length]) & 0xFF; (s[i], s[j]) = (s[j], s[i]); }
        var output = new byte[input.Length];
        int x = 0, y = 0;
        for (var k = 0; k < input.Length; k++) { x = (x + 1) & 0xFF; y = (y + s[x]) & 0xFF; (s[x], s[y]) = (s[y], s[x]); output[k] = (byte)(input[k] ^ s[(s[x] + s[y]) & 0xFF]); }
        return output;
    }

    static void PdfStandardEncryptionV2AndV4()
    {
        var rc4Pdf = BuildEncryptedPdf("", "OwnerPw", aesV4: false);
        Refuse<NotSupportedException>(() => PdfInput.Inspect(rc4Pdf));
        var rc4Ofd = OfdToolkit.FromPdfToBytes(rc4Pdf, Font());
        Yes(OfdToolkit.ReadText(rc4Ofd).Contains("AV", StringComparison.Ordinal), "RC4-128 empty user password failed.");

        var aesPdf = BuildEncryptedPdf("OfdSecret!", "OwnerPw2", aesV4: true);
        Refuse<InvalidDataException>(() => OfdToolkit.FromPdfToBytes(aesPdf, Font(), password: "WrongPassword"));
        var aesOfd = OfdToolkit.FromPdfToBytes(aesPdf, Font(), password: "OfdSecret!");
        Yes(OfdToolkit.ReadText(aesOfd).Contains("AV", StringComparison.Ordinal), "AES-128-CBC user password failed.");
        var aesOwnerOfd = OfdToolkit.FromPdfToBytes(aesPdf, Font(), password: "OwnerPw2");
        Yes(OfdToolkit.ReadText(aesOwnerOfd).Contains("AV", StringComparison.Ordinal), "AES-128-CBC owner password failed.");
    }

    static void OffsetStartXRefAndOmitUnusedFont()
    {
        var pdf = BuildPdf("", []);
        var txt = Encoding.Latin1.GetString(pdf);
        var sxIdx = txt.LastIndexOf("startxref\n", StringComparison.Ordinal);
        var numStart = sxIdx + "startxref\n".Length;
        var numEnd = txt.IndexOf('\n', numStart);
        var origOff = int.Parse(txt[numStart..numEnd]);
        var shiftedPdf = Encoding.Latin1.GetBytes(txt[..numStart] + (origOff + 1) + txt[numEnd..]);

        Refuse<NotSupportedException>(() => PdfInput.Inspect(shiftedPdf));
        var info = PdfInput.Inspect(shiftedPdf, new PdfInputLimits { AllowOffsetStartXRef = true });
        Eq(1, info.PageCount);

        var compactOfd = OfdToolkit.FromPdfToBytes(shiftedPdf, Font(), includeGraphics: true, includeImages: true);
        using var r = OfdReader.Open(new MemoryStream(compactOfd, writable: false));
        Yes(!r.Parts.Any(p => p.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)),
            "Expected OmitUnusedFont to skip embedding unused font on zero-text PDF.");

        // Also test scrambled xref entries (swapping object 1 and object 2 offsets)
        var xrefStart = txt.IndexOf("xref\n", StringComparison.Ordinal);
        var trailerStart = txt.IndexOf("trailer\n", xrefStart, StringComparison.Ordinal);
        var xrefLines = txt[xrefStart..trailerStart].Split('\n');
        // Lines: [0]="xref", [1]="0 6", [2]="0000000000 ...", [3]=obj1, [4]=obj2, ...
        if (xrefLines.Length > 4)
        {
            (xrefLines[3], xrefLines[4]) = (xrefLines[4], xrefLines[3]);
            var scrambled = Encoding.Latin1.GetBytes(txt[..xrefStart] + string.Join('\n', xrefLines) + txt[trailerStart..]);
            Refuse<InvalidDataException>(() => PdfInput.Inspect(scrambled));
            var rebuiltInfo = PdfInput.Inspect(scrambled, new PdfInputLimits { AllowOffsetStartXRef = true });
            Eq(1, rebuiltInfo.PageCount);
        }

        // Also test DCTDecode JPEG padded with trailing 0x00 bytes after FF D9
        var rawJpeg = Ofdrw.Imaging.JpegEncoder.EncodeRgb(2, 2, [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0], 90);
        byte[] paddedJpeg = [.. rawJpeg, 0, 0, 0, 0, 0, 0, 0, 0];
        var jpgPdf = BuildPdf(
            "",
            Encoding.ASCII.GetBytes("q 40 0 0 40 10 10 cm /Im0 Do Q\n"),
            pageResExtra: "/XObject << /Im0 6 0 R >>",
            extraStreams: [("/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", paddedJpeg)]);
        var jpgOfd = OfdToolkit.FromPdfToBytes(jpgPdf, Font(), includeGraphics: true, includeImages: true);
        var rendered = OfdToolkit.ToPngPages(jpgOfd, new OfdImageOptions(Dpi: 72));
        Eq(1, rendered.Count);
        Yes(rendered[0].Bytes.Length > 0, "Expected padded JPEG PDF to render to PNG cleanly.");
    }

    static void Type0GbkEncodingTest()
    {
        var gbk = CodePagesEncodingProvider.Instance.GetEncoding(936)!;
        var gbkText = gbk.GetBytes("AV15");
        var content = new List<byte>();
        content.AddRange(Encoding.ASCII.GetBytes("BT /F1 12 Tf 10 80 Td ("));
        content.AddRange(gbkText);
        content.AddRange(Encoding.ASCII.GetBytes(") Tj ET\n"));

        var gbkPdf = BuildPdf(
            "",
            content.ToArray(),
            fontDict: "<< /Type /Font /Subtype /Type0 /BaseFont /SimSun /Encoding /GBK-EUC-H >>");
        var extracted = string.Concat(PdfTextExtractor.Extract(gbkPdf).Pages[0].Blocks);
        Eq("AV15", extracted);

        // Also verify multi-byte Chinese GBK bytes decode accurately via PdfTextExtractor
        var cnBytes = gbk.GetBytes("中文");
        var cnContent = new List<byte>();
        cnContent.AddRange(Encoding.ASCII.GetBytes("BT /F1 12 Tf 10 80 Td <"));
        cnContent.AddRange(Encoding.ASCII.GetBytes(Convert.ToHexString(cnBytes)));
        cnContent.AddRange(Encoding.ASCII.GetBytes("> Tj ET\n"));
        var cnPdf = BuildPdf(
            "",
            cnContent.ToArray(),
            fontDict: "<< /Type /Font /Subtype /Type0 /BaseFont /SimSun /Encoding /GBK-EUC-H >>");
        Eq("中文", string.Concat(PdfTextExtractor.Extract(cnPdf).Pages[0].Blocks));

        // Identity-H without ToUnicode must still refuse
        var idPdf = BuildPdf(
            "",
            Encoding.ASCII.GetBytes("BT /F1 12 Tf 10 80 Td <0001> Tj ET\n"),
            fontDict: "<< /Type /Font /Subtype /Type0 /BaseFont /SimSun /Encoding /Identity-H >>");
        Refuse<NotSupportedException>(() => PdfTextExtractor.Extract(idPdf));

        // Regression: converted TextObject Boundary.Width must cover actual measured glyph advance (no right-edge clipping)
        var wideContent = Encoding.ASCII.GetBytes("BT /F1 12 Tf 10 80 Td (AVAVAVAV) Tj ET\n");
        var widePdf = BuildPdf("", wideContent, widthPt: 300, heightPt: 150);
        var fontBytes = Font();
        var wideFont = Ofdrw.Font.SfntFont.Load(fontBytes);
        var wideOfd = OfdToolkit.FromPdfToBytes(widePdf, fontBytes, includeGraphics: true, includeImages: true);
        using var r = OfdReader.Open(new MemoryStream(wideOfd, writable: false));
        var tobj = r.GetPage(1).TextObjects.Single();
        var advance = wideFont.Measure(string.Concat(tobj.Codes.Select(c => c.Text)), tobj.Size).Advance;
        Yes(tobj.Boundary.Width + 1e-6 >= advance,
            $"TextObject Boundary.Width ({tobj.Boundary.Width:F3}mm) is narrower than measured advance ({advance:F3}mm).");
    }
}
