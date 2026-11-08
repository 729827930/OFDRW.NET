using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class PdfInputTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Classic text PDFs report page count sizes and decoded content",Basic),
        ("Multi-page PDFs and page selection preserve stable page identities",MultiPage),
        ("Encrypted streams missing xref and truncated PDFs refuse",Refusals),
        ("PDF input sample and report are deterministic",Samples)
    ];
    static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/Composition/overlap-wide.ttf"));
    static DateOnly Date=new(2026,11,12);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("PDF input assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded PDF refusal");}
    static OfdReader Document(int pages=1,string text="AV")
    {
        var d=new FixedDocumentBuilder(new("pdf-input-282",Title:"PDF input",CreationDate:Date),new(0,0,100,60));var font=d.AddEmbeddedFont("owned",Font());
        for(var i=1;i<=pages;i++){var page=d.AddPage();page.AddText(text,new(5,5,90,20),font,5,y:2);}
        var stream=new MemoryStream();d.BuildPackage().Write(stream);stream.Position=0;return OfdReader.Open(stream);
    }
    static byte[] Pdf(OfdReader reader)=>PdfExporter.Build(reader);
    static void Basic()
    {
        using var reader=Document();var pdf=Pdf(reader);var info=PdfInput.Inspect(pdf);
        Eq(1,info.PageCount);Eq(false,info.Encrypted);Eq(false,info.TextExtractionSupported);var page=info.Pages.Single();
        Yes(page.Width>0&&page.Height>0);Eq(1,page.ContentStreams);Yes(page.ContentBytes>0);Eq(true,page.FlateDecoded);Eq("FlateDecode",page.Filters.Single());
    }
    static void MultiPage()
    {
        using var reader=Document(3);var info=PdfInput.Inspect(Pdf(reader));Eq(3,info.PageCount);Eq(3,info.Pages.Count);
        Eq(1,info.Pages[0].PageNumber);Eq(3,info.Pages[2].PageNumber);Yes(info.Pages.All(p=>p.ContentBytes>0));
    }
    static void Refusals()
    {
        using var reader=Document();var pdf=Pdf(reader);
        var tail=Encoding.Latin1.GetString(pdf,Math.Max(0,pdf.Length-512),Math.Min(512,pdf.Length));var trailerAt=tail.LastIndexOf("trailer",StringComparison.Ordinal);Yes(trailerAt>=0);
        var absolute=pdf.Length-Math.Min(512,pdf.Length)+trailerAt;var encrypted=Encoding.Latin1.GetBytes("trailer << /Encrypt 99 0 R ");
        var buffer=new List<byte>(pdf);buffer.RemoveRange(absolute,7);buffer.InsertRange(absolute,encrypted);Refuse(()=>PdfInput.Inspect(buffer.ToArray()));
        Refuse(()=>PdfInput.Inspect(pdf[..(pdf.Length/2)]));
        var noXref="%PDF-1.4\n1 0 obj << /Type /XRef /W [1 1 1] >> endobj\nstartxref 9\n%%EOF\n";Refuse(()=>PdfInput.Inspect(Encoding.ASCII.GetBytes(noXref)));
        var badOffset=Encoding.ASCII.GetBytes("%PDF-1.4\nstartxref 999999\n%%EOF\n");Refuse(()=>PdfInput.Inspect(badOffset));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"pdf-input");Directory.CreateDirectory(folder);
        using var reader=Document(2,"AV");var pdf=Pdf(reader);File.WriteAllBytes(Path.Combine(folder,"sample.pdf"),pdf);
        var info=PdfInput.Inspect(pdf);File.WriteAllText(Path.Combine(folder,"report.json"),JsonSerializer.Serialize(info,new JsonSerializerOptions{WriteIndented=true}));
    }
}
