using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;

internal static class SourcePageSearchTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Source page search null empty and duplicate selections use ascending page membership",Selection),
        ("Source page search retains hidden off-page baselines and complete Unicode offsets",Sources),
        ("Source page search never joins separate codes or pages and retains old region semantics",Boundaries),
        ("Source page search expanded templates composites keep source instance identities",Expanded),
        ("Source page search validates metadata and refuses excessive all-page scans",Admission),
        ("Source page search aggregate failure retains charges without a partial result",Aggregate),
        ("Source page search underlying budgets and per-reader query ceilings remain shared",Budgets),
        ("Source page search survives materialized reorder duplicate merge and signature declarations",Documents)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);m.Position=0;return OfdReader.Open(m);}
    static FixedDocumentBuilder Basic(int count=3)
    {var d=new FixedDocumentBuilder(new("page-search142"),new(0,0,80,60));var f=d.AddFont("Source fixture only");for(var i=0;i<count;i++)d.AddPage().AddText("A中A",new(10,10,30,10),f,4,y:5,advances:[4,4]);return d;}
    static void Selection()
    {
        using var r=Open(Basic().BuildPackage());var all=r.FindSourceTextOnPages("A");Eq("1,2,3",string.Join(',',all.PageNumbers));Eq("1,1,2,2,3,3",string.Join(',',all.Matches.Select(m=>m.PageNumber)));
        var set=r.FindSourceTextOnPages("A",[3,1,3]);Eq("1,3",string.Join(',',set.PageNumbers));Eq("1,1,3,3",string.Join(',',set.Matches.Select(m=>m.PageNumber)));Eq("0,2,0,2",string.Join(',',set.Matches.Select(m=>m.Utf16Start)));
        Eq(6,r.FindSourceTextOnPages("A",[]).Matches.Count);Eq(0,r.FindSourceTextOnPages("absent",[2]).Matches.Count);Eq(true,((IList<int>)set.PageNumbers).IsReadOnly);Eq(true,((IList<SourceTextMatch>)set.Matches).IsReadOnly);
    }
    static void Sources()
    {
        var d=new FixedDocumentBuilder(new("page-source-hidden"),new(0,0,80,60));var f=d.AddFont("Source fixture only");d.AddPage().AddText("𠀀中𠀀",new(500,400,100,10),f,4,y:5,advances:[4,4],style:new(Visible:false));using var r=Open(d.BuildPackage());var found=r.FindSourceTextOnPages("𠀀").Matches;Eq(2,found.Count);Eq("0,3",string.Join(',',found.Select(m=>m.Utf16Start)));Eq(true,found.All(m=>m.Utf16Length==2&&m.Characters.Count==1&&m.Characters[0].UnicodeScalar==0x20000));Eq(500d,found[0].Characters[0].Baseline.X);Eq(405d,found[0].Characters[0].Baseline.Y);
        Eq(0,r.FindSourceTextInRegion(1,new(0,0,80,60),"𠀀").Count);
    }
    static void Boundaries()
    {
        var d=new FixedDocumentBuilder(new("page-boundaries"),new(0,0,80,60));var f=d.AddFont("Source fixture only");d.AddPage().AddText("AB",new(10,10,20,10),f,4,y:5,advances:[4]).AddText("C",new(30,10,20,10),f,4,y:5);d.AddPage().AddText("D",new(10,10,20,10),f,4,y:5);using var r=Open(d.BuildPackage());Eq(0,r.FindSourceTextOnPages("BC").Matches.Count);Eq(0,r.FindSourceTextOnPages("CD").Matches.Count);Eq(0,r.FindSourceTextOnPages("ab").Matches.Count);
        var page=r.FindSourceTextInRegion(1,new(0,0,80,60),"AB").Single();var document=r.FindSourceTextOnPages("AB",[1]).Matches.Single();Eq(page,document with{Characters=page.Characters});Eq(true,page.Characters.SequenceEqual(document.Characters));
    }
    static void Expanded()
    {
        var d=new FixedDocumentBuilder(new("page-expanded"),new(0,0,80,60));var f=d.AddFont("Source fixture only");var t=d.AddTemplate();t.AddText("A",new(2,2,10,5),f,2,y:3);var c=d.AddComposite(20,10,b=>b.AddText("A",new(1,1,10,5),f,2,y:3));d.AddPage().UseTemplate(t.Id).AddComposite(c,new(20,20,20,10)).AddText("A",new(40,30,10,5),f,2,y:3);
        using var r=Open(d.BuildPackage());Eq(1,r.FindSourceTextOnPages("A").Matches.Count);var all=r.FindSourceTextOnPages("A",includeTemplatesAndComposites:true).Matches;Eq(3,all.Count);Eq(true,all.Any(m=>m.IsTemplate));Eq(true,all.Any(m=>m.CompositeOwnerId!=null));Eq(3,all.Select(m=>(m.SourcePath,m.SourceInstance,m.ObjectId)).Distinct().Count());
    }
    static void Admission()
    {
        using var r=Open(Basic().BuildPackage());foreach(var word in new[]{"","\uD800",new string('x',257)})Refuse<ArgumentException>(()=>r.FindSourceTextOnPages(word));Eq(0L,r.SourcePageSearchUsage.Queries);
        Refuse<ArgumentOutOfRangeException>(()=>r.FindSourceTextOnPages("A",[0]));Refuse<InvalidDataException>(()=>r.FindSourceTextOnPages("A",Enumerable.Repeat(1,129).ToArray()));Eq(0L,r.SourcePageSearchUsage.Queries);
        Refuse<ArgumentOutOfRangeException>(()=>r.FindSourceTextOnPages("A",[4]));Eq(0L,r.SourcePageSearchUsage.PageVisits);
        Refuse<InvalidDataException>(()=>r.FindSourceTextOnPages("A",limits:new(MaxPages:2)));Eq(0L,r.SourcePageSearchUsage.PageVisits);Eq(2,r.FindSourceTextOnPages("A",Enumerable.Repeat(1,128).ToArray(),limits:new(MaxPages:1)).Matches.Count);
        using var many=Open(Basic(33).BuildPackage());Refuse<InvalidDataException>(()=>many.FindSourceTextOnPages("A"));Eq(0L,many.SourcePageSearchUsage.PageVisits);Eq(2,many.FindSourceTextOnPages("A",[33]).Matches.Count);
    }
    static void Aggregate()
    {
        using var r=Open(Basic().BuildPackage());Refuse<InvalidDataException>(()=>r.FindSourceTextOnPages("A",limits:new(MaxMatches:3)));Eq(2L,r.SourcePageSearchUsage.PageVisits);Eq(3L,r.SourcePageSearchUsage.Matches);Eq(3L,r.SourceTextSearchUsage.Matches);Eq(true,r.SourcePageSearchUsage.ReservedOutputBytes>0);
        using var small=Open(Basic().BuildPackage());Refuse<InvalidDataException>(()=>small.FindSourceTextOnPages("A",limits:new(MaxOutputReservationBytes:1)));Eq(0L,small.SourcePageSearchUsage.Matches);Eq(1L,small.SourcePageSearchUsage.PageVisits);
        using var work=Open(Basic().BuildPackage());Refuse<InvalidDataException>(()=>work.FindSourceTextOnPages("A",limits:new(MaxCoordinationWork:1)));Eq(1L,work.SourcePageSearchUsage.Queries);Eq(0L,work.SourcePageSearchUsage.PageVisits);
    }
    static void Budgets()
    {
        using var r=Open(Basic().BuildPackage());Refuse<InvalidDataException>(()=>r.FindSourceTextOnPages("A",searchLimits:new(MaxMatches:1)));Eq(1L,r.SourcePageSearchUsage.Matches);Eq(1L,r.SourceTextSearchUsage.Matches);
        using var q=Open(Basic(1).BuildPackage());for(var n=0;n<64;n++)Eq(0,q.FindSourceTextOnPages("absent").Matches.Count);Refuse<InvalidDataException>(()=>q.FindSourceTextOnPages("absent"));Eq(64L,q.SourcePageSearchUsage.Queries);
        using var inner=Open(Basic().BuildPackage());Refuse<InvalidDataException>(()=>inner.FindSourceTextOnPages("A",regionLimits:new(MaxObjects:1,MaxScalars:1)));Eq(1L,inner.SourcePageSearchUsage.PageVisits);Eq(true,inner.TextRegionUsage.Scalars>0);
    }
    static void Documents()
    {
        using var source=Open(Basic().BuildPackage());var edit=new Ofdrw.Tool.OfdEditor(source,modificationDate:new(2026,11,3)).Reorder([3,1,2]).DuplicatePage(1,4);using var e=Open(edit.Build());Eq("1,4",string.Join(',',e.FindSourceTextOnPages("A",[4,1,4]).PageNumbers));Eq(4,e.FindSourceTextOnPages("A",[4,1,4]).Matches.Count);
        using var m=Open(Ofdrw.Tool.OfdMerger.Build([new(source),new(e)]));Eq(14,m.FindSourceTextOnPages("A").Matches.Count);
        var aliases=new OfdPackageBuilder();foreach(var p in source.Parts){if(p=="OFD.xml"){var x=source.ReadXmlPart(p);var body=new XElement(x.Root!.Element(OfdXml.Namespace+"DocBody")!);body.Element(OfdXml.Namespace+"DocInfo")!.Element(OfdXml.Namespace+"DocID")!.Value="alias142";x.Root.Add(body);aliases.AddXml(p,x);}else aliases.AddPart(p,source.ReadPart(p));}using var alias=Open(aliases);Eq(true,alias.FindSourceTextOnPages("A",documentIndex:1).Matches.All(hit=>hit.DocumentIndex==1));Eq(6,alias.FindSourceTextOnPages("A",documentIndex:1).Matches.Count);
        var signed=new OfdPackageBuilder();foreach(var p in source.Parts){if(p=="OFD.xml"){var x=source.ReadXmlPart(p);x.Root!.Element(OfdXml.Namespace+"DocBody")!.Add(OfdXml.Element("Signatures","must-not-follow"));signed.AddXml(p,x);}else signed.AddPart(p,source.ReadPart(p));}using var s=Open(signed);Eq(6,s.FindSourceTextOnPages("A").Matches.Count);s.Dispose();Refuse<ObjectDisposedException>(()=>s.FindSourceTextOnPages("A"));
    }
}
