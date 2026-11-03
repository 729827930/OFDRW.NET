using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using PngImage=Ofdrw.Imaging.PngImage;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class CanvasReuseTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Canvas group targets preserve old null API and empty no-op semantics",EmptyAndNull),
        ("Canvas nested block append captures ordered immutable path image leaves",NestedOrder),
        ("Canvas reusable vector retains literal viewport alpha clip and native pixels",CompositeGeometry),
        ("Canvas reused across documents registers images in each owning resource scope",Ownership),
        ("Canvas group target failures charge work without attaching partial groups",Limits),
        ("Canvas reused vectors survive nesting template page editing merge and PDF",Pipeline)
    ];
    static readonly Box View=new(3,4,30,24);
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static FlowImageAsset Asset()=>new(PngEncoder.EncodeRgba(2,2,[240,30,10,255,30,220,80,128,70,20,230,0,240,190,60,255]));
    static VectorCanvas Canvas()
    {
        var c=new VectorCanvas(View);
        return c.SetFillColor(new(30,70,220)).FillRect(0,0,30,24).Save()
            .Translate(2,2).BeginPath().Rect(0,0,18,14).Clip().SetGlobalAlpha(.5)
            .DrawImage(Asset(),new(1,1,16,12)).SetFillColor(new(20,180,70))
            .FillRect(6,4,3,2).Restore();
    }
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static XDocument PageXml(OfdReader r)=>OfdXml.Parse(Encoding.UTF8.GetString(r.ReadPart(r.GetPagePath(1))));
    static void EmptyAndNull()
    {
        var c=new VectorCanvas(View);Refuse<ArgumentNullException>(()=>c.DrawTo(null!));
        Refuse<ArgumentNullException>(()=>c.DrawToBlock(null!));Refuse<ArgumentNullException>(()=>c.DrawToComposite(null!));Eq(3,c.Usage.Operations);
        var d=new FixedDocumentBuilder(new("canvas-empty147"));var page=d.AddPage();
        page.AddBlock(b=>c.DrawToBlock(b));var id=d.AddComposite(40,35,v=>c.DrawToComposite(v));page.AddComposite(id,new(0,0,40,35));
        using var r=Open(d.BuildPackage());Eq(1,PageXml(r).Descendants(OfdXml.Namespace+"PageBlock").Count());Eq(0,r.GetComposite(id).Objects.Count);Eq(0,c.ImageUsage.PaintedImages);
    }
    static void NestedOrder()
    {
        var c=Canvas();var d=new FixedDocumentBuilder(new("canvas-block147"));var page=d.AddPage();
        var path=PathData.Parse("M 0 0 L 2 0 L 2 2 L 0 2 C");
        page.AddBlock(b=>{b.AddPath(path,new(0,0,2,2));c.DrawToBlock(b);b.AddPath(path,new(50,50,2,2));});
        c.SetFillColor(new(1,2,3)).FillRect(20,20,2,2);
        using var r=Open(d.BuildPackage());Eq("PathObject,PathObject,ImageObject,PathObject,PathObject",string.Join(',',r.GetPage(1).Objects.Select(o=>o.Kind)));
        var groups=PageXml(r).Descendants(OfdXml.Namespace+"PageBlock").ToArray();Eq(2,groups.Length);
        Eq("PathObject,ImageObject,PathObject",string.Join(',',groups[1].Elements().Select(e=>e.Name.LocalName)));
        var ids=PageXml(r).Descendants().Attributes("ID").Select(a=>a.Value).ToArray();Eq(ids.Length,ids.Distinct().Count());
    }
    static void CompositeGeometry()
    {
        var c=Canvas();var direct=new FixedDocumentBuilder(new("canvas-direct147"),new(0,0,40,35));c.DrawTo(direct.AddPage());
        var vector=new FixedDocumentBuilder(new("canvas-vector147"),new(0,0,40,35));var id=vector.AddComposite(40,35,v=>c.DrawToComposite(v));vector.AddPage().AddComposite(id,new(0,0,40,35));
        using var a=Open(direct.BuildPackage());using var b=Open(vector.BuildPackage());var resource=b.GetComposite(id);Eq(1,resource.Entries.Count);Eq(3,resource.Objects.Count);
        var image=resource.Objects.Single(o=>o.Kind=="ImageObject");Eq(View,image.Boundary!.Value);Eq(new AffineMatrix(16,0,0,12,3,3),image.Style.Transform!.Value);Eq((byte)127,image.Style.Alpha!.Value);Eq(false,image.Style.Clips!.TransformWithObject);
        Eq(true,PageRasterizer.Render(a,1,160,140).SequenceEqual(PageRasterizer.Render(b,1,160,140)));
        var saved=resource.ToXml();saved.RequireElement("Content").RemoveNodes();Eq(3,b.GetComposite(id).Objects.Count);
    }
    static void Ownership()
    {
        var c=Canvas();var expected=c.BuildDrawing().Single(p=>p.Image!=null).Image!.GetPngBytes();
        foreach(var sentinel in new[]{false,true})
        {
            var d=new FixedDocumentBuilder(new(sentinel?"canvas-owner-b147":"canvas-owner-a147"));
            if(sentinel)d.AddRgbImage(1,1,[1,2,3]);
            var id=d.AddComposite(40,35,v=>c.DrawToComposite(v));d.AddPage().AddComposite(id,new(0,0,40,35)).AddComposite(id,new(50,0,40,35));
            using var r=Open(d.BuildPackage());Eq(6,r.GetRenderableSequence(1).Sum(s=>s.Layer.Objects.Count));
            var image=r.GetComposite(id).Objects.Single(o=>o.Kind=="ImageObject");Eq(true,expected.SequenceEqual(r.GetResources().ReadImageData(image.ResourceId!.Value)));
            Eq(sentinel?2:1,r.Parts.Count(p=>p.EndsWith(".png",StringComparison.Ordinal)));
        }
    }
    static void Limits()
    {
        var d=new FixedDocumentBuilder(new("canvas-target-limits147"));var page=d.AddPage();
        var measured=Canvas();var encoded=measured.BuildDrawing().Single(p=>p.Image!=null).Image!.GetPngBytes().Length;
        var c=new VectorCanvas(View,null,new(MaxWork:measured.ImageUsage.Work+encoded-1));
        c.DrawImage(Asset(),new(1,1,16,12));var before=c.ImageUsage.Work;
        // This instance's input work is equal: the other canvas has one identical image.
        Refuse<InvalidDataException>(()=>page.AddBlock(b=>c.DrawToBlock(b)));
        Eq(before,c.ImageUsage.Work);Eq(2,c.Usage.Operations);Eq(1,c.ImageUsage.DecodeAttempts);using(var r=Open(d.BuildPackage()))Eq(0,r.GetPage(1).Objects.Count);
        var many=new VectorCanvas(View);for(var i=0;i<65;i++)many.FillRect(0,0,1,1);
        Refuse<InvalidDataException>(()=>d.AddComposite(40,35,v=>many.DrawToComposite(v)));
        var path=PathData.Parse("M 0 0 L 1 0 L 1 1 C");var two=new VectorCanvas(View);two.FillRect(0,0,1,1).FillRect(2,2,1,1);
        var full=d.AddComposite(40,35,v=>
        {
            for(var i=0;i<63;i++)v.AddPath(path,new(0,0,1,1));
            Refuse<InvalidDataException>(()=>two.DrawToComposite(v));v.AddPath(path,new(0,0,1,1));
        });
        var groups=d.AddComposite(40,35,v=>
        {
            for(var i=0;i<64;i++)v.AddBlock(_=>{});
            var one=new VectorCanvas(View);one.FillRect(0,0,1,1);
            Refuse<InvalidDataException>(()=>one.DrawToComposite(v));
        });
        using(var r=Open(d.BuildPackage())){Eq(64,r.GetComposite(full).Objects.Count);Eq(64,r.GetComposite(groups).Entries.Count);Eq(0,r.GetComposite(groups).Objects.Count);}
        void Nest(FixedBlockBuilder b,int depth){if(depth==8)Canvas().DrawToBlock(b);else b.AddBlock(n=>Nest(n,depth+1));}
        Refuse<InvalidDataException>(()=>page.AddBlock(b=>Nest(b,1)));using(var r=Open(d.BuildPackage()))Eq(0,r.GetPage(1).Objects.Count);
        // ID gaps/orphan resources are allowed, no whole-writer transaction claim.
    }
    static void Pipeline()
    {
        var d=new FixedDocumentBuilder(new("canvas-template-pipeline147"),new(0,0,100,90));var c=Canvas();var id=d.AddComposite(40,35,v=>c.DrawToComposite(v));
        var outer=d.AddComposite(50,45,v=>v.AddComposite(id,new(2,3,40,35)));var template=d.AddTemplate("Canvas reuse");template.AddComposite(outer,new(10,12,50,45));d.AddPage().UseTemplate(template.Id);d.AddPage().UseTemplate(template.Id);
        using var r=Open(d.BuildPackage());Eq(3,r.GetRenderableSequence(1).Sum(s=>s.Layer.Objects.Count));
        using var edited=Open(new OfdEditor(r,modificationDate:new(2026,11,3)).RotatePage(1,90).DuplicatePage(1,2).Build());Eq(3,edited.GetPageCount());
        using var merged=Open(OfdMerger.Build([new(r),new(edited)]));Eq(5,merged.GetPageCount());
        for(var n=1;n<=5;n++){Eq(3,merged.GetRenderableSequence(n).Sum(s=>s.Layer.Objects.Count));_=PageRasterizer.Render(merged,n,80,72);}
        Eq(true,PdfExporter.Build(merged).Length>100);foreach(var p in merged.Parts.Where(p=>p.EndsWith(".png",StringComparison.Ordinal)))Eq(2,PngImage.Decode(merged.ReadPart(p)).Width);
    }
}
