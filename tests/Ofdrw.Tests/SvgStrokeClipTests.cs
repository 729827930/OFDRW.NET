using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class SvgStrokeClipTests
{
    internal static readonly(string,Action)[] Cases=[
        ("SVG straight stroke clip caps joins and miter fallback match analytic polygons",Geometry),
        ("SVG pure stroke rings preserve holes and mixed filled unions refuse explicitly",FillUnion),
        ("SVG clip stroke local pens override Area Relative parameters before transformed placement",Parameters),
        ("SVG stroke clip curves round dash hairline zero paths and budgets refuse atomically",Failures),
        ("SVG stroke clips survive templates nested vectors editing and colliding merge",Composition),
        ("Chinese stroke clip and analytic control OFD SVG PDF native fixtures are generated",Fixture)
    ];
    static readonly XNamespace O=OfdXml.Namespace,N="http://www.w3.org/2000/svg";
    static PathData Rect(double w=30,double h=20)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static readonly PathData Elbow=PathData.Parse("M 2 2 L 12 2 L 12 10"),Ring=PathData.Parse("M 2 2 L 12 2 L 12 12 L 2 12 C M 4 4 L 10 4 L 10 10 L 4 10 C"),Diagonal=PathData.Parse("M 2 2 L 8 10");
    static PathData Analytic(string kind)=>PathData.Parse(kind switch{
        "square"=>"M 0 0 L 14 0 L 14 12 L 10 12 L 10 4 L 0 4 C",
        "bevel"or"limit"=>"M 2 0 L 12 0 L 14 2 L 14 10 L 10 10 L 10 4 L 2 4 C",
        "ring"=>"M 1 1 L 13 1 L 13 13 L 1 13 C M 5 5 L 9 5 L 9 9 L 5 9 C",
        "diagonal"=>"M 0.4 3.2 L 6.4 11.2 L 9.6 8.8 L 3.6 0.8 C",
        _=>"M 2 0 L 14 0 L 14 10 L 10 10 L 10 4 L 2 4 C"});
    static void Yes(bool b){if(!b)throw new Exception("SVG stroke clip mismatch");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException or FormatException){return;}throw new Exception("Expected bounded SVG stroke clip refusal");}
    static OfdReader Open(OfdPackageBuilder p,ResourceLimits? limits=null){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false),resourceLimits:limits);}
    static OfdColor Gradient()=>OfdColor.FromAxial(new(new(0,0),new(30,0),new([20,90,190]),new([210,80,40]),3),199);
    static XElement Shape(string kind,bool control)
    {var shape=OfdXml.Element("Path",new XAttribute("Stroke",!control),new XAttribute("Fill",control),new XAttribute("Rule",kind=="ring"?"Even-Odd":"NonZero"),OfdXml.Element("AbbreviatedData",control?Analytic(kind):kind=="ring"?Ring:kind=="diagonal"?Diagonal:Elbow));if(!control){shape.SetAttributeValue("LineWidth",kind=="ring"?2:4);shape.SetAttributeValue("Cap",kind=="square"?"Square":"Butt");shape.SetAttributeValue("Join",kind=="bevel"?"Bevel":"Miter");shape.SetAttributeValue("MiterLimit",kind=="limit"?1:4);}return shape;}
    static ClipSet Set(XElement shape,OfdId? pen=null,bool follows=true)=>new(OfdXml.Element("Clips",new XAttribute("TransFlag",follows),OfdXml.Element("Clip",OfdXml.Element("Area",new XAttribute("CTM","1 0.125 0 1 1 1"),pen is{}p?new XAttribute("DrawParam",p):null,shape))));
    static OfdPackageBuilder Single(string kind="miter",bool control=false,Action<XElement>? mutate=null,bool follows=true)
    {var d=new FixedDocumentBuilder(new("5a0c630b0ba94c56b8e32b6a47140a0d"),new(0,0,40,30));var shape=Shape(kind,control);mutate?.Invoke(shape);d.AddPage().AddPath(Rect(),new(3,3,30,20),false,true,style:new(Transform:new(1,.125,.25,1,0,0),Alpha:173,FillColor:Gradient(),Clips:Set(shape,follows:follows)));return d.BuildPackage();}
    static void Geometry()
    {foreach(var kind in new[]{"miter","bevel","square","limit","diagonal"})foreach(var follows in new[]{false,true}){using var r=Open(Single(kind,follows:follows));using var c=Open(Single(kind,true,follows:follows));var actual=PageRasterizer.Render(r,1,160,120);Yes(actual.Any(v=>v<220)&&actual.SequenceEqual(PageRasterizer.Render(c,1,160,120)));var svg=XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:4))));var polygons=svg.Descendants(N+"clipPath").Elements(N+"path").ToArray();Yes(polygons.Length>0&&polygons.All(p=>(string?)p.Attribute("stroke")=="none"&&!string.IsNullOrEmpty((string?)p.Attribute("d"))));_=SvgPageExporter.Build(c,1);_=PdfExporter.Build(r);}}
    static void FillUnion()
    {ClipGroupCases();using var r=Open(Single("ring"));using var c=Open(Single("ring",true));Yes(PageRasterizer.Render(r,1,160,120).SequenceEqual(PageRasterizer.Render(c,1,160,120)));var svg=XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,1)));var paths=svg.Descendants(N+"clipPath").Elements(N+"path").ToArray();Yes(paths.Length==1&&(string?)paths[0].Attribute("clip-rule")=="nonzero");foreach(var rule in new[]{"NonZero","Even-Odd"}){using var mixed=Open(Single("ring",mutate:s=>{s.SetAttributeValue("Fill",true);s.SetAttributeValue("Rule",rule);}));Refuse(()=>SvgPageExporter.Build(mixed,1));}}
    static void ClipGroupCases()
    {
        foreach(var kind in new[]{"filled","text","intersect"})
        {
            var xml=Set(Shape("miter",false)).ToXml();var extra=OfdXml.Element("Area",kind=="text"?OfdXml.Element("Text",new XAttribute("Font",999),new XAttribute("Size",1),OfdXml.Element("TextCode",new XAttribute("X",0),new XAttribute("Y",0),"A")):Shape("miter",true));
            if(kind=="intersect")xml.Add(OfdXml.Element("Clip",extra));else xml.Element(O+"Clip")!.Add(extra);
            var d=new FixedDocumentBuilder(new("0107a7b305ac49ecba019d60865ffbab"),new(0,0,40,30));d.AddPage().AddPath(Rect(),new(3,3,30,20),false,true,style:new(FillColor:Gradient(),Clips:new(xml)));using var r=Open(d.BuildPackage());
            if(kind=="intersect")_=SvgPageExporter.Build(r,1);else{try{_=SvgPageExporter.Build(r,1);throw new Exception("Mixed group accepted");}catch(NotSupportedException e){Yes(e.Message.Contains("exclusively unfilled",StringComparison.Ordinal));}}
        }
    }
    static void Parameters()
    {
        var d=new FixedDocumentBuilder(new("eb771c5cf9fc446c9b8bd1eb2e86cdd3"),new(0,0,40,30));var parent=d.AddDrawingParameter(new(LineWidth:4,Cap:"Square",Join:"Bevel",FillColor:new([0,0,0],alpha:0)));var child=d.AddDrawingParameter(new(Relative:parent,Cap:"Butt",Join:"Miter",MiterLimit:4));var shape=Shape("miter",false);foreach(var n in new[]{"LineWidth","Cap","Join","MiterLimit"})shape.Attribute(n)!.Remove();d.AddPage().AddPath(Rect(),new(3,3,30,20),false,true,style:new(Transform:new(1,.125,.25,1,0,0),Alpha:173,FillColor:Gradient(),Clips:Set(shape,child)));using var r=Open(d.BuildPackage());using var control=Open(Single());Yes(PageRasterizer.Render(r,1,160,120).SequenceEqual(PageRasterizer.Render(control,1,160,120)));_=SvgPageExporter.Build(r,1);
        using var limited=Open(d.BuildPackage(),new ResourceLimits{Styles=new(MaxReturnedNodes:1)});Refuse(()=>SvgPageExporter.Build(limited,1));Yes(limited.StyleUsage.ReturnedNodes==0);
        var changed=new OfdPackageBuilder();foreach(var name in r.Parts){if(name.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(name);foreach(var path in x.Descendants(O+"Path"))path.SetAttributeValue("Cap","Square");changed.AddXml(name,x);}else changed.AddPart(name,r.ReadPart(name));}using var local=Open(changed);using var square=Open(Single("square"));Yes(PageRasterizer.Render(local,1,160,120).SequenceEqual(PageRasterizer.Render(square,1,160,120)));_=SvgPageExporter.Build(local,1);
    }
    static void Failures()
    {
        foreach(var kind in new[]{"roundcap","roundjoin","dash","hairline","negative","curve","arc","zero","bare","shortlimit","unknown"})
        {using var r=Open(Single(mutate:s=>{switch(kind){case"roundcap":s.SetAttributeValue("Cap","Round");break;case"roundjoin":s.SetAttributeValue("Join","Round");break;case"dash":s.SetAttributeValue("DashPattern","2 1");break;case"hairline":s.SetAttributeValue("LineWidth",0);break;case"negative":s.SetAttributeValue("LineWidth",-1);break;case"curve":s.Element(O+"AbbreviatedData")!.Value="M 2 2 B 2 2 12 2 12 2";break;case"arc":s.Element(O+"AbbreviatedData")!.Value="M 2 2 A 5 5 0 0 1 12 2";break;case"zero":s.Element(O+"AbbreviatedData")!.Value="M 2 2 L 2 2";break;case"bare":s.Element(O+"AbbreviatedData")!.Value="M 2 2";break;case"shortlimit":s.SetAttributeValue("MiterLimit",.5);break;case"unknown":s.Add(OfdXml.Element("Text"));break;}}));Refuse(()=>SvgPageExporter.Build(r,1));using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>SvgPageExporter.Write(r,1,output));Yes(output.Position==1&&output.ToArray().SequenceEqual(new byte[]{7,8}));}
        foreach(var width in new[]{double.Epsilon,1e-300}){using var tiny=Open(Single(mutate:s=>s.SetAttributeValue("LineWidth",OfdXml.Number(width))));Refuse(()=>SvgPageExporter.Build(tiny,1));}
        foreach(var frame in new[]{"0 0 0 1 0 0","1000000000 999999999 999999999 999999998 0 0","0.00000000000000000001 0 0 0.00000000000000000001 0 0"})
        {using var unstable=Open(Single(mutate:s=>s.SetAttributeValue("CTM",frame)));Refuse(()=>SvgPageExporter.Build(unstable,1));}
        using var large=Open(Single(mutate:s=>s.Element(O+"AbbreviatedData")!.Value=string.Join(' ',Enumerable.Range(0,17000).Select(i=>$"M {i%20} 2 L {i%20} 8"))));Refuse(()=>SvgPageExporter.Build(large,1));
    }
    static FixedDocumentBuilder Document(bool control=false)
    {
        var d=new FixedDocumentBuilder(new("1c1a87884560479da5fb01da920f13de0",Title:"描边裁剪 Stroke clips",CreationDate:new(2026,11,4)),new(0,0,100,80));var f=d.AddEmbeddedFont("Owned OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var leaf=d.AddComposite(30,20,b=>b.AddPath(Rect(),new(0,0,30,20),false,true,style:new(FillColor:Gradient(),Clips:Set(Shape("ring",control)))));var outer=d.AddComposite(30,20,b=>b.AddComposite(leaf,new(0,0,30,20)));var template=d.AddTemplate("Stroked clip",new(0,0,100,80));template.AddPath(Rect(),new(65,5,30,20),false,true,style:new(FillColor:Gradient(),Clips:Set(Shape("diagonal",control))));
        for(var i=0;i<2;i++){var page=d.AddPage().UseTemplate(template.Id);foreach(var (kind,x,y)in new[]{("miter",5,5),("bevel",30,5),("square",5,30),("limit",30,30)})page.AddPath(Rect(),new(x,y,30,20),false,true,style:new(Alpha:173,FillColor:Gradient(),Transform:i==0?null:new(-1,.125,.25,1,24,0),Clips:Set(Shape(kind,control),follows:i==0)));page.AddComposite(outer,new(65,35,30,20),new(Transform:new(1,.125,.125,1,0,0)));page.AddText(i==0?"中文测试 Stroke":"中文表单 Clip",new(5,65,90,12),f,3,x:1,y:6);}
        return d;
    }
    static void ReflectedUnion()
    {
        var d=new FixedDocumentBuilder(new("4a5c9ab300c34c8faf85bcc210ed5a1c"),new(0,0,40,30));var first=OfdXml.Element("Area",Shape("miter",false));var second=OfdXml.Element("Area",new XAttribute("CTM","-1 0 0 1 16 0"),Shape("miter",false));var clips=new ClipSet(OfdXml.Element("Clips",OfdXml.Element("Clip",first,second)));d.AddPage().AddPath(Rect(),new(0,0,30,20),false,true,style:new(FillColor:Gradient(),Clips:clips));using var r=Open(d.BuildPackage());var svg=XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,1)));var path=svg.Descendants(N+"clipPath").Elements(N+"path").Single();Yes((string?)path.Attribute("clip-rule")=="nonzero"&&path.Attribute("transform")==null);var data=PathData.Parse(System.Text.RegularExpressions.Regex.Replace(path.Attribute("d")!.Value,"([MLZ])"," $1 ").Replace("Z","C"));var points=new List<Point>();var loops=0;
        foreach(var command in data.Commands){if(command.Operator=="C"){var area=0d;for(var i=0;i<points.Count;i++){var a=points[i];var b=points[(i+1)%points.Count];area+=a.X*b.Y-a.Y*b.X;}Yes(area>0);loops++;points.Clear();}else points.Add(new(command.Operands[0],command.Operands[1]));}Yes(loops>=6);
    }
    static void Composition()
    {ReflectedUnion();using var r=Open(Document().BuildPackage());using var c=Open(Document(true).BuildPackage());for(var page=1;page<=2;page++)Yes(PageRasterizer.Render(r,page,200,160).SequenceEqual(PageRasterizer.Render(c,page,200,160)));using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var m=Open(OfdMerger.Build([new(r),new(e)]));Yes(m.GetPageCount()==5);_=SvgPageExporter.Build(m,5);_=PdfExporter.Build(m);}
    static void Fixture()
    {var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);Document().BuildPackage().Write(Path.Combine(folder,"svg-stroke-clips.ofd"),overwrite:true);Document(true).BuildPackage().Write(Path.Combine(folder,"svg-stroke-clips-control.ofd"),overwrite:true);using var r=Open(Document().BuildPackage());File.WriteAllBytes(Path.Combine(folder,"svg-stroke-clips.pdf"),PdfExporter.Build(r));for(var page=1;page<=2;page++){File.WriteAllBytes(Path.Combine(folder,$"svg-stroke-clips-{page}.svg"),SvgPageExporter.Build(r,page,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(folder,$"svg-stroke-clips-{page}.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,page,200,160)));}}
}
