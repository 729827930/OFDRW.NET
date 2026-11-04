using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class ThirtySeventhTests
{
    internal static readonly(string Name,Action Run)[] Cases=
    [
        ("typed Direct two-stop axial paint round trips without solid fallback",Typed),
        ("axial default and explicit endpoints and four extensions sample independently",Extensions),
        ("native axial uses inverse nonuniform sheared CTM in original local coordinates",Transform),
        ("axial interpolation and opacity defer RGB quantization until final output",Precision),
        ("axial constant opacity composes once with a nonzero hole clip over a coloured underlay",ClipPrecision),
        ("axial stop spaces resolve independently and merge binds default before rebasing",Spaces),
        ("axial source scopes cannot be washed into RGB8 by merge or rotation",Laundering),
        ("axial invalid XML paints endpoint alpha and unsupported shapes explicitly refuse",Refusals),
        ("axial native work and input XML budgets stay finite",Budgets),
        ("gradient vector template editing merging and explicit PDF retain real shading",Composition),
        ("axial multi-page CJK owned actual document fixture",Fixture)
    ];
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C");
    private static AxialShading Axis(int extend=0,OfdId? first=null,OfdId? last=null)=>new(new(5,0),new(15,0),new([20,160,80],colorSpace:first),new([220,40,200],colorSpace:last),extend);
    private static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static OfdPackageBuilder Copy(OfdReader r,Action<string,XDocument>? change=null){var p=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml")){var x=r.ReadXmlPart(n);change?.Invoke(n,x);p.AddXml(n,x);}else p.AddPart(n,r.ReadPart(n));}return p;}
    private static OfdReader Single(AxialShading axis,byte alpha=255,byte objectAlpha=255,AffineMatrix? matrix=null)
    {var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,20,20));d.AddPage().AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(Transform:matrix,Alpha:objectAlpha,FillColor:OfdColor.FromAxial(axis,alpha)));return Open(d.BuildPackage());}
    private static void Typed()
    {
        var color=OfdColor.FromAxial(Axis(3),200);var xml=color.ToXml("FillColor");Equal(true,XNode.DeepEquals(xml,OfdColor.Parse(xml).ToXml("FillColor")));Equal(3,color.ReadAxial().Extend);Throws(()=>color.Resolve(new()));
        using var r=Single(Axis(3));var scene=r.GetRenderableSequence(1).Single();var path=scene.Layer.Objects.Single();Throws(()=>scene.ResolveStyle(path));Equal(new Rgba(20,160,80),scene.ResolvePaintStyle(path).AxialFill!.First);Equal(true,System.Text.Encoding.ASCII.GetString(PdfExporter.Build(r)).Contains("/ShadingType 2"));
    }
    private static void Extensions()
    {
        for(var extend=0;extend<=3;extend++)
        {
            using var r=Single(Axis(extend));var pixels=PageRasterizer.Render(r,1,20,20);
            for(var x=0;x<20;x++)for(var c=0;c<3;c++)
            {
                double sum=0;var a=new[]{20,160,80};var b=new[]{220,40,200};for(var sx=0;sx<8;sx++){var t=(x+(sx+.5)/8-5)/10;sum+=t<0&&(extend&1)==0||t>1&&(extend&2)==0?255:a[c]+(b[c]-a[c])*Math.Clamp(t,0,1);}
                Equal((byte)Math.Round(sum/8,MidpointRounding.AwayFromZero),pixels[(10*20+x)*3+c]);
            }
        }
    }
    private static void Transform()
    {
        var axis=new AxialShading(new(0,0),new(20,0),new([0,0,0]),new([200,100,40]),3);using var r=Single(axis,matrix:new(1,.5,.5,1,0,0));var pixels=PageRasterizer.Render(r,1,20,20);
        // World(10.5,10.5) maps to local(7,7), t=.35, entire sample cell is away from all boundaries.
        Equal((byte)70,pixels[(10*20+10)*3]);Equal((byte)35,pixels[(10*20+10)*3+1]);Equal((byte)14,pixels[(10*20+10)*3+2]);
    }
    private static void Precision()
    {
        using var r=Single(new(new(0,0),new(20,0),new([20,160,80]),new([20,160,80]),3),200,128);Equal(true,new byte[]{162,218,186}.SequenceEqual(PageRasterizer.Render(r,1,1,1)));
    }
    private static void ClipPrecision()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,20,20));var page=d.AddPage();page.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,fillColor:new(30,40,50));
        page.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(Alpha:128,FillColor:OfdColor.FromAxial(new(new(0,0),new(20,0),new([20,160,80]),new([20,160,80]),3),200),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C M 5 5 L 5 15 L 15 15 L 15 5 C"),transformWithObject:true)));
        using var r=Open(d.BuildPackage());var pixels=PageRasterizer.Render(r,1,20,20);Equal(true,new byte[]{26,87,62}.SequenceEqual(pixels.AsSpan((2*20+2)*3,3).ToArray()));Equal(true,new byte[]{30,40,50}.SequenceEqual(pixels.AsSpan((10*20+10)*3,3).ToArray()));_=PdfExporter.Build(r);
    }
    private static void Spaces()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,20,20));var space=d.AddColorSpace(new());d.AddPage().AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromAxial(Axis(3,space,space))));using var original=Open(d.BuildPackage());
        using var source=Open(Copy(original,(n,x)=>{if(n.EndsWith("Document.xml"))x.Root!.Element(OfdXml.Namespace+"CommonData")!.Add(OfdXml.Element("DefaultCS",space));}));using var merged=Open(OfdMerger.Build([new(source),new(source)]));Equal(2,merged.GetPageCount());Equal(true,PageRasterizer.Render(source,1,40,40).SequenceEqual(PageRasterizer.Render(merged,1,40,40)));
        foreach(var color in merged.GetPage(1).Objects.Single().ToXml().Descendants(OfdXml.Namespace+"Color"))Equal(true,color.Attribute("ColorSpace")!=null);
    }
    private static void Laundering()
    {
        using var original=Single(Axis(3));using var bad=Open(Copy(original,(n,x)=>{if(n.EndsWith("Document.xml")){var common=x.Root!.Element(OfdXml.Namespace+"CommonData")!;common.Add(OfdXml.Element("DefaultCS",900000));common.Add(OfdXml.Element("DocumentRes","Bad.xml"));}}).AddXml("Doc_0/Bad.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("ColorSpaces",new ColorSpaceDefinition(DeviceColorSpace.GRAY,16).ToXml(new(900000)))))));
        Throws(()=>PageRasterizer.Render(bad,1,20,20));Throws(()=>OfdMerger.Build([new(bad)]));Throws(()=>new OfdEditor(bad).RotatePage(1,90).Build());
    }
    private static void Refusals()
    {
        using var source=Single(Axis(3));var path=source.GetPagePath(1);
        foreach(var kind in new[]{"stops","alpha","repeat","unit","position","axis","foreign","nested"})
        {
            using var bad=Open(Copy(source,(n,x)=>{if(n!=path)return;var axis=x.Descendants(OfdXml.Namespace+"AxialShd").Single();if(kind=="stops")axis.Add(new XElement(axis.Elements().First()));if(kind=="alpha")axis.Descendants(OfdXml.Namespace+"Color").First().SetAttributeValue("Alpha",128);if(kind=="repeat")axis.SetAttributeValue("MapType","Repeat");if(kind=="unit")axis.SetAttributeValue("MapUnit",10);if(kind=="position")axis.Elements().First().SetAttributeValue("Position",.5);if(kind=="axis")axis.SetAttributeValue("EndPoint",axis.RequireAttribute("StartPoint"));if(kind=="foreign")axis.SetAttributeValue(XName.Get("Extend","urn:foreign"),3);if(kind=="nested")axis.Descendants(OfdXml.Namespace+"Color").First().Add(new XElement(axis));}));Throws(()=>PageRasterizer.Render(bad,1,20,20));Throws(()=>PdfExporter.Build(bad));
        }
        var d=new FixedDocumentBuilder();var inherited=d.AddDrawingParameter(new(FillColor:OfdColor.FromAxial(Axis())));d.AddPage();using(var registered=Open(d.BuildPackage()))Equal(Axis().Start,registered.GetResources().ResolveDrawingParameters(inherited).Element(OfdXml.Namespace+"FillColor")is{}f?OfdColor.Parse(f).ReadAxial().Start:throw new Exception("Missing axial parameter"));Throws(()=>d.AddPage().AddPath(Rect,new(0,0,20,20),style:new(StrokeColor:OfdColor.FromAxial(Axis()))));
        var candidate=new FixedDocumentBuilder(new("writer-axial"));var page=candidate.AddPage();var paint=OfdColor.FromAxial(Axis()).ToXml("FillColor");paint.SetAttributeValue("ColorSpace",999999);Throws(()=>page.AddPath(Rect,new(0,0,20,20),style:new(FillColor:OfdColor.Parse(paint))));Throws(()=>page.AddPath(Rect,new(0,0,20,20),style:new(Transform:new(0,0,0,0,0,0),FillColor:OfdColor.FromAxial(Axis()))));page.AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromAxial(Axis())));
        var baseline=new FixedDocumentBuilder(new("writer-axial"));baseline.AddPage().AddPath(Rect,new(0,0,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromAxial(Axis())));using var a=Open(candidate.BuildPackage());using var b=Open(baseline.BuildPackage());Equal(true,a.Parts.All(n=>a.ReadPart(n).SequenceEqual(b.ReadPart(n))));

    }
    private static void Budgets()
    {using var r=Single(Axis(3));Throws(()=>PageRasterizer.Render(r,1,1024,1024));var xml=OfdColor.FromAxial(Axis()).ToXml("FillColor");xml.Add(new XComment(new string('x',8193)));Throws(()=>AxialShading.ParseColor(xml));}
    private static FixedDocumentBuilder Document(bool cjk=false)
    {
        var d=new FixedDocumentBuilder(new("815b37ab7a0541a4ac6138aa1d451e79",Title:"Axial paint 中文",CreationDate:new(2026,10,29)),new(0,0,100,80));OfdId? font=cjk?d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        var vector=d.AddComposite(25,25,b=>b.AddBlock(g=>g.AddPath(Rect,new(0,0,20,20),stroke:true,fill:true,style:new(LineWidth:.5,FillColor:OfdColor.FromAxial(Axis(3),200),Alpha:128))));
        var template=d.AddTemplate("Gradient template",new(0,0,100,80));template.AddComposite(vector,new(70,50,25,25));var first=d.AddPage().UseTemplate(template.Id);
        for(var extend=0;extend<=3;extend++)first.AddPath(Rect,new(5+extend*23,5,20,20),stroke:false,fill:true,style:new(FillColor:OfdColor.FromAxial(Axis(extend))));
        first.AddComposite(vector,new(8,40,25,25));if(font is{}f)first.AddText("中文测试",new(40,38,40,15),f,4,x:1,y:8);
        d.AddPage().AddPath(Rect,new(10,10,55,55),stroke:true,fill:true,style:new(Transform:new(1,.5,.5,1,0,0),LineWidth:.4,FillColor:OfdColor.FromAxial(Axis(3))))
            .AddPath(Rect,new(60,45,20,20),stroke:false,fill:true,style:new(Alpha:187,FillColor:OfdColor.FromAxial(Axis(3),127),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C M 5 5 L 5 15 L 15 15 L 15 5 C"),transformWithObject:true)));return d;
    }
    private static void Composition()
    {
        using var source=Open(Document().BuildPackage());using var merged=Open(OfdMerger.Build([new(source),new(source)]));Equal(4,merged.GetPageCount());_=PdfExporter.Build(merged);using var edited=Open(new OfdEditor(source).RotatePage(1,90).DuplicatePage(1,2).Build());Equal(3,edited.GetPageCount());_=PdfExporter.Build(edited);_=PageRasterizer.Render(edited,1,240,300);
    }
    private static void Fixture()
    {using var r=Open(Document(true).BuildPackage());Copy(r).Write(Path.Combine(ThirdTests.AssetDirectory,"axial-source.ofd"),overwrite:true);PdfExporter.Write(r,Path.Combine(ThirdTests.AssetDirectory,"axial-source.pdf"));}
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    private static void Throws(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException or FormatException or OverflowException){return;}throw new Exception("Expected explicit axial subset refusal.");}
}
