using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Ofdrw.Packaging;

internal static class EightyFirstTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Text maps match complete ordinal codes noncascading and preserve unmatched spacing",Exact),
        ("Text maps select current pages and report required misses atomically",Selection),
        ("Text maps fail late glyph overflow and font requests without partial edits",Atomic),
        ("Text maps snapshot bounded input and reject aggregate scan replacement limits",Budgets),
        ("Text maps require materialization after prior text edits and mixed pieces",Reopen),
        ("Text maps preserve page rotations duplicates and measured mapped content",Geometry),
        ("Text maps handle empty values blank keys and explicit empty selections",Empty),
        ("Text maps reject unsupported source glyph maps without modifying original codes",Unsupported)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    private static OfdReader Open(OfdPackageBuilder b){using var stream=new MemoryStream();b.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    private static OfdReader Source()
    {
        var d=new FixedDocumentBuilder(new("map-owned"),new(0,0,100,80));var f=d.AddEmbeddedFont("OFL Layout CJK",Font);
        for(var i=0;i<2;i++)
        {var page=d.AddPage();page.AddText("中文",new(5,5,90,40),f,5,x:2,y:8);page.AddText("中文",new(5,50,90,20),f,5,x:2,y:8);}
        using var r=Open(d.BuildPackage());return Mutate(r,x=>
        {var text=x.Descendants(OfdXml.Namespace+"TextObject").First();text.Add(new XComment("retain-order"),OfdXml.Element("TextCode",new XAttribute("X","30"),new XAttribute("Y","8"),new XAttribute("DeltaX","12 2"),"NET"),OfdXml.Element("TextCode",new XAttribute("X","2"),new XAttribute("Y","22"),"测试"));});
    }
    private static OfdReader Mutate(OfdReader r,Action<XElement> action)
    {var b=new OfdPackageBuilder();foreach(var n in r.Parts){if(Enumerable.Range(1,r.GetPageCount()).Any(i=>r.GetPagePath(i)==n)){var x=r.ReadXmlPart(n);action(x.Root!);b.AddXml(n,x);}else b.AddPart(n,r.ReadPart(n));}return Open(b);}
    private static OfdEditor Edit(OfdReader r,EditLimits? l=null)=>new(r,modificationDate:new(2026,10,31),limits:l);
    private static string Text(OfdReader r,int page)=>string.Join('|',r.GetPage(page).TextObjects.SelectMany(t=>t.Codes).Select(c=>c.Text));
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or IOException or InvalidDataException or InvalidOperationException or NotSupportedException or System.Xml.XmlException){return;}throw new Exception("Expected explicit refusal");}
    private static void Exact()
    {
        using var r=Source();var e=Edit(r);var result=e.ReplaceTextMap(new Dictionary<string,string>{{"中文","测试"},{"测试","A"},{"中","B"}});
        Eq(6,result.MatchedCodes);Eq(4,result.MatchedObjects);Eq(2,result.MatchedPages);Eq("中",result.UnmatchedKeys.Single());using var o=Open(e.Build());Eq("测试|NET|A|测试",Text(o,1));Eq("12 2",o.GetPage(1).TextObjects.First().Codes[1].DeltaX!);Eq(30d,o.GetPage(1).TextObjects.First().Codes[1].X!.Value);Eq("中文|NET|测试|中文",Text(r,1));
        var xml=o.GetPage(1).Objects.First().ToXml();Eq(1,xml.Nodes().OfType<XComment>().Count());
    }
    private static void Selection()
    {
        using var r=Source();var e=Edit(r);Refuse(()=>e.ReplaceTextMap(new Dictionary<string,string>{{"中文","测试"},{"absent","A"}},requireEveryKey:true));using(var unchanged=Open(e.Build()))Eq(Text(r,1),Text(unchanged,1));
        var report=e.ReplaceTextMap(new Dictionary<string,string>{{"中文","测试"}},[2],true);Eq(2,report.MatchedCodes);Eq(1,report.MatchedPages);using var o=Open(e.Build());Eq(Text(r,1),Text(o,1));Eq("测试|NET|测试|测试",Text(o,2));
    }
    private static void Atomic()
    {
        using var r=Source();var e=Edit(r);foreach(var bad in new[]{"ｶ",new string('文',100),"A\u0301"})
        {Refuse(()=>e.ReplaceTextMap(new Dictionary<string,string>{{"中文","A"},{"测试",bad}}));using var no=Open(e.Build());Eq(Text(r,1),Text(no,1));Eq(Text(r,2),Text(no,2));}
        Eq(4,e.ReplaceTextMap(new Dictionary<string,string>{{"中文","A"}}).MatchedCodes);
    }
    private static void Budgets()
    {
        using var r=Source();var map=new Dictionary<string,string>{{"中文","A"},{"测试","B"}};
        foreach(var b in new[]{new TextMapLimits(MaxMappings:1),new(MaxMapCharacters:1),new(MaxScannedObjects:1),new(MaxScannedCharacters:1),new(MaxReplacedCodes:1),new(MaxReplacementCharacters:1)})
        {var e=Edit(r);Refuse(()=>e.ReplaceTextMap(map,mapLimits:b));using var no=Open(e.Build());Eq(Text(r,1),Text(no,1));}
        Refuse(()=>Edit(r).ReplaceTextMap(map,[1,1]));Refuse(()=>Edit(r).ReplaceTextMap(map,[3]));Refuse(()=>Edit(r).ReplaceTextMap(new Dictionary<string,string>{{"x","\ud800"}}));
    }
    private static void Reopen()
    {
        using var r=Source();var e=Edit(r);e.ReplaceTextMap(new Dictionary<string,string>{{"中文","A"}});Refuse(()=>e.ReplaceTextMap(new Dictionary<string,string>{{"A","B"}}));using var first=Open(e.Build());var next=Edit(first);Eq(4,next.ReplaceTextMap(new Dictionary<string,string>{{"A","B"}}).MatchedCodes);using var o=Open(next.Build());Eq("B|NET|测试|B",Text(o,1));
        var mixed=Edit(r).OverlayPage(1,r,2);Refuse(()=>mixed.ReplaceTextMap(new Dictionary<string,string>{{"中文","A"}}));
    }
    private static void Geometry()
    {
        using var r=Source();var e=Edit(r).RotatePage(2,90);e.ReplaceTextMap(new Dictionary<string,string>{{"中文","A"}},[2],true);e.DuplicatePage(2,3);using var o=Open(e.Build());Eq(3,o.GetPageCount());Eq(Text(o,2),Text(o,3));Eq(80d,o.GetPageBox(2).Width);Eq(100d,o.GetPageBox(2).Height);
    }
    private static void Empty()
    {
        using var r=Source();var e=Edit(r);Eq(0,e.ReplaceTextMap(new Dictionary<string,string>()).MatchedCodes);Eq(0,e.ReplaceTextMap(new Dictionary<string,string>{{"中文","A"}},[]).MatchedCodes);Refuse(()=>e.ReplaceTextMap(new Dictionary<string,string>{{"中文","A"}},[],true));
        var result=e.ReplaceTextMap(new Dictionary<string,string>{{"中文",""},{" ","A"},{"","B"}});Eq(4,result.MatchedCodes);Eq(2,result.UnmatchedKeys.Count);using var o=Open(e.Build());Eq("|NET|测试|",Text(o,1));
    }
    private static void Unsupported()
    {
        using var r=Source();using var bad=Mutate(r,x=>x.Descendants(OfdXml.Namespace+"TextObject").First().Add(OfdXml.Element("CGTransform",new XAttribute("CodePosition","0"))));var e=Edit(bad);Refuse(()=>e.ReplaceTextMap(new Dictionary<string,string>{{"中文","A"}}));
    }
}
