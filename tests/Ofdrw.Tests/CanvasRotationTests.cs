using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class CanvasRotationTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Canvas fractional degree rotation retains the original integer signature and exact cardinals",Cardinals),
        ("Canvas noncardinal rotation has known geometry and composes in local order",Geometry),
        ("Canvas rotation preserves saved state captured clip and painted snapshots",Snapshots),
        ("Rejected rotation charges operations without mutating transform or attaching a paint",Budgets),
        ("Rotated mixed Chinese canvas works in templates nested vectors PDF SVG and editing",Workflow)
    ];
    static readonly Box View=new(10,10,80,60);
    static readonly string Font=Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf");
    static void Eq<T>(T x,T y){if(!Equals(x,y))throw new Exception($"Expected {x}, actual {y}");}
    static void Near(double x,double y){if(Math.Abs(x-y)>2e-15)throw new Exception($"Expected {x:R}, actual {y:R}");}
    static void Refuse<T>(Action run)where T:Exception{try{run();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static AffineMatrix Paint(VectorCanvas c)=>c.FillRect(0,0,2,1).Build().Last().Style.Transform!.Value;
    static void Cardinals()
    {
        Func<int,VectorCanvas> oldApi=new VectorCanvas(View).Rotate;Eq(true,oldApi!=null);
        foreach(var(degrees,m)in new(int,AffineMatrix)[]{(0,AffineMatrix.Identity),(90,new(0,1,-1,0,0,0)),(180,new(-1,0,0,-1,0,0)),(270,new(0,-1,1,0,0,0)),(360,AffineMatrix.Identity),(-90,new(0,-1,1,0,0,0)),(-360,AffineMatrix.Identity)})
        {Eq(m,Paint(new VectorCanvas(View).Rotate(degrees)));Eq(m,Paint(new VectorCanvas(View).Rotate((double)degrees)));}
    }
    static void Geometry()
    {
        var m=Paint(new VectorCanvas(View).Rotate(30d));Near(Math.Sqrt(3)/2,m.A);Near(.5,m.B);Near(-.5,m.C);Near(Math.Sqrt(3)/2,m.D);Near(1,m.A*m.D-m.B*m.C);
        var c=new VectorCanvas(View).Translate(20,10).Scale(2,.5).Rotate(30d);m=Paint(c);Near(Math.Sqrt(3),m.A);Near(.25,m.B);Near(-1,m.C);Near(Math.Sqrt(3)/4,m.D);Eq(20d,m.E);Eq(10d,m.F);
        var q=Paint(new VectorCanvas(View).Rotate(-37.5).Rotate(37.5));Near(1,q.A);Near(0,q.B);Near(0,q.C);Near(1,q.D);
    }
    static void Snapshots()
    {
        var c=new VectorCanvas(View).BeginPath().Rect(5,5,20,20).Clip().BeginPath().MoveTo(1,2).LineTo(3,4).Save();c.Rotate(22.5).Stroke().Restore().Stroke();var p=c.Build();Eq(2,p.Count);Eq(AffineMatrix.Identity,p[1].Style.Transform!.Value);Eq(false,p[0].Style.Clips!.TransformWithObject);Eq(p[0].Style.Clips!.ToXml().ToString(),p[1].Style.Clips!.ToXml().ToString());Eq(p[0].Path.ToString(),p[1].Path.ToString());var saved=p[0].Style.Transform;c.Rotate(-45d);Eq(saved,p[0].Style.Transform);
    }
    static void Budgets()
    {
        var c=new VectorCanvas(View).Translate(3,4);
        foreach(var d in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity,360.000001,-361d})Refuse<ArgumentOutOfRangeException>(()=>c.Rotate(d));
        Refuse<NotSupportedException>(()=>c.Rotate(double.Epsilon));Eq(new AffineMatrix(1,0,0,1,3,4),Paint(c));Eq(1,c.Usage.PaintedPaths);
        var one=new VectorCanvas(View,new(MaxOperations:1));Refuse<ArgumentOutOfRangeException>(()=>one.Rotate(double.NaN));Eq(1,one.Usage.Operations);Refuse<InvalidDataException>(()=>one.Rotate(30));
        var bounded=new VectorCanvas(View).Scale(10000,10000);Refuse<NotSupportedException>(()=>bounded.Scale(2,2));var m=Paint(bounded);Eq(10000d,m.A);Eq(10000d,m.D);
    }
    static VectorCanvas Mixed(double angle)
    {
        var font=new CanvasFontAsset("Owned OFL layout",File.ReadAllBytes(Font));var image=new FlowImageAsset(PngEncoder.EncodeRgba(2,2,[240,30,10,255,30,220,80,128,70,20,230,0,240,190,60,255]));
        var c=new VectorCanvas(View);c.SetFillColor(new(240,245,250)).FillRect(0,0,80,60).BeginPath().Rect(5,5,70,50).Clip().BeginPath().Save().Translate(40,30).Rotate(angle).SetGlobalAlpha(.65).SetFillColor(new(0,60,140)).FillText("中文测试",font,4,-8,0).SetStrokeColor(new(180,30,40)).SetLineWidth(1).SetLineDash([3,1]).MoveTo(-20,-5).LineTo(20,-5).Stroke().DrawImage(image,new(-10,5,20,8)).Restore();return c;
    }
    static void Workflow()
    {
        var d=new FixedDocumentBuilder(new("rotation183",Title:"中文旋转",CreationDate:new(2026,11,4)),new(0,0,100,80));Mixed(37.5).DrawTo(d.AddPage());
        var unit=d.AddComposite(100,80,c=>Mixed(-30).DrawToComposite(c));var nested=d.AddComposite(100,80,c=>c.AddComposite(unit,new(0,0,100,80)));var template=d.AddTemplate("Rotated canvas",new(0,0,100,80));template.AddComposite(nested,new(0,0,100,80));d.AddPage().UseTemplate(template.Id);
        var pack=d.BuildPackage();using var r=Open(pack);Eq("中文测试",string.Concat(r.ExtractText()));Eq("中文测试中文测试",string.Concat(Enumerable.Range(1,2).SelectMany(p=>r.GetRenderableSequence(p)).SelectMany(s=>s.Layer.Objects).Where(o=>o.Kind=="TextObject").SelectMany(o=>o.ToXml().Descendants(OfdXml.Namespace+"TextCode")).Select(t=>t.Value)));for(var i=1;i<=2;i++){_=PageRasterizer.Render(r,i,200,160);_=SvgPageExporter.Build(r,i);}var pdf=PdfExporter.Build(r);using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var m=Open(OfdMerger.Build([new(r),new(e)]));Eq(5,m.GetPageCount());_=PdfExporter.Build(m);
        var a=ThirdTests.AssetDirectory;Directory.CreateDirectory(a);pack.Write(Path.Combine(a,"canvas-rotation.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(a,"canvas-rotation.pdf"),pdf);File.WriteAllText(Path.Combine(a,"canvas-rotation.json"),JsonSerializer.Serialize(new{angles=new[]{37.5,-30},viewport=View,pageSize=new[]{100,80},image=new byte[]{240,30,10,255,30,220,80,128,70,20,230,0,240,190,60,255}}));
    }
}
