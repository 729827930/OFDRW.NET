using System.Text;
using System.Xml.Linq;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Net;
using Ofdrw.Reader;

internal static class M04PdfToleranceTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("M04: Lenient PDF recovery handles corrupted startxref + trailing garbage, missing xref/trailer, and bad stream /Length", LenientRecoveryMalformedPdfs),
        ("M04: AcroForm flattening handles /AP /N appearance streams and fallback /Tx + /Btn widgets", AcroFormFlatteningAppearanceAndFallback),
        ("M04: Type3 font converts CharProcs to vector outlines with searchable invisible text", Type3FontVectorOutlinesAndSearchableText),
        ("M04: ExtGState ca/CA, Luminosity/Alpha SMask, and BlendMode degradation emit diagnostics and modulate alpha", ExtGStateAlphaSoftMaskAndBlendModeDegradation)
    ];

    static readonly XNamespace Ofd = OfdXml.Namespace;
    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected '{expected}'; actual '{actual}'"); }
    static byte[] FontBytes() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));

    static byte[] BuildPdf(IReadOnlyList<string> objects, int rootObj = 1, bool includeXref = true, long? overrideStartXref = null, string trailingGarbage = "")
    {
        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(ms.Position);
            W($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        if (includeXref)
        {
            var xref = ms.Position;
            W($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
            for (var i = 1; i <= objects.Count; i++)
                W($"{offsets[i]:D10} 00000 n \n");
            W($"trailer\n<< /Size {objects.Count + 1} /Root {rootObj} 0 R >>\nstartxref\n{overrideStartXref ?? xref}\n%%EOF\n");
        }
        if (trailingGarbage.Length > 0) W(trailingGarbage);
        return ms.ToArray();
    }

    static byte[] PackageBytes(PdfOfdConversionResult result)
    {
        using var ms = new MemoryStream();
        result.Package.Write(ms);
        return ms.ToArray();
    }

    static void Refuse(Action action, string msg)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { return; }
        throw new Exception(msg);
    }

    static void LenientRecoveryMalformedPdfs()
    {
        var font = FontBytes();
        var content = "BT /F1 12 Tf 20 60 Td (AV) Tj ET";
        string[] baseObjs =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 120] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"
        ];

        // (a) Corrupted startxref + trailing garbage bytes after %%EOF
        var garbage = new string('X', 200);
        var badXrefPdf = BuildPdf(baseObjs, overrideStartXref: 99999, trailingGarbage: garbage);
        Refuse(() => PdfOfdConverter.Convert(badXrefPdf, font), "Strict mode should reject corrupted startxref.");
        var resA = OfdToolkit.ConvertPdf(badXrefPdf, font, PdfOfdConversionOptions.CreateLenient());
        Eq("AV", OfdToolkit.ReadText(PackageBytes(resA)).Trim());
        Yes(resA.Diagnostics.Count > 0, "Expected recovery diagnostics for corrupted startxref.");

        // (b) Missing xref & trailer completely
        var noXrefPdf = BuildPdf(baseObjs, includeXref: false);
        Refuse(() => PdfOfdConverter.Convert(noXrefPdf, font), "Strict mode should reject PDF without xref.");
        var resB = OfdToolkit.ConvertPdf(noXrefPdf, font, PdfOfdConversionOptions.CreateLenient());
        Eq("AV", OfdToolkit.ReadText(PackageBytes(resB)).Trim());
        Yes(resB.Diagnostics.Any(d => d.Contains("object scan", StringComparison.OrdinalIgnoreCase)), "Expected object-scan recovery diagnostic.");

        // (c) Stream with wrong /Length (too short) and missing /Length
        var wrongLenObjs = (string[])baseObjs.Clone();
        wrongLenObjs[3] = $"<< /Length 5 >>\nstream\n{content}\nendstream";
        var wrongLenPdf = BuildPdf(wrongLenObjs);
        Refuse(() => PdfOfdConverter.Convert(wrongLenPdf, font), "Strict mode should reject wrong stream /Length.");
        var resC = OfdToolkit.ConvertPdf(wrongLenPdf, font, PdfOfdConversionOptions.CreateLenient());
        Eq("AV", OfdToolkit.ReadText(PackageBytes(resC)).Trim());
        Yes(resC.Diagnostics.Any(d => d.Contains("endstream scan", StringComparison.OrdinalIgnoreCase)), "Expected endstream scan recovery diagnostic.");

        var missingLenObjs = (string[])baseObjs.Clone();
        missingLenObjs[3] = $"<< >>\nstream\n{content}\nendstream";
        var missingLenPdf = BuildPdf(missingLenObjs);
        Refuse(() => PdfOfdConverter.Convert(missingLenPdf, font), "Strict mode should reject missing stream /Length.");
        var resD = OfdToolkit.ConvertPdf(missingLenPdf, font, PdfOfdConversionOptions.CreateLenient());
        Eq("AV", OfdToolkit.ReadText(PackageBytes(resD)).Trim());
    }

    static void AcroFormFlatteningAppearanceAndFallback()
    {
        var font = FontBytes();
        var pageStream = "BT /F1 12 Tf 20 180 Td (VA) Tj ET";
        var apStream = "0.8 0.9 1 rg 0 0 80 20 re f 0 0 0 rg BT /F1 10 Tf 4 6 Td (AA) Tj ET";
        string[] objs =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 240 240] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R /Annots [6 0 R 7 0 R 8 0 R] >>",
            $"<< /Length {pageStream.Length} >>\nstream\n{pageStream}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
            // Widget 1: /Tx with /AP /N appearance Form XObject
            "<< /Type /Annot /Subtype /Widget /FT /Tx /Rect [20 120 100 140] /AP << /N 9 0 R >> >>",
            // Widget 2: /Tx without /AP (fallback synthesis)
            "<< /Type /Annot /Subtype /Widget /FT /Tx /Rect [20 80 120 100] /V (AV) /DA (/F1 10 Tf) >>",
            // Widget 3: /Btn checkbox checked without /AP
            "<< /Type /Annot /Subtype /Widget /FT /Btn /Rect [20 40 36 56] /V /Yes /AS /Yes >>",
            // Object 9: /AP /N Form XObject stream
            $"<< /Type /XObject /Subtype /Form /BBox [0 0 80 20] /Resources << /Font << /F1 5 0 R >> >> /Length {apStream.Length} >>\nstream\n{apStream}\nendstream"
        ];
        var pdf = BuildPdf(objs);
        var res = OfdToolkit.ConvertPdf(pdf, font, PdfOfdConversionOptions.CreateLenient());
        var ofdBytes = PackageBytes(res);
        var text = OfdToolkit.ReadText(ofdBytes);
        Yes(text.Contains("VA", StringComparison.Ordinal), "Expected base page text.");
        Yes(text.Contains("AA", StringComparison.Ordinal), "Expected /AP /N text.");
        Yes(text.Contains("AV", StringComparison.Ordinal), "Expected fallback /Tx field text.");
        Yes(res.Pages[0].GraphicsPaths >= 3, $"Expected >=3 paths from AP rect + checkbox border/check, got {res.Pages[0].GraphicsPaths}");
        Yes(res.Diagnostics.Any(d => d.Contains("AcroForm", StringComparison.Ordinal)), "Expected AcroForm diagnostics.");
        var pngs = OfdToolkit.ToPngPages(ofdBytes, new OfdImageOptions(Dpi: 72));
        Eq(1, pngs.Count);
        Yes(pngs[0].Bytes.Length > 100, "Expected non-empty rendered PNG.");
    }

    static void Type3FontVectorOutlinesAndSearchableText()
    {
        var font = FontBytes();
        var charProc = "600 0 0 0 500 700 d1 0 0 m 250 700 l 500 0 l h f";
        var pageStream = "BT /F3 20 Tf 40 60 Td (A) Tj ET";
        string[] objs =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 120] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F3 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {pageStream.Length} >>\nstream\n{pageStream}\nendstream",
            "<< /Type /Font /Subtype /Type3 /FontMatrix [0.001 0 0 0.001 0 0] /FirstChar 65 /LastChar 65 /Widths [600] /Encoding << /Type /Encoding /Differences [65 /A] >> /CharProcs << /A 6 0 R >> >>",
            $"<< /Length {charProc.Length} >>\nstream\n{charProc}\nendstream"
        ];
        var pdf = BuildPdf(objs);

        Refuse(() => PdfOfdConverter.Convert(pdf, font), "Strict mode must reject Type3 fonts.");
        var res = OfdToolkit.ConvertPdf(pdf, font, PdfOfdConversionOptions.CreateLenient());
        var ofdBytes = PackageBytes(res);
        Yes(res.Pages[0].GraphicsPaths >= 1, "Expected Type3 glyph vector outline path.");
        Eq("A", OfdToolkit.ReadText(ofdBytes).Trim());
        Yes(res.Diagnostics.Any(d => d.Contains("Type3", StringComparison.Ordinal)), "Expected Type3 conversion diagnostic.");

        using (var r = OfdReader.Open(new MemoryStream(ofdBytes, writable: false)))
        {
            var textObj = r.ReadXmlPart("Doc_0/Pages/Page_0/Content.xml").Descendants(Ofd + "TextObject").First();
            Eq("false", (string?)textObj.Attribute("Fill"));
            // Per GB/T 33190-2016, TextObject/@Stroke defaults to false and is omitted by PageModels.
            Yes((string?)textObj.Attribute("Stroke") is null or "false", "Expected Stroke attribute absent or false.");
        }

        var pngs = OfdToolkit.ToPngPages(ofdBytes, new OfdImageOptions(Dpi: 72));
        Eq(1, pngs.Count);
        Yes(pngs[0].Bytes.Length > 100, "Expected valid PNG render of Type3 vector glyph.");
    }

    static void ExtGStateAlphaSoftMaskAndBlendModeDegradation()
    {
        var font = FontBytes();
        var maskStream = "0.5 g 0 0 100 100 re f";
        var pageStream = "q /GS1 gs 1 0 0 rg 20 20 60 60 re f Q";
        string[] objs =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 120] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /ExtGState << /GS1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {pageStream.Length} >>\nstream\n{pageStream}\nendstream",
            "<< /Type /ExtGState /ca 0.8 /CA 0.6 /BM /Multiply /SMask << /Type /Mask /S /Luminosity /G 6 0 R >> >>",
            $"<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Length {maskStream.Length} >>\nstream\n{maskStream}\nendstream"
        ];
        var pdf = BuildPdf(objs);

        Refuse(() => PdfOfdConverter.Convert(pdf, font, new PdfOfdConversionOptions(IncludeGraphics: true)),
            "Strict mode must reject non-Normal BlendMode / SMask.");

        var res = OfdToolkit.ConvertPdf(pdf, font, PdfOfdConversionOptions.CreateLenient());
        var ofdBytes = PackageBytes(res);
        Yes(res.Diagnostics.Any(d => d.Contains("Multiply", StringComparison.Ordinal) && d.Contains("Normal", StringComparison.Ordinal)),
            "Expected explicit BlendMode degradation diagnostic.");
        Yes(res.Diagnostics.Any(d => d.Contains("SMask", StringComparison.Ordinal) && d.Contains("Luminosity", StringComparison.Ordinal)),
            "Expected explicit SMask diagnostic.");

        // Effective fill alpha = 0.8 * 0.5 = 0.4 -> ~102
        using (var r = OfdReader.Open(new MemoryStream(ofdBytes, writable: false)))
        {
            var fillColor = r.ReadXmlPart("Doc_0/Pages/Page_0/Content.xml").Descendants(Ofd + "FillColor").First();
            var alpha = int.Parse((string)fillColor.Attribute("Alpha")!, System.Globalization.CultureInfo.InvariantCulture);
            Yes(alpha is >= 98 and <= 106, $"Expected modulated alpha ~102 (0.8 * 0.5 * 255), got {alpha}");
        }

        var pngs = OfdToolkit.ToPngPages(ofdBytes, new OfdImageOptions(Dpi: 72));
        Eq(1, pngs.Count);
        Yes(pngs[0].Bytes.Length > 100, "Expected valid PNG render.");
    }
}
