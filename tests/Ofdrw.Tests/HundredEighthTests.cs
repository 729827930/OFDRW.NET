using System.Text;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class HundredEighthTests
{
    internal static readonly(string,Action)[] Cases=
    [
        ("PDF selection preserves explicit order repeats and page geometry",Order),
        ("PDF null and empty selection keep all-page bytes exactly",Empty),
        ("PDF selected navigation uses first occurrence and missing target refuses atomically",Navigation),
        ("PDF page occurrence invalid indexes and budgets refuse before output",Bounds),
        ("PDF selection retains signature and permission refusal",Restrictions)
    ];
    static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    static OfdReader Source()
    {var b=new FixedDocumentBuilder(new("selection108",Title:"选择 PDF"),new(0,0,60,40));b.AddPage().AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 L 0 10 C"),new(5,5,10,10),stroke:false,fill:true,fillColor:new(30,80,150));b.AddPage(new(20,30,80,50));b.AddPage(new(0,0,90,70));return Open(b.BuildPackage());}
    static void Eq<T>(T e,T a){if(!Equals(e,a))throw new Exception($"Expected {e}, actual {a}");}
    static void Reject(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or ArgumentException or NotSupportedException){return;}throw new Exception("Expected explicit PDF selection refusal");}
    static byte[] Build(OfdReader r,int[]? pages)=>PdfExporter.BuildWithOptions(r,new(){PageIndexes=pages});
    static void Order()
    {using var r=Source();var bytes=Build(r,[2,0,2,1]);var text=Encoding.ASCII.GetString(bytes);Eq(true,text.Contains("/Count 4"));Eq(4,System.Text.RegularExpressions.Regex.Matches(text,@"/Type /Page /Parent").Count);Eq(2,System.Text.RegularExpressions.Regex.Matches(text,@"/MediaBox \[0 0 255\.11811").Count);Eq(3,r.GetPageCount());}
    static void Empty()
    {
        Eq(true,typeof(PdfExportOptions).GetConstructor([typeof(bool),typeof(bool),typeof(bool)])!=null);
        var old=new PdfExportOptions();old.Deconstruct(out var flatten,out var attachments,out var tags);Eq(false,flatten||attachments||tags);
        using var r=Source();Eq(true,PdfExporter.Build(r).SequenceEqual(Build(r,null)));Eq(true,Build(r,null).SequenceEqual(Build(r,[])));
    }
    static void Navigation()
    {
        using var r=Source();using var nav=Open(new OfdNavigationEditor(r).Set(new([new("目标",new(r.GetDocument().Pages[1].Id))])).Build());
        Eq(true,Encoding.ASCII.GetString(Build(nav,[1,0,1])).Contains("/Count 3"));using var output=new MemoryStream();Reject(()=>PdfExporter.WriteWithOptions(nav,output,new(){PageIndexes=[0]}));Eq(0L,output.Length);
    }
    static void Bounds()
    {using var r=Source();foreach(var pages in new[]{new[]{-1},new[]{3},Enumerable.Repeat(0,1001).ToArray()}){using var output=new MemoryStream();Reject(()=>PdfExporter.WriteWithOptions(r,output,new(){PageIndexes=pages}));Eq(0L,output.Length);}Eq(true,Build(r,[2]).Length>0);}
    static void Restrictions()
    {
        using var r=Source();var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p=="OFD.xml"){var x=r.ReadXmlPart(p);x.Root!.Element(OfdXml.Namespace+"DocBody")!.Add(OfdXml.Element("Signatures","never-open.xml"));b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}
        using var signed=Open(b);using var output=new MemoryStream();Reject(()=>PdfExporter.WriteWithOptions(signed,output,new(){PageIndexes=[1]}));Eq(0L,output.Length);
        using var restricted=Open(new OfdPermissionsEditor(r).Build(new(export:false)));Reject(()=>PdfExporter.WriteWithOptions(restricted,output,new(){PageIndexes=[1]}));Eq(0L,output.Length);
    }
}
