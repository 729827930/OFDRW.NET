using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class SvgDiagonalTests
{
    internal static readonly(string,Action)[] Cases=[
        ("SVG diagonal endpoint planes support all signs reversals and extension bits",Directions),
        ("SVG diagonal clipping handles empty tangent thin and subnormal axes",Edges),
        ("SVG diagonal exact intersections retain atomic output budgets",Budgets),
        ("Chinese diagonal gradients survive templates nested vectors and all edited merged pages",Fixture)
    ];
    static readonly XNamespace S="http://www.w3.org/2000/svg";
    static PathData Rect=>PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C");
    static AxialShading Axis(Point start,Point end,int extend)=>new(start,end,new([220,40,80]),new([40,60,220]),extend);
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static OfdPackageBuilder Single(AxialShading axis){var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,30,30));d.AddPage().AddPath(Rect,new(3,3,24,24),true,true,style:new(LineWidth:.5,Alpha:187,FillColor:OfdColor.FromAxial(axis,200),StrokeColor:new([20,100,180])));return d.BuildPackage();}
    static XElement Svg(OfdReader r)=>XElement.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(r,1,new(PixelsPerMillimeter:4))));
    static void Eq(bool ok){if(!ok)throw new Exception("Diagonal SVG assertion failed");}
    static XElement Clip(XElement svg){var fill=svg.Descendants(S+"path").Single(p=>p.Attribute("clip-path")!=null);var id=fill.Attribute("clip-path")!.Value[5..^1];return svg.Descendants(S+"clipPath").Single(c=>(string?)c.Attribute("id")==id);}
    static void Directions()
    {
        foreach(var end in new[]{new Point(15,15),new Point(15,2),new Point(2,15),new Point(2,2)})foreach(var reverse in new[]{false,true})foreach(var extend in new[]{0,1,2})
        {
            using var r=Open(Single(Axis(reverse?end:new(5,5),reverse?new(5,5):end,extend)));var svg=Svg(r);Eq(Clip(svg).Elements().Count()==1);
            var stroke=svg.Descendants(S+"path").Single(p=>(string?)p.Attribute("fill")=="none");Eq(stroke.Attribute("clip-path")==null&&(string?)stroke.Attribute("stroke")=="rgb(20,100,180)");
        }
        using var exact=Open(Single(Axis(new(5,5),new(15,15),0)));Eq((string?)Clip(Svg(exact)).Element(S+"path")!.Attribute("d")=="M -1 11 L 11 -1 L 21 -1 L 21 9 L 9 21 L -1 21 Z");
    }
    static void Edges()
    {
        using var empty=Open(Single(Axis(new(50,50),new(60,60),0)));Eq(!Clip(Svg(empty)).Elements().Any());
        foreach(var end in new[]{new Point(5.000001,5.000001),new Point(15,double.Epsilon),new Point(15,Math.BitIncrement(5d))})
        {using var r=Open(Single(Axis(new(5,5),end,0)));_=Svg(r);}
        // A plane through a hull corner must not create nonfinite intersections.
        using var tangent=Open(Single(Axis(new(21,21),new(22,22),0)));_=Svg(tangent);
    }
    static void Budgets()
    {
        using var r=Open(Single(Axis(new(.1,.2),new(13.7,17.3),0)));using var m=new MemoryStream();m.Write([7,8,9]);m.Position=1;
        try{SvgPageExporter.Write(r,1,m,new(MaxOutputBytes:128));throw new Exception("Expected budget failure");}catch(InvalidDataException){}
        Eq(m.Position==1&&m.ToArray().SequenceEqual(new byte[]{7,8,9}));_=Svg(r);
    }
    static void Fixture()
    {
        var a=Path.Combine(ThirdTests.AssetDirectory,"svg-diagonal");Directory.CreateDirectory(a);
        foreach(var extend in new[]{0,1,2})foreach(var reverse in new[]{false,true})
        {var p=Single(Axis(reverse?new(15,15):new(5,5),reverse?new(5,5):new(15,15),extend));p.Write(Path.Combine(a,$"simple-{extend}-{reverse}.ofd"),overwrite:true);}
        var d=new FixedDocumentBuilder(new("owned-svg-diagonal209",Title:"斜向渐变 中文表单"),new(0,0,80,60));
        var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var leaf=d.AddComposite(20,20,c=>c.AddPath(Rect,new(0,0,20,20),true,true,style:new(LineWidth:.4,Alpha:160,FillColor:OfdColor.FromAxial(Axis(new(5,5),new(15,15),0)),StrokeColor:new([0,0,0]))));
        var parent=d.AddComposite(25,25,c=>c.AddComposite(leaf,new(1,1,22,22),new(Transform:new(.8,.1,.15,.8,0,0))));
        var template=d.AddTemplate();template.AddComposite(parent,new(50,3,25,25));
        for(var i=0;i<2;i++){var p=d.AddPage().UseTemplate(template.Id);p.AddText("中文表单 Diagonal",new(3,40,70,15),font,4,x:1,y:8);for(var e=0;e<3;e++)p.AddPath(Rect,new(3+23*e,12,22,25),true,true,style:new(Transform:new(.9,.1,-.1,.9,2,0),LineWidth:.4,FillColor:OfdColor.FromAxial(Axis(i==0?new(5,5):new(15,15),i==0?new(15,15):new(5,5),e),180),Clips:ClipSet.Polygon(Rect,transformWithObject:true)));}
        var source=d.BuildPackage();source.Write(Path.Combine(a,"source.ofd"),overwrite:true);using var r=Open(source);
        var edit=new OfdEditor(r,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build();edit.Write(Path.Combine(a,"edited.ofd"),overwrite:true);using var er=Open(edit);
        var merge=OfdMerger.Build([new(r),new(er)]);merge.Write(Path.Combine(a,"merged.ofd"),overwrite:true);using var mr=Open(merge);
        foreach(var pair in new[]{("source",r),("edited",er),("merged",mr)})
        {File.WriteAllBytes(Path.Combine(a,pair.Item1+".pdf"),PdfExporter.Build(pair.Item2));for(var i=1;i<=pair.Item2.GetPageCount();i++){File.WriteAllBytes(Path.Combine(a,$"{pair.Item1}-{i}.svg"),SvgPageExporter.Build(pair.Item2,i,new(PixelsPerMillimeter:2)));}}
    }
}
