using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class SvgRadialHoleTests
{
    internal static readonly(string,Action)[] Cases=[
        ("SVG radial inner hole uses one evenodd translated arc path for Extend0 and2",Structure),
        ("SVG inner hole keeps stroke full alpha separate and both fill rule and geometry stable",StrokeAndRules),
        ("SVG inner hole enclosure contains cubic controls move-only paths and offcenter circles",Enclosures),
        ("SVG inner hole geometry precision unsupported paints and output failure remain explicit",Failures),
        ("SVG inner holes compose reusable paint nested templates and rotated page merges",Fixture)
    ];
    static readonly XNamespace S="http://www.w3.org/2000/svg",O=OfdXml.Namespace;
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static RadialShading Paint(int extend,Point? center=null,double inner=3,double outer=10)=>RadialShading.CreateWithStops(center??new(12,10),inner,outer,[new(0,new([220,40,80])),new(.5,new([240,240,240])),new(1,new([40,60,220]))],extend);
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p)));
    static XElement Svg(OfdReader r,int n=1)=>XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,n,new(PixelsPerMillimeter:2))));
    static void Yes(bool x){if(!x)throw new Exception("Radial inner-hole check failed");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected radial hole refusal");}
    static OfdPackageBuilder Single(int extend,PathData? data=null,Point? center=null,double inner=3,AffineMatrix? matrix=null,bool fill=true,bool evenOdd=false)
    {var d=new FixedDocumentBuilder(new("svg-hole198"),new(0,0,40,30));d.AddPage().AddPath(data??Rect(26,22),new(2,3,30,25),true,fill,style:new(Transform:matrix,LineWidth:.6,Alpha:128,FillColor:OfdColor.FromRadial(Paint(extend,center,inner),200),StrokeColor:new([50,70,20],alpha:64)),evenOdd:evenOdd);return d.BuildPackage();}
    static XElement Hole(XElement x)=>x.Descendants(S+"path").Single(v=>(string?)v.Attribute("clip-rule")=="evenodd");
    static void Structure()
    {
        foreach(var extend in new[]{0,2})foreach(var m in new[]{AffineMatrix.Identity,new(.8,.1,.2,.7,1,2),new(-1,.1,0,1,28,0)})
        {
            using var r=Open(Single(extend,matrix:m));var x=Svg(r);var hole=Hole(x);Yes((string?)hole.Parent!.Attribute("clipPathUnits")=="userSpaceOnUse"&&(string?)hole.Attribute("transform")=="matrix(1 0 0 1 12 10)");var d=hole.Attribute("d")!.Value;
            Yes(d.EndsWith("M 3 0 A 3 3 0 1 0 -3 0 A 3 3 0 1 0 3 0 Z",StringComparison.Ordinal));Yes(extend==0?d.StartsWith("M 10 0 A 10 10",StringComparison.Ordinal):d.StartsWith("M -13 -11 L 15 -11 L 15 13 L -13 13 Z",StringComparison.Ordinal));
            Yes(!x.Descendants(S+"circle").Any());var gradient=x.Descendants(S+"radialGradient").Single();Yes(gradient.Elements().First().Attribute("offset")!.Value=="0.3");_=PageRasterizer.Render(r,1,80,60);_=PdfExporter.Build(r);
        }
        // Existing outer-only circles and padded cases retain their frozen bytes in the external probe.
        using var innerExtended=Open(Single(1));Yes(Svg(innerExtended).Descendants(S+"circle").Count()==1);using var allExtended=Open(Single(3));Yes(!Svg(allExtended).Descendants(S+"path").Any(v=>v.Attribute("clip-rule")!=null));
    }
    static void StrokeAndRules()
    {
        foreach(var evenOdd in new[]{false,true})
        {using var r=Open(Single(0,evenOdd:evenOdd));var x=Svg(r);var clipped=x.Descendants(S+"path").Single(v=>v.Attribute("clip-path")!=null);var stroke=x.Descendants(S+"path").Single(v=>(string?)v.Attribute("fill")=="none");Yes((string?)clipped.Attribute("fill-rule")== (evenOdd?"evenodd":"nonzero"));Yes(clipped.Attribute("stroke")!.Value=="none"&&stroke.Attribute("clip-path")==null);Yes(clipped.Attribute("fill-opacity")!.Value==OfdXml.Number(200d*128/65025)&&stroke.Attribute("stroke-opacity")!.Value==OfdXml.Number(64d*128/65025));}
        using var noFill=Open(Single(2,fill:false));Yes(!Svg(noFill).Descendants(S+"path").Any(v=>v.Attribute("clip-rule")!=null));
    }
    static void Enclosures()
    {
        using var curved=Open(Single(2,PathData.Parse("M 0 0 B -10 35 45 -5 20 20 C")));Yes(Hole(Svg(curved)).Attribute("d")!.Value.StartsWith("M -23 -16 L 34 -16 L 34 26 L -23 26 Z",StringComparison.Ordinal));
        using var moveOnly=Open(Single(2,PathData.Parse("M 0 0")));Yes(Hole(Svg(moveOnly)).Attribute("d")!.Value.StartsWith("M -13 -11 L -11 -11 L -11 -9 L -13 -9 Z",StringComparison.Ordinal));
        using var off=Open(Single(0,center:new(100,100)));Yes(Hole(Svg(off)).Attribute("transform")!.Value=="matrix(1 0 0 1 100 100)");
        using var tiny=Open(Single(0,center:new(1000000,1000000),inner:1e-10));Yes(Hole(Svg(tiny)).Attribute("d")!.Value.Contains("M 0.0000000001 0 A 0.0000000001 0.0000000001",StringComparison.Ordinal));
    }
    static OfdPackageBuilder Change(OfdReader r,Action<XDocument> edit)
    {var b=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(n);edit(x);b.AddXml(n,x);}else b.AddPart(n,r.ReadPart(n));}return b;}
    static void Failures()
    {
        using var original=Open(Single(0));using var stream=new MemoryStream();stream.Write([7,8,9]);stream.Position=1;
        foreach(var name in new[]{"MapType","Eccentricity","EndPoint"})
        {using var bad=Open(Change(original,x=>{foreach(var v in x.Descendants(O+"RadialShd"))v.SetAttributeValue(name,name switch{"MapType"=>"Repeat","Eccentricity"=>".5",_=>"13 10"});}));Refuse(()=>SvgPageExporter.Write(bad,1,stream));}
        Refuse(()=>SvgPageExporter.Write(original,1,stream,new(MaxOutputBytes:128)));Yes(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8,9}));
        using var nearEnd=Open(Single(2,inner:9.99999));Refuse(()=>Svg(nearEnd));
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));d.AddPage().AddPath(Rect(20,20),new(0,0,40,30),false,true,
            style:new(Transform:new(1,0,0,1,1e9-20,0),FillColor:OfdColor.FromRadial(Paint(2,new(0,0),.3,1))));
        // Source points and paint are within the old bound, but padded enclosure's
        // right side would exceed it after CTM. Refuse without touching output.
        var overflow=d.BuildPackage();using var enclosureOverflow=Open(overflow);Refuse(()=>SvgPageExporter.Write(enclosureOverflow,1,stream));Yes(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8,9}));
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"svg-enclosure-overflow.ofd"),Bytes(overflow));
    }
    static OfdPackageBuilder Document()
    {
        var d=new FixedDocumentBuilder(new("owned-svg-inner-hole",CreationDate:new(2026,11,5)),new(0,0,100,80));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var param=d.AddDrawingParameter(new(FillColor:OfdColor.FromRadial(Paint(2))));
        var template=d.AddTemplate("中文表头");template.AddText("中文表单",new(5,3,90,12),font,5,y:8);
        var child=d.AddComposite(30,25,c=>c.AddPath(Rect(30,25),new(0,0,30,25),true,true,style:new(DrawParameter:param,LineWidth:.5,StrokeColor:new([30,50,80]))));var parent=d.AddComposite(35,30,c=>c.AddComposite(child,new(0,0,35,30),new(Transform:new(1,.1,.15,1,1,0))));
        for(var n=0;n<2;n++)
        {var p=d.AddPage().UseTemplate(template.Id);p.AddPath(Rect(30,25),new(5,22,35,30),true,true,style:new(LineWidth:.5,Alpha:180,FillColor:OfdColor.FromRadial(Paint(n==0?0:2),200),StrokeColor:new([40,60,80])));p.AddPath(Rect(30,25),new(45,22,35,30),false,true,style:new(Transform:new(.9,.1,-.1,.9,3,1),FillColor:OfdColor.FromRadial(Paint(n==0?2:0)),Clips:ClipSet.Polygon(Rect(30,25),transformWithObject:true)));p.AddComposite(parent,new(5,50,35,27));p.AddText("中文测试",new(50,60,45,12),font,4,y:7);}
        return d.BuildPackage();
    }
    static void Fixture()
    {
        var package=Document();using var r=Open(package);for(var p=1;p<=2;p++){_=SvgPageExporter.Build(r,p);_=PageRasterizer.Render(r,p,200,160);}_=PdfExporter.Build(r);
        using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,5)).RotatePage(1,90).DuplicatePage(1,3).Build());using var merged=Open(OfdMerger.Build([new(e),new(r)]));for(var p=1;p<=5;p++)_=SvgPageExporter.Build(merged,p);_=PdfExporter.Build(merged);
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"svg-radial-hole.ofd"),Bytes(package));
    }
}
