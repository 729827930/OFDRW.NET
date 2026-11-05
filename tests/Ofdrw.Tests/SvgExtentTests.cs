using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class SvgExtentTests
{
    internal static readonly(string,Action)[] Cases=[
        ("SVG local horizontal vertical and reversed axial extensions clip fill independently",Directions),
        ("SVG default zero extension and wholly outside fill retain the independent stroke",DefaultAndEmpty),
        ("SVG extent clipping keeps declared endpoint coordinates and bounded cubic hull",Precision),
        ("SVG invalid gradient definitions and quotas refuse atomically",Refusals),
        ("SVG extent templates vectors clipping and rotated merged pages retain local semantics",Composition),
        ("Chinese two-page axial extent OFD SVG native and PDF fixture is generated",Fixture)
    ];
    static readonly XNamespace S="http://www.w3.org/2000/svg",O=OfdXml.Namespace;
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static AxialShading Axis(int extend,bool vertical=false,bool reverse=false)=>new(vertical?new(0,reverse?15:5):new(reverse?15:5,0),vertical?new(0,reverse?5:15):new(reverse?5:15,0),new([220,40,80]),new([40,60,220]),extend);
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static void Eq(bool yes){if(!yes)throw new Exception("SVG extent mismatch");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is NotSupportedException or InvalidDataException){return;}throw new Exception("Expected SVG extent refusal");}
    static OfdPackageBuilder Single(AxialShading? a=null,PathData? path=null,GraphicStyle? style=null)
    {var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));d.AddPage().AddPath(path??Rect(20,20),new(2,3,25,25),true,true,style:style??new(LineWidth:.5,Alpha:187,FillColor:OfdColor.FromAxial(a??Axis(0),200),StrokeColor:new([20,100,180])));return d.BuildPackage();}
    static XElement Svg(OfdReader r,int page=1)=>XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,page,new(PixelsPerMillimeter:2))));
    static void Directions()
    {foreach(var e in new[]{0,1,2})foreach(var v in new[]{true,false})foreach(var reverse in new[]{true,false}){using var r=Open(Single(Axis(e,v,reverse)));var svg=Svg(r);var paths=svg.Descendants(S+"path").Where(p=>p.Attribute("fill")!=null).ToArray();Eq(paths.Length==2);Eq(paths[0].Attribute("clip-path")!=null&&(string?)paths[0].Attribute("stroke")=="none");Eq(paths[1].Attribute("clip-path")==null&&(string?)paths[1].Attribute("fill")=="none"&&(string?)paths[1].Attribute("stroke")=="rgb(20,100,180)");}}
    static void DefaultAndEmpty()
    {
        var color=OfdColor.FromAxial(Axis(0)).ToXml("FillColor");color.Element(O+"AxialShd")!.Attribute("Extend")!.Remove();using var d=Open(Single(style:new(FillColor:OfdColor.Parse(color))));_=Svg(d);
        using var empty=Open(Single(new(new(30,0),new(35,0),new([0,0,0]),new([255,255,255]),0)));var svg=Svg(empty);Eq(svg.Descendants(S+"clipPath").Any(c=>!c.Elements().Any()));Eq(svg.Descendants(S+"path").Any(p=>(string?)p.Attribute("stroke")=="rgb(20,100,180)"));
    }
    static void Precision()
    {
        using var r=Open(Single(new(new(.1,0),new(.3,0),new([0,0,0]),new([255,255,255]),0),Rect(1,1)));var svg=Svg(r);var fill=svg.Descendants(S+"path").Single(p=>p.Attribute("clip-path")!=null);var id=fill.Attribute("clip-path")!.Value[5..^1];var clip=svg.Descendants(S+"clipPath").Single(c=>(string?)c.Attribute("id")==id);Eq((string?)clip.Element(S+"path")!.Attribute("d")=="M 0.1 -1 L 0.3 -1 L 0.3 2 L 0.1 2 Z");
        using var curve=Open(Single(Axis(0),PathData.Parse("M 0 0 B 30 -20 30 30 0 20 C")));_=Svg(curve);
    }
    static void Refusals()
    {
        using var original=Open(Single());var invalid=new OfdPackageBuilder();foreach(var part in original.Parts){if(part==original.GetPagePath(1)){var xml=original.ReadXmlPart(part);xml.Descendants(O+"PathObject").Single().SetAttributeValue("CTM","0 0 0 0 0 0");invalid.AddXml(part,xml);}else invalid.AddPart(part,original.ReadPart(part));}using var r=Open(invalid);using var stream=new MemoryStream();stream.Write([7,8]);stream.Position=1;Refuse(()=>SvgPageExporter.Write(r,1,stream));using var good=Open(Single());Refuse(()=>SvgPageExporter.Write(good,1,stream,new(MaxOutputBytes:128)));Eq(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8}));
        using var big=Open(Single(Axis(0),PathData.Parse("M 0 0 L 0 1000000000 L 10 1000000000 C")));Refuse(()=>Svg(big));
    }
    static FixedDocumentBuilder Document()
    {
        var d=new FixedDocumentBuilder(new("owned-svg-extent168",Title:"轴向延伸 Extents",CreationDate:new(2026,11,4)),new(0,0,100,80));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var leaf=d.AddComposite(20,20,c=>c.AddPath(Rect(20,20),new(0,0,20,20),true,true,style:new(LineWidth:.5,Alpha:128,FillColor:OfdColor.FromAxial(Axis(0),200),StrokeColor:new([20,100,180]))));
        var t=d.AddTemplate();t.AddComposite(leaf,new(65,5,25,25),new(Transform:new(1,.15,.1,1,0,0),Clips:ClipSet.Polygon(Rect(18,18),transformWithObject:true)));
        for(var page=0;page<2;page++)
        {var p=d.AddPage().UseTemplate(t.Id);for(var e=0;e<4;e++)for(var rev=0;rev<2;rev++)p.AddPath(Rect(20,10),new(5+30*rev,5+12*e,20,10),true,true,style:new(LineWidth:.5,Alpha:187,FillColor:OfdColor.FromAxial(page==0?Axis(e,false,rev==1):new AxialShading(new(0,rev==1?7.5:2.5),new(0,rev==1?2.5:7.5),new([220,40,80]),new([40,60,220]),e),200),StrokeColor:new([20,100,180])));p.AddText(page==0?"中文测试 Extents":"中文表单 Reverse",new(5,62,90,15),font,4,x:1,y:8);}
        return d;
    }
    static void Composition()
    {using var r=Open(Document().BuildPackage());using var edit=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var merged=Open(OfdMerger.Build([new(r),new(edit)]));Eq(merged.GetPageCount()==5);var svg=Svg(merged,5);Eq((string?)svg.Attribute("width")=="160");_=PdfExporter.Build(merged);_=PageRasterizer.Render(merged,5,160,200);}
    static void Fixture()
    {var a=ThirdTests.AssetDirectory;Directory.CreateDirectory(a);var p=Document().BuildPackage();p.Write(Path.Combine(a,"svg-extents.ofd"),overwrite:true);using var r=Open(p);for(var i=1;i<=2;i++){File.WriteAllBytes(Path.Combine(a,$"svg-extents-{i}.svg"),SvgPageExporter.Build(r,i,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(a,$"svg-extents-native-{i}.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,i,200,160)));}File.WriteAllBytes(Path.Combine(a,"svg-extents.pdf"),PdfExporter.Build(r));}
}
