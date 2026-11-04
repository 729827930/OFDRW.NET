using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class SvgAxialTests
{
    internal static readonly(string,Action)[] Cases=[
        ("SVG padded axial fills retain local axes sRGB knots and independent stroke alpha",Structure),
        ("SVG sixteen axial stops survive explicit color resources and affine coordinates",StopsAndCoordinates),
        ("SVG axial templates nested Composite clips and page edits retain references",Composition),
        ("SVG unsupported diagonal extensions and malformed hidden colors refuse",Refusals),
        ("SVG gradient output budgets and unsupported paints leave caller output intact",Atomic),
        ("Chinese multipage padded axial OFD SVG PDF and native sample is generated",Fixture)
    ];
    static readonly XNamespace S="http://www.w3.org/2000/svg",O=OfdXml.Namespace;
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static AxialShading Axis(int extend=3)=>AxialShading.CreateWithStops(new(5,0),new(25,0),[new(0,new([220,40,80])),new(.25,new([20,180,100])),new(1,new([40,60,220]))],extend);
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static void Eq(bool yes){if(!yes)throw new Exception("SVG axial mismatch");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is NotSupportedException or InvalidDataException or ArgumentException){return;}throw new Exception("Expected explicit SVG axial refusal");}
    static XElement Svg(OfdReader r,int page=1)=>XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,page,new(PixelsPerMillimeter:2))));
    static OfdPackageBuilder Single(int extend=3,bool visible=true)
    {var d=new FixedDocumentBuilder(new("svg-axial165"),new(0,0,40,30));d.AddPage().AddPath(Rect(35,20),new(2,3,35,20),true,true,style:new(LineWidth:.5,Alpha:128,Visible:visible,FillColor:OfdColor.FromAxial(Axis(extend),200),StrokeColor:new([100,20,30],alpha:64)));return d.BuildPackage();}
    static OfdReader Change(OfdPackageBuilder p,Action<XElement> change)
    {using var r=Open(p);var copy=new OfdPackageBuilder();foreach(var name in r.Parts){if(name==r.GetPagePath(1)){var x=r.ReadXmlPart(name);change(x.Root!);copy.AddXml(name,x);}else copy.AddPart(name,r.ReadPart(name));}return Open(copy);}
    static void Structure()
    {
        using var r=Open(Single());var svg=Svg(r);var g=svg.Descendants(S+"linearGradient").Single();Eq((string?)g.Attribute("gradientUnits")=="userSpaceOnUse"&&(string?)g.Attribute("spreadMethod")=="pad"&&(string?)g.Attribute("color-interpolation")=="sRGB");Eq((string?)g.Attribute("x1")=="5"&&(string?)g.Attribute("x2")=="25");Eq(g.Elements(S+"stop").Select(x=>(string?)x.Attribute("offset")).SequenceEqual(new[]{"0","0.25","1"}));
        var path=svg.Descendants(S+"path").Single();Eq((string?)path.Attribute("fill")=="url(#"+(string?)g.Attribute("id")+")");Eq((string?)path.Attribute("stroke")=="rgb(100,20,30)");Eq(double.Parse(path.Attribute("fill-opacity")!.Value,CultureInfo.InvariantCulture)==200d*128/65025);Eq(double.Parse(path.Attribute("stroke-opacity")!.Value,CultureInfo.InvariantCulture)==64d*128/65025);Eq((string?)path.Parent!.Attribute("transform")=="matrix(1 0 0 1 2 3)");
    }
    static void StopsAndCoordinates()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(10,20,40,30));var cs=d.AddColorSpace(new());var stops=Enumerable.Range(0,16).Select(i=>new GradientStop(i/15d,new([i*10,200-i*5,i*5],colorSpace:cs))).ToArray();var axis=AxialShading.CreateWithStops(new(2,3),new(15,10),stops,3);d.AddPage().AddPath(Rect(20,20),new(12,22,30,25),false,true,style:new(Transform:new(.8,.1,.2,.7,1,1),FillColor:OfdColor.FromAxial(axis)));using var r=Open(d.BuildPackage());var svg=Svg(r);Eq(svg.Descendants(S+"linearGradient").Single().Elements().Count()==16);Eq((string?)svg.Elements(S+"g").Single().Attribute("transform")=="matrix(2 0 0 2 -20 -40)");var p=svg.Descendants(S+"path").Single();Eq((string?)p.Parent!.Attribute("transform")=="matrix(0.8 0.1 0.2 0.7 13 23)");Eq((string?)svg.Descendants(S+"stop").Last().Attribute("stop-color")=="rgb(150,125,75)");
    }
    static FixedDocumentBuilder Document()
    {
        var d=new FixedDocumentBuilder(new("owned-svg-axial165",Title:"轴向渐变 Axial",CreationDate:new(2026,11,4)),new(0,0,100,80));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var template=d.AddTemplate("Axial header",new(0,0,100,80));template.AddPath(Rect(90,10),new(5,5,90,10),false,true,style:new(FillColor:OfdColor.FromAxial(AxialShading.CreateWithStops(new(10,0),new(80,0),[new(0,new([220,40,80])),new(.5,new([240,240,240])),new(1,new([40,60,220]))],3))));
        var leaf=d.AddComposite(20,20,c=>c.AddBlock(b=>b.AddPath(Rect(20,20),new(0,0,20,20),true,true,style:new(LineWidth:.4,StrokeColor:new([15,30,45]),FillColor:OfdColor.FromAxial(Axis(),200),Alpha:128))));
        var parent=d.AddComposite(30,30,c=>c.AddComposite(leaf,new(2,3,25,25),new(Transform:new(1,.15,-.1,1,1,0))));
        var page=d.AddPage().UseTemplate(template.Id);page.AddPath(Rect(35,25),new(5,25,35,25),false,true,fillColor:new(80,100,120));page.AddPath(Rect(35,25),new(5,25,35,25),true,true,style:new(Transform:new(.8,.15,.1,.8,1,1),LineWidth:.4,StrokeColor:new([0,0,0]),Alpha:128,FillColor:OfdColor.FromAxial(Axis(),200),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 35 0 L 35 25 L 0 25 C M 10 5 L 10 15 L 20 15 L 20 5 C"),transformWithObject:true)));page.AddComposite(parent,new(55,25,35,30));page.AddText("中文测试 Axial",new(5,62,90,15),font,4,x:1,y:8);
        var second=d.AddPage().UseTemplate(template.Id);second.AddPath(Rect(80,35),new(10,25,80,35),false,true,style:new(FillColor:OfdColor.FromAxial(AxialShading.CreateWithStops(new(5,0),new(75,0),Enumerable.Range(0,16).Select(i=>new GradientStop(i/15d,new([i*10,200-i*5,i*5]))),3))));second.AddText("中文表单 Gradients",new(5,62,90,15),font,4,x:1,y:8);return d;
    }
    static void Composition()
    {
        using var source=Open(Document().BuildPackage());Eq(Svg(source).Descendants(S+"linearGradient").Count()==3);using var edit=Open(new OfdEditor(source,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var merge=Open(OfdMerger.Build([new(source),new(edit)]));Eq(merge.GetPageCount()==5);var svg=Svg(merge,5);Eq((string?)svg.Attribute("width")=="160"&&(string?)svg.Attribute("height")=="200");Eq(svg.Descendants(S+"linearGradient").Count()==3);Eq(svg.Descendants().Attributes("id").Select(x=>x.Value).Distinct().Count()==svg.Descendants().Attributes("id").Count());_=PdfExporter.Build(merge);_=PageRasterizer.Render(merge,5,160,200);
    }
    static void Refusals()
    {
        foreach(var extend in new[]{0,1,2})foreach(var visible in new[]{true,false}){using var r=Change(Single(extend,visible),x=>x.Descendants(O+"AxialShd").Single().SetAttributeValue("EndPoint","25 5"));Refuse(()=>Svg(r));}
        foreach(var kind in new[]{"repeat","stop-alpha","singular","foreign"}){using var r=Change(Single(),x=>{var axis=x.Descendants(O+"AxialShd").Single();if(kind=="repeat")axis.SetAttributeValue("MapType","Repeat");if(kind=="stop-alpha")axis.Descendants(O+"Color").First().SetAttributeValue("Alpha",128);if(kind=="singular")x.Descendants(O+"PathObject").Single().SetAttributeValue("CTM","0 0 0 0 0 0");if(kind=="foreign")axis.Add(new XElement(XName.Get("Segment","urn:foreign")));});Refuse(()=>Svg(r));}
    }
    static void Atomic()
    {
        using var r=Open(Single());using var stream=new MemoryStream();stream.Write([7,8,9]);stream.Position=1;Refuse(()=>SvgPageExporter.Write(r,1,stream,new(MaxOutputBytes:128)));Eq(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8,9}));using var no=Change(Single(0),x=>x.Descendants(O+"AxialShd").Single().SetAttributeValue("EndPoint","25 5"));Refuse(()=>SvgPageExporter.Write(no,1,stream));Eq(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8,9}));
    }
    static void Fixture()
    {
        var output=ThirdTests.AssetDirectory;Directory.CreateDirectory(output);var p=Document().BuildPackage();p.Write(Path.Combine(output,"svg-axial.ofd"),overwrite:true);using var r=Open(p);for(var i=1;i<=2;i++){File.WriteAllBytes(Path.Combine(output,$"svg-axial-{i}.svg"),SvgPageExporter.Build(r,i,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(output,$"svg-axial-native-{i}.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,i,200,160)));}File.WriteAllBytes(Path.Combine(output,"svg-axial.pdf"),PdfExporter.Build(r));
    }
}
