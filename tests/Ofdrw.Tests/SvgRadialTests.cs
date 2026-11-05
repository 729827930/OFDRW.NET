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

internal static class SvgRadialTests
{
    internal static readonly(string,Action)[] Cases=[
        ("SVG concentric radial paint maps inner radius and knots without changing stroke alpha",Structure),
        ("SVG zero inner radius and sixteen knots retain local affine circles",Coordinates),
        ("SVG radial template nested vectors and edited merged pages retain scoped paints",Composition),
        ("SVG hidden nonconcentric repeated and unextended radial paints explicitly refuse",Refusals),
        ("SVG thin normalized radial ramps and output quotas refuse atomically",Budgets),
        ("Chinese multipage radial OFD SVG PDF native fixture is generated",Fixture)
    ];
    static readonly XNamespace S="http://www.w3.org/2000/svg",O=OfdXml.Namespace;
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static RadialShading Paint(double inner=2,double outer=8,int extend=3)=>RadialShading.CreateWithStops(new(10,10),inner,outer,[new(0,new([220,40,80])),new(.25,new([20,180,100])),new(1,new([40,60,220]))],extend);
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static void Eq(bool yes){if(!yes)throw new Exception("SVG radial mismatch");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is NotSupportedException or InvalidDataException or ArgumentException){return;}throw new Exception("Expected explicit SVG radial refusal");}
    static XElement Svg(OfdReader r,int page=1)=>XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,page,new(PixelsPerMillimeter:2))));
    static OfdPackageBuilder Single(RadialShading? paint=null,bool visible=true)
    {var d=new FixedDocumentBuilder(new("svg-radial166"),new(0,0,40,30));d.AddPage().AddPath(Rect(25,20),new(2,3,25,20),true,true,style:new(LineWidth:.5,Alpha:128,Visible:visible,FillColor:OfdColor.FromRadial(paint??Paint(),200),StrokeColor:new([100,20,30],alpha:64)));return d.BuildPackage();}
    static OfdReader Change(Action<XElement> change)
    {using var r=Open(Single());var copy=new OfdPackageBuilder();foreach(var n in r.Parts){if(n==r.GetPagePath(1)){var x=r.ReadXmlPart(n);change(x.Root!);copy.AddXml(n,x);}else copy.AddPart(n,r.ReadPart(n));}return Open(copy);}
    static void Structure()
    {
        using var r=Open(Single());var svg=Svg(r);var g=svg.Descendants(S+"radialGradient").Single();Eq((string?)g.Attribute("gradientUnits")=="userSpaceOnUse"&&(string?)g.Attribute("spreadMethod")=="pad"&&(string?)g.Attribute("color-interpolation")=="sRGB");Eq((string?)g.Attribute("cx")=="10"&&(string?)g.Attribute("cy")=="10"&&(string?)g.Attribute("fx")=="10"&&(string?)g.Attribute("fy")=="10"&&(string?)g.Attribute("r")=="8");Eq(g.Elements(S+"stop").Select(x=>(string?)x.Attribute("offset")).SequenceEqual(new[]{"0.25","0.4375","1"}));var p=svg.Descendants(S+"path").Single();Eq((string?)p.Attribute("fill")=="url(#"+(string?)g.Attribute("id")+")");Eq((string?)p.Attribute("stroke")=="rgb(100,20,30)");Eq(double.Parse(p.Attribute("fill-opacity")!.Value,CultureInfo.InvariantCulture)==200d*128/65025);Eq(double.Parse(p.Attribute("stroke-opacity")!.Value,CultureInfo.InvariantCulture)==64d*128/65025);
    }
    static void Coordinates()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(10,20,40,30));var cs=d.AddColorSpace(new());var ramp=RadialShading.CreateWithStops(new(8,9),0,8,Enumerable.Range(0,16).Select(i=>new GradientStop(i/15d,new([i*10,200-i*5,i*5],colorSpace:cs))),3);d.AddPage().AddPath(Rect(20,20),new(12,22,30,25),false,true,style:new(Transform:new(.8,.1,.2,.7,1,1),FillColor:OfdColor.FromRadial(ramp)));using var r=Open(d.BuildPackage());var svg=Svg(r);var g=svg.Descendants(S+"radialGradient").Single();Eq(g.Elements().Count()==16&&(string?)g.Elements().First().Attribute("offset")=="0");Eq((string?)g.Attribute("cx")=="8"&&(string?)g.Attribute("cy")=="9");Eq((string?)svg.Elements(S+"g").Single().Attribute("transform")=="matrix(2 0 0 2 -20 -40)");Eq((string?)svg.Descendants(S+"path").Single().Parent!.Attribute("transform")=="matrix(0.8 0.1 0.2 0.7 13 23)");
    }
    static FixedDocumentBuilder Document()
    {
        var d=new FixedDocumentBuilder(new("owned-svg-radial166",Title:"径向渐变 Radial",CreationDate:new(2026,11,4)),new(0,0,100,80));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var template=d.AddTemplate("Radial header",new(0,0,100,80));template.AddPath(Rect(90,10),new(5,5,90,10),false,true,style:new(FillColor:OfdColor.FromRadial(RadialShading.CreateWithStops(new(45,5),3,30,[new(0,new([220,40,80])),new(.5,new([240,240,240])),new(1,new([40,60,220]))],3))));
        var leaf=d.AddComposite(20,20,c=>c.AddBlock(b=>b.AddPath(Rect(20,20),new(0,0,20,20),true,true,style:new(LineWidth:.4,StrokeColor:new([15,30,45]),FillColor:OfdColor.FromRadial(Paint(),200),Alpha:128))));var parent=d.AddComposite(30,30,c=>c.AddComposite(leaf,new(2,3,25,25),new(Transform:new(1,.15,-.1,1,1,0))));
        var page=d.AddPage().UseTemplate(template.Id);page.AddPath(Rect(35,25),new(5,25,35,25),false,true,fillColor:new(80,100,120));page.AddPath(Rect(35,25),new(5,25,35,25),true,true,style:new(Transform:new(.8,.15,.1,.8,1,1),LineWidth:.4,StrokeColor:new([0,0,0]),Alpha:128,FillColor:OfdColor.FromRadial(new(new(17.5,12.5),0,10,new([220,40,80]),new([40,60,220]),3),200),Clips:ClipSet.Polygon(PathData.Parse("M 0 0 L 35 0 L 35 25 L 0 25 C M 10 5 L 10 15 L 20 15 L 20 5 C"),transformWithObject:true)));page.AddComposite(parent,new(55,25,35,30));page.AddText("中文测试 Radial",new(5,62,90,15),font,4,x:1,y:8);
        var second=d.AddPage().UseTemplate(template.Id);second.AddPath(Rect(80,35),new(10,25,80,35),false,true,style:new(FillColor:OfdColor.FromRadial(RadialShading.CreateWithStops(new(40,17.5),5,16,Enumerable.Range(0,16).Select(i=>new GradientStop(i/15d,new([i*10,200-i*5,i*5]))),3))));second.AddText("中文表单 Ramps",new(5,62,90,15),font,4,x:1,y:8);return d;
    }
    static void Composition()
    {using var r=Open(Document().BuildPackage());Eq(Svg(r).Descendants(S+"radialGradient").Count()==3);using var edit=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var merge=Open(OfdMerger.Build([new(r),new(edit)]));Eq(merge.GetPageCount()==5);var svg=Svg(merge,5);Eq((string?)svg.Attribute("width")=="160"&&svg.Descendants(S+"radialGradient").Count()==3);_=PdfExporter.Build(merge);_=PageRasterizer.Render(merge,5,160,200);}
    static void Refusals()
    {
        foreach(var extend in new[]{0,1,2})foreach(var visible in new[]{true,false}){using var r=Open(Single(Paint(extend:extend),visible));var x=Svg(r);if(extend==1)Eq(x.Descendants(S+"circle").Count()==(visible?1:0));else Eq(x.Descendants(S+"path").Count(p=>(string?)p.Attribute("clip-rule")=="evenodd")== (visible?1:0));} //198: original Extend0/2 positive inner radii now export a fill-only hole.
        foreach(var kind in new[]{"nonconcentric","eccentric","angle","repeat","alpha","foreign","singular"}){using var r=Change(x=>{var g=x.Descendants(O+"RadialShd").Single();switch(kind){case"nonconcentric":g.SetAttributeValue("EndPoint","10.1 10");break;case"eccentric":g.SetAttributeValue("Eccentricity",.5);break;case"angle":g.SetAttributeValue("Angle",360);break;case"repeat":g.SetAttributeValue("MapType","Repeat");break;case"alpha":g.Descendants(O+"Color").First().SetAttributeValue("Alpha",128);break;case"foreign":g.SetAttributeValue(XName.Get("Extend","urn:foreign"),3);break;case"singular":x.Descendants(O+"PathObject").Single().SetAttributeValue("CTM","0 0 0 0 0 0");break;}});Refuse(()=>Svg(r));}
    }
    static void Budgets()
    {using var r=Open(Single());using var stream=new MemoryStream();stream.Write([7,8,9]);stream.Position=1;Refuse(()=>SvgPageExporter.Write(r,1,stream,new(MaxOutputBytes:128)));using var thin=Open(Single(Paint(999999,1000000)));Refuse(()=>SvgPageExporter.Write(thin,1,stream));Eq(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8,9}));}
    static void Fixture()
    {var a=ThirdTests.AssetDirectory;Directory.CreateDirectory(a);var p=Document().BuildPackage();p.Write(Path.Combine(a,"svg-radial.ofd"),overwrite:true);using var r=Open(p);for(var i=1;i<=2;i++){File.WriteAllBytes(Path.Combine(a,$"svg-radial-{i}.svg"),SvgPageExporter.Build(r,i,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(a,$"svg-radial-native-{i}.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,i,200,160)));}File.WriteAllBytes(Path.Combine(a,"svg-radial.pdf"),PdfExporter.Build(r));}
}
