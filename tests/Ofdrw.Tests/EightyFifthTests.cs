using System.Text;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Writer;
using Ofdrw.Packaging;

internal static class EightyFifthTests
{
    internal static readonly (string,Action)[] Cases=[
        ("ExtractorFilter exact Java trim and verbatim replacement semantics",Semantics),
        ("Source filter receives immutable typed object and code in source order",Order),
        ("Filtered text export honors ordered repeated pages and object IDs",Export),
        ("Dropped source codes still consume code budgets before callbacks",Codes),
        ("Filtered output UTF8 bytes and code limits are validated before writes",Output),
        ("Extraction rejects reentry and recovers guard after callback failure",Reentry),
        ("Extraction aggregate query budgets and disposed readers are explicit",Queries),
        ("Filtered export is atomic on callback failure and invalid page selection",Atomic),
        ("TextExportOptions retains original constructor and deconstruction ABI",ABI),
        ("Filtered source extraction preserves passive declaration rejection boundaries",Permissions)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    private static OfdReader Source(OfdPermissions? permission=null)
    {
        var b=new FixedDocumentBuilder(new("filter85"),new(0,0,100,80)){Permissions=permission};var f=b.AddEmbeddedFont("OFL",Font);var p=b.AddPage();
        p.AddBlock(b1=>b1.AddBlock(b2=>b2.AddText("中文",new(1,1,90,30),f,3,advances:[3])));
        foreach(var text in new[]{""," A ","\u2003"})p.AddText(text,new(1,1,90,30),f,3,advances:Enumerable.Repeat(3d,Math.Max(0,text.EnumerateRunes().Count()-1)).ToArray());
        b.AddPage().AddText("ABC",new(1,1,90,30),f,3,advances:[3,3]);using var bytes=new MemoryStream();b.BuildPackage().Write(bytes);bytes.Position=0;return OfdReader.Open(bytes);
    }
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or InvalidOperationException or IOException or NotSupportedException){return;}throw new Exception("Expected refusal");}
    private static void Semantics()
    {using var r=Source();Eq("中文|| A |\u2003",string.Join('|',r.ExtractPageContent(1).Items));Eq("中文| A |\u2003",string.Join('|',r.ExtractPageContent(1,(t,c)=>c.Text).Items));Eq(0,r.ExtractPageContent(1,(t,c)=>"\t\r\n ").Items.Count);Eq(4,r.ExtractPageContent(1,(t,c)=>" 译 ").Items.Count);Eq(0,r.ExtractPageContent(1,(t,c)=>null).Items.Count);}
    private static void Order()
    {using var r=Source();var seen=new List<string>();var before=string.Join('|',r.GetPageText(1));var v=r.ExtractPageContent(1,(t,c)=>{if(t.Codes is IList<TextCode> x)Refuse(()=>x[0]=new("changed",0,0));seen.Add(t.Id+":"+c.Text);return c.Text;});Eq(4,v.VisitedCodes);Eq(4,v.VisitedObjects);Eq(before,string.Join('|',r.GetPageText(1)));Eq("中文",seen[0].Split(':')[1]);}
    private static void Export()
    {using var r=Source();var id=r.GetPage(1).TextObjects[0].Id;var bytes=TextExporter.Build(r,new(PageIndexes:[1,0,0]){Filter=(t,c)=>t.Id==id?c.Text:null});Eq("中文\n中文\n",Encoding.UTF8.GetString(bytes));Eq("",Encoding.UTF8.GetString(TextExporter.Build(r,new(){Filter=(t,c)=>null})));}
    private static void Codes()
    {using var r=Source();var calls=0;Refuse(()=>r.ExtractPageContent(1,(t,c)=>{calls++;return null;},limits:new(MaxCodes:1)));Eq(1,calls);Refuse(()=>TextExporter.Build(r,new(MaxCodes:2){Filter=(t,c)=>null}));using var r2=Source();Eq(0,r2.ExtractPageContent(2,(t,c)=>null,limits:new(MaxOutputBytes:0)).Items.Count);Refuse(()=>r2.ExtractPageContent(1,limits:new(MaxObjects:0)));}
    private static void Output()
    {using var r=Source();Refuse(()=>r.ExtractPageContent(2,(t,c)=>"中文",limits:new(MaxOutputBytes:6)));Eq(7,r.ExtractPageContent(2,(t,c)=>"中文",limits:new(MaxOutputBytes:7)).ReservedOutputBytes);Refuse(()=>r.ExtractPageContent(2,(t,c)=>new string('a',32769)));Refuse(()=>r.ExtractPageContent(2,(t,c)=>"\ud800"));Refuse(()=>r.ExtractPageContent(2,limits:new(MaxCodeUtf16:2)));Refuse(()=>r.ExtractPageContent(1,limits:new(MaxWork:1)));}
    private static void Reentry()
    {using var r=Source();Refuse(()=>r.ExtractPageContent(1,(t,c)=>{r.ExtractPageContent(1);return c.Text;}));Eq(1,r.ExtractPageContent(2).Items.Count);Refuse(()=>r.ExtractPageContent(2,(t,c)=>throw new InvalidOperationException("owned failure")));Eq(1,r.ExtractPageContent(2).Items.Count);}
    private static void Queries()
    {using var r=Source();for(var i=0;i<128;i++)r.ExtractPageContent(2,(t,c)=>null);Refuse(()=>r.ExtractPageContent(2));using var d=Source();Refuse(()=>d.ExtractPageContent(1,(t,c)=>{d.Dispose();return c.Text;}));Refuse(()=>d.ExtractPageContent(1));}
    private static void Atomic()
    {using var r=Source();using var stream=new MemoryStream();Refuse(()=>TextExporter.Write(r,stream,new(){Filter=(t,c)=>c.Text==""?throw new InvalidOperationException("late failure"):c.Text}));Eq(0L,stream.Length);var calls=0;Refuse(()=>TextExporter.Write(r,stream,new(PageIndexes:[0,99]){Filter=(t,c)=>{calls++;return c.Text;}}));Eq(0,calls);Eq(0L,stream.Length);Refuse(()=>TextExporter.Write(r,stream,new(PageIndexes:Enumerable.Repeat(0,129).ToArray()){Filter=(t,c)=>{calls++;return c.Text;}}));Eq(0,calls);Eq(0L,stream.Length);}
    private static void ABI()
    {var type=typeof(TextExportOptions);if(type.GetConstructor([typeof(int),typeof(IReadOnlyList<int>),typeof(int),typeof(int)])is null)throw new Exception("Original four-argument ctor removed");var o=new TextExportOptions();var(d,p,b,c)=o;Eq(0,d);Eq(4*1024*1024,b);Eq(100000,c);}
    private static void Permissions()
    {using var r=Source(new(edit:false));Refuse(()=>r.ExtractPageContent(1,(t,c)=>c.Text));Refuse(()=>TextExporter.Build(r,new(){Filter=(t,c)=>c.Text}));}
}
