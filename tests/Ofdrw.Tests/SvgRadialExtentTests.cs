using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class SvgRadialExtentTests
{
    internal static readonly(string,Action)[] Cases=[
        ("SVG radial outer extent clips only fill and preserves independent alpha stroke and affine frame",Structure),
        ("SVG default Extend0 matches omitted0 while zero-radius Extend2 matches exact existing pad bytes",Defaults),
        ("SVG radial extent does not bound strokes when fill is disabled or circle misses path",Outside),
        ("SVG radial inner-hole admission preserves unsupported geometry singular frame and output refusals",Failures),
        ("SVG radial extents resolve reusable parameters and nested template edit merge frames",Composition),
        ("Chinese two-page circular extent files and unchanged native PDF controls are generated",Fixture)
    ];
    static readonly XNamespace S="http://www.w3.org/2000/svg",O=OfdXml.Namespace;
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static RadialShading Paint(int extend,double inner=0,Point? center=null)=>RadialShading.CreateWithStops(center??new(10,10),inner,8,[new(0,new([220,40,80])),new(.25,new([80,200,100])),new(1,new([40,60,220]))],extend);
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static void Yes(bool v){if(!v)throw new Exception("SVG radial extent mismatch");}
    static void Same(byte[] a,byte[] b)=>Yes(a.SequenceEqual(b));
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected explicit radial extent refusal");}
    static OfdPackageBuilder Single(int extend,double inner=0,AffineMatrix? matrix=null,bool fill=true,Point? center=null,bool visible=true)
    {var d=new FixedDocumentBuilder(new("svg-radial-extent180"),new(0,0,40,30));d.AddPage().AddPath(Rect(20,20),new(2,3,25,25),true,fill,style:new(Transform:matrix,LineWidth:.5,Alpha:128,Visible:visible,FillColor:OfdColor.FromRadial(Paint(extend,inner,center),200),StrokeColor:new([100,20,30],alpha:64)));return d.BuildPackage();}
    static XElement Svg(OfdReader r,int page=1)=>XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,page,new(PixelsPerMillimeter:2))));
    static void Structure()
    {
        foreach(var e in new[]{0,1})foreach(var inner in e==0?new[]{0d}:new[]{0d,2d})foreach(var m in new[]{AffineMatrix.Identity,new(.8,.1,.2,.7,1,1),new(-1,.1,0,1,22,0)})
        {using var r=Open(Single(e,inner,m));var x=Svg(r);var circle=x.Descendants(S+"circle").Single();Yes((string?)circle.Attribute("cx")=="10"&&(string?)circle.Attribute("cy")=="10"&&(string?)circle.Attribute("r")=="8");Yes((string?)circle.Parent!.Attribute("clipPathUnits")=="userSpaceOnUse");var paths=x.Descendants(S+"path").ToArray();Yes(paths.Length==2&&paths[0].Attribute("clip-path")!=null&&(string?)paths[0].Attribute("stroke")=="none");Yes(paths[1].Attribute("clip-path")==null&&(string?)paths[1].Attribute("fill")=="none"&&(string?)paths[1].Attribute("stroke")=="rgb(100,20,30)");Yes((string?)paths[0].Attribute("fill-opacity")==OfdXml.Number(200d*128/65025)&&(string?)paths[1].Attribute("stroke-opacity")==OfdXml.Number(64d*128/65025));_=PageRasterizer.Render(r,1,80,60);_=PdfExporter.Build(r);}
    }
    static OfdPackageBuilder Copy(OfdReader r,Action<XDocument> edit)
    {var p=new OfdPackageBuilder();foreach(var name in r.Parts)if(name.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(name);edit(x);p.AddXml(name,x);}else p.AddPart(name,r.ReadPart(name));return p;}
    static void Defaults()
    {using var zero=Open(Single(0));using var omitted=Open(Copy(zero,x=>x.Descendants(O+"RadialShd").Attributes("Extend").Remove()));Same(SvgPageExporter.Build(zero,1),SvgPageExporter.Build(omitted,1));using var two=Open(Single(2));using var three=Open(Single(3));Same(SvgPageExporter.Build(two,1),SvgPageExporter.Build(three,1));Yes(!Svg(two).Descendants(S+"circle").Any());}
    static void Outside()
    {using var r=Open(Single(0,center:new(100,100)));Yes(Svg(r).Descendants(S+"circle").Single().Attribute("cx")!.Value=="100");using var stroke=Open(Single(0,fill:false));var x=Svg(stroke);Yes(!x.Descendants(S+"circle").Any());Yes(x.Descendants(S+"path").Single().Attribute("stroke")!.Value=="rgb(100,20,30)");}
    static void Failures()
    {
        using var output=new MemoryStream();output.Write([7,8]);output.Position=1;
        foreach(var e in new[]{0,2})foreach(var inner in new[]{1e-10,2d})foreach(var visible in new[]{false,true}){using var r=Open(Single(e,inner,visible:visible));Yes(Svg(r).Descendants(S+"path").Count(v=>(string?)v.Attribute("clip-rule")=="evenodd")== (visible?1:0));} //198: same inner-hole inputs now have exact positive structure checks.
        Refuse(()=>Single(0,matrix:new(0,0,0,0,0,0)));using(var original=Open(Single(0)))using(var singular=Open(Copy(original,x=>{foreach(var p in x.Descendants(O+"PathObject"))p.SetAttributeValue("CTM","0 0 0 0 0 0");})))Refuse(()=>SvgPageExporter.Write(singular,1,output));
        using var valid=Open(Single(0));Refuse(()=>SvgPageExporter.Write(valid,1,output,new(MaxOutputBytes:128)));
        foreach(var attr in new[]{"Eccentricity","Angle","MapType","EndPoint"}){using var bad=Open(Copy(valid,x=>{foreach(var v in x.Descendants(O+"RadialShd"))v.SetAttributeValue(attr,attr switch{"Eccentricity"=>"0.5","Angle"=>"90","MapType"=>"Repeat",_=>"11 10"});}));Refuse(()=>SvgPageExporter.Write(bad,1,output));}Yes(output.Position==1);Same(new byte[]{7,8},output.ToArray());
    }
    static OfdPackageBuilder Document()
    {
        var d=new FixedDocumentBuilder(new("radial-outer-extent180",Title:"径向延伸 Radial extents",CreationDate:new(2026,11,4)),new(0,0,100,80));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        GraphicStyle Style(int e,double inner=0,AffineMatrix? m=null)=>new(Transform:m,LineWidth:.5,Alpha:187,FillColor:OfdColor.FromRadial(Paint(e,inner),200),StrokeColor:new([20,100,180]));
        var leaf=d.AddComposite(22,22,c=>c.AddPath(Rect(20,20),new(0,0,22,22),true,true,style:Style(1,2)));var t=d.AddTemplate("圆形范围",new(0,0,100,80));t.AddComposite(leaf,new(65,4,25,25),new(Transform:new(1,.1,.15,1,0,0),Clips:ClipSet.Polygon(Rect(20,20),transformWithObject:true)));
        for(var n=0;n<2;n++){var p=d.AddPage().UseTemplate(t.Id);p.AddPath(Rect(25,22),new(4,5,25,22),true,true,style:Style(n==0?0:1,n==0?0:2));p.AddPath(Rect(22,22),new(34,5,24,24),true,true,style:Style(0,m:new(.8,.1,.2,.8,1,1)));p.AddComposite(leaf,new(8,32,25,25));p.AddPath(Rect(22,22),new(40,32,24,24),true,true,style:Style(2));p.AddText(n==0?"中文测试 Extent":"中文表单 Circle",new(5,62,90,15),font,4,x:1,y:8);}
        using var raw=Open(d.BuildPackage());return Copy(raw,x=>{foreach(var v in x.Descendants(O+"RadialShd").Where(v=>(string?)v.Attribute("Extend")=="0"))v.Attribute("Extend")!.Remove();});
    }
    static void Composition()
    {
        var d=new FixedDocumentBuilder();var dp=d.AddDrawingParameter(new(FillColor:OfdColor.FromRadial(Paint(0))));d.AddPage().SetDrawingParameters(dp).AddPath(Rect(20,20),new(2,3,25,25),false,true);using(var r=Open(d.BuildPackage()))Yes(Svg(r).Descendants(S+"circle").Count()==1);
        using var source=Open(Document());using var e=Open(new OfdEditor(source,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var m=Open(OfdMerger.Build([new(source),new(e)]));Yes(m.GetPageCount()==5);var x=Svg(m,5);Yes((string?)x.Attribute("width")=="160"&&x.Descendants(S+"circle").Count()==4);_=PdfExporter.Build(m);_=PageRasterizer.Render(m,5,160,200);
    }
    static void Fixture()
    {var a=ThirdTests.AssetDirectory;Directory.CreateDirectory(a);Document().Write(Path.Combine(a,"svg-radial-extents.ofd"),overwrite:true);using var r=Open(Document());for(var n=1;n<=2;n++){File.WriteAllBytes(Path.Combine(a,$"svg-radial-extents-{n}.svg"),SvgPageExporter.Build(r,n,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(a,$"svg-radial-extents-native-{n}.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,n,200,160)));}File.WriteAllBytes(Path.Combine(a,"svg-radial-extents.pdf"),PdfExporter.Build(r));}
}
