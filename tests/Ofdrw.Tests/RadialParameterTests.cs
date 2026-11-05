using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class RadialParameterTests
{
    internal static readonly(string,Action)[] Cases=[
        ("radial drawing parameters serialize immutable colors and validate writer references atomically",Model),
        ("radial inherited fills preserve complete-field precedence and precise alpha",Precedence),
        ("radial parameter stop color spaces resolve in each page catalog without descriptor leakage",Scope),
        ("vector parameter stop references cannot borrow page-only declaration dependencies",CompositeClosure),
        ("radial parameter cycles unsupported consumers maps and return-work budgets refuse",Failures),
        ("radial parameter templates clipping page edits and merges match inline control pixels",Editing),
        ("Chinese inherited radial source and inline control OFD native PDF SVG fixtures are generated",Fixture)
    ];
    static readonly XNamespace O=OfdXml.Namespace;
    static PathData Rect(double w=20,double h=10)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static void Yes(bool value){if(!value)throw new Exception("Radial parameter mismatch");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException){return;}throw new Exception("Expected radial parameter refusal");}
    static OfdReader Open(OfdPackageBuilder p,ResourceLimits? limits=null){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false),resourceLimits:limits);}
    static OfdPackageBuilder Copy(OfdReader r,Action<string,XDocument>? change=null)
    {var p=new OfdPackageBuilder();foreach(var name in r.Parts){if(name.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(name);change?.Invoke(name,x);p.AddXml(name,x);}else p.AddPart(name,r.ReadPart(name));}return p;}
    static RadialShading Axis(OfdId? cs=null,int extend=3)=>RadialShading.CreateWithStops(new(10,5),2,12,[new(0,new([220,40,80],colorSpace:cs)),new(.5,new([30,160,80],colorSpace:cs)),new(1,new([40,60,220],colorSpace:cs))],extend);
    static OfdColor A(OfdId? cs=null)=>OfdColor.FromRadial(Axis(cs),173);
    static OfdColor B()=>OfdColor.FromRadial(new(new(3,4),0,8,new([30,80,180]),new([200,140,30]),3),199);
    static void Model()
    {
        var color=A();var definition=new DrawingParameterDefinition(FillColor:color,LineWidth:.5);var xml=definition.ToXml(new(7));var parsed=DrawingParameterDefinition.Parse(xml);Yes(parsed.FillColor!.ReadRadial().Stops.Count==3&&parsed.FillColor.Alpha==173);xml.Element(O+"FillColor")!.RemoveNodes();Yes(parsed.FillColor.ReadRadial().Stops.Count==3);
        var d=new FixedDocumentBuilder(new("84057e19744240bba28cf83c12109da2"));var bad=A(new(99999));Refuse(()=>d.AddDrawingParameter(new(FillColor:bad)));var id=d.AddDrawingParameter(new(FillColor:color));Yes(id.Value==1);d.AddPage();using var r=Open(d.BuildPackage());Yes(r.GetResources().ResolveDrawingParameters(id).Element(O+"FillColor")!.Descendants(O+"Segment").Count()==3);
        Refuse(()=>new DrawingParameterDefinition(StrokeColor:color).Validate());Refuse(()=>new DrawingParameterDefinition(FillColor:OfdColor.FromPattern(new(new(999),4,4,PathData.Parse("M 0 0 L 1 0 L 1 1 C"),new([0,0,0])))).Validate());
    }
    static FixedDocumentBuilder Document(bool inline=false)
    {
        var d=new FixedDocumentBuilder(new("613d8313c6bb4f6cb594e2276588ce19",Title:"继承渐变 Radial parameters",CreationDate:new(2026,11,4)),new(0,0,100,80));var cs=d.AddColorSpace(new(DeviceColorSpace.RGB));var paint=A(cs);var pen=d.AddDrawingParameter(new(LineWidth:.5,StrokeColor:new([20,100,180]),FillColor:inline?null:paint));var relative=d.AddDrawingParameter(new(Relative:pen));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var unit=d.AddComposite(20,15,c=>c.AddPath(Rect(20,15),new(0,0,20,15),true,true,style:new(FillColor:inline?paint:null)));
        var nested=d.AddComposite(20,15,c=>c.AddComposite(unit,new(0,0,20,15)));
        var t=d.AddTemplate("Inherited paint",new(0,0,100,80));t.SetDrawingParameters(pen).AddPath(Rect(),new(65,5,20,10),true,true,style:new(FillColor:inline?paint:null));
        for(var i=0;i<2;i++)
        {
            var p=d.AddPage().SetDrawingParameters(pen).UseTemplate(t.Id);
            p.AddPath(Rect(),new(5,5,20,10),true,true,style:new(DrawParameter:relative,Alpha:201,FillColor:inline?paint:null));
            p.AddPath(Rect(),new(5,20,20,10),true,true,style:new(DrawParameter:relative,Alpha:201,FillColor:B()));
            p.AddPath(Rect(),new(5,35,20,10),true,true,style:new(FillColor:new([60,140,190],alpha:180)));
            p.AddPath(Rect(),new(5,50,20,10),true,true,style:new(Alpha:201,FillColor:inline?paint:null));
            p.AddComposite(nested,new(55,35,25,20),new(DrawParameter:relative,Transform:new(1,.1,.15,1,0,0),Clips:ClipSet.Polygon(Rect(18,14),transformWithObject:true)));
            p.AddText(i==0?"中文测试 Radial":"中文表单 Paint",new(5,65,90,12),font,3,x:1,y:6,style:new(FillColor:new([0,0,0])));
        }
        return d;
    }
    static void Precedence()
    {
        using var r=Open(Document().BuildPackage());var objects=r.GetRenderableSequence(1).Where(s=>!s.IsTemplate).SelectMany(s=>s.Layer.Objects.Select(o=>(s,o))).ToArray();Yes(objects.Length==6);
        var first=objects[0].s.ResolvePaintStyle(objects[0].o);Yes(first.RadialFill!.Ramp!.Stops.Count==3&&first.Style.Fill.Alpha==173&&first.Style.Alpha==201);Yes(OpacityMath.Product(first.Style.Fill.Alpha,first.Style.Alpha)==34773);Yes(first.RadialFill.Sample(new(17,5),out var red,out var green,out var blue)&&red==30&&green==160&&blue==80);
        var second=objects[1].s.ResolvePaintStyle(objects[1].o);Yes(second.RadialFill!.Center==new Point(3,4)&&second.RadialFill.EndRadius==8&&second.Style.Fill.Alpha==199);
        var solid=objects[2].s.ResolvePaintStyle(objects[2].o);Yes(solid.RadialFill==null&&solid.Style.Fill==new Rgba(60,140,190,180));
        Yes(objects[3].s.ResolvePaintStyle(objects[3].o).RadialFill!=null);Yes(objects[4].s.ResolvePaintStyle(objects[4].o).RadialFill!=null);Yes(objects[5].s.ResolvePaintStyle(objects[5].o).RadialFill==null);Refuse(()=>objects[0].s.ResolveStyle(objects[0].o));
        var p=new FixedDocumentBuilder();var root=p.AddDrawingParameter(new(FillColor:A()));var child=p.AddDrawingParameter(new(Relative:root,FillColor:new([10,20,30])));p.AddPage().AddPath(Rect(),new(0,0,20,10),false,true,style:new(DrawParameter:child));using var q=Open(p.BuildPackage());Yes(q.GetDrawingSequence(1).Single().ResolvePaintStyle(q.GetPage(1).Objects.Single()).RadialFill==null);
        foreach(var radialChild in new[]{false,true})
        {var d=new FixedDocumentBuilder();var axial=OfdColor.FromAxial(new(new(0,0),new(20,0),new([0,0,0]),new([255,255,255]),3));var parent=d.AddDrawingParameter(new(FillColor:radialChild?axial:A()));var own=d.AddDrawingParameter(new(Relative:parent,FillColor:radialChild?A():axial));d.AddPage().AddPath(Rect(),new(0,0,20,10),false,true,style:new(DrawParameter:own));using var mixed=Open(d.BuildPackage());var paint=mixed.GetDrawingSequence(1).Single().ResolvePaintStyle(mixed.GetPage(1).Objects.Single());Yes(radialChild?paint.RadialFill!=null&&paint.AxialFill==null:paint.RadialFill==null&&paint.AxialFill!=null);}
        for(var extend=0;extend<=3;extend++)
        {var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,30,20));var fill=OfdColor.FromRadial(Axis(extend:extend));var dp=d.AddDrawingParameter(new(FillColor:fill));d.AddPage().AddPath(Rect(),new(0,0,20,10),false,true,style:new(DrawParameter:dp));using var ext=Open(d.BuildPackage());var paint=ext.GetDrawingSequence(1).Single().ResolvePaintStyle(ext.GetPage(1).Objects.Single()).RadialFill!;Yes(paint.Sample(new(10,5),out _,out _,out _)==((extend&1)!=0));Yes(paint.Sample(new(30,5),out _,out _,out _)==((extend&2)!=0));_=PageRasterizer.Render(ext,1,60,40);_=PdfExporter.Build(ext);var svg=XElement.Parse(System.Text.Encoding.UTF8.GetString(SvgPageExporter.Build(ext,1)));Yes(svg.Descendants(XName.Get("path","http://www.w3.org/2000/svg")).Count(x=>(string?)x.Attribute("clip-rule")=="evenodd")== (extend is 0 or 2?1:0)); /*198: same inherited paints now support inner-hole SVG clips.*/}
    }
    static void Scope()
    {
        var d=new FixedDocumentBuilder();var cs=d.AddColorSpace(new(DeviceColorSpace.RGB));var pen=d.AddDrawingParameter(new(FillColor:A(cs)));for(var i=0;i<2;i++)d.AddPage().AddPath(Rect(),new(0,0,20,10),false,true,style:new(DrawParameter:pen));using var r=Open(d.BuildPackage());
        var local=new OfdPackageBuilder();foreach(var name in r.Parts)
        {if(name=="Doc_0/PublicRes.xml")local.AddXml("Doc_0/LocalGood.xml",r.ReadXmlPart(name));else if(name==r.GetDocumentPath()){var x=r.ReadXmlPart(name);x.Descendants(O+"PublicRes").Remove();local.AddXml(name,x);}else if(name==r.GetPagePath(1)||name==r.GetPagePath(2)){var x=r.ReadXmlPart(name);x.Root!.Add(OfdXml.Element("PageRes","../../LocalGood.xml"));local.AddXml(name,x);}else local.AddPart(name,r.ReadPart(name));}
        using(var positive=Open(local)){Yes(positive.GetResources().Resources.Count==0);Yes(PageRasterizer.Render(positive,1,40,20).SequenceEqual(PageRasterizer.Render(r,1,40,20)));_=PdfExporter.Build(positive);_=SvgPageExporter.Build(positive,1);using var rebound=Open(OfdMerger.Build([new(positive)]));Yes(PageRasterizer.Render(rebound,1,40,20).SequenceEqual(PageRasterizer.Render(r,1,40,20)));}
        var p=Copy(r,(name,x)=>{if(name==r.GetPagePath(2))x.Root!.Add(OfdXml.Element("PageRes","../../Wrong.xml"));});p.AddXml("Doc_0/Wrong.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("ColorSpaces",new ColorSpaceDefinition(DeviceColorSpace.GRAY).ToXml(cs)))));using var scoped=Open(p);_=PageRasterizer.Render(scoped,1,40,20);Refuse(()=>PageRasterizer.Render(scoped,2,40,20));
        var missing=Copy(r,(_,x)=>x.Descendants(O+"ColorSpace").Remove());using var bad=Open(missing);Refuse(()=>PageRasterizer.Render(bad,1,40,20));Refuse(()=>PdfExporter.Build(bad));
    }
    static void CompositeClosure()
    {
        var d=new FixedDocumentBuilder();var cs=d.AddColorSpace(new(DeviceColorSpace.RGB));var pen=d.AddDrawingParameter(new(FillColor:A(cs)));var unit=d.AddComposite(20,10,c=>c.AddPath(Rect(),new(0,0,20,10),false,true,style:new(DrawParameter:pen)));d.AddPage().AddComposite(unit,new(0,0,20,10));using var r=Open(d.BuildPackage());var p=new OfdPackageBuilder();
        foreach(var name in r.Parts)
        {if(name=="Doc_0/PublicRes.xml"){var x=r.ReadXmlPart(name);var color=x.Descendants(O+"ColorSpace").Single();color.Remove();p.AddXml(name,x);p.AddXml("Doc_0/Local.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("ColorSpaces",color))));}else if(name==r.GetPagePath(1)){var x=r.ReadXmlPart(name);x.Root!.Add(OfdXml.Element("PageRes","../../Local.xml"));p.AddXml(name,x);}else p.AddPart(name,r.ReadPart(name));}
        using var bad=Open(p);Refuse(()=>bad.GetRenderableSequence(1));var usage=bad.CompositeUsage;Refuse(()=>bad.GetRenderableSequence(1));Yes(usage==bad.CompositeUsage);
        var host=new FixedDocumentBuilder();var hostCs=host.AddColorSpace(new(DeviceColorSpace.RGB));var hostPen=host.AddDrawingParameter(new(FillColor:A(hostCs)));var plain=host.AddComposite(20,10,c=>c.AddPath(Rect(),new(0,0,20,10),false,true,fillColor:new(10,20,30)));host.AddPage().SetDrawingParameters(hostPen).AddComposite(plain,new(0,0,20,10));using var hostGood=Open(host.BuildPackage());using var hostBad=Open(Copy(hostGood,(_,x)=>{foreach(var color in x.Descendants(O+"DrawParam").Descendants(O+"Segment").Elements(O+"Color"))color.SetAttributeValue("ColorSpace",99999);}));Refuse(()=>hostBad.GetRenderableSequence(1));
    }
    static void Failures()
    {
        using var source=Open(Document().BuildPackage());
        foreach(var kind in new[]{"repeat","cycle","stop-cs","many","eccentric","nonconcentric","duplicate","value","hidden"})
        {using var bad=Open(Copy(source,(_,x)=>{if(kind=="hidden")foreach(var path in x.Descendants(O+"PathObject"))path.SetAttributeValue("Visible",false);foreach(var dp in x.Descendants(O+"DrawParam")){if(kind=="cycle"&&dp.Attribute("Relative")!=null)dp.SetAttributeValue("Relative",dp.RequireAttribute("ID"));foreach(var axis in dp.Descendants(O+"RadialShd").ToArray()){if(kind=="repeat")axis.SetAttributeValue("MapType","Repeat");if(kind is"stop-cs"or"hidden")axis.Descendants(O+"Color").First().SetAttributeValue("ColorSpace",99999);if(kind=="many")axis.Add(Enumerable.Range(0,17).Select(_=>new XElement(axis.Elements().First())));if(kind=="eccentric")axis.SetAttributeValue("Eccentricity",.5);if(kind=="nonconcentric")axis.SetAttributeValue("EndPoint","12 5");if(kind=="duplicate")axis.Parent!.Add(new XElement(axis));if(kind=="value")axis.Parent!.SetAttributeValue("Value","1 2 3");}}}));Refuse(()=>PageRasterizer.Render(bad,1,200,160));Refuse(()=>PdfExporter.Build(bad));Refuse(()=>SvgPageExporter.Build(bad,1));}
        var d=new FixedDocumentBuilder();var pen=d.AddDrawingParameter(new(FillColor:A()));var font=d.AddEmbeddedFont("CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));d.AddPage().AddText("中文",new(0,0,20,10),font,3,x:1,y:5,style:new(DrawParameter:pen));using var text=Open(d.BuildPackage());Refuse(()=>PdfExporter.Build(text));Refuse(()=>SvgPageExporter.Build(text,1));
        var img=new FixedDocumentBuilder();var ip=img.AddDrawingParameter(new(FillColor:A()));var image=img.AddRgbImage(1,1,[1,2,3]);img.AddPage().AddImage(image,new(0,0,10,10),new(DrawParameter:ip));using var im=Open(img.BuildPackage());using var basicImage=Open(Copy(im,(_,x)=>{foreach(var fill in x.Descendants(O+"DrawParam").Elements(O+"FillColor").ToArray())fill.ReplaceWith(new OfdColor([0,0,0],alpha:0).ToXml("FillColor"));}));Yes(PageRasterizer.Render(im,1,20,20).SequenceEqual(PageRasterizer.Render(basicImage,1,20,20)));Yes(PdfExporter.Build(im).SequenceEqual(PdfExporter.Build(basicImage)));Yes(SvgPageExporter.Build(im,1).SequenceEqual(SvgPageExporter.Build(basicImage,1))); //179: unchanged original image input now has actual basic-control equivalence.
        var many=new FixedDocumentBuilder();var ramp=RadialShading.CreateWithStops(new(10,5),2,12,Enumerable.Range(0,16).Select(i=>new GradientStop(i/15d,new([i,2*i,3*i]))),3);var parent=many.AddDrawingParameter(new(FillColor:OfdColor.FromRadial(ramp)));var child=many.AddDrawingParameter(new(Relative:parent));many.AddPage().AddPath(Rect(),new(0,0,20,10),false,true,style:new(DrawParameter:child));var pack=many.BuildPackage();using(var good=Open(pack)){Yes(good.GetResources().ResolveDrawingParameters(child).Descendants(O+"Segment").Count()==16);_=PdfExporter.Build(good);}
        var parentXml=new DrawingParameterDefinition(FillColor:OfdColor.FromRadial(ramp)).ToXml(parent);var childXml=new DrawingParameterDefinition(Relative:parent).ToXml(child);var effectiveXml=new XElement(childXml);effectiveXml.Attribute("Relative")!.Remove();effectiveXml.Add(new XElement(parentXml.Element(O+"FillColor")!));var fieldNodes=CompositeGraphicUnit.Measure(parentXml.Element(O+"FillColor")!).Nodes;var wireNodes=CompositeGraphicUnit.Measure(parentXml).Nodes+CompositeGraphicUnit.Measure(childXml).Nodes+CompositeGraphicUnit.Measure(effectiveXml).Nodes;var effectiveNodes=CompositeGraphicUnit.Measure(effectiveXml).Nodes;
        using(var wireOnly=Open(pack,new ResourceLimits{Styles=new(MaxXmlNodes:wireNodes)})){Refuse(()=>wireOnly.GetResources().ResolveDrawingParameters(child));var cost=wireOnly.StyleUsage;Refuse(()=>wireOnly.GetResources().ResolveDrawingParameters(child));Yes(cost==wireOnly.StyleUsage);}
        using(var exact=Open(pack,new ResourceLimits{Styles=new(MaxXmlNodes:wireNodes+2*fieldNodes,MaxReturnedNodes:effectiveNodes)})){_=exact.GetResources().ResolveDrawingParameters(child);Yes(exact.StyleUsage.XmlNodes==wireNodes+2*fieldNodes&&exact.StyleUsage.ReturnedNodes==effectiveNodes);var cost=exact.StyleUsage;Refuse(()=>exact.GetResources().ResolveDrawingParameters(child));Yes(cost==exact.StyleUsage);}
        using var limited=Open(pack,new ResourceLimits{Styles=new(MaxReturnedNodes:1)});Refuse(()=>limited.GetResources().ResolveDrawingParameters(child));var costs=limited.StyleUsage;Refuse(()=>limited.GetResources().ResolveDrawingParameters(child));Yes(costs==limited.StyleUsage);
        using var invalid=Open(Copy(source,(_,x)=>{foreach(var axis in x.Descendants(O+"DrawParam").Descendants(O+"RadialShd"))axis.SetAttributeValue("MapType","Repeat");}));using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>SvgPageExporter.Write(invalid,1,output));Yes(output.Position==1&&output.ToArray().SequenceEqual(new byte[]{7,8}));
    }
    static void Editing()
    {using var source=Open(Document().BuildPackage());using var control=Open(Document(true).BuildPackage());for(var page=1;page<=2;page++)Yes(PageRasterizer.Render(source,page,200,160).SequenceEqual(PageRasterizer.Render(control,page,200,160)));using var edited=Open(new OfdEditor(source,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var merged=Open(OfdMerger.Build([new(source),new(edited)]));merged.ValidateAllComposites();Yes(merged.GetPageCount()==5);for(var page=1;page<=2;page++)Yes(PageRasterizer.Render(source,page,200,160).SequenceEqual(PageRasterizer.Render(merged,page,200,160)));_=PdfExporter.Build(merged);_=SvgPageExporter.Build(merged,5);}
    static void Fixture()
    {var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);var source=Document().BuildPackage();var control=Document(true).BuildPackage();source.Write(Path.Combine(folder,"radial-parameters.ofd"),overwrite:true);control.Write(Path.Combine(folder,"radial-parameters-control.ofd"),overwrite:true);using var r=Open(source);File.WriteAllBytes(Path.Combine(folder,"radial-parameters.pdf"),PdfExporter.Build(r));File.WriteAllBytes(Path.Combine(folder,"radial-parameters.svg"),SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(folder,"radial-parameters.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,1,200,160)));}
}
