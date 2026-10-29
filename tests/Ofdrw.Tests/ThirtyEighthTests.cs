using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class ThirtyEighthTests
{
    internal static readonly(string Name,Action Run)[] Cases=
    [
        ("nested vector wire references stay immutable and unscoped expansion refuses",Model),
        ("three vector levels compose nonzero origins scaling and rotation in order",Geometry),
        ("nearest wrapper fields override individually without leaking across DAG siblings",Styles),
        ("nested native clips retain all owner nominal and child viewports and hidden parents",Clipping),
        ("nested self and mutual cycles wrong kinds actions and shadows refuse",Invalid),
        ("nested occurrence and aggregate XML budgets precede geometry clone admission",Budgets),
        ("nested cached definition heights enforce eight levels in either access order",Depth),
        ("nested writer accepts only existing document references and bounded depth",Writer),
        ("nested resources survive colliding merge page rotation crop duplicate and overlay",Editing),
        ("nested axial paths retain local axes exact alpha and real PDF shadings",Axial),
        ("nested actual CJK PNG PDF fixture retains Unicode draw order and resources",Fixture)
    ];
    private static PathData Rect=PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C");
    private static OfdReader Open(OfdPackageBuilder p,CompositeLimits? limits=null){using var m=new MemoryStream();p.Write(m);m.Position=0;return OfdReader.Open(m,compositeLimits:limits);}
    private static OfdPackageBuilder Copy(OfdReader r,Action<string,XDocument> change){var p=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml")){var x=r.ReadXmlPart(n);change(n,x);p.AddXml(n,x);}else p.AddPart(n,r.ReadPart(n));}return p;}
    private static FixedDocumentBuilder Simple(bool font=false,bool axis=false)
    {
        var d=new FixedDocumentBuilder(new("nested-test-38"),new(0,0,80,60));OfdId? f=font?d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        var leaf=d.AddComposite(20,20,c=>{c.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:axis?OfdColor.FromAxial(new(new(0,0),new(20,0),new([20,160,80]),new([20,160,80]),3),200):null,Alpha:128));if(f is{}id)c.AddText("中文测试",new(0,0,20,10),id,3,x:1,y:5,style:new(FillColor:new([0,0,0])));});
        var mid=d.AddComposite(35,30,c=>c.AddBlock(b=>b.AddComposite(leaf,new(4,3,20,20))));
        var root=d.AddComposite(50,40,c=>c.AddComposite(mid,new(2,1,35,30),new(Transform:new(0,1,-1,0,30,0))));
        d.AddPage().AddComposite(root,new(5,7,50,40),new(Transform:new(1.5,0,0,1,0,0),DrawParameter:d.AddDrawingParameter(new(FillColor:new([20,160,80],alpha:200)))));return d;
    }
    private static OfdId Root(OfdReader r)=>r.GetPage(1).Objects.Single().ResourceId!.Value;
    private static void Model()
    {
        using var r=Open(Simple().BuildPackage());var model=r.GetComposite(Root(r));Equal("CompositeObject",model.Objects.Single().Kind);var xml=model.ToXml();xml.RequireElement("Content").RemoveNodes();Equal(1,model.Objects.Count);Throws(()=>model.Expand(r.GetPage(1).Objects.Single()));Equal(true,r.GetRenderableSequence(1).SelectMany(s=>s.Layer.Objects).All(o=>o.Kind!="CompositeObject"));Equal("CompositeObject",r.GetPage(1).Objects.Single().Kind);
    }
    private static void Geometry()
    {
        using var r=Open(Simple().BuildPackage());var s=r.GetRenderableSequence(1).Single();var leaf=s.Layer.Objects.Single();
        // p=(1,2): leafT(4,3)->(5,5), midR(0,1,-1,0,30,0)->(25,5),
        // mid boundaryT(2,1)->(27,6), rootScale(1.5,1)->(40.5,6), pageT(5,7)->(45.5,13).
        Equal(new Point(45.5,13),leaf.TransformPoint(new(1,2)));Equal(3,r.CompositeUsage.Instances);Equal(1,r.CompositeUsage.ExpandedObjects);Equal(Root(r),s.CompositeResourceId!.Value);var usage=r.CompositeUsage;Equal(true,ReferenceEquals(r.GetRenderableSequence(1),r.GetRenderableSequence(1)));Equal(usage,r.CompositeUsage);
    }
    private static void Styles()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,80,50));var outer=d.AddDrawingParameter(new(LineWidth:2,FillColor:new([20,160,80],alpha:200),Cap:"Round",DashPattern:[3,2]));var inner=d.AddDrawingParameter(new(FillColor:new([180,40,100],alpha:200),DashPattern:[]));
        var leaf=d.AddComposite(10,10,c=>c.AddPath(Rect,new(0,0,10,10),stroke:false,fill:true));var root=d.AddComposite(40,20,c=>{c.AddComposite(leaf,new(2,2,10,10),new(DrawParameter:inner,LineWidth:.4));c.AddComposite(leaf,new(20,2,10,10));});d.AddPage().AddComposite(root,new(2,2,40,20),new(DrawParameter:outer));using var r=Open(d.BuildPackage());var scenes=r.GetRenderableSequence(1);Equal(2,scenes.Count);var first=scenes[0].ResolveStyle(scenes[0].Layer.Objects.Single());var second=scenes[1].ResolveStyle(scenes[1].Layer.Objects.Single());Equal(new Rgba(180,40,100,200),first.Fill);Equal(.4,first.LineWidth);Equal("Round",first.Cap);Equal(0,first.DashPattern.Count);Equal(new Rgba(20,160,80,200),second.Fill);Equal(2d,second.LineWidth);Equal(2,second.DashPattern.Count);
    }
    private static void Clipping()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,30,30));var leaf=d.AddComposite(10,10,c=>c.AddPath(Rect,new(-2,-2,20,20),stroke:false,fill:true,fillColor:new(255,0,0)));var root=d.AddComposite(20,20,c=>c.AddComposite(leaf,new(4,4,6,12),new(Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 8 0 L 8 8 L 0 8 C M 2 2 L 2 4 L 4 4 L 4 2 C"),transformWithObject:true))));d.AddPage().AddComposite(root,new(5,5,12,12));using var r=Open(d.BuildPackage());var rgb=PageRasterizer.Render(r,1,60,60);
        void Check(int x,int y,bool red){var i=(y*2*60+x*2)*3;Equal((byte)255,rgb[i]);Equal((byte)(red?0:255),rgb[i+1]);}
        Check(10,10,true);Check(12,12,false);Check(15,10,false);Check(10,17,false);Check(8,8,false);
        using var hidden=Open(Copy(r,(n,x)=>{if(n==r.GetPagePath(1))x.Descendants(OfdXml.Namespace+"CompositeObject").First().SetAttributeValue("Visible",false);}));Equal(true,PageRasterizer.Render(hidden,1,30,30).All(v=>v==255));_=PdfExporter.Build(r);
    }
    private static void Invalid()
    {
        using var good=Open(Simple().BuildPackage());
        foreach(var kind in new[]{"self","mutual","wrong","alpha","unstable","action"})
        {
            using var bad=Open(Copy(good,(n,x)=>{if(n!="Doc_0/PublicRes.xml")return;var units=x.Descendants(OfdXml.Namespace+"CompositeGraphicUnit").ToArray();var first=units[1].Descendants(OfdXml.Namespace+"CompositeObject").Single();if(kind=="self")first.SetAttributeValue("ResourceID",units[1].RequireAttribute("ID"));if(kind=="mutual")first.SetAttributeValue("ResourceID",units[2].RequireAttribute("ID"));if(kind=="wrong")first.SetAttributeValue("ResourceID",x.Descendants(OfdXml.Namespace+"DrawParam").Single().RequireAttribute("ID"));if(kind=="alpha")first.SetAttributeValue("Alpha",128);if(kind=="unstable")first.SetAttributeValue("CTM","1 1 1 1.0000000000001 0 0");if(kind=="action")first.Add(OfdXml.Element("Actions"));}));Throws(()=>bad.GetRenderableSequence(1));var u=bad.CompositeUsage;Throws(()=>bad.GetRenderableSequence(1));Equal(u,bad.CompositeUsage);
        }
    }
    private static void Budgets()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,20,20));var leaf=d.AddComposite(10,10,c=>c.AddPath(Rect,new(0,0,10,10),stroke:false,fill:true,fillColor:new(10,20,30)));var root=d.AddComposite(10,10,c=>{for(var i=0;i<3;i++)c.AddComposite(leaf,new(0,0,10,10));});d.AddPage().AddComposite(root,new(0,0,10,10));
        foreach(var limits in new[]{new CompositeLimits(MaxInstances:3),new(MaxExpandedObjects:2),new(MaxExpandedNodes:100),new(MaxExpandedCharacters:1000)}){using var bad=Open(d.BuildPackage(),limits);Throws(()=>bad.GetRenderableSequence(1));Equal(0,bad.CompositeUsage.Instances);Equal(0,bad.CompositeUsage.ExpandedObjects);var usage=bad.CompositeUsage;Throws(()=>bad.GetRenderableSequence(1));Equal(usage,bad.CompositeUsage);}
        using(var closure=Open(d.BuildPackage(),new(MaxInstances:1))){Throws(()=>closure.GetComposite(root));var usage=closure.CompositeUsage;Throws(()=>closure.GetComposite(root));Equal(usage,closure.CompositeUsage);}
        using var ok=Open(d.BuildPackage());_=ok.GetRenderableSequence(1);Equal(4,ok.CompositeUsage.Instances);Equal(3,ok.CompositeUsage.ExpandedObjects);
        var clip=ClipSet.Polygon(Rect).ToXml();var one=new XElement(clip.Elements().Single());clip.Add(Enumerable.Range(0,63).Select(_=>new XElement(one)));var many=new ClipSet(clip);
        var clipped=new FixedDocumentBuilder();var a=clipped.AddComposite(10,10,c=>c.AddPath(Rect,new(0,0,10,10),stroke:false,fill:true));var b=clipped.AddComposite(10,10,c=>c.AddComposite(a,new(0,0,10,10),new(Clips:many)));clipped.AddPage().AddComposite(b,new(0,0,10,10),new(Clips:many));using var excessive=Open(clipped.BuildPackage());Throws(()=>excessive.GetRenderableSequence(1));Equal(0,excessive.CompositeUsage.Instances);Equal(0L,excessive.CompositeUsage.ExpandedNodes);
    }
    private static void Depth()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,20,20));var id=d.AddComposite(10,10,c=>c.AddPath(Rect,new(0,0,10,10),stroke:false,fill:true,fillColor:new(10,20,30)));for(var i=1;i<8;i++){var child=id;id=d.AddComposite(10,10,c=>c.AddComposite(child,new(0,0,10,10)));}d.AddPage().AddComposite(id,new(0,0,10,10));using var eight=Open(d.BuildPackage());eight.ValidateAllComposites();Equal(8,eight.CompositeUsage.Instances);_=PageRasterizer.Render(eight,1,20,20);
        var extra=new OfdId(900000);var p=Copy(eight,(n,x)=>{if(n=="Doc_0/PublicRes.xml")x.Descendants(OfdXml.Namespace+"CompositeGraphicUnits").Single().Add(CompositeGraphicUnit.Create(extra,10,10,[new CompositeObject(new(900001),new(0,0,10,10),id).ToXml()]).ToXml());if(n==eight.GetPagePath(1))x.Descendants(OfdXml.Namespace+"CompositeObject").Single().SetAttributeValue("ResourceID",extra);});
        foreach(var warm in new[]{false,true}){using var nine=Open(p);if(warm)_=nine.GetComposite(id);Throws(()=>nine.GetComposite(extra));Equal(id,nine.GetComposite(id).Id);Throws(()=>nine.GetRenderableSequence(1));}
    }
    private static void Writer()
    {
        var d=new FixedDocumentBuilder();Throws(()=>d.AddComposite(10,10,c=>c.AddComposite(new(99999),new(0,0,10,10))));var id=d.AddComposite(10,10,_=>{});for(var i=1;i<8;i++){var prev=id;id=d.AddComposite(10,10,c=>c.AddComposite(prev,new(0,0,10,10)));}Throws(()=>d.AddComposite(10,10,c=>c.AddComposite(id,new(0,0,10,10))));d.AddPage().AddComposite(id,new(0,0,10,10));using var good=Open(d.BuildPackage());good.ValidateAllComposites();
    }
    private static void Editing()
    {
        using var source=Open(Simple().BuildPackage());using var second=Open(Simple().BuildPackage());using var merged=Open(OfdMerger.Build([new(source),new(second)]));merged.ValidateAllComposites();Equal(6,merged.GetResources().Resources.Count(v=>v.Descriptor.Kind==ResourceKind.CompositeGraphicUnit));Equal(true,PageRasterizer.Render(source,1,160,120).SequenceEqual(PageRasterizer.Render(merged,2,160,120)));
        using var edit=Open(new OfdEditor(source,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90).CropPage(1,new(0,0,70,55)).Build());edit.ValidateAllComposites();Equal(2,edit.GetPageCount());_=PdfExporter.Build(edit);
    }
    private static void Axial()
    {using var r=Open(Simple(axis:true).BuildPackage());var s=r.GetRenderableSequence(1).Single();Equal(true,s.ResolvePaintStyle(s.Layer.Objects.Single()).AxialFill!=null);Equal(true,System.Text.Encoding.ASCII.GetString(PdfExporter.Build(r)).Contains("/ShadingType 2"));var pixels=PageRasterizer.Render(r,1,160,120);var i=(26*160+80)*3;Equal(true,new byte[]{162,218,186}.SequenceEqual(pixels.AsSpan(i,3).ToArray()));}
    private static void Fixture()
    {var d=Simple(font:true);using var r=Open(d.BuildPackage());Equal("中文测试",string.Concat(r.GetPageTextWithTemplates(1)));var directory=ThirdTests.AssetDirectory;Directory.CreateDirectory(directory);d.BuildPackage().Write(Path.Combine(directory,"nested-source.ofd"),overwrite:true);PdfExporter.Write(r,Path.Combine(directory,"nested-source.pdf"));Equal(true,File.ReadAllBytes(Path.Combine(directory,"nested-source.pdf")).Length>1000);}
    private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected{expected},actual{actual}");}
    private static void Throws(Action action){try{action();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or KeyNotFoundException){return;}throw new Exception("Expected explicit refusal.");}
}
