using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class HundredNineteenthTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Body PageBlock writer links retain leaf order identity and page coordinates",Grouped),
        ("Nested writer links trigger actual target bookmark and host validation",Validation),
        ("Template and Composite block descendants never gain body link eligibility",Provenance),
        ("Grouped link replacement and clearing preserve state and package bytes",Replacement),
        ("Grouped link pages retain finite depth and per page action budgets",Bounds),
        ("Grouped link assignment refuses hidden clipped and container owners",Unsupported)
    ];
    static readonly PathData Rect=PathData.Parse("S 0 0 L 10 0 L 10 10 L 0 10 C");
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static void Grouped()
    {
        var d=new FixedDocumentBuilder(new("groups119"),new(10,20,100,80));var font=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var image=d.AddRgbImage(1,1,[1,2,3]);var first=d.AddPage();var target=d.AddPage();
        first.AddBlock(g=>
        {
            g.AddText("A中",new(15,25,40,20),font,4,y:8).SetLastObjectLink(new(new(target.Id)));
            g.AddBlock(n=>{n.AddPath(Rect,new(20,55,10,10)).SetLastObjectLink(new(new(first.Id)));n.AddImage(image,new(40,55,10,10)).SetLastObjectLink(new(new(target.Id)));});
        });
        using var r=Open(d.BuildPackage());r.ValidateAllLinks();var links=r.GetPageLinks(1);Eq(3,links.Count);Eq(new Box(15,25,40,20),links[0].Boundary);Eq(new Box(20,55,10,10),links[1].Boundary);Eq(new Box(40,55,10,10),links[2].Boundary);Eq(target.Id,links[0].Destination.PageId);Eq(first.Id,links[1].Destination.PageId);Eq(3,links.Select(l=>l.ObjectId).Distinct().Count());Eq(false,links.Any(l=>l.HasExplicitRegion));_=PdfExporter.Build(r);
    }
    static void Validation()
    {
        var d=new FixedDocumentBuilder(new("validation119"),new(10,20,100,80));var p=d.AddPage();var target=d.AddPage();
        p.AddBlock(g=>g.AddBlock(n=>n.AddPath(Rect,new(15,25,10,10)).SetLastObjectLink(new(Bookmark:"章"))));Refuse<InvalidDataException>(()=>d.BuildPackage());
        d.Navigation=new([new("章",new(target.Id,DestinationKind.XYZ,20,30))]);using(var r=Open(d.BuildPackage()))Eq(1,r.GetPageLinks(1).Count);
        target.SetArea(new(new(30,40,10,10)));Refuse<NotSupportedException>(()=>d.BuildPackage());target.SetArea(new(new(10,20,100,80)));p.SetArea(new(new(30,40,10,10)));Refuse<NotSupportedException>(()=>d.BuildPackage());
        var foreign=new FixedDocumentBuilder(new("foreign119"));var t=foreign.AddPage();t.AddBlock(g=>g.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(new(new(new OfdId(999999)))));Refuse<InvalidDataException>(()=>foreign.BuildPackage());
        using var stream=new MemoryStream();stream.Write([7,8]);Refuse<InvalidDataException>(()=>foreign.Write(stream));Eq(true,stream.ToArray().SequenceEqual(new byte[]{7,8}));
    }
    static void Provenance()
    {
        var d=new FixedDocumentBuilder(new("scope119"));var p=d.AddPage();var target=new NavigationTarget(new(p.Id));
        Refuse<NotSupportedException>(()=>d.AddTemplate().AddBlock(g=>g.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target)));
        Refuse<NotSupportedException>(()=>d.AddTemplate().AddBlock(g=>g.AddBlock(n=>n.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target))));
        Refuse<NotSupportedException>(()=>d.AddComposite(20,20,c=>c.AddBlock(g=>g.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target))));
        Refuse<NotSupportedException>(()=>d.AddComposite(20,20,c=>c.AddBlock(g=>g.AddBlock(n=>n.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target)))));
        p.AddBlock(g=>g.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target));using var r=Open(d.BuildPackage());Eq(1,r.GetPageLinks(1).Count);
    }
    static void Replacement()
    {
        static byte[] Build(bool edit)
        {
            var d=new FixedDocumentBuilder(new("clear119"));var p=d.AddPage();var target=d.AddPage();
            p.AddBlock(g=>
            {
                g.AddBlock(n=>
                {
                    n.AddPath(Rect,new(1,1,10,10));if(!edit)return;
                    n.SetLastObjectLink(new(new(target.Id)));Refuse<InvalidDataException>(()=>n.SetLastObjectLink(new()));n.SetLastObjectLink(new(new(p.Id)));n.SetLastObjectLink(null);
                });
            });return Bytes(d.BuildPackage());
        }
        Eq(true,Build(false).SequenceEqual(Build(true)));
        var doc=new FixedDocumentBuilder(new("snapshot119"));var page=doc.AddPage();var to=doc.AddPage();FixedBlockBuilder? escaped=null;
        page.AddBlock(g=>{escaped=g;g.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(new(new(to.Id)));});var before=Bytes(doc.BuildPackage());escaped!.SetLastObjectLink(null);Eq(true,before.SequenceEqual(Bytes(doc.BuildPackage()))); // Completed AddBlock snapshots its callback content.
        using var r=OfdReader.Open(new MemoryStream(before,false));Eq(to.Id,r.GetPageLinks(1)[0].Destination.PageId);
    }
    static void Bounds()
    {
        var d=new FixedDocumentBuilder(new("limit119"));var p=d.AddPage();var to=new NavigationTarget(new(p.Id));
        void Depth(FixedBlockBuilder block,int remaining){if(remaining==0)block.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(to);else block.AddBlock(n=>Depth(n,remaining-1));}
        p.AddBlock(g=>Depth(g,7));using(var r=Open(d.BuildPackage()))Eq(1,r.GetPageLinks(1).Count);Refuse<InvalidDataException>(()=>p.AddBlock(g=>Depth(g,8)));
        var many=new FixedDocumentBuilder(new("many119"));var page=many.AddPage();var target=new NavigationTarget(new(page.Id));page.AddBlock(g=>{for(var i=0;i<256;i++)g.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target);});using(var r=Open(many.BuildPackage()))Eq(256,r.GetPageLinks(1).Count);
        page.AddBlock(g=>g.AddPath(Rect,new(1,1,10,10)).SetLastObjectLink(target));Refuse<InvalidDataException>(()=>many.BuildPackage());
    }
    static void Unsupported()
    {
        var d=new FixedDocumentBuilder(new("unsupported119"));var p=d.AddPage();var to=new NavigationTarget(new(p.Id));
        p.AddBlock(g=>
        {
            Refuse<InvalidOperationException>(()=>g.SetLastObjectLink(to));g.AddPath(Rect,new(1,1,10,10),style:new(Visible:false));Refuse<NotSupportedException>(()=>g.SetLastObjectLink(to));
            g.AddPath(Rect,new(1,1,10,10),style:new(Clips:ClipSet.Polygon(Rect)));Refuse<NotSupportedException>(()=>g.SetLastObjectLink(to));
            g.AddBlock(n=>n.AddPath(Rect,new(1,1,10,10)));Refuse<NotSupportedException>(()=>g.SetLastObjectLink(to));
        });using var r=Open(d.BuildPackage());Eq(0,r.GetPageLinks(1).Count);
    }
}
