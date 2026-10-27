using System.IO.Compression;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Converter;

internal static class TenthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("orphan widow planning finds feasible three-page splits beyond greedy balancing",Policies),
        ("keep-together moves measured whole paragraphs without repeating indent or spacing",Together),
        ("page fragment policies use variable glyph ink line heights",Variable),
        ("impossible pagination policies fail atomically and short unsplit paragraphs stay legal",Impossible),
        ("native caps and overlapping stroke alpha follow a single coverage union",Caps),
        ("native closed seam joins and positive odd dashes preserve subpath phase",Dashes),
        ("affine stroked paths and curved masks retain global tile sample phase",Seams),
        ("native clip Areas union with opposite winding while groups intersect",ClipGroups),
        ("native clipping composes child Area and conditional object transforms",ClipTransforms),
        ("native filled stroked CJK and shaped text clip resources export real PDF",TextClips),
        ("unsupported hairlines dotted dashes and malformed complex clips fail explicitly",Unsupported),
        ("scalar clip leaves reject unknown structure and absent path color stays transparent",Leaves),
        ("dash geometry clip count and text input budgets stop before output",Bounds),
        ("real managed stroke and clip showcase creates reusable two-page fixtures",Fixtures)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    private static OfdReader Open(FixedDocumentBuilder d){using var m=new MemoryStream();d.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static OfdReader Open(OfdPackageBuilder d){using var m=new MemoryStream();d.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static FlowDocument Flow(double body=20,byte[]? font=null){var d=new FlowDocument(new(40,body+4,2,2,2,2),new("0123456789ab8def8abc0123456789ab"));d.AddFont("Own metrics",font??SyntheticFont.Create());return d;}
    private static PathData Rect(double x,double y,double w,double h)=>new([new("M",x,y),new("L",x+w,y),new("L",x+w,y+h),new("L",x,y+h),new("C")]);
    private static string Counts(FlowResult r,int block=0)=>string.Join(',',r.Lines.Where(l=>l.Block==block).GroupBy(l=>l.Page).Select(g=>g.Count()));
    private static void Policies()
    {
        var d=Flow();var source=string.Join('\n',Enumerable.Repeat("A",9));d.AddParagraph(source,new(1,Size:4,After:0,OrphanLines:3,WidowLines:3));var r=d.Build();Equal("3,3,3",Counts(r));Equal(source,string.Concat(r.Lines.Select(l=>l.Text+(l.HardBreak?"\n":""))));
        var asymmetric=Flow();asymmetric.AddParagraph(string.Join('\n',Enumerable.Repeat("A",9)),new(1,Size:4,After:0,OrphanLines:2,WidowLines:3));Equal("4,2,3",Counts(asymmetric.Build()));
    }
    private static void Together()
    {
        var d=Flow();d.AddParagraph("A\nA\nA",new(1,Size:4,After:0));d.AddParagraph("A\nB",new(1,Size:4,FirstLineIndent:2,Before:1,After:0,KeepTogether:true));var r=d.Build();Equal(2,r.PageCount);var ls=r.Lines.Where(l=>l.Block==1).ToArray();Equal(true,ls.All(l=>l.Page==2));Equal(3d,ls[0].Y);Equal(4d,ls[0].X);Equal(true,ls[1].X>=2&&ls[1].X<2.1);Equal(7.8,Math.Round(ls[1].Y,8));
    }
    private static void Variable()
    {
        var font=SyntheticFont.Create();var glyf=SyntheticFont.TableOffset(font,"glyf");SyntheticFont.Put16(font,glyf+2*36+8,1600);SyntheticFont.Put16(font,glyf+2*36+30,1600);SyntheticFont.Put16(font,SyntheticFont.TableOffset(font,"head")+42,1600);
        var d=Flow(21,font);d.AddParagraph("A\nB\nA\nB\nB",new(1,Size:4,After:0,OrphanLines:2,WidowLines:3));var r=d.Build();Equal("2,3",Counts(r));Equal(true,r.Lines.Select(l=>Math.Round(l.Height,6)).Distinct().Count()==2);Equal(true,r.Lines.All(l=>l.Y+l.Height<=23+1e-9));
    }
    private static void Impossible()
    {
        foreach(var style in new[]{new ParagraphStyle(1,Size:4,KeepTogether:true),new(1,Size:4,OrphanLines:2,WidowLines:3)})
        {
            var d=Flow(15);d.AddParagraph("A\nA\nA\nA",style);using var m=new MemoryStream();m.Write([7]);Throws<NotSupportedException>(()=>d.Write(m));Equal((byte)7,m.ToArray().Single());
        }
        var shortOne=Flow();shortOne.AddParagraph("A",new(1,Size:4,OrphanLines:100,WidowLines:100));Equal(1,shortOne.Build().PageCount);
        var bad=Flow();Throws<ArgumentException>(()=>bad.AddParagraph("A",new(1,OrphanLines:0)));Throws<ArgumentException>(()=>bad.AddParagraph("A",new(1,WidowLines:1001)));
    }
    private static FixedDocumentBuilder Stroke(string path,string cap="Butt",string join="Miter",double width=4,IReadOnlyList<double>? dash=null,double phase=0)
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));var pen=d.AddDrawingParameters(lineWidth:width,strokeColor:new(0,0,0),cap:cap,join:join,dashPattern:dash,dashOffset:phase);d.AddPage().AddPath(PathData.Parse(path),new(0,0,40,30),style:new(DrawParameter:pen,Alpha:128));return d;
    }
    private static byte Pixel(byte[] image,int width,int x,int y)=>image[(y*width+x)*3];
    private static void Caps()
    {
        foreach(var cap in new[]{"Butt","Round","Square"})
        {
            using var r=Open(Stroke("M 10 10 L 20 10 L 10 10",cap,"Round"));var rgb=PageRasterizer.Render(r,1,400,300);Equal((byte)127,Pixel(rgb,400,200,100));Equal((byte)127,Pixel(rgb,400,150,100));
            Equal(cap=="Butt"?(byte)255:(byte)127,Pixel(rgb,400,85,100));Equal(cap=="Square"?(byte)127:(byte)255,Pixel(rgb,400,85,115));
        }
        using var closed=Open(Stroke("M 10 10 L 20 10 L 20 20 L 10 20 C",width:2));var pixels=PageRasterizer.Render(closed,1,400,300);Equal((byte)127,Pixel(pixels,400,95,95));Equal((byte)255,Pixel(pixels,400,150,150));
    }
    private static void Dashes()
    {
        using var a=Open(Stroke("M 4 4 L 28 4 M 4 12 L 28 12",width:1,dash:[3,2,1],phase:-1));using var b=Open(Stroke("M 4 4 L 10 4 L 28 4 M 4 12 L 10 12 L 28 12",width:1,dash:[3,2,1],phase:-1));var aa=PageRasterizer.Render(a,1,400,300);var bb=PageRasterizer.Render(b,1,400,300);Equal(true,aa.SequenceEqual(bb));Equal((byte)255,Pixel(aa,400,45,40));Equal((byte)127,Pixel(aa,400,55,40));
        for(var x=0;x<400;x++)Equal(Pixel(aa,400,x,40),Pixel(aa,400,x,120));
        using var canonical=Open(Stroke("M 4 4 L 28 4 M 4 12 L 28 12",width:1,dash:[3,2,1,3,2,1],phase:11));Equal(true,aa.SequenceEqual(PageRasterizer.Render(canonical,1,400,300)));
    }
    private static FixedDocumentBuilder Seam(Box physical)
    {
        var d=new FixedDocumentBuilder(defaultPageBox:physical);var pen=d.AddDrawingParameters(lineWidth:2,strokeColor:new(20,80,200),cap:"Round",join:"Miter",dashPattern:[4,2,1],dashOffset:-.7);
        var clip=ClipSet.Polygon(PathData.Parse("M 2 12 Q 8 0 25 4 L 30 20 Q 10 30 2 12 C"),transformWithObject:true);
        d.AddPage().AddPath(PathData.Parse("M 4 5 Q 15 0 28 18 L 5 20"),new(498,245,40,30),style:new(Transform:new(1.1,.2,.3,.8,0,0),DrawParameter:pen,Alpha:171,Clips:clip));return d;
    }
    private static void Seams()
    {
        using var a=Open(Seam(new(0,0,1023,513)));using var b=Open(Seam(new(498,245,40,30)));var aa=PageRasterizer.Render(a,1,1023,513);var bb=PageRasterizer.Render(b,1,40,30);
        for(var y=0;y<30;y++)for(var x=0;x<40;x++)for(var c=0;c<3;c++)Equal(bb[(y*40+x)*3+c],aa[((y+245)*1023+x+498)*3+c]);
    }
    private static XElement ClipPath(string data,bool fill=true,bool stroke=false)=>OfdXml.Element("Path",new XAttribute("Fill",fill),new XAttribute("Stroke",stroke),OfdXml.Element("AbbreviatedData",data));
    private static XElement Area(XElement shape,AffineMatrix? matrix=null,OfdId? pen=null)=>OfdXml.Element("Area",matrix is{}m?new XAttribute("CTM",m):null,pen is{}p?new XAttribute("DrawParam",p):null,shape);
    private static ClipSet Clips(params XElement[] groups)=>new(OfdXml.Element("Clips",groups));
    private static FixedDocumentBuilder Mask(ClipSet clip,AffineMatrix? transform=null,Box? boundary=null)
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));d.AddPage().AddPath(Rect(0,0,40,30),boundary??new(0,0,40,30),stroke:false,fill:true,fillColor:new(0,0,0),style:new(Transform:transform,Alpha:128,Clips:clip));return d;
    }
    private static void ClipGroups()
    {
        var forward=ClipPath("M 4 4 L 22 4 L 22 20 L 4 20 C");var reverse=ClipPath("M 4 4 L 4 20 L 22 20 L 22 4 C");
        var clip=Clips(OfdXml.Element("Clip",Area(forward),Area(reverse)),OfdXml.Element("Clip",Area(ClipPath("M 10 0 L 30 0 L 30 30 L 10 30 C"))));using var r=Open(Mask(clip));var rgb=PageRasterizer.Render(r,1,400,300);Equal((byte)127,Pixel(rgb,400,150,100));Equal((byte)255,Pixel(rgb,400,50,100));Equal((byte)255,Pixel(rgb,400,250,100));
    }
    private static void ClipTransforms()
    {
        foreach(var flag in new[]{false,true})
        {
            var path=ClipPath("M 0 0 L 5 0 L 5 5 L 0 5 C");path.SetAttributeValue("CTM",new AffineMatrix(1,0,0,1,1,0));var root=OfdXml.Element("Clips",new XAttribute("TransFlag",flag),OfdXml.Element("Clip",Area(path,new(1,0,0,1,0,2))));
            using var r=Open(Mask(new(root),new(2,0,0,2,0,0),new(10,10,20,20)));var rgb=PageRasterizer.Render(r,1,400,300);Equal(flag?(byte)127:(byte)255,Pixel(rgb,400,200,200));Equal(flag?(byte)255:(byte)127,Pixel(rgb,400,120,130));
        }
    }
    private static XElement ShapedText(OfdId target)
    {
        var d=new FixedDocumentBuilder();var f=d.AddEmbeddedFont("Licensed shaped clip",Font);d.AddPage().AddShapedText("office",new(0,0,50,20),f,8,x:1,y:10,horizontalScale:.8);using var reader=Open(d);var text=reader.GetPage(1).Objects.Single().ToXml();text.Name=OfdXml.Namespace+"Text";text.Attribute("ID")!.Remove();text.Attribute("Boundary")!.Remove();text.SetAttributeValue("Font",target);return text;
    }
    private static FixedDocumentBuilder TextClipDocument()
    {
        var d=new FixedDocumentBuilder(new("0123456789ab8def8abc0123456789ab"),new(0,0,80,60));var f=d.AddEmbeddedFont("Licensed native clip",Font);var parent=d.AddDrawingParameters(lineWidth:.7,cap:"Round",join:"Round");var image=d.AddRgbImage(2,1,[220,30,40,20,160,70]);
        var text=OfdXml.Element("Text",new XAttribute("Font",f),new XAttribute("Size",14),new XAttribute("HScale",.7),new XAttribute("Fill",true),new XAttribute("Stroke",true),OfdXml.Element("TextCode",new XAttribute("X",2),new XAttribute("Y",17),"中文"));
        var group=OfdXml.Element("Clip",Area(text,new(1,0,0,1,1,1),parent),Area(ShapedText(f),new(1,0,0,1,4,30),parent));
        var clip=Clips(group,OfdXml.Element("Clip",Area(ClipPath("M 0 0 L 65 0 L 65 52 L 0 52 C"))));d.AddPage().AddImage(image,new(6,4,65,52),new(Alpha:191,Clips:clip));return d;
    }
    private static void TextClips()
    {
        var d=TextClipDocument();using var r=Open(d);var pixels=PageRasterizer.Render(r,1,640,480);Equal(true,pixels.Any(v=>v<200));Equal(true,pixels.Any(v=>v==255));Equal(true,PdfExporter.Build(r).Length>1000);
        d.Write(Path.Combine(ThirdTests.AssetDirectory,"native-text-clips.ofd"),overwrite:true);
    }
    private static void Unsupported()
    {
        using(var r=Open(Stroke("M 5 5 L 20 5",width:0)))Throws<NotSupportedException>(()=>PageRasterizer.Render(r,1,100,75));
        using(var r=Open(Stroke("M 5 5 L 20 5",dash:[0,3])))Throws<NotSupportedException>(()=>PageRasterizer.Render(r,1,100,75));
        using(var r=Open(Stroke("M 5 5 L 5 5")))Throws<NotSupportedException>(()=>PageRasterizer.Render(r,1,100,75));
        using(var r=Open(Stroke("M 5 5 L 5 5",cap:"Round",dash:[1,2])))Throws<NotSupportedException>(()=>PageRasterizer.Render(r,1,100,75));
        using(var r=Open(Stroke("M 5 5 L 10 5 C L 20 5")))Throws<NotSupportedException>(()=>PageRasterizer.Render(r,1,100,75));
        foreach(var attribute in new[]{"Boundary","FutureStyle"})
        {
            var path=ClipPath("M 0 0 L 10 0 L 10 10 C");path.SetAttributeValue(attribute,"0 0 10 10");using var r=Open(Mask(Clips(OfdXml.Element("Clip",Area(path)))));Throws<NotSupportedException>(()=>PageRasterizer.Render(r,1,100,75));
        }
        var nested=ClipPath("M 0 0 L 10 0 L 10 10 C");nested.Add(OfdXml.Element("Clips"));using var reader=Open(Mask(Clips(OfdXml.Element("Clip",Area(nested)))));Throws<NotSupportedException>(()=>PageRasterizer.Render(reader,1,100,75));
    }
    private static void Leaves()
    {
        foreach(var nested in new[]{false,true})
        {
            var path=ClipPath("M 0 0 L 10 0 L 10 10 C");var data=path.Element(OfdXml.Namespace+"AbbreviatedData")!;
            if(nested)data.Add(OfdXml.Element("Future"));else data.SetAttributeValue("Future",1);
            using var r=Open(Mask(Clips(OfdXml.Element("Clip",Area(path)))));
            Throws<NotSupportedException>(()=>PageRasterizer.Render(r,1,100,75));Throws<NotSupportedException>(()=>PdfExporter.Build(r));
        }
        var duplicate=ClipPath("M 0 0 L 10 0 L 10 10 C");duplicate.Add(OfdXml.Element("AbbreviatedData","M 20 20 L 30 20"));
        using(var r=Open(Mask(Clips(OfdXml.Element("Clip",Area(duplicate)))))){Throws<InvalidDataException>(()=>PageRasterizer.Render(r,1,100,75));Throws<InvalidDataException>(()=>PdfExporter.Build(r));}
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));d.AddPage().AddPath(Rect(0,0,30,20),new(0,0,40,30),stroke:false,fill:true);
        using var transparent=Open(d);Equal(true,PageRasterizer.Render(transparent,1,100,75).All(v=>v==255));
        var textDocument=new FixedDocumentBuilder();var font=textDocument.AddEmbeddedFont("Licensed",Font);var text=ShapedText(font);
        var glyphs=text.Descendants(OfdXml.Namespace+"Glyphs").First();glyphs.SetAttributeValue("Future",1);
        textDocument.AddPage().AddPath(Rect(0,0,30,30),new(0,0,40,30),stroke:false,fill:true,fillColor:new(0,0,0),style:new(Clips:Clips(OfdXml.Element("Clip",Area(text)))));
        using var malformed=Open(textDocument);Throws<NotSupportedException>(()=>PageRasterizer.Render(malformed,1,100,75));Throws<NotSupportedException>(()=>PdfExporter.Build(malformed));
    }
    private static void Bounds()
    {
        var heavy=Stroke("M 5 5 L 35 25",width:1,dash:[1e-9,1e-9]);using(var r=Open(heavy))Throws<InvalidDataException>(()=>PageRasterizer.Render(r,1,100,75));heavy.Write(Path.Combine(ThirdTests.AssetDirectory,"native-dash-budget.ofd"),overwrite:true);
        var groups=Enumerable.Range(0,129).Select(_=>OfdXml.Element("Clip",Area(ClipPath("M 0 0 L 10 0 L 10 10 C")))).ToArray();using var many=Open(Mask(Clips(groups)));Throws<InvalidDataException>(()=>PageRasterizer.Render(many,1,100,75));
        var areas=Enumerable.Range(0,129).Select(_=>Area(ClipPath("M 0 0 L 10 0 L 10 10 C"))).ToArray();using var tooMany=Open(Mask(Clips(OfdXml.Element("Clip",areas))));Throws<InvalidDataException>(()=>PageRasterizer.Render(tooMany,1,100,75));
        var d=new FixedDocumentBuilder();var f=d.AddEmbeddedFont("Licensed",Font);var text=OfdXml.Element("Text",new XAttribute("Font",f),new XAttribute("Size",4),OfdXml.Element("TextCode",new string('A',32769)));d.AddPage().AddPath(Rect(0,0,30,30),new(0,0,30,30),stroke:false,fill:true,fillColor:new(0,0,0),style:new(Clips:Clips(OfdXml.Element("Clip",Area(text)))));using var longText=Open(d);Throws<InvalidDataException>(()=>PageRasterizer.Render(longText,1,100,75));
    }
    private static void Fixtures()
    {
        var d=new FixedDocumentBuilder(new("0123456789ab8def8abc0123456789ab"),new(0,0,80,60));var page=d.AddPage();
        var row=0;foreach(var cap in new[]{"Butt","Round","Square"})foreach(var join in new[]{"Miter","Round","Bevel"})
        {
            var col=row%3;var line=row/3;var pen=d.AddDrawingParameters(lineWidth:1.4,strokeColor:new(0,0,0),cap:cap,join:join,miterLimit:2.5);
            page.AddPath(PathData.Parse("M 1 7 L 7 2 L 13 7 L 19 2"),new(5+col*24,3+line*13,22,10),style:new(DrawParameter:pen,Alpha:171));row++;
        }
        var dashed=d.AddDrawingParameters(lineWidth:1,strokeColor:new(20,80,210),cap:"Round",join:"Miter",dashPattern:[3,1.5,2],dashOffset:-.7,miterLimit:1.2);
        page.AddPath(PathData.Parse("M 0 6 A 10 6 25 1 1 20 6 Q 30 18 42 0"),new(10,43,60,15),style:new(Transform:new(1,.1,.2,.8,0,0),DrawParameter:dashed));
        d.Write(Path.Combine(ThirdTests.AssetDirectory,"native-strokes.ofd"),overwrite:true);
        var clipPath=ClipPath("M 3 9 B 3 0 22 0 22 9 Q 10 23 3 9 C");var pen2=d.AddDrawingParameters(lineWidth:1.2,cap:"Round",join:"Round");clipPath.SetAttributeValue("Stroke",true);clipPath.SetAttributeValue("Fill",false);
        d.AddPage().AddPath(Rect(0,0,35,25),new(12,15,35,25),stroke:false,fill:true,fillColor:new(10,120,210),style:new(Clips:Clips(OfdXml.Element("Clip",Area(clipPath,pen:pen2))),Alpha:171));
        d.Write(Path.Combine(ThirdTests.AssetDirectory,"native-stroke-clips.ofd"),overwrite:true);
    }
    private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action run)where T:Exception{try{run();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
