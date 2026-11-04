using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class ImageInheritedRadialTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Images validate inherited radial paint without a shader tint or color-alpha multiplication",Alpha),
        ("Unused radial image paint still rejects malformed geometry maps stops and color scopes",Malformed),
        ("Unused radial image paint preserves template nested vector affine and clipping frames",Frames),
        ("Unused radial image declarations retain scoped budgets cached failures and cycle refusal",Budgets),
        ("Radial layer images preserve content through duplicate rotation and collision-safe merge",Editing),
        ("Inline image radial text radial gradient strokes and malformed invisible pixels still refuse",Refusals),
        ("Chinese radial layer image fixtures preserve intrinsic RGBA and explicit basic control",Fixture)
    ];
    static readonly XNamespace O=OfdXml.Namespace;
    static readonly byte[] Pixels=[240,50,80,255,40,100,230,128,60,170,90,0,190,80,30,201];
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static void Yes(bool v){if(!v)throw new Exception("Radial inherited image mismatch");}
    static void Same(byte[] a,byte[] b)=>Yes(a.SequenceEqual(b));
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException){return;}throw new Exception("Expected bounded radial image refusal");}
    static OfdReader Open(OfdPackageBuilder p,ResourceLimits? limits=null){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false),resourceLimits:limits);}
    static OfdPackageBuilder Copy(OfdReader r,Action<string,XDocument> edit)
    {var p=new OfdPackageBuilder();foreach(var name in r.Parts)if(name.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(name);edit(name,x);p.AddXml(name,x);}else p.AddPart(name,r.ReadPart(name));return p;}
    static OfdColor Paint(OfdId cs,byte alpha=173,int extend=3)=>OfdColor.FromRadial(RadialShading.CreateWithStops(new(10,5),2,12,[new(0,new([220,40,80],colorSpace:cs)),new(.4,new([30,160,90],colorSpace:cs)),new(1,new([40,60,220],colorSpace:cs))],extend),alpha);
    static OfdPackageBuilder Single(bool control=false,byte colorAlpha=173,byte objectAlpha=201,int extend=3)
    {var d=new FixedDocumentBuilder(new("34d5812096844329b10f32f04d96bb81"),new(0,0,40,30));var cs=d.AddColorSpace(new(DeviceColorSpace.RGB));var parent=d.AddDrawingParameter(new(FillColor:Paint(cs,colorAlpha,extend)));var child=d.AddDrawingParameter(new(Relative:parent,FillColor:control?new([0,0,0],alpha:0):null));var image=d.AddRgbaImage(4,1,Pixels);d.AddPage().AddImage(image,new(4,5,24,8),new(DrawParameter:child,Alpha:objectAlpha));return d.BuildPackage();}
    static void Alpha()
    {
        foreach(var pair in new(byte Color,byte Object)[]{(0,201),(255,0),(1,255),(173,128),(128,201),(255,255)})foreach(var extend in new[]{0,1,2,3})
        {using var r=Open(Single(false,pair.Color,pair.Object,extend));using var c=Open(Single(true,pair.Color,pair.Object,extend));var scene=r.GetRenderableSequence(1).Single();var image=scene.Layer.Objects.Single();var paint=scene.ResolvePaintStyle(image);Yes(paint.AxialFill==null&&paint.RadialFill==null&&paint.PatternFill==null&&paint.Style.Fill.Alpha==0&&paint.Style.Alpha==pair.Object);Refuse(()=>scene.ResolveStyle(image));var actual=PageRasterizer.Render(r,1,80,60);Same(actual,PageRasterizer.Render(c,1,80,60));Same(PdfExporter.Build(r),PdfExporter.Build(c));Same(SvgPageExporter.Build(r,1),SvgPageExporter.Build(c,1));if(pair.Object==0)Yes(actual.All(v=>v==255));if(pair.Color==0&&pair.Object==201){var at=(14*80+12)*3;Yes(actual[at]==243&&actual[at+1]==93&&actual[at+2]==117);}}
    }
    static OfdPackageBuilder Document(bool control=false)
    {
        var d=new FixedDocumentBuilder(new("a9966c2b3b7a41799782e1b8419e1c02",Title:"径向图层图片 Radial images",CreationDate:new(2026,11,4)),new(0,0,100,80));var cs=d.AddColorSpace(new(DeviceColorSpace.RGB));var parent=d.AddDrawingParameter(new(FillColor:Paint(cs),LineWidth:.5,StrokeColor:new([20,100,180])));var child=d.AddDrawingParameter(new(Relative:parent,FillColor:control?new([0,0,0],alpha:0):null));var im=d.AddRgbaImage(4,1,Pixels);var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        GraphicStyle Style(byte a=201)=>new(DrawParameter:control?child:null,Alpha:a,Clips:ClipSet.Polygon(Rect(.75,1),transformWithObject:true));
        var leaf=d.AddComposite(24,16,c=>{c.AddImage(im,new(0,0,24,8),Style());c.AddPath(Rect(24,4),new(0,10,24,4),false,true,fillColor:new(30,140,90));});var outer=d.AddComposite(28,24,c=>c.AddComposite(leaf,new(2,3,24,16),new(DrawParameter:parent)));
        var template=d.AddTemplate("径向图层",new(0,0,100,80));template.SetDrawingParameters(parent).AddImage(im,new(55,5,24,8),Style(128));template.AddComposite(outer,new(55,23,28,24));
        for(var n=0;n<2;n++){var page=d.AddPage().SetDrawingParameters(parent).UseTemplate(template.Id);var style=Style();if(n==1)style=style with{Transform=new(24,2,3,8,0,0)};page.AddImage(im,new(5,5,28,15),style);page.AddPath(Rect(25,10),new(5,27,25,10),false,true);page.AddText(n==0?"中文测试 Image":"中文表单 Alpha",new(5,64,90,12),font,3,x:1,y:6,style:new(FillColor:new([0,0,0])));}
        return d.BuildPackage();
    }
    static void Frames()
    {
        using var r=Open(Document());using var c=Open(Document(true));for(var n=1;n<=2;n++){Same(PageRasterizer.Render(r,n,200,160),PageRasterizer.Render(c,n,200,160));Same(SvgPageExporter.Build(r,n),SvgPageExporter.Build(c,n));}Same(PdfExporter.Build(r),PdfExporter.Build(c));
        var pagePaths=new[]{r.GetPagePath(1),r.GetPagePath(2),r.GetTemplatePath(r.GetDocument().Templates.Single().Id)}.ToHashSet();var pack=new OfdPackageBuilder();foreach(var name in r.Parts){if(name=="Doc_0/PublicRes.xml"){var xml=r.ReadXmlPart(name);xml.Root!.SetAttributeValue("BaseLoc","/Doc_0/Res");pack.AddXml("Doc_0/Scoped.xml",xml);}else if(name==r.GetDocumentPath()){var xml=r.ReadXmlPart(name);xml.Descendants(O+"PublicRes").Remove();pack.AddXml(name,xml);}else if(pagePaths.Contains(name)){var xml=r.ReadXmlPart(name);xml.Root!.AddFirst(OfdXml.Element("PageRes","/Doc_0/Scoped.xml"));pack.AddXml(name,xml);}else pack.AddPart(name,r.ReadPart(name));}using var scoped=Open(pack);scoped.ValidateAllComposites();Same(PageRasterizer.Render(r,1,200,160),PageRasterizer.Render(scoped,1,200,160));_=PdfExporter.Build(scoped);_=SvgPageExporter.Build(scoped,1);
    }
    static void Malformed()
    {
        using var r=Open(Single(colorAlpha:0));foreach(var kind in new[]{"repeat","eccentric","angle","nonconcentric","radius","stops","outer","stop","gray","hidden","duplicate"})
        {using var bad=Open(Copy(r,(_,x)=>{foreach(var v in x.Descendants(O+"RadialShd").ToArray()){if(kind=="repeat")v.SetAttributeValue("MapType","Repeat");if(kind=="eccentric")v.SetAttributeValue("Eccentricity",.5);if(kind=="angle")v.SetAttributeValue("Angle",90);if(kind=="nonconcentric")v.SetAttributeValue("EndPoint","11 5");if(kind=="radius")v.SetAttributeValue("EndRadius",1);if(kind=="stops")v.Elements().Skip(1).Remove();if(kind=="outer")v.Parent!.SetAttributeValue("ColorSpace",99999);if(kind is"stop"or"hidden")v.Descendants(O+"Color").First().SetAttributeValue("ColorSpace",99999);if(kind=="duplicate")v.Parent!.Add(new XElement(v));}if(kind=="gray")foreach(var v in x.Descendants(O+"ColorSpace"))v.SetAttributeValue("Type","GRAY");if(kind=="hidden")foreach(var v in x.Descendants(O+"ImageObject"))v.SetAttributeValue("Visible",false);}));Refuse(()=>PageRasterizer.Render(bad,1,80,60));foreach(var write in new Action<Stream>[] {s=>PdfExporter.Write(bad,s),s=>SvgPageExporter.Write(bad,1,s)}){using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>write(output));Yes(output.Position==1);Same(new byte[]{7,8},output.ToArray());}}
    }
    static void Budgets()
    {
        using var r=Open(Single());using var cycle=Open(Copy(r,(_,x)=>{foreach(var dp in x.Descendants(O+"DrawParam").Where(v=>v.Attribute("Relative")!=null))dp.SetAttributeValue("Relative",dp.Attribute("ID")!.Value);}));Refuse(()=>PageRasterizer.Render(cycle,1,80,60));var cyclic=cycle.StyleUsage;Refuse(()=>PageRasterizer.Render(cycle,1,80,60));Yes(cyclic==cycle.StyleUsage);
        using var limited=Open(Single(),new(){Styles=new(MaxReferenceVisits:1)});Refuse(()=>PageRasterizer.Render(limited,1,80,60));var cost=limited.StyleUsage;Refuse(()=>PageRasterizer.Render(limited,1,80,60));Yes(cost==limited.StyleUsage);
        var second=Copy(r,(_,x)=>{if(x.Root!.Name==O+"Document"){var pages=x.Root.RequireElement("Pages");var p=new XElement(pages.Elements().Single());p.SetAttributeValue("ID",900001);p.SetAttributeValue("BaseLoc","Pages/Second.xml");pages.Add(p);x.Root.RequireElement("CommonData").RequireElement("MaxUnitID").Value="900003";}});var page=r.ReadXmlPart(r.GetPagePath(1));page.Root!.Descendants(O+"ImageObject").Single().SetAttributeValue("ID",900002);page.Root.Descendants(O+"Layer").Single().SetAttributeValue("ID",900003);page.Root.AddFirst(OfdXml.Element("PageRes","../Wrong.xml"));second.AddXml("Doc_0/Pages/Second.xml",page);second.AddXml("Doc_0/Wrong.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("ColorSpaces",new ColorSpaceDefinition(DeviceColorSpace.GRAY).ToXml(new(1))))));using var scoped=Open(second);_=PageRasterizer.Render(scoped,1,80,60);Refuse(()=>PageRasterizer.Render(scoped,2,80,60));
    }
    static void Editing()
    {using var r=Open(Document());using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var m=Open(OfdMerger.Build([new(r),new(e)]));Yes(m.GetPageCount()==5);m.ValidateAllComposites();for(var n=1;n<=2;n++)Same(PageRasterizer.Render(r,n,200,160),PageRasterizer.Render(m,n,200,160));_=PdfExporter.Build(m);_=SvgPageExporter.Build(m,5);}
    static void Refusals()
    {
        using var r=Open(Single());using var inline=Open(Copy(r,(_,x)=>{foreach(var im in x.Descendants(O+"ImageObject"))im.Add(Paint(new(1)).ToXml("FillColor"));}));Refuse(()=>PageRasterizer.Render(inline,1,80,60));Refuse(()=>PdfExporter.Build(inline));Refuse(()=>SvgPageExporter.Build(inline,1));
        foreach(var kind in new[]{"text","stroke"}){var d=new FixedDocumentBuilder();var cs=d.AddColorSpace(new());if(kind=="stroke")Refuse(()=>d.AddDrawingParameter(new(StrokeColor:Paint(cs))));var pen=d.AddDrawingParameter(new(FillColor:Paint(cs)));var im=d.AddRgbImage(1,1,[1,2,3]);if(kind=="stroke")d.AddPage().AddImage(im,new(0,0,10,10),new(DrawParameter:pen));else{var f=d.AddEmbeddedFont("OFL",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));d.AddPage().AddText("中文",new(0,0,20,10),f,3,x:1,y:5,style:new(DrawParameter:pen));}using var raw=Open(d.BuildPackage());using var bad=Open(Copy(raw,(_,x)=>{if(kind=="stroke")foreach(var fill in x.Descendants(O+"DrawParam").Elements(O+"FillColor"))fill.Name=O+"StrokeColor";}));Refuse(()=>PageRasterizer.Render(bad,1,80,60));Refuse(()=>PdfExporter.Build(bad));Refuse(()=>SvgPageExporter.Build(bad,1));}
        using var zero=Open(Single(colorAlpha:0));var bytes=new OfdPackageBuilder();foreach(var name in zero.Parts)bytes.AddPart(name,name.EndsWith(".png",StringComparison.Ordinal)?[137,80,78,71,13,10,26,10]:zero.ReadPart(name));using var broken=Open(bytes);Refuse(()=>PageRasterizer.Render(broken,1,80,60));using var output=new MemoryStream();output.Write([3,9]);output.Position=1;Refuse(()=>PdfExporter.Write(broken,output));Yes(output.Position==1);Same(new byte[]{3,9},output.ToArray());
        Directory.CreateDirectory(ThirdTests.AssetDirectory);bytes.Write(Path.Combine(ThirdTests.AssetDirectory,"radial-image-bad-pixels.ofd"),overwrite:true);
    }
    static void Fixture()
    {var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);Document().Write(Path.Combine(folder,"radial-image.ofd"),overwrite:true);Document(true).Write(Path.Combine(folder,"radial-image-control.ofd"),overwrite:true);using var r=Open(Document());File.WriteAllBytes(Path.Combine(folder,"radial-image.pdf"),PdfExporter.Build(r));for(var n=1;n<=2;n++){File.WriteAllBytes(Path.Combine(folder,$"radial-image-{n}.svg"),SvgPageExporter.Build(r,n,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(folder,$"radial-image-{n}.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,n,200,160)));}}
}
