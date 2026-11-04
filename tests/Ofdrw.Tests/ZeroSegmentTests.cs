using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class ZeroSegmentTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Open solid Round zero lines produce point markers and keep per-subpath semantics",Markers),
        ("Repeated and overlapping zero-line marks union before source opacity",Opacity),
        ("Zero-line circles retain object affine frame Boundary clipping and stroked clip use",Geometry),
        ("Bare closed curved dashed and non-Round degenerate strokes still refuse",Refusals),
        ("Unrepresentable zero-line radii and aggregate geometry budgets fail explicitly",Budgets),
        ("Chinese point-marker templates vectors edits merges and actual outputs are generated",Fixture)
    ];
    static readonly GraphicStyle Pen=new(LineWidth:4){Cap="Round"};
    static void Eq(bool yes){if(!yes)throw new Exception("Zero-segment stroke mismatch");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is NotSupportedException or InvalidDataException){return;}throw new Exception("Expected explicit zero-segment refusal");}
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static OfdPackageBuilder Single(string path="M 10 10 L 10 10",GraphicStyle? pen=null,Box? boundary=null)
    {var d=new FixedDocumentBuilder(new("point-marker167"),new(0,0,40,30));d.AddPage().AddPath(PathData.Parse(path),boundary??new(0,0,40,30),true,false,strokeColor:new(0,0,0),style:pen??Pen);return d.BuildPackage();}
    static byte At(byte[] rgb,int x,int y)=>rgb[(y*160+x)*3];
    static byte[] Native(OfdReader r)=>PageRasterizer.Render(r,1,160,120);
    static void Markers()
    {
        using var r=Open(Single("M 10 10 L 10 10 L 10 10 M 20 10 L 20 10 M 5 20 L 25 20"));var p=Native(r);Eq(At(p,40,40)==0&&At(p,80,40)==0&&At(p,60,80)==0&&At(p,60,40)==255&&At(p,40,60)==255);_=PdfExporter.Build(r);_=SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:4));
    }
    static void Opacity()
    {using var r=Open(Single("M 10 10 L 10 10 L 10 10 M 11 10 L 11 10",Pen with{Alpha=128}));var p=Native(r);Eq(At(p,40,40)==127&&At(p,44,40)==127&&At(p,50,40)==127);}
    static void Geometry()
    {
        using var r=Open(Single(pen:Pen with{Transform=new(2,.25,.5,1,0,0)}));var p=Native(r);Eq(At(p,100,50)==0&&At(p,120,50)==255);
        using var clipped=Open(Single("M 0 10 L 0 10",boundary:new(5,0,30,30)));var cp=Native(clipped);Eq(At(cp,19,40)==255&&At(cp,20,40)==0);
        var path=OfdXml.Element("Path",new XAttribute("Stroke",true),new XAttribute("Fill",false),new XAttribute("Cap","Round"),new XAttribute("LineWidth",4),OfdXml.Element("AbbreviatedData","M 10 10 L 10 10"));var clip=new ClipSet(OfdXml.Element("Clips",OfdXml.Element("Clip",OfdXml.Element("Area",path))));var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));d.AddPage().AddPath(Rect(40,30),new(0,0,40,30),false,true,fillColor:new(0,0,0),style:new(Clips:clip));using var masked=Open(d.BuildPackage());var mask=Native(masked);Eq(At(mask,40,40)==0&&At(mask,60,40)==255);_=PdfExporter.Build(masked);
    }
    static void Refusals()
    {
        foreach(var path in new[]{"M 10 10","M 10 10 L 10 10 C","M 10 10 Q 10 10 10 10","M 10 10 B 10 10 10 10 10 10","M 10 10 B 10.001 10 10.001 10 10 10","M 10 10 A 1 1 0 0 0 10 10 L 10 10","M 10 10 L 10 10 A 1 1 0 0 0 10 10"}){using var r=Open(Single(path));Refuse(()=>Native(r));}
        foreach(var pen in new[]{Pen with{Cap="Butt"},Pen with{Cap="Square"},Pen with{DashPattern=[2,2]},Pen with{DashPattern=[0,2]},Pen with{LineWidth=0}}){using var r=Open(Single(pen:pen));Refuse(()=>Native(r));}
        using var mixed=Open(Single("M 10 10 L 10 10 M 20 20"));Refuse(()=>Native(mixed));
        var arcPath=OfdXml.Element("Path",new XAttribute("Stroke",true),new XAttribute("Fill",false),new XAttribute("Cap","Round"),new XAttribute("LineWidth",4),OfdXml.Element("AbbreviatedData","M 10 10 A 1 1 0 0 0 10 10 L 10 10"));var arcClip=new ClipSet(OfdXml.Element("Clips",OfdXml.Element("Clip",OfdXml.Element("Area",arcPath))));var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,30));d.AddPage().AddPath(Rect(40,30),new(0,0,40,30),false,true,style:new(Clips:arcClip));using var clippedArc=Open(d.BuildPackage());Refuse(()=>Native(clippedArc));

    }
    static void Budgets()
    {
        foreach(var width in new[]{double.Epsilon,1e-100}){using var r=Open(Single(pen:Pen with{LineWidth=width}));Refuse(()=>Native(r));}
        var dense=string.Join(' ',Enumerable.Repeat("M 10 10 L 10 10",20000));using var many=Open(Single(dense));Refuse(()=>Native(many));
    }
    static void Fixture()
    {
        var d=new FixedDocumentBuilder(new("owned-point-markers167",Title:"Point markers 中文",CreationDate:new(2026,11,4)),new(0,0,100,80));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var t=d.AddTemplate();t.AddPath(PathData.Parse("M 10 10 L 10 10 M 20 10 L 20 10"),new(0,0,100,80),true,false,strokeColor:new(20,100,180),style:Pen);
        var leaf=d.AddComposite(30,20,c=>c.AddPath(PathData.Parse("M 8 8 L 8 8 M 9 8 L 9 8"),new(0,0,30,20),true,false,strokeColor:new(0,0,0),style:Pen with{Alpha=128}));
        var page=d.AddPage().UseTemplate(t.Id);page.AddPath(PathData.Parse("M 15 35 L 15 35 M 30 35 L 30 35 M 45 35 L 45 35"),new(0,0,100,80),true,false,strokeColor:new(140,30,60),style:Pen with{Transform=new(1,.15,.1,1,0,0)});page.AddComposite(leaf,new(60,30,30,20));page.AddText("中文表单 Points",new(5,62,90,15),font,4,x:1,y:8);
        d.AddPage().UseTemplate(t.Id).AddPath(PathData.Parse("M 10 30 L 10 30 L 10 30 M 15 30 L 15 30 M 25 30 L 70 30"),new(0,0,100,80),true,false,strokeColor:new(20,120,60),style:Pen).AddText("中文测试 Markers",new(5,62,90,15),font,4,x:1,y:8);
        var a=ThirdTests.AssetDirectory;Directory.CreateDirectory(a);var source=d.BuildPackage();source.Write(Path.Combine(a,"point-markers.ofd"),overwrite:true);using var r=Open(source);for(var i=1;i<=2;i++){File.WriteAllBytes(Path.Combine(a,$"point-markers-{i}.png"),PngEncoder.EncodeRgb(400,320,PageRasterizer.Render(r,i,400,320)));File.WriteAllBytes(Path.Combine(a,$"point-markers-{i}.svg"),SvgPageExporter.Build(r,i,new(PixelsPerMillimeter:4)));}File.WriteAllBytes(Path.Combine(a,"point-markers.pdf"),PdfExporter.Build(r));
        using var edit=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,3).RotatePage(3,90).Build());using var merge=Open(OfdMerger.Build([new(r),new(edit)]));Eq(merge.GetPageCount()==5);_=PageRasterizer.Render(merge,5,320,400);_=PdfExporter.Build(merge);
    }
}
