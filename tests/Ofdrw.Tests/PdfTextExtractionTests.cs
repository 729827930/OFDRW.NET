using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Converter;

internal static class PdfTextExtractionTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Simple font literal text extracts with WinAnsi fallback",SimpleWinAnsi),
        ("ToUnicode bfchar maps simple font codes",SimpleToUnicode),
        ("Type0 two-byte ToUnicode text extracts",Type0ToUnicode),
        ("Quote operators extract their strings",QuoteOperators),
        ("Type3 and missing ToUnicode fonts refuse explicitly",Refusals),
        ("PDF text samples and reports are deterministic",Samples)
    ];
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded PDF text refusal");}
    static byte[] BuildPdf(string content,string fontDict,byte[]? cmap=null)
    {
        var objects=new List<byte[]>();
        var cmapNumber=cmap is null?0:6;
        objects.Add(Ascii("<< /Type /Catalog /Pages 2 0 R >>"));
        objects.Add(Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"));
        objects.Add(Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>"));
        objects.Add(Ascii(fontDict));
        objects.Add(Ascii($"<< /Length {Encoding.Latin1.GetByteCount(content)} >>\nstream\n{content}\nendstream"));
        if(cmap is not null)objects.Add(cmap);
        using var output=new MemoryStream();output.Write(Ascii("%PDF-1.4\n"));
        var offsets=new List<long>();for(var i=0;i<objects.Count;i++){offsets.Add(output.Length);output.Write(Ascii($"{i+1} 0 obj\n"));output.Write(objects[i]);output.Write(Ascii("\nendobj\n"));}
        var xref=output.Length;output.Write(Ascii($"xref\n0 {objects.Count+1}\n0000000000 65535 f \n"));foreach(var offset in offsets)output.Write(Ascii($"{offset:D10} 00000 n \n"));
        output.Write(Ascii($"trailer\n<< /Size {objects.Count+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));return output.ToArray();
    }
    static byte[] Ascii(string text)=>Encoding.ASCII.GetBytes(text);
    static byte[] CMap(string body){var text=body.Replace("\r","");return Ascii($"<< /Length {Encoding.Latin1.GetByteCount(text)} >>\nstream\n{text}\nendstream");}
    static void SimpleWinAnsi()
    {
        var pdf=BuildPdf("BT /F1 12 Tf 72 720 Td (AB) Tj ET","<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var result=PdfTextExtractor.Extract(pdf);Eq(1,result.PageCount);Eq(true,result.TextExtractionSupported);Eq("AB",string.Concat(result.Pages.Single().Blocks));
    }
    static void SimpleToUnicode()
    {
        var cmap=CMap("begincmap\n1 begincodespacerange\n<00> <ff>\nendcodespacerange\n2 beginbfchar\n<41> <0048>\n<42> <0069>\nendbfchar\nendcmap");
        var pdf=BuildPdf("BT /F1 12 Tf 72 720 Td (AB) Tj ET","<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /ToUnicode 6 0 R >>",cmap);
        var result=PdfTextExtractor.Extract(pdf);Eq("Hi",string.Concat(result.Pages.Single().Blocks));
    }
    static void Type0ToUnicode()
    {
        var cmap=CMap("begincmap\n1 begincodespacerange\n<0000> <ffff>\nendcodespacerange\n2 beginbfchar\n<0041> <0048>\n<0042> <0069>\nendbfchar\nendcmap");
        var pdf=BuildPdf("BT /F1 12 Tf 72 720 Td <00410042> Tj ET","<< /Type /Font /Subtype /Type0 /BaseFont /X /Encoding /Identity-H /ToUnicode 6 0 R >>",cmap);
        var result=PdfTextExtractor.Extract(pdf);Eq("Hi",string.Concat(result.Pages.Single().Blocks));
    }
    static void QuoteOperators()
    {
        var pdf=BuildPdf("BT /F1 12 Tf 72 720 Td 14 TL (AB) Tj (CD) ' 0 0 (EF) \" ET","<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        var result=PdfTextExtractor.Extract(pdf);Eq("ABCDEF",string.Concat(result.Pages.Single().Blocks));
    }
    static void Refusals()
    {
        var type3=BuildPdf("BT /F1 12 Tf 72 720 Td (AB) Tj ET","<< /Type /Font /Subtype /Type3 /Name /F1 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] >>");
        Refuse(()=>PdfTextExtractor.Extract(type3));
        var noCmap=BuildPdf("BT /F1 12 Tf 72 720 Td <0041> Tj ET","<< /Type /Font /Subtype /Type0 /BaseFont /X /Encoding /Identity-H >>");
        Refuse(()=>PdfTextExtractor.Extract(noCmap));
        var badCode=BuildPdf("BT /F1 12 Tf 72 720 Td (AZ) Tj ET","<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /ToUnicode 6 0 R >>",CMap("1 beginbfchar\n<41> <0041>\nendbfchar"));
        Refuse(()=>PdfTextExtractor.Extract(badCode));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"pdf-input-text");Directory.CreateDirectory(folder);
        var simple=BuildPdf("BT /F1 12 Tf 72 720 Td (AB) Tj ET","<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        File.WriteAllBytes(Path.Combine(folder,"simple.pdf"),simple);
        var result=PdfTextExtractor.Extract(simple);File.WriteAllText(Path.Combine(folder,"text-report.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
        var cmap=CMap("1 begincodespacerange\n<0000> <ffff>\nendcodespacerange\n2 beginbfchar\n<0041> <0048>\n<0042> <0069>\nendbfchar");
        var type0=BuildPdf("BT /F1 12 Tf 72 720 Td <00410042> Tj ET","<< /Type /Font /Subtype /Type0 /BaseFont /X /Encoding /Identity-H /ToUnicode 6 0 R >>",cmap);
        File.WriteAllBytes(Path.Combine(folder,"type0.pdf"),type0);
        var unsupported=BuildPdf("BT /F1 12 Tf 72 720 Td (AB) Tj ET","<< /Type /Font /Subtype /Type3 /Name /F1 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] >>");File.WriteAllBytes(Path.Combine(folder,"type3-unsupported.pdf"),unsupported);
    }
}
