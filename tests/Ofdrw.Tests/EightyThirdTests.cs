using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class EightyThirdTests
{
    internal static readonly (string,Action)[] Cases=[
        ("Text conversion preserves Java logical CR LF CRLF line boundaries",Lines),
        ("Text conversion handles strict UTF8 and BOM marked UTF16 both endian",Encodings),
        ("Text conversion rejects malformed encoding control tab and empty inputs",BadInputs),
        ("Text conversion bounds input snapshots and logical lines before output",Limits),
        ("Text conversion explicit font identity is deterministic with real pagination",Pagination),
        ("Bounded nonseekable input keeps stream ownership and exact byte quota",Streams),
        ("Text export preserves ordered duplicate pages and empty code newlines",Export),
        ("Text export validates complete page selections and atomic limits",ExportLimits),
        ("Source text export respects declared permissions and never verifies signatures",Declarations),
        ("Text export file creation refuses overwrite and leaves source unchanged",Files)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    private static ReadOnlyMemory<byte>[] Inputs(params string[] texts)=>texts.Select(s=>(ReadOnlyMemory<byte>)Encoding.UTF8.GetBytes(s)).ToArray();
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    private static OfdReader Source(OfdPermissions? permissions=null)
    {var b=new FixedDocumentBuilder(new("text-export-owned"),new(0,0,100,80)){Permissions=permissions};var f=b.AddEmbeddedFont("OFL CJK",Font);b.AddPage().AddText("中文",new(2,2,80,30),f,3,x:1,y:5).AddText("",new(2,35,80,30),f,3,x:1,y:5);b.AddPage().AddText("ABC",new(2,2,80,30),f,3,x:1,y:5);return Open(b.BuildPackage());}
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or IOException or NotSupportedException or InvalidOperationException or System.Xml.XmlException){return;}throw new Exception("Expected refusal");}
    private static void Lines()
    {
        var result=TextConverter.Build(Inputs("中文\r\n\r\nABC\r测试\n","中文\n"),Font);Eq("4,1",string.Join(',',result.LinesPerInput));Eq("中文||ABC|测试|中文",string.Join('|',result.Flow.Lines.GroupBy(x=>x.Block).Select(g=>string.Concat(g.Select(x=>x.Text)))));
        foreach(var(s,n)in new[]{("",0),("A",1),("A\n",1),("A\n\n",2),("\r\n",1),("\r",1),("A\rB\nC\r\n",3)}){var r=TextConverter.Build(Inputs(s,"中文"),Font);Eq(n,r.LinesPerInput[0]);}
    }
    private static void Encodings()
    {
        foreach(var(enc,bom,name)in new[]{(new UTF8Encoding(false,true)as Encoding,new byte[]{239,187,191},"UTF8-BOM"),(new UnicodeEncoding(false,false,true),new byte[]{255,254},"UTF16LE-BOM"),(new UnicodeEncoding(true,false,true),new byte[]{254,255},"UTF16BE-BOM")})
        {var r=TextConverter.Build([bom.Concat(enc.GetBytes("中文\r\nABC")).ToArray()],Font);Eq(name,r.Encodings.Single());using var ofd=Open(r.Flow.Package);Eq("中文\nABC\n",Encoding.UTF8.GetString(TextExporter.Build(ofd)));}
    }
    private static void BadInputs()
    {
        foreach(var b in new byte[][]{[],[0xff],[0xc0,0xaf],[0xff,0xfe,0],[0xfe,0xff,0xd8,0],[255,254,0,0],Encoding.UTF8.GetBytes("A\0B"),Encoding.UTF8.GetBytes("A\tB"),Encoding.UTF8.GetBytes("A\fB")})Refuse(()=>TextConverter.Build([b],Font));
        Refuse(()=>TextConverter.Build(Inputs("😀"),Font));Refuse(()=>TextConverter.Build(Inputs("中文"),ReadOnlyMemory<byte>.Empty));Refuse(()=>TextConverter.Build(Inputs("中文"),Font,new(FontSize:double.NaN)));Refuse(()=>TextConverter.Build(Inputs("中文"),Font,new(Page:new(20,20))));
    }
    private static void Limits()
    {
        Refuse(()=>TextConverter.Build([],Font));Refuse(()=>TextConverter.Build(Enumerable.Repeat((ReadOnlyMemory<byte>)"A"u8.ToArray(),17).ToArray(),Font));Refuse(()=>TextConverter.Build([new byte[1024*1024+1]],Font));Refuse(()=>TextConverter.Build(Inputs("A","B"),Font,new(MaxInputBytes:1)));Refuse(()=>TextConverter.Build(Inputs("A\nB"),Font,new(MaxLines:1)));Eq(1,TextConverter.Build(Inputs("A\n"),Font,new(MaxInputBytes:2,MaxLines:1)).LinesPerInput[0]);
    }
    private static void Pagination()
    {
        var src=Inputs(string.Join('\n',Enumerable.Repeat("中文测试 ABC123",35)));var o=new TextConversionOptions(new(85,65),3);var a=TextConverter.Build(src,Font,o);var b=TextConverter.Build(src,Font,o);Eq(true,a.Flow.PageCount>1);Eq(true,Bytes(a.Flow.Package).SequenceEqual(Bytes(b.Flow.Package)));using var r=Open(a.Flow.Package);Eq(35,a.LinesPerInput[0]);Eq(35,r.ExtractText().Count);var different=TextConverter.Build(src,Font,o with{Page=new(95,75)});using var d=Open(different.Flow.Package);Eq(false,r.Root.Documents[0].Info.DocId==d.Root.Documents[0].Info.DocId);
    }
    private sealed class Nonseek(byte[] bytes):MemoryStream(bytes){public override bool CanSeek=>false;}
    private static void Streams()
    {using var s=new Nonseek("ABC"u8.ToArray());Eq("ABC",Encoding.UTF8.GetString(TextConverter.ReadInput(s,3)));Eq(true,s.CanRead);using var t=new Nonseek("ABCD"u8.ToArray());Refuse(()=>TextConverter.ReadInput(t,3));Eq(true,t.CanRead);using var z=new Nonseek([]);Eq(0,TextConverter.ReadInput(z,0).Length);using var n=new Nonseek([1]);Refuse(()=>TextConverter.ReadInput(n,0));}
    private static void Export()
    {using var r=Source();Eq("ABC\n中文\n\nABC\n",Encoding.UTF8.GetString(TextExporter.Build(r,new(PageIndexes:new[]{1,0,1}))));Eq(true,TextExporter.Build(r).SequenceEqual(TextExporter.Build(r,new(PageIndexes:Array.Empty<int>()))));using var target=new MemoryStream();TextExporter.Write(r,target);Eq(true,target.CanWrite);}
    private static void ExportLimits()
    {using var r=Source();foreach(var o in new[]{new TextExportOptions(PageIndexes:new[]{0,2}),new(PageIndexes:new[]{-1}),new(MaxCodes:1),new(MaxOutputBytes:6),new(MaxCodes:0),new(PageIndexes:new int[1001])}){using var s=new MemoryStream();s.WriteByte(7);Refuse(()=>TextExporter.Write(r,s,o));Eq("07",Convert.ToHexString(s.ToArray()));}Eq(8,TextExporter.Build(r,new(PageIndexes:new[]{0},MaxOutputBytes:8,MaxCodes:2)).Length);}
    private static void Declarations()
    {
        using var restricted=Source(new OfdPermissions(edit:false));Refuse(()=>TextExporter.Build(restricted));using var r=Source();var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p=="OFD.xml"){var x=r.ReadXmlPart(p);x.Root!.Element(OfdXml.Namespace+"DocBody")!.Add(OfdXml.Element("Signatures","unopened-signatures.xml"));b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}b.AddPart("unopened-signatures.xml","opaque-not-signature-verified"u8);using var signed=Open(b);Eq(true,TextExporter.Build(r).SequenceEqual(TextExporter.Build(signed)));Refuse(()=>PdfExporter.Build(signed));
    }
    private static void Files()
    {using var r=Source();var root=Path.Combine(Path.GetTempPath(),"ofdrw-text83-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);try{var p=Path.Combine(root,"out.txt");TextExporter.Write(r,p,new(PageIndexes:new[]{1}));Eq("ABC\n",File.ReadAllText(p));Refuse(()=>TextExporter.Write(r,p));Eq("ABC\n",File.ReadAllText(p));Refuse(()=>TextExporter.Write(r,Path.Combine(root,"bad.txt"),new(PageIndexes:new[]{9})));Eq(1,Directory.GetFiles(root).Length);}finally{Directory.Delete(root,true);}}
}
