using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class NinetyFirstTests
{
    internal static readonly (string Name,Action Run)[] Cases=[
        ("Cross-code source search follows contained prefix and last-suffix priority", Priority),
        ("Cross-code joining skips only Java trim-empty source values", Whitespace),
        ("Source span fragments retain complete supplementary Unicode and local offsets", Unicode),
        ("Source span matching priority precedes half-open region filtering", Regions),
        ("Source span query work fragment match and output budgets are exact and retained", Budgets),
        ("Source span snapshots are immutable isolated and enforce extraction permission", Isolation),
        ("Split Chinese text survives real multi-page native PDF editing and merge", Workflow)
    ];
    private static Box All=>new(-1000,-1000,2000,2000);
    private static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdPackageBuilder Raw(params TextCode[] codes)
    {
        var d=new FixedDocumentBuilder(new("span91-unit"),new(0,0,100,100));var f=d.AddFont("Unresolved source metadata");d.AddPage().AddText("A",new(10,20,80,70),f,3,x:1,y:2);
        using var r=Open(d.BuildPackage());return Change(r,(name,xml)=>
        {
            if(name!=r.GetPagePath(1))return;
            var model=r.GetPage(1).TextObjects.Single()with{Codes=Array.AsReadOnly(codes)};
            xml.Descendants(OfdXml.Namespace+"TextObject").Single().ReplaceWith(OfdPage.Create(new(1),[model]).ToXml().Descendants(OfdXml.Namespace+"TextObject").Single());
        });
    }
    private static OfdPackageBuilder Change(OfdReader r,Action<string,XDocument> edit)
    {var b=new OfdPackageBuilder();foreach(var name in r.Parts){if(!name.EndsWith(".xml",StringComparison.Ordinal)){b.AddPart(name,r.ReadPart(name));continue;}var xml=r.ReadXmlPart(name);edit(name,xml);b.AddXml(name,xml);}return b;}
    private static string Signature(SourceSpanMatch m)=>string.Join("|",m.Fragments.Select(f=>$"{f.CodeIndex}:{f.Utf16Start}:{f.Keyword}"));
    private static void Priority()
    {
        using var r=Open(Raw(new("xx中",1,2,"1"),new("文",4,2),new("测试Z",5,2,"1")));
        Eq("0:2:中|1:0:文|2:0:测试",Signature(r.FindSourceTextAcrossCodes(1,All,"中文测试").Single()));
        Eq(0,r.FindSourceTextInRegion(1,All,"中文测试").Count);
        using var normal=Open(Raw(new("ABABXAB",1,2,"1"),new("AB",10,2,"1")));
        Eq(true,normal.FindSourceTextAcrossCodes(1,All,"AB").Select(Signature).SequenceEqual(["0:0:AB","0:2:AB","0:5:AB","1:0:AB"]));
        using var overlap=Open(Raw(new("AB",1,2,"1"),new("ABAB",3,2,"1")));
        Eq(true,overlap.FindSourceTextAcrossCodes(1,All,"BAB").Select(Signature).SequenceEqual(["0:1:B|1:0:AB","1:1:BAB"]));
        using var last=Open(Raw(new("AXAB",1,2,"1"),new("C",5,2)));
        Eq("0:2:AB|1:0:C",Signature(last.FindSourceTextAcrossCodes(1,All,"ABC").Single()));
        using var longTail=Open(Raw(new("AXYZ",1,2,"1"),new("B",8,2)));Eq(0,longTail.FindSourceTextAcrossCodes(1,All,"AB").Count);
        using var mismatch=Open(Raw(new("A",1,2),new("X",2,2),new("B",3,2)));Eq(0,mismatch.FindSourceTextAcrossCodes(1,All,"AB").Count);
    }
    private static void Whitespace()
    {
        using var r=Open(Raw(new("A",1,2),new(" \t\r\n",2,2,"1"),new("",5,5),new("B",10,10)));
        Eq("0:0:A|3:0:B",Signature(r.FindSourceTextAcrossCodes(1,All,"AB").Single()));
        foreach(var space in new[]{"\u00a0","\u3000"})
        {using var x=Open(Raw(new("A",1,2),new(space,2,2),new("B",3,2)));Eq(0,x.FindSourceTextAcrossCodes(1,All,"AB").Count);Eq(3,x.FindSourceTextAcrossCodes(1,All,"A"+space+"B").Single().Fragments.Count);}
    }
    private static void Unicode()
    {
        using var r=Open(Raw(new("x𠀀",1,2,"2"),new("中𠀀",5,3,"3")));
        var m=r.FindSourceTextAcrossCodes(1,All,"𠀀中𠀀").Single();Eq(2,m.Fragments.Count);Eq(1,m.Fragments[0].Utf16Start);Eq(2,m.Fragments[0].Utf16Length);Eq(1,m.Fragments[0].Characters.Count);Eq(3,m.Fragments[1].Utf16Length);Eq(new Point(13,22),m.Fragments[0].Characters[0].Baseline);Eq(new Point(18,23),m.Fragments[1].Characters[1].Baseline);
        foreach(var bad in new[]{"","\ud800","\udc00","a\ud800b",new string('A',257)})Refuse(()=>r.FindSourceTextAcrossCodes(1,All,bad));
        Eq(1L,r.SourceSpanSearchUsage.Queries);
        using var lastUnit=Open(Raw(new("x𠀀A𠀁",1,2,"1"),new("B",8,2)));Eq(0,lastUnit.FindSourceTextAcrossCodes(1,All,"𠀀A𠀁B").Count);
        using var wholePrefix=Open(Raw(new("𠀀A𠀁",1,2,"1"),new("B",8,2)));Eq(1,wholePrefix.FindSourceTextAcrossCodes(1,All,"𠀀A𠀁B").Count);
    }
    private static void Regions()
    {
        using var r=Open(Raw(new("ABA",1,2,"10"),new("B",31,2)));
        // The contained AB at x11/x21 suppresses the suffix A at31 plus next B41.
        Eq(0,r.FindSourceTextAcrossCodes(1,new(30,22,20,1),"AB").Count);
        using var split=Open(Raw(new("A",1,2),new("B",2,2)));
        Eq(1,split.FindSourceTextAcrossCodes(1,new(11,22,2,1),"AB").Count);
        Eq(0,split.FindSourceTextAcrossCodes(1,new(11,22,1,1),"AB").Count);
        Eq(0,split.FindSourceTextAcrossCodes(1,new(11,22.01,2,1),"AB").Count);
    }
    private static void Budgets()
    {
        var source=Raw(new("A",1,2),new("B",2,2));
        using var baseline=Open(source);Eq(1,baseline.FindSourceTextAcrossCodes(1,All,"AB").Count);var usage=baseline.SourceSpanSearchUsage;
        using var exact=Open(source);Eq(1,exact.FindSourceTextAcrossCodes(1,All,"AB",limits:new(MaxMatches:1,MaxFragments:2,MaxWork:usage.Work,MaxOutputReservationBytes:usage.ReservedOutputBytes)).Count);Eq(usage,exact.SourceSpanSearchUsage);
        foreach(var l in new[]{new SourceSpanSearchLimits(MaxFragments:1),new(MaxWork:usage.Work-1),new(MaxOutputReservationBytes:usage.ReservedOutputBytes-1)})
        {using var bad=Open(source);Refuse(()=>bad.FindSourceTextAcrossCodes(1,All,"AB",limits:l));Eq(true,bad.SourceSpanSearchUsage.Work<=l.MaxWork);Eq(true,bad.SourceSpanSearchUsage.ReservedOutputBytes<=l.MaxOutputReservationBytes);var before=bad.SourceSpanSearchUsage;Refuse(()=>bad.FindSourceTextAcrossCodes(1,All,"AB",limits:l));Eq(true,bad.SourceSpanSearchUsage.Work>=before.Work);Eq(2L,bad.SourceSpanSearchUsage.Queries);}
        using var matches=Open(Raw(new TextCode("ABAB",1,2,"1")));Refuse(()=>matches.FindSourceTextAcrossCodes(1,All,"AB",limits:new(MaxMatches:1)));Eq(1L,matches.SourceSpanSearchUsage.Matches);
        using var region=Open(source);Refuse(()=>region.FindSourceTextAcrossCodes(1,All,"AB",regionLimits:new(MaxSelectedScalars:1)));Eq(0L,region.SourceSpanSearchUsage.Matches);
        using var repeated=Open(source);for(var i=0;i<128;i++)Eq(0,repeated.FindSourceTextAcrossCodes(1,All,"Z").Count);Refuse(()=>repeated.FindSourceTextAcrossCodes(1,All,"Z"));Eq(128L,repeated.SourceSpanSearchUsage.Queries);
    }
    private static void Isolation()
    {
        var package=Raw(new("A",1,2),new("B",2,2));using var r=Open(package);var m=r.FindSourceTextAcrossCodes(1,All,"AB");Refuse(()=>((IList<SourceSpanMatch>)m).Clear());Refuse(()=>((IList<SourceTextMatch>)m[0].Fragments).Clear());Refuse(()=>((IList<TextRegionCharacter>)m[0].Fragments[0].Characters).Clear());
        Eq(Signature(m.Single()),Signature(r.FindSourceTextAcrossCodes(1,All,"AB").Single()));using var other=Open(package);Eq(0L,other.SourceSpanSearchUsage.Queries);
        using var restricted=Open(Change(r,(name,xml)=>{if(name.EndsWith("Document.xml",StringComparison.Ordinal))xml.Root!.Add(new Ofdrw.Core.OfdPermissions(edit:false).ToXml());}));Refuse(()=>restricted.FindSourceTextAcrossCodes(1,All,"AB"));
    }
    private static void Workflow()
    {
        var font=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
        var d=new FixedDocumentBuilder(new("source-spans91",Title:"中文拆分文字测试",CreationDate:new(2026,10,31)),new(0,0,100,80));var f=d.AddEmbeddedFont("Owned OFL Layout",font);
        var template=d.AddTemplate("Header",new(0,0,100,80));template.AddText("测",new(2,2,10,8),f,3,x:1,y:5);template.AddText("试",new(5,2,10,8),f,3,x:1,y:5);
        var composite=d.AddComposite(24,12,v=>{v.AddText("中文",new(0,0,12,10),f,4,x:1,y:6,advances:[4]);v.AddText("测试",new(8,0,14,10),f,4,x:1,y:6,advances:[4]);});
        for(var i=0;i<3;i++)
        {
            var page=d.AddPage().UseTemplate(template.Id);page.AddText("中文测试",new(5,15,60,10),f,4,x:2,y:7,advances:[4,4,4]);page.AddText("中文测试中文测试",new(5,35,80,10),f,4,x:2,y:7,advances:Enumerable.Repeat(4d,7).ToArray());
            page.AddBlock(v=>{v.AddText("中文",new(5,50,60,10),f,4,x:2,y:7,advances:[4]);v.AddText("测试",new(5,60,60,10),f,4,x:2,y:7,advances:[4]);});page.AddComposite(composite,new(60,55,24,12));
        }
        using var original=Open(d.BuildPackage());var package=Change(original,(name,xml)=>
        {if(!name.Contains("Pages/Page_",StringComparison.Ordinal)||!name.EndsWith("Content.xml",StringComparison.Ordinal))return;var text=xml.Descendants(OfdXml.Namespace+"TextObject").First();foreach(var code in text.Elements(OfdXml.Namespace+"TextCode").ToArray())code.Remove();foreach(var code in new[]{new TextCode("中",2,7),new(" ",6,7),new("文",6,7),new("测试",10,7,"4")})text.Add(OfdXml.Element("TextCode",code.X is{}x?new XAttribute("X",OfdXml.Number(x)):null,code.Y is{}y?new XAttribute("Y",OfdXml.Number(y)):null,code.DeltaX is{}dx?new XAttribute("DeltaX",dx):null,code.Text));});
        using var r=Open(package);Eq(4,r.FindSourceTextAcrossCodes(1,All,"中文测试").Count);Eq(2,r.FindSourceTextInRegion(1,All,"中文测试").Count);
        var expanded=r.FindSourceTextAcrossCodes(1,All,"中文测试",includeTemplatesAndComposites:true);Eq(5,expanded.Count);Eq(1,expanded.Count(m=>m.Fragments.All(f=>f.CompositeOwnerId is not null)));
        Eq(true,r.FindSourceTextAcrossCodes(1,All,"测试",includeTemplatesAndComposites:true).Any(m=>m.Fragments.All(f=>f.IsTemplate)));
        var edit=new OfdEditor(r,modificationDate:new(2026,10,31));edit.DuplicatePage(1,2).RotatePage(2,90);using var edited=Open(edit.Build());var rotated=edited.FindSourceTextAcrossCodes(2,All,"中文测试",includeTemplatesAndComposites:true);Eq(5,rotated.Count);
        for(var i=0;i<5;i++)for(var j=0;j<expanded[i].Fragments.Count;j++)for(var k=0;k<expanded[i].Fragments[j].Characters.Count;k++){var before=expanded[i].Fragments[j].Characters[k].Baseline;Eq(new Point(80-before.Y,before.X),rotated[i].Fragments[j].Characters[k].Baseline);}
        using var merged=Open(OfdMerger.Build([new(r),new(edited)]));Eq(7,merged.GetPageCount());Eq(5,merged.FindSourceTextAcrossCodes(5,All,"中文测试",includeTemplatesAndComposites:true).Count);_=PdfExporter.Build(merged);_=PageRasterizer.Render(r,1,200,160);
        var assets=ThirdTests.AssetDirectory;Directory.CreateDirectory(assets);package.Write(Path.Combine(assets,"source-spans.ofd"),overwrite:true);
    }
    private static void Eq<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or IOException or NotSupportedException or InvalidOperationException or FormatException or OverflowException){return;}throw new Exception("Expected rejection");}
}
