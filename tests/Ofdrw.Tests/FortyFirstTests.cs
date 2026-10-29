using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class FortyFirstTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("composite general affine wire preserves shear oblique reflection and bounds",Model),
        ("noncommuting nested composite transforms keep exact source origin order",Order),
        ("general affine nominal clip remains a polygon instead of a widened envelope",Clips),
        ("failed composite wrapper validation consumes no document identity",Atomic),
        ("general affine closure retains hidden rejection caching and occurrence budgets",Limits),
        ("general affine resources survive merge quarter turns crop and repeated references",Editing),
        ("general affine solid output stays vector and keeps independent field inheritance",Styles)
    ];
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C");
    private static OfdReader Open(OfdPackageBuilder p,CompositeLimits? limits=null){using var m=new MemoryStream();p.Write(m);m.Position=0;return OfdReader.Open(m,compositeLimits:limits);}
    private static void Model()
    {
        foreach(var m in new[]{new AffineMatrix(1,.1,0,1,0,0),new(1,.2,0,1,0,0),new(.8,.6,-.6,.8,4,5),new(-.8,.6,.6,.8,15,0)})
        {var c=new CompositeObject(new(1),new(2,3,30,30),new(2),new(Transform:m));var x=c.ToXml();Equal(m,CompositeObject.Parse(x).Style!.Transform!.Value);Equal(true,XNode.DeepEquals(x,CompositeObject.Parse(x).ToXml()));}
        foreach(var m in new[]{new AffineMatrix(0,0,0,1,0,0),new(1,1,1,1.0000000000001,0,0),new(1001,.1,0,1,0,0)})Throws(()=>new CompositeObject(new(1),new(0,0,20,20),new(2),new(Transform:m)).ToXml());
    }
    private static FixedDocumentBuilder Document(bool styled=false)
    {
        var d=new FixedDocumentBuilder(new("affine-41"),new(0,0,80,60));var leaf=d.AddComposite(20,20,c=>c.AddPath(Rect,new(2,3,10,12),stroke:false,fill:true,style:new(Transform:new(.8,.2,.1,1,0,0))));
        var root=d.AddComposite(40,35,c=>c.AddComposite(leaf,new(4,5,25,25),new(Transform:new(1,.25,.5,1,0,0))));var pen=styled?d.AddDrawingParameter(new(FillColor:new([20,160,80],alpha:200))):(OfdId?)null;
        d.AddPage().AddComposite(root,new(10,7,50,48),new(DrawParameter:pen,Transform:new(.9,-.2,.3,1,2,15)));return d;
    }
    private static void Order()
    {using var r=Open(Document().BuildPackage());var scene=r.GetRenderableSequence(1).Single();var leaf=scene.Layer.Objects.Single();var p=leaf.TransformPoint(new(1,2));Near(23.925,p.X);Near(31.03,p.Y);Equal(2,r.CompositeUsage.Instances);var u=r.CompositeUsage;Equal(true,ReferenceEquals(r.GetRenderableSequence(1),r.GetRenderableSequence(1)));Equal(u,r.CompositeUsage);}
    private static void Clips()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,30,30));var leaf=d.AddComposite(10,10,c=>c.AddPath(Rect,new(-10,-10,40,40),stroke:false,fill:true,fillColor:new(240,60,30)));d.AddPage().AddComposite(leaf,new(5,5,20,20),new(Transform:new(1,.5,.5,1,0,0)));using var r=Open(d.BuildPackage());var rgb=PageRasterizer.Render(r,1,120,120);
        void Check(int x,int y,bool painted){var at=(y*120+x)*3;Equal(painted?(byte)240:(byte)255,rgb[at]);Equal(painted?(byte)60:(byte)255,rgb[at+1]);}
        Check(23,64,false);Check(60,60,true);Check(76,76,true);Check(82,28,false);
        var graphic=r.GetRenderableSequence(1).Single().Layer.Objects.Single();Equal(false,graphic.Style.Clips!.TransformWithObject);Equal(2,graphic.Style.Clips.ToXml().Elements().Count());_=PdfExporter.Build(r);
    }
    private static void Atomic()
    {
        FixedDocumentBuilder Make(out OfdId unit){var d=new FixedDocumentBuilder(new("affine-atomic"));unit=d.AddComposite(20,20,c=>c.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true));return d;}
        var d=Make(out var unit);var page=d.AddPage();foreach(var style in new[]{new GraphicStyle(Alpha:128),new(Transform:new(1,1,1,1.0000000000001,0,0)),new(Transform:new(1001,.1,0,1,0,0))})Throws(()=>page.AddComposite(unit,new(0,0,20,20),style));Throws(()=>page.AddComposite(unit,new(0,0,0,20)));page.AddComposite(unit,new(0,0,20,20),new(Transform:new(1,.1,0,1,0,0)));
        var baseline=Make(out var same);baseline.AddPage().AddComposite(same,new(0,0,20,20),new(Transform:new(1,.1,0,1,0,0)));using var a=Open(d.BuildPackage());using var b=Open(baseline.BuildPackage());Equal(true,a.Parts.All(n=>a.ReadPart(n).SequenceEqual(b.ReadPart(n))));
    }
    private static void Limits()
    {
        foreach(var limits in new[]{new CompositeLimits(MaxInstances:1),new(MaxExpandedObjects:1,MaxExpandedNodes:1),new(MaxExpandedCharacters:1)})
        {using var r=Open(Document().BuildPackage(),limits);Throws(()=>r.GetRenderableSequence(1));var u=r.CompositeUsage;Throws(()=>r.GetRenderableSequence(1));Equal(u,r.CompositeUsage);Equal(0,u.Instances);}
        using var source=Open(Document().BuildPackage());var p=new OfdPackageBuilder();foreach(var n in source.Parts)
        {if(n!=source.GetPagePath(1)){p.AddPart(n,source.ReadPart(n));continue;}var x=source.ReadXmlPart(n);var root=x.Descendants(OfdXml.Namespace+"CompositeObject").Single();root.SetAttributeValue("Visible",false);root.SetAttributeValue("CTM","1 1 1 1.0000000000001 0 0");p.AddXml(n,x);}using var bad=Open(p);Throws(()=>PageRasterizer.Render(bad,1,80,60));Throws(()=>PdfExporter.Build(bad));Throws(()=>OfdMerger.Build([new(bad)]));
    }
    private static void Editing()
    {
        using var r=Open(Document(true).BuildPackage());using var merged=Open(OfdMerger.Build([new(r),new(r)]));Equal(true,PageRasterizer.Render(r,1,160,120).SequenceEqual(PageRasterizer.Render(merged,2,160,120)));
        using var edit=Open(new OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90).Build());var one=PageRasterizer.Render(edit,1,160,120);var two=PageRasterizer.Render(edit,2,120,160);for(var y=0;y<120;y++)for(var x=0;x<160;x++)for(var c=0;c<3;c++)Equal(one[(y*160+x)*3+c],two[(x*120+119-y)*3+c]);_=PdfExporter.Build(edit);
        var owner=r.GetPage(1).Objects.Single();var world=new AffineMatrix(.8,.6,-.6,.8,10,0);var editor=new OfdEditor(r,modificationDate:new(2026,10,29)).TransformObject(1,owner.Id!.Value,world);Throws(()=>editor.SetObjectAppearance(1,owner.Id!.Value,new(Alpha:128)));
        using var transformed=Open(editor.Build());var source=r.GetRenderableSequence(1).Single().Layer.Objects.Single();var actual=transformed.GetRenderableSequence(1).Single().Layer.Objects.Single().TransformPoint(new(1,2));var expected=world.Transform(source.TransformPoint(new(1,2)));Near(expected.X,actual.X);Near(expected.Y,actual.Y);Equal(true,transformed.GetPage(1).Objects.Single().Style.Clips!.ToXml().Elements().Any());_=PdfExporter.Build(transformed);
    }
    private static void Styles()
    {
        using var r=Open(Document(true).BuildPackage());var scene=r.GetRenderableSequence(1).Single();var style=scene.ResolveStyle(scene.Layer.Objects.Single());Equal(new Rgba(20,160,80,200),style.Fill);var pdf=System.Text.Encoding.ASCII.GetString(PdfExporter.Build(r));Equal(false,pdf.Contains("/Subtype /Image"));
    }
    private static void Near(double e,double a){if(Math.Abs(e-a)>1e-9)throw new Exception($"Expected{e},actual{a}");}
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected{e},actual{a}");}
    private static void Throws(Action f){try{f();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or KeyNotFoundException){return;}throw new Exception("Expected explicit refusal.");}
}
