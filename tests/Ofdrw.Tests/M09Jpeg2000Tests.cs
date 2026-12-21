using System.Buffers.Binary;
using System.Text;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Net;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class M09Jpeg2000Tests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("M09: Lossless 5/3 grayscale and RGB (RCT) JP2/J2K decode with exact zero-error pixels", Lossless53ExactRoundTrip),
        ("M09: Lossy 9/7 grayscale and RGB (ICT) JP2/J2K decode within bounded pixel tolerance", Lossy97BoundedError),
        ("M09: Bomb SIZ dimensions and corrupt markers are rejected before frame allocation", BudgetAndMalformedRefusal),
        ("M09: End-to-end OFD embedding JP2 renders PNG/PDF and PDF /JPXDecode converts to OFD/PNG", EndToEndOfdAndPdfJpxDecode)
    ];

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected '{expected}'; actual '{actual}'"); }

    static void Refuse(Action action, string msg)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { return; }
        throw new Exception(msg);
    }

    static byte[] SampleGray(int w, int h)
    {
        var px = new byte[w * h];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
            px[y * w + x] = (byte)((x * 7 + y * 11 + ((x ^ y) << 2)) & 0xFF);
        return px;
    }

    static byte[] SampleRgb(int w, int h)
    {
        var px = new byte[w * h * 3];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = (y * w + x) * 3;
            px[i] = (byte)((x * 13 + y * 3) & 0xFF);
            px[i + 1] = (byte)((y * 15 + 40) & 0xFF);
            px[i + 2] = (byte)(((w - x) * 11 + (h - y) * 7) & 0xFF);
        }
        return px;
    }

    static void Lossless53ExactRoundTrip()
    {
        const int w = 24, h = 20;
        var gray = SampleGray(w, h);
        var j2kGray = Jpeg2000Encoder.Encode(w, h, 1, gray, lossless53: true, wrapJp2: false, decompLevels: 2);
        Eq("J2K", EncodedImageFormat.Detect(j2kGray));
        var dGray = Jpeg2000Decoder.Decode(j2kGray);
        Eq(w, dGray.Width); Eq(h, dGray.Height); Eq(1, dGray.Components);
        for (var i = 0; i < w * h; i++)
            if (dGray.Rgba[i * 4] != gray[i])
                throw new Exception($"Gray pixel mismatch at {i}: expected {gray[i]}, got {dGray.Rgba[i * 4]}");

        var rgb = SampleRgb(w, h);
        var jp2Rgb = Jpeg2000Encoder.Encode(w, h, 3, rgb, lossless53: true, wrapJp2: true, decompLevels: 2);
        Eq("JP2", EncodedImageFormat.Detect(jp2Rgb));
        var dRgb = Jpeg2000Decoder.Decode(jp2Rgb);
        Eq(w, dRgb.Width); Eq(h, dRgb.Height); Eq(3, dRgb.Components);
        for (var i = 0; i < w * h; i++)
        {
            for (var c = 0; c < 3; c++)
                if (dRgb.Rgba[i * 4 + c] != rgb[i * 3 + c])
                    throw new Exception($"RGB pixel mismatch at ({i}, ch {c}): expected {rgb[i * 3 + c]}, got {dRgb.Rgba[i * 4 + c]}");
        }
    }

    static void Lossy97BoundedError()
    {
        const int w = 24, h = 20;
        var gray = SampleGray(w, h);
        var jp2Gray = Jpeg2000Encoder.Encode(w, h, 1, gray, lossless53: false, wrapJp2: true, decompLevels: 2, lossyQuantScale: 4.0);
        var dGray = Jpeg2000Decoder.Decode(jp2Gray);
        var maxErrG = 0;
        for (var i = 0; i < w * h; i++) maxErrG = Math.Max(maxErrG, Math.Abs(dGray.Rgba[i * 4] - gray[i]));
        Yes(maxErrG <= 6, $"Expected lossy 9/7 grayscale max error <= 6, got {maxErrG}");

        var rgb = SampleRgb(w, h);
        var jp2Rgb = Jpeg2000Encoder.Encode(w, h, 3, rgb, lossless53: false, wrapJp2: true, decompLevels: 2, lossyQuantScale: 4.0);
        var dRgb = Jpeg2000Decoder.Decode(jp2Rgb);
        var maxErrC = 0;
        for (var i = 0; i < w * h; i++)
        for (var c = 0; c < 3; c++)
            maxErrC = Math.Max(maxErrC, Math.Abs(dRgb.Rgba[i * 4 + c] - rgb[i * 3 + c]));
        Yes(maxErrC <= 8, $"Expected lossy 9/7 RGB max error <= 8, got {maxErrC}");
    }

    static void BudgetAndMalformedRefusal()
    {
        // Craft minimal SOC + SIZ declaring 65535 x 65535 bomb dimensions
        var bomb = new byte[4 + 41];
        BinaryPrimitives.WriteUInt16BigEndian(bomb.AsSpan(0, 2), 0xFF4F); // SOC
        BinaryPrimitives.WriteUInt16BigEndian(bomb.AsSpan(2, 2), 0xFF51); // SIZ
        BinaryPrimitives.WriteUInt16BigEndian(bomb.AsSpan(4, 2), 41);
        BinaryPrimitives.WriteUInt32BigEndian(bomb.AsSpan(8, 4), 65535);
        BinaryPrimitives.WriteUInt32BigEndian(bomb.AsSpan(12, 4), 65535);
        BinaryPrimitives.WriteUInt32BigEndian(bomb.AsSpan(24, 4), 65535);
        BinaryPrimitives.WriteUInt32BigEndian(bomb.AsSpan(28, 4), 65535);
        BinaryPrimitives.WriteUInt16BigEndian(bomb.AsSpan(40, 2), 1);

        Refuse(() => Jpeg2000Decoder.Decode(bomb), "Bomb 65535x65535 J2K header must be refused before allocation.");
        Refuse(() => Jpeg2000Decoder.Decode([0x00, 0x01, 0x02, 0x03]), "Invalid J2K signature must be refused.");
        Refuse(() => Jpeg2000Decoder.Decode([0xFF, 0x4F, 0xFF, 0x51]), "Truncated SIZ segment must be refused.");
    }

    static void EndToEndOfdAndPdfJpxDecode()
    {
        const int w = 16, h = 16;
        var rgb = new byte[w * h * 3];
        for (var i = 0; i < w * h; i++) { rgb[i * 3] = 30; rgb[i * 3 + 1] = 150; rgb[i * 3 + 2] = 220; }
        var jp2 = Jpeg2000Encoder.Encode(w, h, 3, rgb, lossless53: true, wrapJp2: true, decompLevels: 1);

        // 1. Embed JP2 in OFD -> render PNG & export PDF
        var doc = new FixedDocumentBuilder(new DocumentInfo(Guid.NewGuid().ToString("N"), Title: "JP2 Test"), new Box(0, 0, 50, 50));
        var imgId = doc.AddEncodedImage(jp2, "JP2");
        doc.AddPage().AddImage(imgId, new Box(5, 5, 40, 40));
        using var ofdMs = new MemoryStream();
        doc.Write(ofdMs);
        using (var reader = OfdReader.Open(new MemoryStream(ofdMs.ToArray(), writable: false)))
        {
            var raster = PageRasterizer.Render(reader, 1, 50, 50);
            var ci = (25 * 50 + 25) * 3;
            Yes(Math.Abs(raster[ci] - 30) <= 2 && Math.Abs(raster[ci + 1] - 150) <= 2 && Math.Abs(raster[ci + 2] - 220) <= 2,
                $"Expected JP2 blue-teal render, got ({raster[ci]},{raster[ci + 1]},{raster[ci + 2]})");
            var pdf = PdfExporter.Build(reader);
            Yes(pdf.Length > 200, "Expected valid PDF export from JP2 OFD.");
        }

        // 2. Build PDF containing /Filter /JPXDecode Image XObject -> PdfOfdConverter -> OFD -> PNG
        var pageStream = Encoding.ASCII.GetBytes("q 40 0 0 40 10 10 cm /Im1 Do Q");
        var objs = new List<byte[]>
        {
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 60 60] >>"),
            Encoding.ASCII.GetBytes("<< /Type /Page /Parent 2 0 R /Resources << /XObject << /Im1 5 0 R >> >> /Contents 4 0 R >>"),
            Encoding.ASCII.GetBytes($"<< /Length {pageStream.Length} >>\nstream\n").Concat(pageStream).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray(),
            Encoding.ASCII.GetBytes($"<< /Type /XObject /Subtype /Image /Width {w} /Height {h} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /JPXDecode /Length {jp2.Length} >>\nstream\n").Concat(jp2).Concat(Encoding.ASCII.GetBytes("\nendstream")).ToArray()
        };
        var pdfBytes = BuildBinaryPdf(objs);
        var font = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));
        var conv = PdfOfdConverter.Convert(pdfBytes, font, new PdfOfdConversionOptions(IncludeGraphics: true, IncludeImages: true));
        using var outMs = new MemoryStream();
        conv.Package.Write(outMs);
        var pngs = OfdToolkit.ToPngPages(outMs.ToArray(), new OfdImageOptions(Dpi: 72));
        Eq(1, pngs.Count);
        Yes(pngs[0].Bytes.Length > 100, "Expected rendered PNG from /JPXDecode PDF->OFD.");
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
