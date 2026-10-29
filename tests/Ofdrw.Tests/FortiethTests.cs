using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class FortiethTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("piecewise gradient typed stops are immutable with strict order and original constructors",Model),
        ("piecewise gradients interpolate every interval without per-sample byte quantization",Samples),
        ("piecewise parser distinguishes selected explicit positions and upstream unsupported defaults",Parse),
        ("piecewise XML count position interval and sampled work budgets are bounded",Budgets),
        ("piecewise writer validates middle stop ownership before consuming identity",Atomic),
        ("piecewise reader and merge cannot launder a middle stop color space",Spaces),
        ("piecewise native inverse transforms and mixed resource merges preserve all knots",Compose),
        ("piecewise PDF uses stitching functions and distinct middle colors with searchable CJK",Fixture)
    ];
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C");
    private static GradientStop[] Stops(OfdId? space=null)=>[new(0,new([0,40,80])),new(.25,new([200,100,0],colorSpace:space)),new(.75,new([40,220,160])),new(1,new([240,0,200]))];
    private static AxialShading Axis(OfdId? space=null)=>AxialShading.CreateWithStops(new(0,10),new(20,10),Stops(space),3);
    private static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static void Model()
    {
        var input=Stops();var axis=AxialShading.CreateWithStops(new(0,0),new(20,0),input,3);input[1]=new(.2,new([0,0,0]));Equal(.25,axis.Stops[1].Position);Equal(200,axis.Stops[1].Color.Values![0]);
        var round=OfdColor.FromAxial(axis).ReadAxial();Equal(true,XNode.DeepEquals(axis.ToXml(),round.ToXml()));
        var radial=RadialShading.CreateWithStops(new(10,10),0,8,Stops(),3);Equal(4,OfdColor.FromRadial(radial).ReadRadial().Stops.Count);
        var legacy=new AxialShading(new(0,0),new(20,0),new([0,0,0]),new([255,255,255]));Equal(2,legacy.Stops.Count);Equal(0d,legacy.Stops[0].Position);Equal(1d,legacy.Stops[1].Position);
    }
    private static ResolvedColorRamp Ramp()=>new(Stops().Select(s=>new ResolvedGradientStop(s.Position,s.Color.Resolve(new()))));
    private static void Samples()
    {
        var p=new ResolvedAxialShading(new(0,0),new(20,0),Ramp(),3);foreach(var(t,r,g,b)in new[]{(0d,0d,40d,80d),(.125,100d,70d,40d),(.25,200d,100d,0d),(.5,120d,160d,80d),(.75,40d,220d,160d),(1d,240d,0d,200d)})
        {Equal(true,p.Sample(new(t*20,0),out var rr,out var gg,out var bb));Equal(r,rr);Equal(g,gg);Equal(b,bb);}
        var radial=new ResolvedRadialShading(new(0,0),0,10,Ramp(),3);Equal(true,radial.Sample(new(3,4),out var r0,out var g0,out var b0));Equal(120d,r0);Equal(160d,g0);Equal(80d,b0);
        var changed=p with{First=new(5,5,5)};Throws(()=>changed.Sample(new(1,0),out _,out _,out _));
        _=p.Sample(new(3,4),out _,out _,out _);var before=GC.GetAllocatedBytesForCurrentThread();for(var i=0;i<10000;i++)_=p.Sample(new(3,4),out _,out _,out _);Equal(true,GC.GetAllocatedBytesForCurrentThread()-before<1024);
    }
    private static void Parse()
    {
        var x=OfdColor.FromAxial(Axis()).ToXml("FillColor");foreach(var kind in new[]{"missing","duplicate","order","endpoint","tiny","alpha","foreign","map"})
        {var bad=new XElement(x);var axis=bad.Elements().Single();var s=axis.Elements().ToArray();if(kind=="missing")s[1].Attribute("Position")!.Remove();if(kind=="duplicate")s[1].SetAttributeValue("Position",0);if(kind=="order")s[2].SetAttributeValue("Position",.2);if(kind=="endpoint")s[^1].SetAttributeValue("Position",.9);if(kind=="tiny")s[1].SetAttributeValue("Position",1e-9);if(kind=="alpha")s[1].Elements().Single().SetAttributeValue("Alpha",128);if(kind=="foreign")s[1].SetAttributeValue(XName.Get("Position","urn:foreign"),.2);if(kind=="map")axis.SetAttributeValue("MapType","Repeat");Throws(()=>AxialShading.ParseColor(bad));}
        var two=OfdColor.FromAxial(new(new(0,0),new(20,0),new([0,0,0]),new([255,255,255]))).ToXml("FillColor");foreach(var s in two.Elements().Single().Elements())s.Attribute("Position")!.Remove();Equal(2,AxialShading.ParseColor(two).Stops.Count);
    }
    private static void Budgets()
    {
        var maximum=Enumerable.Range(0,16).Select(i=>new GradientStop(i/15d,new([i,0,0])));Equal(16,AxialShading.CreateWithStops(new(0,0),new(20,0),maximum).Stops.Count);
        Throws(()=>AxialShading.CreateWithStops(new(0,0),new(20,0),Enumerable.Range(0,17).Select(i=>new GradientStop(i/16d,new([i,0,0])))));
        var x=OfdColor.FromAxial(Axis()).ToXml("FillColor");x.Add(new XComment(new string('x',16385)));Throws(()=>AxialShading.ParseColor(x));
        var nodes=OfdColor.FromAxial(Axis()).ToXml("FillColor");for(var i=0;i<73;i++)nodes.Add(new XComment("x"));Throws(()=>AxialShading.ParseColor(nodes));
        var p=new FixedDocumentBuilder(defaultPageBox:new(0,0,20,20));p.AddPage().AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromAxial(Axis())));using var r=Open(p.BuildPackage());Throws(()=>PageRasterizer.Render(r,1,800,800));
    }
    private static void Atomic()
    {
        var d=new FixedDocumentBuilder(new("multi-atomic"));var page=d.AddPage();Throws(()=>page.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromAxial(Axis(new(999))))));page.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromAxial(Axis())));
        var baseline=new FixedDocumentBuilder(new("multi-atomic"));baseline.AddPage().AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromAxial(Axis())));using var a=Open(d.BuildPackage());using var b=Open(baseline.BuildPackage());Equal(true,a.Parts.All(n=>a.ReadPart(n).SequenceEqual(b.ReadPart(n))));
    }
    private static void Spaces()
    {
        var d=new FixedDocumentBuilder();d.AddPage().AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromAxial(Axis())));using var source=Open(d.BuildPackage());
        foreach(var kind in new[]{"gray","missing","image"})
        {
            var p=new OfdPackageBuilder();foreach(var name in source.Parts)
            {
                if(!name.EndsWith(".xml")){p.AddPart(name,source.ReadPart(name));continue;}var x=source.ReadXmlPart(name);
                if(name==source.GetPagePath(1))x.Descendants(OfdXml.Namespace+"Color").Skip(1).First().SetAttributeValue("ColorSpace",900000);
                if(name==source.GetDocumentPath())x.Root!.RequireElement("CommonData").Add(OfdXml.Element("DocumentRes","Wrong.xml"));p.AddXml(name,x);
            }
            var res=OfdXml.Element("Res");if(kind=="gray")res.Add(OfdXml.Element("ColorSpaces",new ColorSpaceDefinition(DeviceColorSpace.GRAY).ToXml(new(900000))));if(kind=="image")res.Add(OfdXml.Element("MultiMedias",OfdXml.Element("MultiMedia",new XAttribute("ID",900000),new XAttribute("Type","Image"),new XAttribute("Format","PNG"),OfdXml.Element("MediaFile","missing.png"))));p.AddXml("Doc_0/Wrong.xml",OfdXml.Document(res));using var bad=Open(p);Throws(()=>PageRasterizer.Render(bad,1,80,80));Throws(()=>PdfExporter.Build(bad));Throws(()=>OfdMerger.Build([new(bad)]));
        }
    }
    private static FixedDocumentBuilder Document()
    {
        var d=new FixedDocumentBuilder(new("multi-fixture"),new(0,0,60,40));var cs=d.AddColorSpace(new());var unit=d.AddComposite(22,22,c=>c.AddPath(Rect,new(1,1,20,20),stroke:false,fill:true,style:new(Alpha:128,FillColor:OfdColor.FromAxial(Axis(cs),200))));var parent=d.AddComposite(25,25,c=>c.AddBlock(b=>b.AddComposite(unit,new(1,1,22,22))));var template=d.AddTemplate("multi",new(0,0,60,40));template.AddComposite(parent,new(30,2,25,25));d.AddPage().UseTemplate(template.Id).AddComposite(parent,new(1,1,25,25));return d;
    }
    private static void Compose()
    {
        using var r=Open(Document().BuildPackage());using var other=Open(Document().BuildPackage());using var merged=Open(OfdMerger.Build([new(r),new(other)]));Equal(true,PageRasterizer.Render(r,1,120,80).SequenceEqual(PageRasterizer.Render(merged,2,120,80)));
        using var edit=Open(new OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90).Build());var first=PageRasterizer.Render(edit,1,120,80);var second=PageRasterizer.Render(edit,2,80,120);for(var y=0;y<80;y++)for(var x=0;x<120;x++)for(var c=0;c<3;c++)Equal(first[(y*120+x)*3+c],second[(x*80+79-y)*3+c]);
    }
    private static void Fixture()
    {
        using var source=Open(Document().BuildPackage());var pdf=System.Text.Encoding.ASCII.GetString(PdfExporter.Build(source));Equal(true,pdf.Contains("/FunctionType 3"));Equal(true,pdf.Contains("/Bounds [0.25 0.75]"));Equal(true,pdf.Contains("/Encode [0 1 0 1 0 1]"));
        // Finite pure-vector controls; public sample separately covers the licensed CJK font.
        var dir=ThirdTests.AssetDirectory;Directory.CreateDirectory(dir);Document().BuildPackage().Write(Path.Combine(dir,"multistop-source.ofd"),overwrite:true);
    }
    private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected{expected},actual{actual}");}
    private static void Throws(Action action){try{action();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or KeyNotFoundException){return;}throw new Exception("Expected explicit refusal.");}
}
