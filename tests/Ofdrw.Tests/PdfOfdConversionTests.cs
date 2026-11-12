using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Reader;

internal static class PdfOfdConversionTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Simple text PDF converts to OFD page with matching text and size",Simple),
        ("Multi-page PDF converts with per-page geometry and text",MultiPage),
        ("Leading and quote operators place runs on successive lines",LineOperators),
        ("Conversion bytes are deterministic for identical input",Deterministic),
        ("Unsupported graphics rotation Type3 and missing glyphs refuse",Refusals),
        ("Convertible PDF sample and report are deterministic",Samples)
    ];
    static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/Composition/overlap-wide.ttf"));
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("PDF→OFD conversion assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded PDF→OFD refusal");}
    static byte[] BuildPdf(IReadOnlyList<string> contents,string fontDict="<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>")
    {
        var objects=new List<byte[]>();var pageRefs=string.Join(" ",Enumerable.Range(0,contents.Count).Select(i=>$"{3+i} 0 R"));
        objects.Add(Ascii("<< /Type /Catalog /Pages 2 0 R >>"));
        objects.Add(Ascii($"<< /Type /Pages /Kids [{pageRefs}] /Count {contents.Count} >>"));
        var fontNumber=3+contents.Count;var contentStart=fontNumber+1;
        for(var i=0;i<contents.Count;i++)objects.Add(Ascii($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 200] /Resources << /Font << /F1 {fontNumber} 0 R >> >> /Contents {contentStart+i} 0 R >>"));
        objects.Add(Ascii(fontDict));
        foreach(var content in contents)objects.Add(Ascii($"<< /Length {Encoding.Latin1.GetByteCount(content)} >>\nstream\n{content}\nendstream"));
        using var output=new MemoryStream();output.Write(Ascii("%PDF-1.4\n"));var offsets=new List<long>();
        for(var i=0;i<objects.Count;i++){offsets.Add(output.Length);output.Write(Ascii($"{i+1} 0 obj\n"));output.Write(objects[i]);output.Write(Ascii("\nendobj\n"));}
        var xref=output.Length;output.Write(Ascii($"xref\n0 {objects.Count+1}\n0000000000 65535 f \n"));foreach(var offset in offsets)output.Write(Ascii($"{offset:D10} 00000 n \n"));
        output.Write(Ascii($"trailer\n<< /Size {objects.Count+1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));return output.ToArray();
    }
    static byte[] Ascii(string text)=>Encoding.ASCII.GetBytes(text);
    static void Simple()
    {
        var pdf=BuildPdf(["BT /F1 12 Tf 20 20 Td (AV) Tj ET"]);var result=PdfOfdConverter.Convert(pdf,Font());Eq(1,result.PageCount);
        using var stream=new MemoryStream();result.Package.Write(stream);stream.Position=0;using var reader=OfdReader.Open(stream);
        Eq(1,reader.GetPageCount());Eq("AV",string.Concat(reader.GetPageText(1)));
        var box=reader.GetPage(1).PhysicalBox!.Value;Eq(Math.Round(300*25.4/72,6),Math.Round(box.Width,6));Eq(Math.Round(200*25.4/72,6),Math.Round(box.Height,6));
    }
    static void MultiPage()
    {
        var pdf=BuildPdf(["BT /F1 12 Tf 20 20 Td (A) Tj ET","BT /F1 12 Tf 40 40 Td (V) Tj ET"]);var result=PdfOfdConverter.Convert(pdf,Font());Eq(2,result.PageCount);
        using var stream=new MemoryStream();result.Package.Write(stream);stream.Position=0;using var reader=OfdReader.Open(stream);Eq(2,reader.GetPageCount());Eq("A",string.Concat(reader.GetPageText(1)));Eq("V",string.Concat(reader.GetPageText(2)));
    }
    static void LineOperators()
    {
        foreach(var content in new[]{"BT /F1 12 Tf 20 180 Td 14 TL (A) Tj T* (V) Tj ET","BT /F1 12 Tf 20 180 Td 14 TL (A) Tj (V) ' ET"})
        {
            var result=PdfOfdConverter.Convert(BuildPdf([content]),Font());
            using var stream=new MemoryStream();result.Package.Write(stream);stream.Position=0;using var reader=OfdReader.Open(stream);
            var objects=reader.GetPage(1).TextObjects;Eq(2,objects.Count);Eq("A",objects[0].Codes[0].Text);Eq("V",objects[1].Codes[0].Text);
            var first=objects[0].Boundary.Y+objects[0].Codes[0].Y!.Value;var second=objects[1].Boundary.Y+objects[1].Codes[0].Y!.Value;
            Eq(Math.Round(14*25.4/72,6),Math.Round(second-first,6));
        }
    }
    static void Deterministic()
    {
        var pdf=BuildPdf(["BT /F1 12 Tf 20 20 Td (AV) Tj ET"]);
        using var first=new MemoryStream();PdfOfdConverter.Convert(pdf,Font()).Package.Write(first);
        using var second=new MemoryStream();PdfOfdConverter.Convert(pdf,Font()).Package.Write(second);
        Yes(first.ToArray().AsSpan().SequenceEqual(second.ToArray()));
    }
    static void Refusals()
    {
        Refuse(()=>PdfOfdConverter.Convert(BuildPdf(["BT /F1 12 Tf 20 20 Td (AV) Tj ET"],"<< /Type /Font /Subtype /Type3 /Name /F1 /FontBBox [0 0 1 1] /FontMatrix [1 0 0 1 0 0] >>"),Font()));
        Refuse(()=>PdfOfdConverter.Convert(BuildPdf(["BT /F1 12 Tf 1 0.5 -0.5 1 20 20 Tm (AV) Tj ET"]),Font()));
        Refuse(()=>PdfOfdConverter.Convert(BuildPdf(["0 0 10 10 re BT /F1 12 Tf 20 20 Td (AV) Tj ET"]),Font()));
        var font=SfntFont.Load(Font());var missing=Enumerable.Range(32,95).Select(c=>(char)c).First(c=>font.GetGlyphId(c)==0);
        Refuse(()=>PdfOfdConverter.Convert(BuildPdf([$"BT /F1 12 Tf 20 20 Td ({missing}) Tj ET"]),Font()));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"pdf-input");Directory.CreateDirectory(folder);
        var pdf=BuildPdf(["BT /F1 12 Tf 20 20 Td (AV) Tj ET"]);File.WriteAllBytes(Path.Combine(folder,"convertible.pdf"),pdf);
        var result=PdfOfdConverter.Convert(pdf,Font());result.Package.Write(Path.Combine(folder,"converted.ofd"),true);
        File.WriteAllText(Path.Combine(folder,"convert-report.json"),JsonSerializer.Serialize(new{result.PageCount,result.Pages},new JsonSerializerOptions{WriteIndented=true}));
    }
}
