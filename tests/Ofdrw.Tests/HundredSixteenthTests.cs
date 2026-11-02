using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class HundredSixteenthTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Writer emits nested immutable outlines bookmarks and all supported internal destinations",Model),
        ("Writer navigation validates actual body IDs and current physical application viewports",Targets),
        ("Writer resolves template area order ties and page overrides exactly as Reader",TemplateAreas),
        ("Writer rechecks later area mutations without consuming IDs on failed builds",Mutation),
        ("Null and empty writer navigation preserve legacy bytes and large no-navigation path",Legacy),
        ("Writer navigation retains existing model depth name and page budgets",Bounds),
        ("Generated navigation survives PDF rotation page ordering and merge with dangling targets refused",Composition)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected writer navigation refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static FixedDocumentBuilder Basis(out FixedPageBuilder a,out FixedPageBuilder b)
    {
        var d=new FixedDocumentBuilder(new("writer116",Title:"中文导航"),new(10,20,100,80));var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());
        a=d.AddPage().AddText("A中",new(15,25,50,20),f,4,y:8);b=d.AddPage().SetArea(new(new(5,7,80,90),new(10,12,60,70))).AddText("B",new(15,20,50,20),f,4,y:8);return d;
    }
    static void Model()
    {
        var d=Basis(out var a,out var b);var kinds=new[]{new OfdDestination(a.Id),new(b.Id,DestinationKind.XYZ,20,30,1.5),new(a.Id,DestinationKind.FitH,Top:40),new(b.Id,DestinationKind.FitV,Left:15),new(b.Id,DestinationKind.FitR,15,20){Right=50,Bottom=50}};
        var books=kinds.Select((v,i)=>new OfdBookmark("目标"+i,v)).ToArray();d.Navigation=new(books,[new("目录",children:books.Select(v=>new OfdOutline(v.Name,new(Bookmark:v.Name))),expanded:false,advisoryCount:999),new("直接",new(kinds[1]))]);
        using var r=Open(d.BuildPackage());var n=r.GetNavigation();Eq(5,n.Bookmarks.Count);Eq(2,n.Outlines.Count);Eq(false,n.Outlines[0].Expanded);Eq(999,n.Outlines[0].AdvisoryCount);Eq(5,n.Outlines[0].Children.Count);
        for(var i=0;i<kinds.Length;i++){Eq(kinds[i],n.Bookmarks[i].Destination);Eq(kinds[i],n.Resolve(n.Outlines[0].Children[i].Target!));}Eq(true,PdfExporter.Build(r).Length>100);
    }
    static void Targets()
    {
        var d=Basis(out var a,out var b);var t=d.AddTemplate("Not a page",new(0,0,200,200));
        foreach(var target in new[]{new OfdDestination(t.Id),new(new OfdId(999999)),new(b.Id,DestinationKind.XYZ,8,20),new(a.Id,DestinationKind.FitH,Top:0),new(b.Id,DestinationKind.FitR,15,20){Right=75,Bottom=50}})
        {d.Navigation=new([new("target",target)]);Reject(()=>d.BuildPackage());}
        d.Navigation=new([new("edge",new(b.Id,DestinationKind.XYZ,70,82))]);using var r=Open(d.BuildPackage());Eq(70d,r.GetNavigation().Bookmarks[0].Destination.Left);
    }
    static void TemplateAreas()
    {
        var d=new FixedDocumentBuilder(new("templates116"),new(0,0,300,300));var first=d.AddTemplate("first",new(10,20,20,20),LayerType.Foreground);var tie=d.AddTemplate("tie",new(60,70,20,20),LayerType.Foreground);var lower=d.AddTemplate("lower",new(100,110,20,20),LayerType.Background);
        var p=d.AddPage().UseTemplate(first.Id,LayerType.Background).UseTemplate(tie.Id,LayerType.Foreground).UseTemplate(lower.Id,LayerType.Foreground);
        d.Navigation=new([new("point",new(p.Id,DestinationKind.XYZ,15,25))]);using(var r=Open(d.BuildPackage()))Eq(new Box(10,20,20,20),r.GetPageBox(1));
        d.Navigation=new([new("point",new(p.Id,DestinationKind.XYZ,65,75))]);Reject(()=>d.BuildPackage());
        first.SetArea(new(new(60,70,20,20)));using(var r=Open(d.BuildPackage()))Eq(new Box(60,70,20,20),r.GetPageBox(1));
        p.SetArea(new(new(0,0,5,5)));Reject(()=>d.BuildPackage());d.Navigation=new([new("point",new(p.Id,DestinationKind.XYZ,2,2))]);using var own=Open(d.BuildPackage());Eq(new Box(0,0,5,5),own.GetPageBox(1));
    }
    static void Mutation()
    {
        var d=Basis(out var a,out var b);var nav=new OfdNavigation([new("point",new(b.Id,DestinationKind.XYZ,20,30))]);d.Navigation=nav;var original=Bytes(d.BuildPackage());
        b.SetArea(new(new(5,7,80,90),new(30,40,10,10)));Reject(()=>d.BuildPackage());Eq(nav,d.Navigation);
        b.SetArea(new(new(5,7,80,90),new(10,12,60,70)));Eq(true,original.SequenceEqual(Bytes(d.BuildPackage())));using var snapshot=OfdReader.Open(new MemoryStream(original,false));Eq(snapshot.GetDocument().MaxUnitId+1,d.AddPage().Id.Value);
    }
    static void Legacy()
    {
        var d=Basis(out _,out _);var original=Bytes(d.BuildPackage());d.Navigation=OfdNavigation.Empty;Eq(true,original.SequenceEqual(Bytes(d.BuildPackage())));d.Navigation=null;Eq(true,original.SequenceEqual(Bytes(d.BuildPackage())));
        var many=new FixedDocumentBuilder(new("many116"));var page=many.AddPage();for(var i=1;i<1001;i++)many.AddPage();_=many.BuildPackage();many.Navigation=new([new("fit",new(page.Id))]);Reject(()=>many.BuildPackage());many.Navigation=OfdNavigation.Empty;_=many.BuildPackage();
    }
    static void Bounds()
    {
        var d=Basis(out var a,out _);Reject(()=>new OfdNavigation([new("same",new(a.Id)),new("same",new(a.Id))]));Reject(()=>new OfdNavigation(outlines:[new("x",new(Bookmark:"missing"))]));
        var node=new OfdOutline("leaf");for(var i=0;i<16;i++)node=new("node",children:[node]);var root=node;Reject(()=>new OfdNavigation(outlines:[root]));
        d.Navigation=new(outlines:[new("container")]);using var r=Open(d.BuildPackage());Eq(1,r.GetNavigation().Outlines.Count);Eq(0,r.GetNavigation().Bookmarks.Count);
    }
    static void Composition()
    {
        var d=Basis(out var a,out var b);d.Navigation=new([new("chapter",new(b.Id,DestinationKind.XYZ,20,30))],[new("Go",new(Bookmark:"chapter"))]);using var source=Open(d.BuildPackage());var edit=new OfdEditor(source,modificationDate:new(2026,11,2)).Reorder([2,1]).RotatePage(1,90);using var result=Open(edit.Build());var target=result.GetNavigation().Bookmarks[0].Destination;Eq(result.GetDocument().Pages[0].Id,target.PageId);Eq(72d,target.Left);Eq(22d,target.Top);_=PdfExporter.Build(result);
        Reject(()=>new OfdEditor(source).RemovePages([2]).Build());var other=new FixedDocumentBuilder(new("blank116"));other.AddPage();using var blank=Open(other.BuildPackage());using var merged=Open(OfdMerger.Build([new(source),new(blank)]));Eq(3,merged.GetPageCount());Eq(merged.GetDocument().Pages[1].Id,merged.GetNavigation().Bookmarks[0].Destination.PageId);using var repeated=Open(OfdMerger.Build([new(source),new(source)]));Eq(4,repeated.GetPageCount());Eq(1,repeated.GetNavigation().Bookmarks.Count);Eq(repeated.GetDocument().Pages[1].Id,repeated.GetNavigation().Bookmarks[0].Destination.PageId);
        using var twin=Open(d.BuildPackage());Reject(()=>OfdMerger.Build([new(source),new(twin)]));
    }
}
