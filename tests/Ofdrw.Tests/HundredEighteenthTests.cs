using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class HundredEighteenthTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Writer direct graphic links generate all bounded destinations without document navigation",Direct),
        ("Writer replaces and clears links atomically without consuming identities",Replacement),
        ("Writer object links recheck actual target body page and current destination area",Targets),
        ("Writer object links validate host viewport and template area fallback",Areas),
        ("Writer refuses hidden clipped template grouped and composite link owners",Unsupported),
        ("Writer object links enforce per page aggregate and page lookup budgets",Bounds),
        ("Writer bookmark links resolve exact current declarations without interpreting names as URLs",Bookmarks),
        ("Writer generated links survive page reorder rotation and merge and refuse dangling removal",Composition),
        ("Clearing writer links preserves no action package bytes and later build snapshots",Legacy)
    ];
    static readonly PathData Rect=PathData.Parse("S 0 0 L 10 0 L 10 10 L 0 10 C");
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static FixedDocumentBuilder Basis(out FixedPageBuilder a,out FixedPageBuilder b)
    {
        var d=new FixedDocumentBuilder(new("writer118",Title:"中文链接"),new(10,20,100,80));var font=d.AddEmbeddedFont("Owned",SyntheticFont.Create());
        a=d.AddPage().AddText("A中",new(15,25,50,20),font,4,y:8);b=d.AddPage().SetArea(new(new(5,7,80,90),new(10,12,60,70))).AddText("B",new(15,20,50,20),font,4,y:8);return d;
    }
    static void Direct()
    {
        var d=Basis(out var a,out var b);var xyz=new OfdDestination(b.Id,DestinationKind.XYZ,20,30,1.5);a.SetLastObjectLink(new(xyz));var image=d.AddRgbImage(1,1,[200,40,20]);
        a.AddPath(Rect,new(20,55,10,10)).SetLastObjectLink(new(new(b.Id,DestinationKind.FitH,Top:30)));
        a.AddImage(image,new(40,55,10,10)).SetLastObjectLink(new(new(b.Id,DestinationKind.FitV,Left:20)));
        a.AddPath(Rect,new(60,55,10,10)).SetLastObjectLink(new(new(b.Id,DestinationKind.FitR,15,20){Right=50,Bottom=50}));b.SetLastObjectLink(new(new(a.Id)));
        using var r=Open(d.BuildPackage());r.ValidateAllLinks();Eq(false,r.GetNavigation().HasContent);Eq(4,r.GetPageLinks(1).Count);Eq(xyz,r.GetPageLinks(1)[0].Destination);Eq(new Box(15,25,50,20),r.GetPageLinks(1)[0].Boundary);Eq(false,r.GetPageLinks(1)[0].HasExplicitRegion);Eq(a.Id,r.GetPageLinks(2)[0].Destination.PageId);_=PdfExporter.Build(r);
    }
    static void Replacement()
    {
        var d=Basis(out var a,out var b);var body=Bytes(d.BuildPackage());a.SetLastObjectLink(new(new(b.Id)));var linked=Bytes(d.BuildPackage());
        Refuse<InvalidDataException>(()=>a.SetLastObjectLink(new()));Eq(true,linked.SequenceEqual(Bytes(d.BuildPackage())));
        Refuse<InvalidDataException>(()=>a.SetLastObjectLink(new(new(b.Id),"ambiguous")));Eq(true,linked.SequenceEqual(Bytes(d.BuildPackage())));
        a.SetLastObjectLink(new(new(a.Id)));using(var r=Open(d.BuildPackage())){Eq(1,r.GetPageLinks(1).Count);Eq(a.Id,r.GetPageLinks(1)[0].Destination.PageId);}
        a.SetLastObjectLink(null);Eq(true,body.SequenceEqual(Bytes(d.BuildPackage())));using var before=OfdReader.Open(new MemoryStream(body,false));Eq(before.GetDocument().MaxUnitId+1,d.AddPage().Id.Value);
    }
    static void Targets()
    {
        var d=Basis(out var a,out var b);var template=d.AddTemplate("not a body page",new(0,0,100,100));
        foreach(var id in new[]{template.Id,new OfdId(999999)}){a.SetLastObjectLink(new(new(id)));Refuse<InvalidDataException>(()=>d.BuildPackage());}
        a.SetLastObjectLink(new(new(b.Id,DestinationKind.XYZ,20,30)));var valid=Bytes(d.BuildPackage());b.SetArea(new(new(5,7,80,90),new(30,40,10,10)));
        using var target=new MemoryStream();target.Write([1,2,3]);Refuse<NotSupportedException>(()=>d.Write(target));Eq(true,target.ToArray().SequenceEqual(new byte[]{1,2,3}));
        b.SetArea(new(new(5,7,80,90),new(10,12,60,70)));Eq(true,valid.SequenceEqual(Bytes(d.BuildPackage())));
    }
    static void Areas()
    {
        var d=new FixedDocumentBuilder(new("area118"),new(0,0,300,300));var first=d.AddTemplate("first",new(10,20,30,30),LayerType.Foreground);var tie=d.AddTemplate("tie",new(100,100,30,30),LayerType.Foreground);var p=d.AddPage().UseTemplate(first.Id).UseTemplate(tie.Id).AddPath(Rect,new(15,25,10,10));var target=d.AddPage();p.SetLastObjectLink(new(new(target.Id)));
        using(var r=Open(d.BuildPackage()))Eq(new Box(15,25,10,10),r.GetPageLinks(1)[0].Boundary);
        first.SetArea(new(new(100,100,30,30)));Refuse<NotSupportedException>(()=>d.BuildPackage());p.SetArea(new(new(10,20,30,30),new(20,20,20,30)));Refuse<NotSupportedException>(()=>d.BuildPackage());
        p.SetArea(new(new(10,20,30,30)));using var own=Open(d.BuildPackage());Eq(1,own.GetPageLinks(1).Count);
    }
    static void Unsupported()
    {
        var d=Basis(out _,out var b);var dest=new NavigationTarget(new(b.Id));var empty=d.AddPage();Refuse<InvalidOperationException>(()=>empty.SetLastObjectLink(dest));
        var template=d.AddTemplate().AddPath(Rect,new(0,0,10,10));Refuse<NotSupportedException>(()=>template.SetLastObjectLink(dest));
        var group=d.AddPage().AddBlock(block=>block.AddPath(Rect,new(15,25,10,10)));Refuse<NotSupportedException>(()=>group.SetLastObjectLink(dest));
        var resource=d.AddComposite(10,10,c=>c.AddPath(Rect,new(0,0,10,10)));var composite=d.AddPage().AddComposite(resource,new(15,25,10,10));Refuse<NotSupportedException>(()=>composite.SetLastObjectLink(dest));
        foreach(var style in new[]{new GraphicStyle(Visible:false),new GraphicStyle(Clips:ClipSet.Polygon(Rect))})
        {var page=d.AddPage().AddPath(Rect,new(15,25,10,10),style:style);var bytes=Bytes(d.BuildPackage());Refuse<NotSupportedException>(()=>page.SetLastObjectLink(dest));Eq(true,bytes.SequenceEqual(Bytes(d.BuildPackage())));}
    }
    static void Bounds()
    {
        var d=new FixedDocumentBuilder(new("budgets118"),new(0,0,40,40));var a=d.AddPage();var target=new NavigationTarget(new(a.Id));
        for(var i=0;i<256;i++)a.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target);using(var r=Open(d.BuildPackage()))Eq(256,r.GetPageLinks(1).Count);
        a.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target);Refuse<InvalidDataException>(()=>d.BuildPackage());a.SetLastObjectLink(null);
        for(var page=1;page<16;page++){var p=d.AddPage();for(var i=0;i<256;i++)p.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target);}
        using(var r=Open(d.BuildPackage())){r.ValidateAllLinks();Eq(4096,r.ObjectLinkUsage.PhysicalLinks);}
        d.AddPage().AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target);Refuse<InvalidDataException>(()=>d.BuildPackage());
        var many=new FixedDocumentBuilder(new("pagebudget118"));var first=many.AddPage().AddPath(Rect,new(1,1,10,10));first.SetLastObjectLink(new(new(first.Id)));for(var i=1;i<1001;i++)many.AddPage();Refuse<InvalidDataException>(()=>many.BuildPackage());first.SetLastObjectLink(null);_=many.BuildPackage();
    }
    static void Bookmarks()
    {
        var d=Basis(out var a,out var b);a.SetLastObjectLink(new(Bookmark:"https://example.invalid/internal-name"));Refuse<InvalidDataException>(()=>d.BuildPackage());
        d.Navigation=new([new("https://example.invalid/internal-name",new(b.Id))]);using(var r=Open(d.BuildPackage()))Eq(b.Id,r.GetPageLinks(1)[0].Destination.PageId);
        var valid=Bytes(d.BuildPackage());d.Navigation=null;Refuse<InvalidDataException>(()=>d.BuildPackage());d.Navigation=new([new("https://example.invalid/internal-name",new(b.Id))]);Eq(true,valid.SequenceEqual(Bytes(d.BuildPackage())));
        a.SetLastObjectLink(new(Bookmark:"HTTPS://example.invalid/internal-name"));Refuse<InvalidDataException>(()=>d.BuildPackage());
    }
    static void Composition()
    {
        var d=Basis(out var a,out var b);a.SetLastObjectLink(new(new(b.Id,DestinationKind.XYZ,20,30)));b.SetLastObjectLink(new(new(a.Id)));using var source=Open(d.BuildPackage());
        using var edited=Open(new OfdEditor(source,modificationDate:new(2026,11,2)).Reorder([2,1]).RotatePage(1,90).Build());
        Eq(new Box(62,17,20,50),edited.GetPageLinks(1)[0].Boundary);Eq(edited.GetDocument().Pages[1].Id,edited.GetPageLinks(1)[0].Destination.PageId);Eq(72d,edited.GetPageLinks(2)[0].Destination.Left);Eq(22d,edited.GetPageLinks(2)[0].Destination.Top);_=PdfExporter.Build(edited);
        Refuse<NotSupportedException>(()=>new OfdEditor(source).RemovePages([2]).Build());var other=new FixedDocumentBuilder(new("blank118"));other.AddPage();using var blank=Open(other.BuildPackage());using var merged=Open(OfdMerger.Build([new(source),new(blank)]));merged.ValidateAllLinks();Eq(3,merged.GetPageCount());Eq(merged.GetDocument().Pages[1].Id,merged.GetPageLinks(1)[0].Destination.PageId);
    }
    static void Legacy()
    {
        var d=Basis(out var a,out var b);var original=Bytes(d.BuildPackage());a.SetLastObjectLink(new(new(b.Id)));var linked=Bytes(d.BuildPackage());a.SetLastObjectLink(null);d.Navigation=OfdNavigation.Empty;Eq(true,original.SequenceEqual(Bytes(d.BuildPackage())));d.Navigation=null;Eq(true,original.SequenceEqual(Bytes(d.BuildPackage())));
        using var snapshot=OfdReader.Open(new MemoryStream(linked,false));a.SetLastObjectLink(new(new(a.Id)));Eq(b.Id,snapshot.GetPageLinks(1)[0].Destination.PageId);using var current=Open(d.BuildPackage());Eq(a.Id,current.GetPageLinks(1)[0].Destination.PageId);
    }
}
