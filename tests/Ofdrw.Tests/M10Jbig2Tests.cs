using System.Buffers.Binary;
using System.Text;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Net;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class M10Jbig2Tests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("M10: Generic MMR (Group4/T.6) sequential and random-access decode with exact zero-error pixels", GenericMmrExact),
        ("M10: Generic arithmetic templates 0..3 with and without TPGDON decode with exact zero-error pixels", GenericArithmeticExact),
        ("M10: Symbol dictionary + text region (OR/XOR/REPLACE) and refinement region (templates 0/1 + TPGRON)", SymbolTextAndRefinementExact),
        ("M10: Pattern dictionary + halftone region decode with Gray-coded bit planes", HalftoneExact),
        ("M10: Malformed headers, forward/cyclic segment refs, and bomb dimensions are rejected before allocation", BudgetAndMalformedRefusal),
        ("M10: End-to-end OFD embedding JB2 renders PNG/PDF and PDF /JBIG2Decode with JBIG2Globals converts to OFD/PNG", EndToEndOfdAndPdfJbig2Decode)
    ];

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected '{expected}'; actual '{actual}'"); }

    static void Refuse(Action action, string msg)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { return; }
        throw new Exception(msg);
    }

    static void AssertExact(Jbig2Bitmap expected, DecodedJbig2 actual, string label)
    {
        Eq(expected.Width, actual.Width);
        Eq(expected.Height, actual.Height);
        for (var y = 0; y < expected.Height; y++)
        for (var x = 0; x < expected.Width; x++)
        {
            var eVal = expected.Get(x, y) != 0 ? (byte)0 : (byte)255;
            var aVal = actual.Rgba[(y * actual.Width + x) * 4];
            if (aVal != eVal)
                throw new Exception($"{label} mismatch at ({x},{y}): expected {eVal}, got {aVal}");
        }
    }

    static Jbig2Bitmap SamplePattern(int w, int h)
    {
        var bmp = new Jbig2Bitmap(w, h);
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            // Mix of horizontal stripes (exercises TPGDON), diagonals, and border frame
            bool black = y == 0 || y == h - 1 || x == 0 || x == w - 1
                || (y is >= 3 and <= 6 && x >= 4 && x <= w - 5)
                || (y > 8 && ((x + y) % 5 == 0));
            bmp.Set(x, y, black ? 1 : 0);
        }
        return bmp;
    }

    static void GenericMmrExact()
    {
        var bmp = SamplePattern(28, 20);
        // Sequential with EOFB
        var seqWithEofb = Jbig2Encoder.WrapStandaloneFile([
            (0, 48, [], 1, Jbig2Encoder.PageInfoPayload(bmp.Width, bmp.Height)),
            (1, 38, [], 1, Jbig2Encoder.EncodeGenericMmrPayload(bmp, includeEofb: true)),
            (2, 49, [], 1, []),
            (3, 51, [], 0, [])
        ], sequential: true);
        Eq("JB2", EncodedImageFormat.Detect(seqWithEofb));
        AssertExact(bmp, Jbig2Decoder.Decode(seqWithEofb), "MMR-Seq-EOFB");

        // Random-access without EOFB
        var randNoEofb = Jbig2Encoder.WrapStandaloneFile([
            (0, 48, [], 1, Jbig2Encoder.PageInfoPayload(bmp.Width, bmp.Height)),
            (1, 38, [], 1, Jbig2Encoder.EncodeGenericMmrPayload(bmp, includeEofb: false)),
            (2, 49, [], 1, []),
            (3, 51, [], 0, [])
        ], sequential: false);
        AssertExact(bmp, Jbig2Decoder.Decode(randNoEofb), "MMR-Random-NoEOFB");
    }

    static void GenericArithmeticExact()
    {
        var bmp = SamplePattern(24, 18);
        for (var template = 0; template <= 3; template++)
        foreach (var tpgdon in new[] { false, true })
        {
            var file = Jbig2Encoder.WrapStandaloneFile([
                (0, 48, [], 1, Jbig2Encoder.PageInfoPayload(bmp.Width, bmp.Height)),
                (1, 38, [], 1, Jbig2Encoder.EncodeGenericArithmeticPayload(bmp, template, tpgdon)),
                (2, 49, [], 1, []),
                (3, 51, [], 0, [])
            ]);
            AssertExact(bmp, Jbig2Decoder.Decode(file), $"GenArith-T{template}-TPGDON{tpgdon}");
        }
    }

    static void SymbolTextAndRefinementExact()
    {
        // Build two crisp 6x8 glyphs: 'H' and 'O'
        var gH = new Jbig2Bitmap(6, 8);
        for (var y = 0; y < 8; y++) { gH.Set(0, y, 1); gH.Set(5, y, 1); if (y == 3) for (var x = 0; x < 6; x++) gH.Set(x, y, 1); }
        var gO = new Jbig2Bitmap(6, 8);
        for (var y = 0; y < 8; y++)
        for (var x = 0; x < 6; x++)
            if (x == 0 || x == 5 || y == 0 || y == 7) gO.Set(x, y, 1);

        var symbols = new[] { gH, gO };
        var symDict = Jbig2Encoder.EncodeSymbolDictionaryPayload(symbols, template: 0);

        foreach (var combOp in new[] { Jbig2CombOp.Or, Jbig2CombOp.Xor })
        {
            var pageW = 32;
            var pageH = 24;
            // Include overlapping pair (0,10,2) and (1,12,2) so OR and XOR produce distinct pixels.
            var instances = new (int SymId, int X, int Y)[]
            {
                (0, 2, 2), (0, 10, 2), (1, 12, 2),
                (1, 4, 13), (0, 10, 13)
            };
            var expected = new Jbig2Bitmap(pageW, pageH);
            foreach (var inst in instances) expected.Combine(symbols[inst.SymId], inst.X, inst.Y, combOp);

            var textPayload = Jbig2Encoder.EncodeTextRegionPayload(pageW, pageH, symbols, instances, combOp);
            var file = Jbig2Encoder.WrapStandaloneFile([
                (0, 0, [], 0, symDict),
                (1, 48, [], 1, Jbig2Encoder.PageInfoPayload(pageW, pageH)),
                (2, 6, [0], 1, textPayload),
                (3, 49, [], 1, []),
                (4, 51, [], 0, [])
            ]);
            AssertExact(expected, Jbig2Decoder.Decode(file), $"TextRegion-{combOp}");
        }

        // Verify 3-bit region-to-page REPLACE overwrites black page background (defaultPixel: 1) with white pixels.
        {
            const int pageW = 32, pageH = 24;
            var instances = new (int SymId, int X, int Y)[] { (0, 2, 2), (1, 12, 2) };
            var expected = new Jbig2Bitmap(pageW, pageH, defaultPixel: 1);
            var regionBmp = new Jbig2Bitmap(pageW, pageH);
            foreach (var inst in instances) regionBmp.Combine(symbols[inst.SymId], inst.X, inst.Y, Jbig2CombOp.Or);
            expected.Combine(regionBmp, 0, 0, Jbig2CombOp.Replace);

            var textPayload = Jbig2Encoder.EncodeTextRegionPayload(pageW, pageH, symbols, instances, Jbig2CombOp.Or);
            // Override region header combOp byte (offset 16) to REPLACE (4).
            textPayload[16] = (byte)Jbig2CombOp.Replace;
            var file = Jbig2Encoder.WrapStandaloneFile([
                (0, 0, [], 0, symDict),
                (1, 48, [], 1, Jbig2Encoder.PageInfoPayload(pageW, pageH, defaultPixel: 1)),
                (2, 6, [0], 1, textPayload),
                (3, 49, [], 1, []),
                (4, 51, [], 0, [])
            ]);
            AssertExact(expected, Jbig2Decoder.Decode(file), "TextRegion-RegionReplaceOnBlackPage");
        }

        // Refinement region (templates 0 and 1, with and without TPGRON)
        var refBmp = SamplePattern(18, 14);
        var target = new Jbig2Bitmap(18, 14);
        Array.Copy(refBmp.Pixels, target.Pixels, refBmp.Pixels.Length);
        target.Set(5, 5, target.Get(5, 5) ^ 1);
        target.Set(12, 9, target.Get(12, 9) ^ 1);
        target.Set(2, 11, target.Get(2, 11) ^ 1);

        foreach (var tmpl in new[] { 0, 1 })
        foreach (var tpgron in new[] { false, true })
        {
            var file = Jbig2Encoder.WrapStandaloneFile([
                (0, 48, [], 1, Jbig2Encoder.PageInfoPayload(18, 14)),
                (1, 36, [], 1, Jbig2Encoder.EncodeGenericArithmeticPayload(refBmp, template: 1)), // intermediate ref bitmap
                (2, 42, [1], 1, Jbig2Encoder.EncodeRefinementPayload(target, refBmp, tmpl, tpgron)),
                (3, 49, [], 1, []),
                (4, 51, [], 0, [])
            ]);
            AssertExact(target, Jbig2Decoder.Decode(file), $"Refine-T{tmpl}-TPGRON{tpgron}");
        }
    }

    static void HalftoneExact()
    {
        // 4 square 4x4 halftone patterns of increasing density
        var p0 = new Jbig2Bitmap(4, 4);
        var p1 = new Jbig2Bitmap(4, 4); p1.Set(0, 0, 1); p1.Set(2, 2, 1);
        var p2 = new Jbig2Bitmap(4, 4);
        for (var y = 0; y < 4; y++) for (var x = 0; x < 4; x++) if (((x + y) & 1) == 0) p2.Set(x, y, 1);
        var p3 = new Jbig2Bitmap(4, 4, defaultPixel: 1);
        var patterns = new[] { p0, p1, p2, p3 };

        var grid = new int[,]
        {
            { 0, 1, 2, 3 },
            { 3, 2, 1, 0 },
            { 1, 3, 0, 2 }
        };
        const int w = 16, h = 12;
        var expected = new Jbig2Bitmap(w, h);
        for (var mg = 0; mg < 3; mg++)
        for (var ng = 0; ng < 4; ng++)
            expected.Combine(patterns[grid[mg, ng]], ng * 4, mg * 4, Jbig2CombOp.Or);

        var file = Jbig2Encoder.WrapStandaloneFile([
            (0, 16, [], 0, Jbig2Encoder.EncodePatternDictionaryPayload(patterns, template: 1)),
            (1, 48, [], 1, Jbig2Encoder.PageInfoPayload(w, h)),
            (2, 22, [0], 1, Jbig2Encoder.EncodeHalftoneRegionPayload(w, h, 4, 4, grid, patterns.Length, template: 1)),
            (3, 49, [], 1, []),
            (4, 51, [], 0, [])
        ]);
        AssertExact(expected, Jbig2Decoder.Decode(file), "Halftone");
    }

    static void BudgetAndMalformedRefusal()
    {
        Refuse(() => Jbig2Decoder.Decode([0x00, 0x01, 0x02, 0x03]), "Invalid JB2 signature must fail.");

        // Bomb page dimensions 65535 x 65535
        var bomb = Jbig2Encoder.WrapStandaloneFile([
            (0, 48, [], 1, Jbig2Encoder.PageInfoPayload(65535, 65535)),
            (1, 51, [], 0, [])
        ]);
        Refuse(() => Jbig2Decoder.Decode(bomb), "Bomb JBIG2 page dimensions must fail before allocation.");

        // Forward/cyclic reference: segment 0 referring to segment 0
        using (var ms = new MemoryStream())
        {
            ms.Write(Jbig2Decoder.FileSignature);
            ms.WriteByte(0x01);
            ms.Write([0, 0, 0, 1]); // page count = 1
            ms.Write([0, 0, 0, 0]); // segNum = 0
            ms.WriteByte(6);        // Immediate Text Region
            ms.WriteByte(1 << 5);   // 1 ref
            ms.WriteByte(0);        // ref = 0 (self/cyclic!)
            ms.WriteByte(1);        // pageAssoc
            ms.Write([0, 0, 0, 0]); // dataLen = 0
            Refuse(() => Jbig2Decoder.Decode(ms.ToArray()), "Cyclic/forward segment ref must fail.");
        }

        // Truncated segment payload
        var truncated = Jbig2Encoder.WrapStandaloneFile([
            (0, 48, [], 1, Jbig2Encoder.PageInfoPayload(16, 16)),
            (1, 51, [], 0, [])
        ]);
        Refuse(() => Jbig2Decoder.Decode(truncated.AsSpan(0, truncated.Length - 10)), "Truncated JB2 must fail.");
    }

    static void EndToEndOfdAndPdfJbig2Decode()
    {
        var gBox = new Jbig2Bitmap(6, 6);
        for (var y = 0; y < 6; y++) for (var x = 0; x < 6; x++) if (x == 0 || x == 5 || y == 0 || y == 5) gBox.Set(x, y, 1);
        var gFill = new Jbig2Bitmap(6, 6, defaultPixel: 1);
        var symbols = new[] { gBox, gFill };

        const int w = 24, h = 16;
        var expected = new Jbig2Bitmap(w, h);
        var instances = new (int SymId, int X, int Y)[] { (0, 2, 5), (1, 10, 5), (0, 18, 5) };
        foreach (var inst in instances) expected.Combine(symbols[inst.SymId], inst.X, inst.Y, Jbig2CombOp.Or);

        // 1. Standalone JB2 embedded in OFD -> render PNG & export PDF
        var standalone = Jbig2Encoder.WrapStandaloneFile([
            (0, 0, [], 0, Jbig2Encoder.EncodeSymbolDictionaryPayload(symbols)),
            (1, 48, [], 1, Jbig2Encoder.PageInfoPayload(w, h)),
            (2, 6, [0], 1, Jbig2Encoder.EncodeTextRegionPayload(w, h, symbols, instances)),
            (3, 49, [], 1, []),
            (4, 51, [], 0, [])
        ]);
        var doc = new FixedDocumentBuilder(new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "JB2 Test"), new Box(0, 0, 60, 40));
        var imgId = doc.AddEncodedImage(standalone, "JB2");
        doc.AddPage().AddImage(imgId, new Box(6, 4, 48, 32));
        using var ofdMs = new MemoryStream();
        doc.Write(ofdMs);
        using (var reader = OfdReader.Open(new MemoryStream(ofdMs.ToArray(), writable: false)))
        {
            var raster = PageRasterizer.Render(reader, 1, 60, 40);
            // Center (30,20) hits filled black glyph gFill (10..15, 5..10 scaled 2x -> 20..30, 10..20)
            var ci = (20 * 60 + 30) * 3;
            Yes(raster[ci] < 30 && raster[ci + 1] < 30 && raster[ci + 2] < 30,
                $"Expected black filled glyph at center, got ({raster[ci]},{raster[ci + 1]},{raster[ci + 2]})");
            var pdf = PdfExporter.Build(reader);
            Yes(pdf.Length > 200, "Expected valid PDF export from JB2 OFD.");
        }

        // 2. Embedded PDF /JBIG2Decode with /DecodeParms << /JBIG2Globals 6 0 R >> -> PdfOfdConverter -> OFD -> PNG
        var globals = Jbig2Encoder.BuildStream([(0, 0, [], 0, Jbig2Encoder.EncodeSymbolDictionaryPayload(symbols))]);
        var pageJb2 = Jbig2Encoder.BuildStream([
            (1, 48, [], 1, Jbig2Encoder.PageInfoPayload(w, h)),
            (2, 6, [0], 1, Jbig2Encoder.EncodeTextRegionPayload(w, h, symbols, instances)),
            (3, 49, [], 1, [])
        ]);
        var direct = Jbig2Decoder.DecodeEmbedded(pageJb2, globals);
        AssertExact(expected, direct, "Embedded-JB2-Globals");

        var pageStream = Encoding.ASCII.GetBytes("q 48 0 0 32 6 4 cm /Im1 Do Q");
        var objs = new List<byte[]>
        {
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 60 40] >>"),
            Encoding.ASCII.GetBytes("<< /Type /Page /Parent 2 0 R /Resources << /XObject << /Im1 5 0 R >> >> /Contents 4 0 R >>"),
            Encoding.ASCII.GetBytes($"<< /Length {pageStream.Length} >>\nstream\n").Concat(pageStream).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray(),
            Encoding.ASCII.GetBytes($"<< /Type /XObject /Subtype /Image /Width {w} /Height {h} /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /JBIG2Decode /DecodeParms << /JBIG2Globals 6 0 R >> /Length {pageJb2.Length} >>\nstream\n").Concat(pageJb2).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray(),
            Encoding.ASCII.GetBytes($"<< /Length {globals.Length} >>\nstream\n").Concat(globals).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray()
        };
        var pdfBytes = BuildBinaryPdf(objs);
        var font = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));
        var conv = PdfOfdConverter.Convert(pdfBytes, font, new PdfOfdConversionOptions(IncludeGraphics: true, IncludeImages: true));
        using var outMs = new MemoryStream();
        conv.Package.Write(outMs);
        var pngs = OfdToolkit.ToPngPages(outMs.ToArray(), new OfdImageOptions(Dpi: 72));
        Eq(1, pngs.Count);
        Yes(pngs[0].Bytes.Length > 100, "Expected rendered PNG from /JBIG2Decode PDF->OFD.");
    }

    static byte[] BuildBinaryPdf(IReadOnlyList<byte[]> objects)
    {
        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.4\n");
        var offs = new List<long> { 0 };
        for (var i = 0; i < objects.Count; i++)
        {
            offs.Add(ms.Position);
            W($"{i + 1} 0 obj\n");
            ms.Write(objects[i]);
            W("\nendobj\n");
        }
        var xref = ms.Position;
        W($"xref\n0 {offs.Count}\n0000000000 65535 f \n");
        for (var i = 1; i < offs.Count; i++) W($"{offs[i]:D10} 00000 n \n");
        W($"trailer\n<< /Size {offs.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }
}
