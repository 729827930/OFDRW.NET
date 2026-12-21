using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Graphics;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class PdfFontFidelityTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SfntFontCollection strips optional EBDT/EBLC only when opted in and stays subsettable", BitmapStrippingOptIn),
        ("GBK-escaped PDF BaseFont names decode cleanly with bold and italic metadata", GbkBaseFontDecoding),
        ("Multi-font PDF conversion deduplicates shared fonts, applies Weight/Italic/synthetic bold and round-trips", MultiFontWeightAndRoundTrip),
        ("PDF embedded FontFile2 stream is extracted and falls back gracefully when glyphs are missing", EmbeddedFontFile2AndFallback),
        ("Text rendering mode 2 Tr marks PDF text runs bold with Weight 700", TextRenderingModeBold),
        ("Identical images across PDF pages are deduplicated to one shared ResourceID", CrossPageImageDeduplication)
    ];

    static byte[] WideFont() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));
    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected '{expected}'; actual '{actual}'"); }
    static void Yes(bool value, string message = "Font fidelity assertion failed") { if (!value) throw new Exception(message); }
    static void Refuse(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is NotSupportedException or InvalidDataException) { return; }
        throw new Exception("Expected NotSupportedException or InvalidDataException");
    }

    static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    static uint Checksum(ReadOnlySpan<byte> data, bool head = false)
    {
        uint sum = 0;
        for (var i = 0; i < data.Length; i += 4)
        {
            if (head && i == 8) continue;
            uint val = 0;
            for (var j = 0; j < 4; j++) val = (val << 8) | (i + j < data.Length ? data[i + j] : 0u);
            sum = unchecked(sum + val);
        }
        return sum;
    }

    static byte[] AddTable(byte[] sfnt, string tag, byte[] payload)
    {
        var count = BinaryPrimitives.ReadUInt16BigEndian(sfnt.AsSpan(4));
        var list = new List<(string Tag, byte[] Data)>();
        for (var i = 0; i < count; i++)
        {
            var at = 12 + 16 * i;
            var t = Encoding.ASCII.GetString(sfnt, at, 4);
            var off = (int)BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(at + 8));
            var len = (int)BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(at + 12));
            var data = sfnt.AsSpan(off, len).ToArray();
            if (t == "head") Array.Clear(data, 8, 4);
            list.Add((t, data));
        }
        list.Add((tag, payload));
        list.Sort((a, b) => string.CompareOrdinal(a.Tag, b.Tag));
        var outSize = 12 + 16 * list.Count + list.Sum(x => (x.Data.Length + 3) & ~3);
        var output = new byte[outSize];
        BinaryPrimitives.WriteUInt32BigEndian(output, BinaryPrimitives.ReadUInt32BigEndian(sfnt));
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4), (ushort)list.Count);
        var power = 1; ushort selector = 0; while (power * 2 <= list.Count) { power *= 2; selector++; }
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(6), (ushort)(16 * power));
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(8), selector);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(10), (ushort)(16 * list.Count - 16 * power));
        var cursor = 12 + 16 * list.Count; var headOff = -1;
        for (var i = 0; i < list.Count; i++)
        {
            var (t, d) = list[i]; var at = 12 + 16 * i;
            Encoding.ASCII.GetBytes(t, output.AsSpan(at, 4));
            d.CopyTo(output, cursor);
            if (t == "head") headOff = cursor;
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at + 4), Checksum(d));
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at + 8), (uint)cursor);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at + 12), (uint)d.Length);
            cursor = (cursor + d.Length + 3) & ~3;
        }
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(headOff + 8), unchecked(0xB1B0AFBAu - Checksum(output)));
        return output;
    }

    static byte[] WrapTtc(params byte[][] sfnts)
    {
        var header = 12 + 4 * sfnts.Length;
        var total = header + sfnts.Sum(f => f.Length);
        var output = new byte[total];
        BinaryPrimitives.WriteUInt32BigEndian(output, 0x74746366u);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(4), 0x00010000u);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(8), (uint)sfnts.Length);
        var cursor = header;
        for (var i = 0; i < sfnts.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(12 + 4 * i), (uint)cursor);
            var f = sfnts[i];
            f.CopyTo(output, cursor);
            var nt = BinaryPrimitives.ReadUInt16BigEndian(f.AsSpan(4));
            for (var j = 0; j < nt; j++)
            {
                var at = cursor + 12 + 16 * j;
                var rel = BinaryPrimitives.ReadUInt32BigEndian(output.AsSpan(at + 8));
                BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at + 8), (uint)(cursor + rel));
            }
            cursor += f.Length;
        }
        return output;
    }

    static HashSet<string> TableTags(byte[] sfnt)
    {
        var count = BinaryPrimitives.ReadUInt16BigEndian(sfnt.AsSpan(4));
        var tags = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < count; i++) tags.Add(Encoding.ASCII.GetString(sfnt, 12 + 16 * i, 4));
        return tags;
    }

    static byte[] BuildRawPdf(IReadOnlyList<byte[]> objects)
    {
        using var output = new MemoryStream();
        output.Write(Ascii("%PDF-1.4\n"));
        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Length);
            output.Write(Ascii($"{i + 1} 0 obj\n"));
            output.Write(objects[i]);
            output.Write(Ascii("\nendobj\n"));
        }
        var xref = output.Length;
        output.Write(Ascii($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n"));
        foreach (var off in offsets) output.Write(Ascii($"{off:D10} 00000 n \n"));
        output.Write(Ascii($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return output.ToArray();
    }

    static void BitmapStrippingOptIn()
    {
        var withBitmap = AddTable(AddTable(WideFont(), "EBDT", [1, 2, 3, 4]), "EBLC", [5, 6, 7, 8]);
        var ttc = WrapTtc(withBitmap);
        var collection = SfntFontCollection.Load(ttc);
        Refuse(() => collection.ExtractFace(0));
        var stripped = collection.ExtractFace(0, stripBitmapTables: true);
        var tags = TableTags(stripped);
        Yes(!tags.Contains("EBDT") && !tags.Contains("EBLC"), "Bitmap tables must be stripped.");
        Yes(tags.Contains("glyf"), "Vector glyf table must be retained.");
        Eq(0xB1B0AFBAu, Checksum(stripped));
        var loaded = collection.GetFont(0, stripBitmapTables: true);
        var gid = loaded.GetGlyphId('A');
        Yes(gid != 0, "Expected glyph A in stripped font.");
        Yes(loaded.GetOutline(gid).Commands.Count > 0, "Expected outlines in stripped font.");
        var sub = TtfSubsetter.Subset(stripped, [0, gid]);
        Yes(sub.FontBytes.Length > 0);
        // Standalone helper
        var strippedStandalone = SfntFontCollection.StripOptionalBitmapTables(withBitmap);
        Yes(!TableTags(strippedStandalone).Contains("EBDT"));
        Eq(0xB1B0AFBAu, Checksum(strippedStandalone));
        // Bitmap-only or variable font must still refuse
        var withFvar = WrapTtc(AddTable(WideFont(), "fvar", [0, 1, 0, 0]));
        Refuse(() => SfntFontCollection.Load(withFvar).ExtractFace(0, stripBitmapTables: true));
    }

    static void GbkBaseFontDecoding()
    {
        var content = "BT /F0 12 Tf 20 160 Td (A) Tj /F1 12 Tf 0 -20 Td (V) Tj /F2 12 Tf 0 -20 Td (A) Tj ET";
        var pdf = BuildRawPdf([
            Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Resources << /Font << /F0 4 0 R /F1 5 0 R /F2 6 0 R >> >> /Contents 7 0 R >>"),
            Ascii("<< /Type /Font /Subtype /TrueType /BaseFont /#CB#CE#CC#E5 /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /Font /Subtype /TrueType /BaseFont /#CB#CE#CC#E5,Bold /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+SimHei,Italic /Encoding /WinAnsiEncoding >>"),
            Ascii($"<< /Length {content.Length} >>\nstream\n{content}\nendstream")
        ]);
        var seen = new List<PdfFontReference>();
        _ = PdfOfdConverter.Convert(pdf, WideFont(), new PdfOfdConversionOptions
        {
            OmitUnusedFont = true,
            FontResolver = r => { seen.Add(r); return null; }
        });
        Eq(3, seen.Count);
        Eq("宋体", seen[0].FamilyName);
        Eq(false, seen[0].IsBold);
        Eq(false, seen[0].IsItalic);
        Eq("宋体", seen[1].FamilyName);
        Eq(true, seen[1].IsBold);
        Eq(700, seen[1].FontWeight);
        Eq("SimHei", seen[2].FamilyName);
        Eq(false, seen[2].IsBold); // SimHei is NOT bold
        Eq(true, seen[2].IsItalic);
    }

    static void MultiFontWeightAndRoundTrip()
    {
        var baseFont = WideFont();
        var boldDedicatedFont = AddTable(WideFont(), "meta", [0, 0, 0, 1]); // distinct bytes
        var content = "BT /F0 12 Tf 20 160 Td (A) Tj /F1 12 Tf 0 -20 Td (V) Tj /F2 12 Tf 0 -20 Td (A) Tj ET";
        var pdf = BuildRawPdf([
            Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Resources << /Font << /F0 4 0 R /F1 5 0 R /F2 6 0 R >> >> /Contents 7 0 R >>"),
            Ascii("<< /Type /Font /Subtype /TrueType /BaseFont /#CB#CE#CC#E5 /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /Font /Subtype /TrueType /BaseFont /#CB#CE#CC#E5,Bold /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /Font /Subtype /TrueType /BaseFont /DengXian,BoldItalic /Encoding /WinAnsiEncoding >>"),
            Ascii($"<< /Length {content.Length} >>\nstream\n{content}\nendstream")
        ]);
        var res = PdfOfdConverter.Convert(pdf, baseFont, new PdfOfdConversionOptions
        {
            OmitUnusedFont = true,
            FontResolver = r => r.FamilyName switch
            {
                "宋体" => new PdfResolvedFont(baseFont, "宋体", "SimSun", IsDedicatedBoldFace: false),
                "DengXian" => new PdfResolvedFont(boldDedicatedFont, "等线", "DengXian", IsDedicatedBoldFace: true, IsDedicatedItalicFace: true),
                _ => null
            }
        });
        using var ms = new MemoryStream();
        res.Package.Write(ms);
        ms.Position = 0;
        using var reader = OfdReader.Open(ms);
        var fontResources = reader.GetResources().Resources.Where(r => r.Descriptor.Kind == ResourceKind.Font).ToList();
        Eq(2, fontResources.Count); // /F0 and /F1 share identical bytes -> deduplicated to 1 font
        Yes(fontResources.Any(f => f.Descriptor.Font!.FontName == "宋体" && f.Descriptor.Font.FamilyName == "SimSun"));
        Yes(fontResources.Any(f => f.Descriptor.Font!.FontName == "等线" && f.Descriptor.Font.FamilyName == "DengXian"));
        var texts = reader.GetPage(1).TextObjects;
        Eq(3, texts.Count);
        // Regular SimSun
        Eq(null, texts[0].Weight);
        Eq(false, texts[0].Stroke);
        Eq(false, texts[0].Italic);
        // Default: Weight="700" with Fill-only (no forced Stroke double-bolding)
        Eq(700, texts[1].Weight);
        Eq(false, texts[1].Stroke);
        // Dedicated bold+italic DengXian
        Eq(700, texts[2].Weight);
        Eq(false, texts[2].Stroke);
        Eq(true, texts[2].Italic);
        // Round-trip through TextRegions, PageRasterizer, SvgPageExporter, PdfExporter
        var regions = reader.GetPageTextInRegion(1, new Box(0, 0, 200, 200));
        Eq(3, regions.Count);
        var pixels = PageRasterizer.Render(reader, 1, 200, 140);
        Yes(pixels.Length == 200 * 140 * 3);
        var svg = SvgPageExporter.Build(reader, 1);
        Yes(svg.Length > 0);
        var outPdf = PdfExporter.Build(reader);
        Yes(outPdf.Length > 0);

        // Opt-in SynthesizeBoldStroke adds a subtle stroke for non-dedicated bold fonts
        var optIn = PdfOfdConverter.Convert(pdf, baseFont, new PdfOfdConversionOptions
        {
            OmitUnusedFont = true,
            SynthesizeBoldStroke = true,
            FontResolver = r => r.FamilyName switch
            {
                "宋体" => new PdfResolvedFont(baseFont, "宋体", "SimSun", IsDedicatedBoldFace: false),
                "DengXian" => new PdfResolvedFont(boldDedicatedFont, "等线", "DengXian", IsDedicatedBoldFace: true, IsDedicatedItalicFace: true),
                _ => null
            }
        });
        using var msOpt = new MemoryStream();
        optIn.Package.Write(msOpt);
        msOpt.Position = 0;
        using var readerOpt = OfdReader.Open(msOpt);
        var optTexts = readerOpt.GetPage(1).TextObjects;
        Eq(700, optTexts[1].Weight);
        Eq(true, optTexts[1].Stroke);
        Yes((optTexts[1].Style?.LineWidth ?? 0) > 0);
        Eq(false, optTexts[2].Stroke);
        Yes(PageRasterizer.Render(readerOpt, 1, 200, 140).Length == 200 * 140 * 3);
        Yes(SvgPageExporter.Build(readerOpt, 1).Length > 0);
        Yes(PdfExporter.Build(readerOpt).Length > 0);
    }

    static byte[] Deflate(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true)) z.Write(raw);
        return ms.ToArray();
    }

    static void EmbeddedFontFile2AndFallback()
    {
        var embeddedFont = AddTable(WideFont(), "meta", [0, 0, 0, 2]);
        var fallbackFont = WideFont();
        var compressed = Deflate(embeddedFont);
        var content = "BT /F0 12 Tf 20 160 Td (A) Tj ET";
        using var streamObj = new MemoryStream();
        streamObj.Write(Ascii($"<< /Length {compressed.Length} /Length1 {embeddedFont.Length} /Filter /FlateDecode >>\nstream\n"));
        streamObj.Write(compressed);
        streamObj.Write(Ascii("\nendstream"));
        var pdf = BuildRawPdf([
            Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Resources << /Font << /F0 4 0 R >> >> /Contents 7 0 R >>"),
            Ascii("<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+MyEmbedded /FontDescriptor 5 0 R /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /FontDescriptor /FontName /ABCDEF+MyEmbedded /Flags 32 /FontWeight 400 /FontFile2 6 0 R >>"),
            streamObj.ToArray(),
            Ascii($"<< /Length {content.Length} >>\nstream\n{content}\nendstream")
        ]);
        var res = PdfOfdConverter.Convert(pdf, fallbackFont, new PdfOfdConversionOptions { OmitUnusedFont = true, PreferEmbeddedPdfFonts = true });
        using var ms = new MemoryStream();
        res.Package.Write(ms);
        ms.Position = 0;
        using var reader = OfdReader.Open(ms);
        var fonts = reader.GetResources().Resources.Where(r => r.Descriptor.Kind == ResourceKind.Font).ToList();
        Eq(1, fonts.Count);
        Eq("MyEmbedded", fonts[0].Descriptor.Font!.FontName);
        var fontBytes = reader.ReadPart(fonts[0].DataPath!);
        Yes(fontBytes.SequenceEqual(embeddedFont), "Expected embedded FontFile2 bytes to be used verbatim.");

        // Broken embedded stream falls back cleanly to caller font.
        var badPdf = BuildRawPdf([
            Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Resources << /Font << /F0 4 0 R >> >> /Contents 7 0 R >>"),
            Ascii("<< /Type /Font /Subtype /TrueType /BaseFont /BrokenEmbed /FontDescriptor 5 0 R /Encoding /WinAnsiEncoding >>"),
            Ascii("<< /Type /FontDescriptor /FontName /BrokenEmbed /Flags 32 /FontFile2 6 0 R >>"),
            Ascii("<< /Length 4 >>\nstream\nXXXX\nendstream"),
            Ascii($"<< /Length {content.Length} >>\nstream\n{content}\nendstream")
        ]);
        var fallbackRes = PdfOfdConverter.Convert(badPdf, fallbackFont, new PdfOfdConversionOptions { OmitUnusedFont = true, PreferEmbeddedPdfFonts = true });
        using var ms2 = new MemoryStream();
        fallbackRes.Package.Write(ms2);
        ms2.Position = 0;
        using var r2 = OfdReader.Open(ms2);
        Eq("A", string.Concat(r2.GetPageText(1)));
    }

    static void TextRenderingModeBold()
    {
        var content = "BT /F0 12 Tf q 2 Tr 20 160 Td (A) Tj Q 0 -20 Td (V) Tj ET";
        var pdf = BuildRawPdf([
            Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Resources << /Font << /F0 4 0 R >> >> /Contents 5 0 R >>"),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"),
            Ascii($"<< /Length {content.Length} >>\nstream\n{content}\nendstream")
        ]);
        var res = PdfOfdConverter.Convert(pdf, WideFont(), new PdfOfdConversionOptions(IncludeGraphics: true));
        using var ms = new MemoryStream();
        res.Package.Write(ms);
        ms.Position = 0;
        using var reader = OfdReader.Open(ms);
        var texts = reader.GetPage(1).TextObjects;
        Eq(2, texts.Count);
        Eq(700, texts[0].Weight);
        Eq(true, texts[0].Stroke);
        Eq(null, texts[1].Weight);
        Eq(false, texts[1].Stroke);
    }

    static void CrossPageImageDeduplication()
    {
        var page1 = "q 40 0 0 40 10 100 cm /Im1 Do Q BT /F0 12 Tf 10 50 Td (A) Tj ET";
        var page2 = "q 40 0 0 40 10 100 cm /Im2 Do Q BT /F0 12 Tf 10 50 Td (V) Tj ET";
        // Identical 2x2 RGB raw image data referenced under different XObject names (/Im1 and /Im2) across 2 pages.
        byte[] rgb = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0];
        byte[] imgStream = [.. Ascii($"<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Length {rgb.Length} >>\nstream\n"), .. rgb, .. Ascii("\nendstream")];
        var pdf = BuildRawPdf([
            Ascii("<< /Type /Catalog /Pages 2 0 R >>"),
            Ascii("<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F0 5 0 R >> /XObject << /Im1 6 0 R >> >> /Contents 7 0 R >>"),
            Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F0 5 0 R >> /XObject << /Im2 6 0 R >> >> /Contents 8 0 R >>"),
            Ascii("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"),
            imgStream,
            Ascii($"<< /Length {page1.Length} >>\nstream\n{page1}\nendstream"),
            Ascii($"<< /Length {page2.Length} >>\nstream\n{page2}\nendstream")
        ]);
        var res = PdfOfdConverter.Convert(pdf, WideFont(), new PdfOfdConversionOptions(IncludeGraphics: true, IncludeImages: true));
        using var ms = new MemoryStream();
        res.Package.Write(ms);
        ms.Position = 0;
        using var reader = OfdReader.Open(ms);
        Eq(2, reader.GetPageCount());
        var imageParts = reader.Parts.Where(p => p.StartsWith("Doc_0/Res/image-", StringComparison.Ordinal)).ToArray();
        Eq(1, imageParts.Length);
        var p1Xml = reader.ReadXmlPart("Doc_0/Pages/Page_0/Content.xml");
        var p2Xml = reader.ReadXmlPart("Doc_0/Pages/Page_1/Content.xml");
        var r1 = p1Xml.Descendants(OfdXml.Namespace + "ImageObject").Single().Attribute("ResourceID")!.Value;
        var r2 = p2Xml.Descendants(OfdXml.Namespace + "ImageObject").Single().Attribute("ResourceID")!.Value;
        Eq(r1, r2);
    }
}
