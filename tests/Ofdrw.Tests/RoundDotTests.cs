using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;
using Ofdrw.Packaging;

internal static class RoundDotTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Round dotted strokes place phase-normalized centers and exclude the final path endpoint",Centers),
        ("Round dotted strokes preserve arc distance across vertices and reset on moveto",Vertices),
        ("Overlapping round dots union opacity before compositing",Opacity),
        ("Round dotted strokes respect transforms clips templates composites and page editing",Scopes),
        ("Other zero-entry dash modes zero-length sources and hairlines still refuse",Refusals),
        ("Round dotted strokes cap candidates and refuse numerically stalled dense subdivisions",Budgets),
        ("Round dotted endpoint neighbors and boundary phases remain distinct",EndpointNeighbors),
        ("Round dotted shared pen expansion supports stroked text and Path Text clipping",SharedCallers)
    ];
    static void Eq(bool ok){if(!ok)throw new Exception("Round dotted stroke/control mismatch");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    internal static GraphicStyle Pen(double phase=0,byte alpha=255,double gap=6,double width=2)=>new(Alpha:alpha,LineWidth:width){Cap="Round",Join="Miter",DashPattern=[0,gap],DashOffset=phase};
    static FixedDocumentBuilder New()=>new(new("owned-round-dots161"),new(0,0,60,40));
    static OfdPackageBuilder Source(double phase=0,string path="M 4 8 L 40 8",GraphicStyle? style=null)
    {var d=New();d.AddPage().AddPath(PathData.Parse(path),new(0,0,60,40),stroke:true,fill:false,strokeColor:new(0,0,0),style:style??Pen(phase));return d.BuildPackage();}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static byte At(byte[] p,int x,int y)=>p[(y*240+x)*3];
    static void Centers()
    {
        foreach(var phase in new[]{0,1,-1,6})
        {
            using var r=Open(Source(phase));var p=PageRasterizer.Render(r,1,240,160);
            var start=phase==1?9:phase==-1?5:4;var centers=Enumerable.Range(0,7).Select(i=>start+i*6).Where(x=>x<40).ToArray();
            foreach(var x in centers)Eq(At(p,x*4,32)==0);
            for(var x=2;x<=43;x++)if(centers.All(c=>Math.Abs(x-c)>1.5))Eq(At(p,x*4,32)==255);
            Eq(At(p,160,32)==255);Eq(PdfExporter.Build(r).Length>500);
        }
    }
    static void Vertices()
    {
        using var r=Open(Source(path:"M 4 8 L 10 8 L 10 20 M 24 8 L 24 21"));var p=PageRasterizer.Render(r,1,240,160);
        foreach(var c in new[]{(4,8),(10,8),(10,14),(24,8),(24,14),(24,20)})Eq(At(p,c.Item1*4,c.Item2*4)==0);
        Eq(At(p,40,80)==255);Eq(At(p,96,44)==255);
        using var closed=Open(Source(path:"M 4 8 L 16 8 L 16 20 L 4 20 C"));Eq(PageRasterizer.Render(closed,1,240,160).Any(x=>x==0));
    }
    static void Opacity()
    {
        using var r=Open(Source(path:"M 4 8 L 24 8",style:Pen(alpha:128,gap:2,width:8)));var p=PageRasterizer.Render(r,1,240,160);foreach(var x in new[]{5,6,7,10,15,20})Eq(At(p,x*4,32)==127);
    }
    static void Scopes()
    {
        var d=New();var t=d.AddTemplate();t.AddPath(PathData.Parse("M 4 8 L 40 8"),new(0,0,60,40),true,false,style:Pen());
        var u=d.AddComposite(30,15,b=>b.AddPath(PathData.Parse("M 2 6 L 26 6"),new(0,0,30,15),true,false,style:Pen(-1)));
        d.AddPage().UseTemplate(t.Id).AddComposite(u,new(20,20,30,15)).AddBlock(b=>b.AddPath(PathData.Parse("M 4 8 L 40 8"),new(0,0,60,40),true,false,style:Pen()with{Transform=new(1,0,0,1,0,6),Clips=ClipSet.Polygon(PathData.Parse("M 0 0 L 25 0 L 25 30 L 0 30 C"))}));
        using var r=Open(d.BuildPackage());Eq(PageRasterizer.Render(r,1,240,160).Any(x=>x==0));_=PdfExporter.Build(r);using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,2).RotatePage(2,90).Build());Eq(PageRasterizer.Render(e,2,160,240).Any(x=>x==0));using var m=Open(OfdMerger.Build([new(r),new(e)]));Eq(m.GetPageCount()==3);_=PdfExporter.Build(m);
    }
    static void Refusals()
    {
        foreach(var style in new[]{Pen()with{Cap="Butt"},Pen()with{Cap="Square"},Pen()with{DashPattern=[3,0]},Pen()with{DashPattern=[0,3,1,2]},Pen()with{LineWidth=0}})
        {using var r=Open(Source(style:style));Refuse<NotSupportedException>(()=>PageRasterizer.Render(r,1,240,160));}
        using var zero=Open(Source(path:"M 4 8 L 4 8"));Refuse<NotSupportedException>(()=>PageRasterizer.Render(zero,1,240,160));
    }
    static void Budgets()
    {
        using var dense=Open(Source(style:Pen(gap:.0001)));Refuse<InvalidDataException>(()=>PageRasterizer.Render(dense,1,60,40));
        using var stalled=Open(Source(style:Pen(gap:1e-300)));Refuse<InvalidDataException>(()=>PageRasterizer.Render(stalled,1,60,40));
        foreach(var phase in new[]{1e-300,-1e-300}){using var r=Open(Source(phase));Refuse<InvalidDataException>(()=>PageRasterizer.Render(r,1,60,40));}
        var folded="M 0 0 "+string.Concat(Enumerable.Repeat("L 0 0.0000000000000001 L 0 0 ",50))+"L 5 0";using var lost=Open(Source(1,path:folded));Refuse<InvalidDataException>(()=>PageRasterizer.Render(lost,1,60,40));
    }
    static void EndpointNeighbors()
    {
        foreach(var end in new[]{Math.BitDecrement(10),10,Math.BitIncrement(10)})
        {using var r=Open(Source(path:"M 4 8 L "+OfdXml.Number(end)+" 8"));var rgb=PageRasterizer.Render(r,1,240,160);Eq(At(rgb,40,32)==(end>10?0:255));}
        foreach(var phase in new[]{Math.BitDecrement(6),6,Math.BitIncrement(6)})
        {using var r=Open(Source(phase,path:"M 4 8 L 10 8"));var rgb=PageRasterizer.Render(r,1,240,160);Eq(At(rgb,16,32)==(phase<=6?0:255));}
    }
    static void SharedCallers()
    {
        var d=New();var f=d.AddEmbeddedFont("Owned stroke",SyntheticFont.Create());var pen=d.AddDrawingParameters(lineWidth:1,cap:"Round",dashPattern:[0,2]);d.AddPage().AddPaintedText("A",new(0,0,60,40),f,8,true,false,x:10,y:20,style:new(DrawParameter:pen));using(var r=Open(d.BuildPackage())){Eq(PageRasterizer.Render(r,1,240,160).Any(x=>x==0));_=PdfExporter.Build(r);}
        foreach(var text in new[]{false,true})
        {
            d=New();f=d.AddEmbeddedFont("Owned clip",SyntheticFont.Create());var e=OfdXml.Element(text?"Text":"Path",new System.Xml.Linq.XAttribute("Stroke",true),new System.Xml.Linq.XAttribute("Fill",false),new System.Xml.Linq.XAttribute("Cap","Round"),new System.Xml.Linq.XAttribute("LineWidth",1),new System.Xml.Linq.XAttribute("DashPattern","0 2"));
            if(text){e.SetAttributeValue("Font",f);e.SetAttributeValue("Size",8);e.Add(OfdXml.Element("TextCode",new System.Xml.Linq.XAttribute("X",10),new System.Xml.Linq.XAttribute("Y",20),"A"));}else e.Add(OfdXml.Element("AbbreviatedData","M 4 8 L 40 8"));
            var clip=new ClipSet(OfdXml.Element("Clips",OfdXml.Element("Clip",OfdXml.Element("Area",e))));d.AddPage().AddPath(PathData.Parse("M 0 0 L 60 0 L 60 40 L 0 40 C"),new(0,0,60,40),false,true,fillColor:new(0,0,0),style:new(Clips:clip));using var r=Open(d.BuildPackage());var rgb=PageRasterizer.Render(r,1,240,160);if(!rgb.Any(x=>x==0))throw new Exception("Dotted clip text="+text+" min="+rgb.Min());_=PdfExporter.Build(r);
        }
    }
}
