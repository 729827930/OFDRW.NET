using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class ImageInheritedPaintTests
{
    internal static readonly(string,Action)[] Cases=[
        ("inherited axial pen fill does not tint RGBA images or multiply their object alpha",Alpha),
        ("image unused axial fill follows page template and nested vector resource frames",Frames),
        ("image unused axial declarations still reject bad maps stops inline fields and bad pixels",Failures),
        ("image unused axial validation respects page color scope and cached style work limits",Scopes),
        ("mixed inherited-paint images survive clipping rotation duplication and merge",Editing),
        ("Chinese mixed image and axial layer source basic override control fixtures are generated",Fixture)
    ];
    static readonly XNamespace O=OfdXml.Namespace;
    static readonly byte[] Pixels=[240,50,80,255,40,100,230,128,60,170,90,0,190,80,30,201];
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static void Yes(bool value){if(!value)throw new Exception("Inherited image fill mismatch");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException){return;}throw new Exception("Expected inherited image refusal");}
    static OfdReader Open(OfdPackageBuilder p,ResourceLimits? limits=null){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false),resourceLimits:limits);}
    static OfdPackageBuilder Copy(OfdReader r,Action<string,XDocument>? mutate=null)
    {var p=new OfdPackageBuilder();foreach(var name in r.Parts){if(name.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(name);mutate?.Invoke(name,x);p.AddXml(name,x);}else p.AddPart(name,r.ReadPart(name));}return p;}
    static OfdColor Paint(OfdId cs,byte alpha=173)=>OfdColor.FromAxial(new(new(0,0),new(20,0),new([220,40,80],colorSpace:cs),new([40,60,220],colorSpace:cs),3),alpha);
    static OfdPackageBuilder Single(bool control=false,byte colorAlpha=173,byte objectAlpha=201)
    {
        var d=new FixedDocumentBuilder(new("557cf2701ce34f64b9f6a2f9087bf3a5"),new(0,0,40,30));var cs=d.AddColorSpace(new(DeviceColorSpace.RGB));var parent=d.AddDrawingParameter(new(FillColor:Paint(cs,colorAlpha)));var own=d.AddDrawingParameter(new(Relative:parent,FillColor:control?new([0,0,0],alpha:0):null));var image=d.AddRgbaImage(4,1,Pixels);d.AddPage().AddImage(image,new(4,5,24,8),new(DrawParameter:own,Alpha:objectAlpha));return d.BuildPackage();
    }
    static void Alpha()
    {
        foreach(var pair in new(byte Color,byte Object)[]{(0,201),(255,0),(1,255),(173,128),(128,201),(255,255)})
        {
            using var source=Open(Single(false,pair.Color,pair.Object));using var control=Open(Single(true,pair.Color,pair.Object));var scene=source.GetRenderableSequence(1).Single();var image=scene.Layer.Objects.Single();var paint=scene.ResolvePaintStyle(image);Yes(paint.AxialFill==null&&paint.RadialFill==null&&paint.PatternFill==null&&paint.Style.Fill.Alpha==0&&paint.Style.Alpha==pair.Object);Refuse(()=>scene.ResolveStyle(image));
            var actual=PageRasterizer.Render(source,1,80,60);Yes(actual.SequenceEqual(PageRasterizer.Render(control,1,80,60)));Yes(PdfExporter.Build(source).SequenceEqual(PdfExporter.Build(control)));Yes(SvgPageExporter.Build(source,1).SequenceEqual(SvgPageExporter.Build(control,1)));
            if(pair.Object==0)Yes(actual.All(v=>v==255));if(pair.Color==0&&pair.Object==201){var at=(14*80+12)*3;Yes(actual[at]==243&&actual[at+1]==93&&actual[at+2]==117);}
        }
    }
    static FixedDocumentBuilder Document(bool control=false)
    {
        var d=new FixedDocumentBuilder(new("0bdd06ec473842f3b7b32827dad41746",Title:"混合图层 Mixed images",CreationDate:new(2026,11,4)),new(0,0,100,80));var cs=d.AddColorSpace(new(DeviceColorSpace.RGB));var parent=d.AddDrawingParameter(new(FillColor:Paint(cs),LineWidth:.5,StrokeColor:new([20,100,180])));var clear=d.AddDrawingParameter(new(Relative:parent,FillColor:control?new([0,0,0],alpha:0):null));var image=d.AddRgbaImage(4,1,Pixels);var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        GraphicStyle ImageStyle(byte alpha=201)=>new(DrawParameter:control?clear:null,Alpha:alpha,Clips:ClipSet.Polygon(Rect(.75,1),transformWithObject:true));
        var leaf=d.AddComposite(24,16,c=>{c.AddImage(image,new(0,0,24,8),ImageStyle());c.AddPath(Rect(24,4),new(0,10,24,4),false,true,fillColor:new(30,140,90));});var outer=d.AddComposite(28,24,c=>c.AddComposite(leaf,new(2,3,24,16),new(DrawParameter:parent)));
        var t=d.AddTemplate("Inherited image fill",new(0,0,100,80));t.SetDrawingParameters(parent).AddImage(image,new(55,5,24,8),ImageStyle(128));t.AddComposite(outer,new(55,23,28,24));
        for(var i=0;i<2;i++)
        {
            var p=d.AddPage().SetDrawingParameters(parent).UseTemplate(t.Id);var style=ImageStyle();if(i==1)style=style with{Transform=new(24,2,3,8,0,0)};p.AddImage(image,new(5,5,28,15),style);p.AddPath(Rect(25,10),new(5,27,25,10),false,true);p.AddText(i==0?"中文测试 Image":"中文表单 Alpha",new(5,64,90,12),font,3,x:1,y:6,style:new(FillColor:new([0,0,0])));
        }
        return d;
    }
    static void Frames()
    {
        using var r=Open(Document().BuildPackage());using var c=Open(Document(true).BuildPackage());for(var page=1;page<=2;page++)Yes(PageRasterizer.Render(r,page,200,160).SequenceEqual(PageRasterizer.Render(c,page,200,160)));var p=new OfdPackageBuilder();var pages=new HashSet<string>{r.GetPagePath(1),r.GetPagePath(2),r.GetTemplatePath(r.GetDocument().Templates.Single().Id)};
        foreach(var name in r.Parts)
        {if(name=="Doc_0/PublicRes.xml"){var x=r.ReadXmlPart(name);x.Root!.SetAttributeValue("BaseLoc","/Doc_0/Res");p.AddXml("Doc_0/Scoped.xml",x);}else if(name==r.GetDocumentPath()){var x=r.ReadXmlPart(name);x.Descendants(O+"PublicRes").Remove();p.AddXml(name,x);}else if(pages.Contains(name)){var x=r.ReadXmlPart(name);x.Root!.AddFirst(OfdXml.Element("PageRes","/Doc_0/Scoped.xml"));p.AddXml(name,x);}else p.AddPart(name,r.ReadPart(name));}
        using var scoped=Open(p);scoped.ValidateAllComposites();Yes(PageRasterizer.Render(scoped,1,200,160).SequenceEqual(PageRasterizer.Render(r,1,200,160)));_=PdfExporter.Build(scoped);_=SvgPageExporter.Build(scoped,1);
    }
    static void Failures()
    {
        using var source=Open(Single(colorAlpha:0));
        foreach(var kind in new[]{"repeat","missing","gray","hidden","inline"})
        {
            using var bad=Open(Copy(source,(_,x)=>{if(kind=="repeat")foreach(var a in x.Descendants(O+"AxialShd"))a.SetAttributeValue("MapType","Repeat");if(kind is"missing"or"hidden")foreach(var color in x.Descendants(O+"Segment").Elements(O+"Color"))color.SetAttributeValue("ColorSpace",99999);if(kind=="gray")foreach(var cs in x.Descendants(O+"ColorSpace"))cs.SetAttributeValue("Type","GRAY");if(kind=="hidden")foreach(var image in x.Descendants(O+"ImageObject"))image.SetAttributeValue("Visible",false);if(kind=="inline")foreach(var image in x.Descendants(O+"ImageObject"))image.Add(Paint(new(1)).ToXml("FillColor"));}));Refuse(()=>PageRasterizer.Render(bad,1,80,60));Refuse(()=>PdfExporter.Build(bad));Refuse(()=>SvgPageExporter.Build(bad,1));
        }
        using var badReference=Open(Copy(source,(_,x)=>{foreach(var image in x.Descendants(O+"ImageObject"))image.SetAttributeValue("ResourceID",1);}));Refuse(()=>PageRasterizer.Render(badReference,1,80,60));
        var package=new OfdPackageBuilder();foreach(var name in source.Parts)if(name.EndsWith(".png",StringComparison.Ordinal))package.AddPart(name,[137,80,78,71,13,10,26,10]);else package.AddPart(name,source.ReadPart(name));using var pixels=Open(package);Refuse(()=>PageRasterizer.Render(pixels,1,80,60));using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>SvgPageExporter.Write(pixels,1,output));Yes(output.Position==1&&output.ToArray().SequenceEqual(new byte[]{7,8}));
    }
    static void Scopes()
    {
        using var r=Open(Single());var second=r.GetPagePath(1);var package=Copy(r,(_,x)=>{if(x.Root!.Name==O+"Document"){var pages=x.Root.RequireElement("Pages");var page=new XElement(pages.Elements().Single());page.SetAttributeValue("ID",900001);page.SetAttributeValue("BaseLoc","Pages/Second.xml");pages.Add(page);x.Root.RequireElement("CommonData").RequireElement("MaxUnitID").Value="900003";}});var pageXml=r.ReadXmlPart(second);pageXml.Root!.Descendants(O+"ImageObject").Single().SetAttributeValue("ID",900002);pageXml.Root.Descendants(O+"Layer").Single().SetAttributeValue("ID",900003);pageXml.Root.AddFirst(OfdXml.Element("PageRes","../Wrong.xml"));package.AddXml("Doc_0/Pages/Second.xml",pageXml);package.AddXml("Doc_0/Wrong.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("ColorSpaces",new ColorSpaceDefinition(DeviceColorSpace.GRAY).ToXml(new(1))))));using var scoped=Open(package);_=PageRasterizer.Render(scoped,1,80,60);Refuse(()=>PageRasterizer.Render(scoped,2,80,60));
        using var limited=Open(Single(),new ResourceLimits{Styles=new(MaxReferenceVisits:1)});Refuse(()=>PageRasterizer.Render(limited,1,80,60));var costs=limited.StyleUsage;Refuse(()=>PageRasterizer.Render(limited,1,80,60));Yes(costs==limited.StyleUsage);
    }
    static void Editing()
    {using var source=Open(Document().BuildPackage());using var edited=Open(new OfdEditor(source,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var merged=Open(OfdMerger.Build([new(source),new(edited)]));merged.ValidateAllComposites();Yes(merged.GetPageCount()==5);for(var page=1;page<=2;page++)Yes(PageRasterizer.Render(source,page,200,160).SequenceEqual(PageRasterizer.Render(merged,page,200,160)));_=PdfExporter.Build(merged);_=SvgPageExporter.Build(merged,5);}
    static void Fixture()
    {var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);var source=Document().BuildPackage();var control=Document(true).BuildPackage();source.Write(Path.Combine(folder,"image-inherited-paint.ofd"),overwrite:true);control.Write(Path.Combine(folder,"image-inherited-paint-control.ofd"),overwrite:true);using var r=Open(source);File.WriteAllBytes(Path.Combine(folder,"image-inherited-paint.pdf"),PdfExporter.Build(r));File.WriteAllBytes(Path.Combine(folder,"image-inherited-paint.svg"),SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(folder,"image-inherited-paint.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,1,200,160)));}
}
