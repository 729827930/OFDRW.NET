using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class ThirtyNinthTests
{
    internal static readonly(string Name,Action Run)[] Cases=
    [
        ("radial typed XML preserves concentric radii colors extensions and original paint ABI",Model),
        ("radial required geometry and optional format defaults have explicit acceptance",Defaults),
        ("radial analytical three four five samples respect unpainted inner disk and extension",Samples),
        ("radial native paint retains exact outer opacity and deferred RGB over underlay",Precision),
        ("radial source local circle survives shear as an ellipse without Boundary fitting",Transform),
        ("radial malformed nonconcentric elliptical stop and nonpath paints refuse",Invalid),
        ("radial writer rejects wrong spaces before allocation and merge cannot wash defaults",Spaces),
        ("radial paint XML sampling and native output work remain bounded",Budgets),
        ("radial nested vectors templates edits and colliding merges preserve resource semantics",Composition),
        ("radial real CJK fixture emits true searchable vector PDF shading",Fixture)
    ];
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C");
    private static RadialShading Paint(int extend=0,OfdId? space=null)=>new(new(10,10),4,8,new([20,160,80],colorSpace:space),new([220,40,200],colorSpace:space),extend);
    private static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static OfdPackageBuilder Copy(OfdReader r,Action<string,XDocument>? change=null){var p=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml")){var x=r.ReadXmlPart(n);change?.Invoke(n,x);p.AddXml(n,x);}else p.AddPart(n,r.ReadPart(n));}return p;}
    private static OfdReader Single(RadialShading paint,byte alpha=255,byte opacity=255,AffineMatrix? matrix=null){var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,20,20));d.AddPage().AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(Alpha:opacity,Transform:matrix,FillColor:OfdColor.FromRadial(paint,alpha)));return Open(d.BuildPackage());}
    private static void Model()
    {
        var c=OfdColor.FromRadial(Paint(3),200);Equal(false,c.IsBasic);Equal(true,c.HasRadialShading);Equal(true,XNode.DeepEquals(c.ToXml("FillColor"),OfdColor.Parse(c.ToXml("FillColor")).ToXml("FillColor")));Equal(4d,c.ReadRadial().StartRadius);Throws(()=>c.ReadAxial());Throws(()=>c.Resolve(new()));
        var style=new ResolvedGraphicStyle(1,"Miter","Butt",0,[],1,new(0,0,0),new(0,0,0),true,255);var legacy=new ResolvedPaintStyle(style,null);var(s,a)=legacy;Equal(style,s);Equal<ResolvedAxialShading?>(null,a);Equal<ResolvedRadialShading?>(null,legacy.RadialFill);
    }
    private static void Defaults()
    {
        var x=OfdColor.FromRadial(Paint()).ToXml("FillColor");var radial=x.Elements().Single();foreach(var name in new[]{"StartRadius","Eccentricity","Angle","MapType","Extend"})radial.Attribute(name)!.Remove();foreach(var stop in radial.Elements())stop.Attribute("Position")!.Remove();var p=RadialShading.ParseColor(x);Equal(0d,p.StartRadius);Equal(0,p.Extend);
        foreach(var name in new[]{"StartPoint","EndPoint","EndRadius"}){var bad=new XElement(x);bad.Elements().Single().Attribute(name)!.Remove();Throws(()=>RadialShading.ParseColor(bad));}
    }
    private static void Samples()
    {
        for(var mode=0;mode<4;mode++)
        {
            var p=new ResolvedRadialShading(new(0,0),4,8,new(20,160,80),new(220,40,200),mode);Equal(true,p.Sample(new(3,4),out var r,out var g,out var b));Equal(70d,r);Equal(130d,g);Equal(110d,b);Equal((mode&1)!=0,p.Sample(new(0,0),out r,out g,out b));if((mode&1)!=0)Equal(20d,r);Equal((mode&2)!=0,p.Sample(new(0,10),out r,out g,out b));if((mode&2)!=0)Equal(220d,r);
        }
        var zero=new ResolvedRadialShading(new(0,0),0,8,new(20,160,80),new(220,40,200),0);Equal(true,zero.Sample(new(0,0),out var red,out _,out _));Equal(20d,red);
    }
    private static void Precision()
    {
        var constant=new RadialShading(new(10,10),0,8,new([20,160,80]),new([20,160,80]),3);using var r=Single(constant,200,128);Equal(true,new byte[]{162,218,186}.SequenceEqual(PageRasterizer.Render(r,1,1,1)));
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,20,20));var p=d.AddPage();p.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,fillColor:new(30,40,50));p.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(Alpha:128,FillColor:OfdColor.FromRadial(constant,200)));using var under=Open(d.BuildPackage());Equal(true,new byte[]{26,87,62}.SequenceEqual(PageRasterizer.Render(under,1,1,1)));
    }
    private static void Transform()
    {
        using var r=Single(Paint(3),matrix:new(1,.5,.5,1,0,0));var s=r.GetRenderableSequence(1).Single();var g=s.Layer.Objects.Single();var radial=s.ResolvePaintStyle(g).RadialFill!;Equal(new Point(10,10),radial.Center);Equal(8d,radial.EndRadius);Throws(()=>s.ResolveStyle(g));Equal(true,System.Text.Encoding.ASCII.GetString(PdfExporter.Build(r)).Contains("/ShadingType 3"));
    }
    private static void Invalid()
    {
        using var r=Single(Paint(3));foreach(var kind in new[]{"centre","eccentricity","angle","map","unit","reverse","negative","gap","stop","stopalpha","foreign","mixed"})
        {
            using var bad=Open(Copy(r,(n,x)=>{if(n!=r.GetPagePath(1))return;var p=x.Descendants(OfdXml.Namespace+"RadialShd").Single();if(kind=="centre")p.SetAttributeValue("EndPoint","10.000000001 10");if(kind=="eccentricity")p.SetAttributeValue("Eccentricity",.5);if(kind=="angle")p.SetAttributeValue("Angle",360);if(kind=="map")p.SetAttributeValue("MapType","Repeat");if(kind=="unit")p.SetAttributeValue("MapUnit",1);if(kind=="reverse")p.SetAttributeValue("StartRadius",8);if(kind=="negative")p.SetAttributeValue("StartRadius",-1);if(kind=="gap"){p.SetAttributeValue("StartRadius",1);p.SetAttributeValue("EndRadius",1.00000001);}if(kind=="stop")p.Elements().First().SetAttributeValue("Position",.2);if(kind=="stopalpha")p.Descendants(OfdXml.Namespace+"Color").First().SetAttributeValue("Alpha",128);if(kind=="foreign")p.SetAttributeValue(XName.Get("Extend","urn:foreign"),3);if(kind=="mixed")p.Parent!.Add(new AxialShading(new(0,0),new(20,0),new([0,0,0]),new([255,255,255])).ToXml());}));Throws(()=>PageRasterizer.Render(bad,1,20,20));Throws(()=>PdfExporter.Build(bad));Throws(()=>OfdMerger.Build([new(bad)]));
        }
        var d=new FixedDocumentBuilder();var dp=d.AddDrawingParameter(new(FillColor:OfdColor.FromRadial(Paint())));d.AddPage(new(0,0,20,20)).AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(DrawParameter:dp));using var supported=Open(d.BuildPackage());using var control=Single(Paint());Equal(true,PageRasterizer.Render(supported,1,40,40).SequenceEqual(PageRasterizer.Render(control,1,40,40)));Equal(8d,supported.GetDrawingSequence(1).Single().ResolvePaintStyle(supported.GetPage(1).Objects.Single()).RadialFill!.EndRadius);Throws(()=>d.AddPage().AddPath(Rect,new(0,0,20,20),style:new(StrokeColor:OfdColor.FromRadial(Paint()))));
    }
    private static void Spaces()
    {
        var d=new FixedDocumentBuilder(new("radial-ownership"));var page=d.AddPage();var xml=OfdColor.FromRadial(Paint()).ToXml("FillColor");xml.SetAttributeValue("ColorSpace",9999);Throws(()=>page.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.Parse(xml))));page.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromRadial(Paint())));var baseline=new FixedDocumentBuilder(new("radial-ownership"));baseline.AddPage().AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromRadial(Paint())));using var a=Open(d.BuildPackage());using var b=Open(baseline.BuildPackage());Equal(true,a.Parts.All(n=>a.ReadPart(n).SequenceEqual(b.ReadPart(n))));
        using var source=Single(Paint(3));var wrong=Copy(source,(n,x)=>{if(n!=source.GetDocumentPath())return;var common=x.Root!.RequireElement("CommonData");common.Add(OfdXml.Element("DefaultCS",900000),OfdXml.Element("DocumentRes","Wrong.xml"));}).AddXml("Doc_0/Wrong.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("ColorSpaces",new ColorSpaceDefinition(DeviceColorSpace.GRAY).ToXml(new(900000))))));using var bad=Open(wrong);Throws(()=>PdfExporter.Build(bad));Throws(()=>OfdMerger.Build([new(bad)]));
    }
    private static void Budgets()
    {
        var x=OfdColor.FromRadial(Paint()).ToXml("FillColor");x.Add(new XComment(new string('x',8193)));Throws(()=>RadialShading.ParseColor(x));using var r=Single(Paint(3));Throws(()=>PageRasterizer.Render(r,1,1024,1024));
        var p=new ResolvedRadialShading(new(0,0),0,8,new(0,0,0),new(255,255,255),3);_=p.Sample(new(3,4),out _,out _,out _);var before=GC.GetAllocatedBytesForCurrentThread();for(var i=0;i<10000;i++)_=p.Sample(new(3,4),out _,out _,out _);Equal(true,GC.GetAllocatedBytesForCurrentThread()-before<1024);
    }
    private static FixedDocumentBuilder Document(bool cjk=false)
    {
        var d=new FixedDocumentBuilder(new("radial-fixture"),new(0,0,80,60));var cs=d.AddColorSpace(new());OfdId? font=cjk?d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        var leaf=d.AddComposite(22,22,c=>c.AddPath(Rect,new(1,1,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromRadial(Paint(3,cs),200),Alpha:128)));var parent=d.AddComposite(25,25,c=>c.AddBlock(b=>b.AddComposite(leaf,new(1,1,22,22))));var t=d.AddTemplate("radial",new(0,0,80,60));t.AddComposite(parent,new(30,20,25,25));var page=d.AddPage().UseTemplate(t.Id).AddComposite(parent,new(2,2,25,25));if(font is{}f)page.AddText("中文测试",new(2,40,30,10),f,3,x:1,y:5);return d;
    }
    private static void Composition()
    {
        using var r=Open(Document().BuildPackage());using var other=Open(Document().BuildPackage());using var merged=Open(OfdMerger.Build([new(r),new(other)]));Equal(2,merged.GetPageCount());Equal(true,PageRasterizer.Render(r,1,160,120).SequenceEqual(PageRasterizer.Render(merged,2,160,120)));using var edit=Open(new OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90).Build());Equal(2,edit.GetPageCount());Equal(true,System.Text.Encoding.ASCII.GetString(PdfExporter.Build(edit)).Contains("/ShadingType 3"));
    }
    private static void Fixture()
    {var d=Document(true);using var r=Open(d.BuildPackage());Equal("中文测试",string.Concat(r.GetPageTextWithTemplates(1)));var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);d.BuildPackage().Write(Path.Combine(folder,"radial-source.ofd"),overwrite:true);PdfExporter.Write(r,Path.Combine(folder,"radial-source.pdf"));}
    private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected{expected},actual{actual}");}
    private static void Throws(Action action){try{action();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or KeyNotFoundException){return;}throw new Exception("Expected explicit refusal.");}
}
