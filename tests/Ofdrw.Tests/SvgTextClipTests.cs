using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class SvgTextClipTests
{
    internal static readonly(string,Action)[] Cases=[
        ("SVG filled text clip geometry applies child Area conditional owner and origin once",Geometry),
        ("SVG text clip Unicode clusters and character orientations preserve glyph identity",Mappings),
        ("SVG text clip Areas union empty glyphs while groups intersect without source metadata",EmptyAndUnion),
        ("SVG text clip malformed unsupported and collapsed empty inputs refuse atomically",Failures),
        ("SVG clip and visible text share font limits cached glyph bounds and output budgets",Budgets),
        ("SVG CJK clip fonts follow page scope templates nested vectors and edited merged pages",Composition),
        ("Chinese filled text clip OFD SVG PDF and native fixtures are generated",Fixture)
    ];
    static readonly XNamespace O=OfdXml.Namespace,N="http://www.w3.org/2000/svg",X="http://www.w3.org/1999/xlink";
    static readonly byte[] Font=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static readonly AffineMatrix Child=new(1,.25,.125,1,1,2),Area=new(.5,.125,.25,1,1,1),Owner=new(1,.125,-.25,1,3,1);
    static PathData Rect(double w=40,double h=24)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static void Yes(bool b){if(!b)throw new Exception("SVG Text clip mismatch");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or KeyNotFoundException or FormatException){return;}throw new Exception("Expected SVG Text clip refusal");}
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static XElement Text(OfdId font,string value="AB",double size=10,double scale=.5,double x=2,double y=9,string? dx="6",int direction=0)=>OfdXml.Element("Text",new XAttribute("Font",font),new XAttribute("Size",size),new XAttribute("HScale",scale),new XAttribute("CharDirection",direction),new XAttribute("Fill",true),new XAttribute("Stroke",false),OfdXml.Element("TextCode",new XAttribute("X",x),new XAttribute("Y",y),dx==null?null:new XAttribute("DeltaX",dx),value));
    static XElement PathArea(double w=40,double h=24)=>OfdXml.Element("Area",OfdXml.Element("Path",new XAttribute("Stroke",false),new XAttribute("Fill",true),OfdXml.Element("AbbreviatedData",Rect(w,h))));
    static ClipSet Set(XElement text,bool follows=false,bool matrices=false)=>new(OfdXml.Element("Clips",new XAttribute("TransFlag",follows),OfdXml.Element("Clip",OfdXml.Element("Area",matrices?new XAttribute("CTM",Area):null,text))));
    static OfdPackageBuilder Single(Action<XElement>? mutate=null,bool follows=false,bool matrices=false,bool visibleText=false,byte[]? font=null)
    {var d=new FixedDocumentBuilder(new("01893538a89c4fc598ed9e8fd519f919"),new(0,0,60,45));var f=d.AddEmbeddedFont("Owned",font??SyntheticFont.Create());var t=Text(f);if(matrices)t.SetAttributeValue("CTM",Child);mutate?.Invoke(t);var p=d.AddPage();p.AddPath(Rect(),new(6,4,40,24),false,true,fillColor:new(20,100,170),style:new(Transform:Owner,Clips:Set(t,follows,matrices)));if(visibleText)p.AddText("AB",new(5,32,30,8),f,3,x:1,y:5);return d.BuildPackage();}
    static XElement Svg(OfdReader r,int page=1,SvgPageOptions? options=null)=>XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,page,options??new(PixelsPerMillimeter:2))));
    static AffineMatrix Matrix(XElement use)=>AffineMatrix.Parse(use.RequireAttribute("transform")[7..^1]);
    static Point Map(Point p,AffineMatrix m)=>new(m.A*p.X+m.C*p.Y+m.E,m.B*p.X+m.D*p.Y+m.F);
    static void Near(Point a,Point b)=>Yes(Math.Abs(a.X-b.X)<1e-12&&Math.Abs(a.Y-b.Y)<1e-12);
    static void Geometry()
    {
        foreach(var follows in new[]{false,true})
        {using var r=Open(Single(follows:follows,matrices:true,visibleText:true));var svg=Svg(r);var uses=svg.Descendants(N+"clipPath").Elements(N+"use").ToArray();Yes(uses.Length==2&&!svg.Descendants(N+"mask").Any());var defs=svg.Element(N+"defs")!;var clipIds=new HashSet<string>();
            for(var i=0;i<2;i++)
            {var href=uses[i].Attribute(X+"href")!.Value[1..];clipIds.Add(href);var path=defs.Elements(N+"path").Single(p=>p.RequireAttribute("id")==href);var raw=PathData.Parse(System.Text.RegularExpressions.Regex.Replace(path.RequireAttribute("d"),"([MLZ])"," $1 ").Replace("Z","C",StringComparison.Ordinal));var bearing=i==0?20:-10;Yes(raw.Commands.First().Operands.SequenceEqual(new double[]{bearing,0}));var actual=Matrix(uses[i]);
                foreach(var point in new[]{new Point(bearing,0),new Point(bearing+500,700)}){var p=new Point((2+i*6)+point.X*.005,9-point.Y*.01);p=Map(p,Child);p=Map(p,Area);if(follows)p=Map(p,Owner);p=new(p.X+6,p.Y+4);Near(p,Map(point,actual));}Yes(uses[i].RequireAttribute("clip-rule")=="nonzero"&&uses[i].RequireAttribute("stroke")=="none");}
            var visible=svg.Descendants(N+"g").Single(e=>e.Attribute("data-ofd-source-text")!=null);Yes(visible.RequireAttribute("data-ofd-source-text")=="AB"&&visible.Elements(N+"use").All(e=>clipIds.Contains(e.Attribute(X+"href")!.Value[1..])));Yes(svg.Descendants().Count(e=>e.Attribute("data-ofd-source-text")!=null)==1);
        }
    }
    static void Mappings()
    {
        foreach(var direction in new[]{0,90,180,270})
        {using var r=Open(Single(t=>{t.SetAttributeValue("CharDirection",direction);t.SetAttributeValue("ReadDirection",270);var c=t.Element(O+"TextCode")!;c.Value="😀A";t.AddFirst(OfdXml.Element("CGTransform",new XAttribute("CodePosition",0),new XAttribute("CodeCount",2),new XAttribute("GlyphCount",1),OfdXml.Element("Glyphs",1)));}));var svg=Svg(r);var use=svg.Descendants(N+"clipPath").Elements(N+"use").First();var path=svg.Element(N+"defs")!.Elements(N+"path").Single(p=>p.RequireAttribute("id")==use.Attribute(X+"href")!.Value[1..]);Yes(path.RequireAttribute("d").StartsWith("M 20 0",StringComparison.Ordinal));var m=Matrix(use);var x=.1;var y=0d;var expected=direction switch{0=>new Point(2+x,9-y),90=>new Point(2+y,9+x),180=>new Point(2-x,9+y),_=>new Point(2-y,9-x)};Near(new(expected.X+6,expected.Y+4),Map(new(20,0),m));}
        using var missing=Open(Single(t=>t.Element(O+"TextCode")!.Attribute("DeltaX")!.Remove()));Refuse(()=>Svg(missing));_=Svg(missing,options:new(){PixelsPerMillimeter=2,TextAdvances=TextAdvanceMode.FontMetrics});
    }
    static void EmptyAndUnion()
    {
        var d=new FixedDocumentBuilder(new("abbcce4be3fa48cea9f20b4599179b01"),new(0,0,40,24));var f=d.AddEmbeddedFont("Owned OFL",Font);var empty=Text(f," ",dx:null);d.AddPage().AddPath(Rect(),new(0,0,40,24),false,true,fillColor:new(20,40,90),style:new(Clips:Set(empty)));using var r=Open(d.BuildPackage());var svg=Svg(r);Yes(svg.Descendants(N+"clipPath").Any(c=>!c.Elements().Any())&&!svg.Descendants(N+"clipPath").Elements(N+"use").Any());Yes(PageRasterizer.Render(r,1,80,48).All(v=>v==255));_=PdfExporter.Build(r);
        var mask=OfdXml.Element("Clips",OfdXml.Element("Clip",OfdXml.Element("Area",empty),PathArea(20,24)),OfdXml.Element("Clip",PathArea(40,12)));var mix=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,24));var mf=mix.AddEmbeddedFont("Owned OFL",Font);mask.Descendants(O+"Text").Single().SetAttributeValue("Font",mf);mix.AddPage().AddPath(Rect(),new(0,0,40,24),false,true,fillColor:new(20,40,90),style:new(Clips:new(mask)));using var union=Open(mix.BuildPackage());var pixels=PageRasterizer.Render(union,1,80,48);Yes(pixels[(10*80+10)*3]==20&&pixels[(35*80+10)*3]==255&&pixels[(10*80+60)*3]==255);_=Svg(union);_=PdfExporter.Build(union);
    }
    static void Failures()
    {
        foreach(var kind in new[]{"stroke","nofill","boundary","pen","child","missingfont","mapping","scalar","noCode","collapsed","empty"})
        {using var bad=Open(Single(t=>{switch(kind){case"stroke":t.SetAttributeValue("Stroke",true);break;case"nofill":t.SetAttributeValue("Fill",false);break;case"boundary":t.SetAttributeValue("Boundary","0 0 20 10");break;case"pen":t.SetAttributeValue("LineWidth",.2);break;case"child":t.Add(OfdXml.Element("Clips"));break;case"missingfont":t.SetAttributeValue("Font",99999);break;case"mapping":t.Add(OfdXml.Element("CGTransform",new XAttribute("CodePosition",0),new XAttribute("CodeCount",3),new XAttribute("GlyphCount",1),OfdXml.Element("Glyphs",1)));break;case"scalar":t.Element(O+"TextCode")!.Value="😀";t.Add(OfdXml.Element("CGTransform",new XAttribute("CodePosition",1),new XAttribute("CodeCount",1),new XAttribute("GlyphCount",1),OfdXml.Element("Glyphs",1)));break;case"noCode":t.Element(O+"TextCode")!.Remove();break;case"collapsed":t.SetAttributeValue("CTM","0 0 0 0 0 0");t.SetAttributeValue("Font",99999);break;case"empty":t.Element(O+"TextCode")!.Value=" ";t.SetAttributeValue("Unknown",1);break;}}));Refuse(()=>Svg(bad));using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>SvgPageExporter.Write(bad,1,output));Yes(output.Position==1&&output.ToArray().SequenceEqual(new byte[]{7,8}));}
        using var color=Open(Single(t=>{t.Element(O+"TextCode")!.Value="中";t.Element(O+"TextCode")!.Attribute("DeltaX")!.Remove();},font:File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/MonoColourMetadata/OfdrwMonoMetadata-Regular.otf"))));Refuse(()=>Svg(color));
    }
    static void Budgets()
    {
        using var r=Open(Single());using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>SvgPageExporter.Write(r,1,output,new(MaxOutputBytes:128)));Yes(output.Position==1&&output.ToArray().SequenceEqual(new byte[]{7,8}));
        using var longText=Open(Single(t=>{var c=t.Element(O+"TextCode")!;c.Value=new string('A',16385);c.SetAttributeValue("DeltaX","g 16384 0");}));Refuse(()=>Svg(longText));
        foreach(var count in new[]{32,33}){var many=new FixedDocumentBuilder();var areas=new List<XElement>();for(var i=0;i<count;i++){var f=many.AddEmbeddedFont("Own"+i,SyntheticFont.Create());areas.Add(OfdXml.Element("Area",Text(f,"A",dx:null)));}many.AddPage().AddPath(Rect(),new(0,0,40,24),false,true,fillColor:new(20,40,90),style:new(Clips:new(OfdXml.Element("Clips",OfdXml.Element("Clip",areas)))));using var fonts=Open(many.BuildPackage());if(count==32)_=Svg(fonts);else Refuse(()=>Svg(fonts));}
        using var plain=Open(Single());var p=new OfdPackageBuilder();foreach(var name in plain.Parts){if(name==plain.GetPagePath(1)){var x=plain.ReadXmlPart(name);var clip=x.Descendants(O+"Clip").Single();var a=new XElement(clip.Elements().Single());a.Element(O+"Text")!.SetAttributeValue("CTM","1 0 0 1 999999990 0");clip.Add(a);p.AddXml(name,x);}else p.AddPart(name,plain.ReadPart(name));}using var far=Open(p);Refuse(()=>Svg(far));
    }
    static ClipSet CjkClip(OfdId font,OfdId pen,bool follows,double size=9)
    {var t=Text(font,"中文",size,.8,1,12,OfdXml.Number(size));t.SetAttributeValue("CTM","1 0 0.125 1 0 0");var empty=Text(font," ",1,1,0,0,null);return new(OfdXml.Element("Clips",new XAttribute("TransFlag",follows),OfdXml.Element("Clip",OfdXml.Element("Area",new XAttribute("CTM","1 0 0 1 0.5 0.25"),new XAttribute("DrawParam",pen),t)),OfdXml.Element("Clip",PathArea(28,17),OfdXml.Element("Area",empty))));}
    static FixedDocumentBuilder Document()
    {
        var d=new FixedDocumentBuilder(new("d20417f1bfcc48b5a3479bdc0e962258",Title:"文字裁剪 Text clipping",CreationDate:new(2026,11,4)),new(10,20,100,80));var f=d.AddEmbeddedFont("Owned OFL CJK",Font);var pen=d.AddDrawingParameter(new(LineWidth:.7,FillColor:new([200,20,40],alpha:0)));var image=d.AddRgbaImage(2,1,[220,40,60,255,40,130,210,173]);var leaf=d.AddComposite(30,18,c=>c.AddImage(image,new(0,0,30,18),new(Alpha:201,Clips:CjkClip(f,pen,false))));var parent=d.AddComposite(30,18,c=>c.AddComposite(leaf,new(0,0,30,18)));var template=d.AddTemplate("Text clip",new(10,20,100,80));template.AddPath(Rect(24,14),new(80,25,24,14),false,true,fillColor:new(80,160,50),style:new(Clips:CjkClip(f,pen,true,8)));
        for(var i=0;i<2;i++){var p=d.AddPage().UseTemplate(template.Id);p.AddPath(Rect(30,18),new(15,40,30,18),false,true,fillColor:new(40,110,190),style:new(Transform:new(1,.25,.125,1,0,0),Alpha:173,Clips:CjkClip(f,pen,i==0)));p.AddComposite(parent,new(65,45,30,18),new(Transform:new(1,.125,0,1,0,0)));p.AddText("AB",new(15,65,30,14),f,12,x:2,y:11,style:new(FillColor:new([160,40,100]),Clips:CjkClip(f,pen,true,12)));p.AddText(i==0?"中文测试 Clip":"中文表单 Mask",new(15,85,85,10),f,3,x:1,y:6);}
        return d;
    }
    static void Composition()
    {
        using var r=Open(Document().BuildPackage());for(var page=1;page<=2;page++){var svg=Svg(r,page);Yes(svg.Descendants(N+"clipPath").Elements(N+"use").Count()>=6&&svg.Descendants(N+"mask").Count()==0);_=PageRasterizer.Render(r,page,200,160);}_=PdfExporter.Build(r);using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var m=Open(OfdMerger.Build([new(r),new(e)]));Yes(m.GetPageCount()==5);_=Svg(m,5);_=PdfExporter.Build(m);
        using var raw=Open(Single(font:Font));var p=new OfdPackageBuilder();foreach(var name in raw.Parts){if(name=="Doc_0/PublicRes.xml")p.AddXml("Doc_0/PageFonts.xml",raw.ReadXmlPart(name));else if(name==raw.GetDocumentPath()){var x=raw.ReadXmlPart(name);x.Descendants(O+"PublicRes").Remove();p.AddXml(name,x);}else if(name==raw.GetPagePath(1)){var x=raw.ReadXmlPart(name);x.Root!.AddFirst(OfdXml.Element("PageRes","../../PageFonts.xml"));p.AddXml(name,x);}else p.AddPart(name,raw.ReadPart(name));}using var scoped=Open(p);_=Svg(scoped);using var merged=Open(OfdMerger.Build([new(scoped)]));_=Svg(merged);
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,60,45));var font=d.AddEmbeddedFont("Owned OFL",Font);for(var i=0;i<2;i++)d.AddPage().AddPath(Rect(),new(6,4,40,24),false,true,fillColor:new(20,100,170),style:new(Clips:Set(Text(font))));using var two=Open(d.BuildPackage());var shadow=new OfdPackageBuilder();foreach(var name in two.Parts){if(name==two.GetPagePath(2)){var x=two.ReadXmlPart(name);x.Root!.AddFirst(OfdXml.Element("PageRes","../../MissingFont.xml"));shadow.AddXml(name,x);}else shadow.AddPart(name,two.ReadPart(name));}shadow.AddXml("Doc_0/MissingFont.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("Fonts",OfdXml.Element("Font",new XAttribute("ID",font),new XAttribute("FontName","No font data"))))));using var warm=Open(shadow);_=Svg(warm);Refuse(()=>Svg(warm,2));
    }
    static void Fixture()
    {var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);Document().BuildPackage().Write(Path.Combine(folder,"svg-text-clips.ofd"),overwrite:true);using var r=Open(Document().BuildPackage());File.WriteAllBytes(Path.Combine(folder,"svg-text-clips.pdf"),PdfExporter.Build(r));for(var page=1;page<=2;page++){File.WriteAllBytes(Path.Combine(folder,$"svg-text-clips-{page}.svg"),SvgPageExporter.Build(r,page,new(PixelsPerMillimeter:2)));File.WriteAllBytes(Path.Combine(folder,$"svg-text-clips-{page}.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,page,200,160)));}}
}
