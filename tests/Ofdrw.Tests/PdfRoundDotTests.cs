using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Tool;

internal static class PdfRoundDotTests
{
    internal static readonly(string,Action)[] Cases=[
        ("PDF source dots expand half-open source circles and leave default dashes literal",Geometry),
        ("PDF source dots normalize phases and preserve endpoint neighbors",Phases),
        ("PDF source dots carry distance across vertices reset moveto and close once",Subpaths),
        ("PDF source dots retain CTM clips stroke color and union opacity once",Paint),
        ("PDF source dots survive templates composites page rotation and merge",Scopes),
        ("PDF source dot mode rejects implicit curves filled paths curved glyphs and clip pens",Refusals),
        ("PDF source dot budgets numerical stalls and enum errors are atomic",Budgets)
    ];
    static readonly PdfExportOptions Mode=new(){RoundDots=PdfRoundDotMode.SourceCircles};
    static void Eq(bool ok){if(!ok)throw new Exception("PDF source dot geometry/control mismatch");}
    static GraphicStyle Pen(double phase=0,double gap=8,double width=2,byte alpha=255)=>new(LineWidth:width,Alpha:alpha){Cap="Round",DashPattern=[0,gap],DashOffset=phase};
    static FixedDocumentBuilder New()=>new(new("owned-source-dots163"),new(0,0,100,80));
    static OfdPackageBuilder Source(string path="M 10 20 L 90 20",GraphicStyle? style=null,bool fill=false)
    {var d=New();d.AddPage().AddPath(PathData.Parse(path),new(0,0,100,80),true,fill,strokeColor:new(20,100,180),style:style??Pen());return d.BuildPackage();}
    static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static byte[] Pdf(OfdReader r)=>PdfExporter.BuildWithOptions(r,Mode);
    static string Body(byte[] pdf)
    {
        var s=Encoding.Latin1.GetString(pdf);var at=s.IndexOf("\nstream\n",StringComparison.Ordinal);if(at<0)throw new Exception("Missing PDF stream");var m=Regex.Match(s[..at],@"/Length (\d+) >>$");var n=int.Parse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);using var input=new MemoryStream(pdf,at+8,n);using var z=new ZLibStream(input,CompressionMode.Decompress);using var reader=new StreamReader(z,Encoding.ASCII);return reader.ReadToEnd();
    }
    static int Count(OfdReader r)=>Regex.Matches(Body(Pdf(r)),"c h").Count;
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentOutOfRangeException){return;}throw new Exception("Expected bounded source-dot refusal");}
    static void Geometry()
    {
        using var r=Open(Source());Eq(Count(r)==10);var body=Body(Pdf(r));Eq(body.Contains("11 20 m",StringComparison.Ordinal)&&body.Contains("83 20 m",StringComparison.Ordinal)&&!body.Contains("91 20 m",StringComparison.Ordinal));Eq(body.Split('\n').Count(s=>s=="f")==1);
        Eq(PdfExporter.Build(r).SequenceEqual(PdfExporter.BuildWithOptions(r,new(){RoundDots=PdfRoundDotMode.PdfDashes})));Eq(Body(PdfExporter.Build(r)).Contains("90 20 l\nS",StringComparison.Ordinal));
    }
    static void Phases()
    {
        foreach(var phase in new[]{0d,2,-2,8}){using var r=Open(Source(style:Pen(phase)));var offset=phase==2?6:phase==-2?2:0;Eq(Count(r)==10);Eq(Body(Pdf(r)).Contains(OfdXml.Number(11+offset)+" 20 m",StringComparison.Ordinal));}
        foreach(var end in new[]{Math.BitDecrement(40),40,Math.BitIncrement(40)}){using var r=Open(Source("M 4 8 L "+OfdXml.Number(end)+" 8",Pen(gap:6)));Eq(Count(r)==(end>40?7:6));}
        using var off=Open(Source("M 4 8 L 5 8",Pen(1,gap:6)));Eq(Count(off)==0);
    }
    static void Subpaths()
    {
        using var r=Open(Source("M 4 8 L 10 8 L 10 20 M 24 8 L 24 21",Pen(gap:6)));Eq(Count(r)==6);
        using var closed=Open(Source("M 4 8 L 16 8 L 16 20 L 4 20 C",Pen(gap:6)));Eq(Count(closed)==8);
        using var back=Open(Source("M 4 8 L 16 8 C",Pen(gap:6)));Eq(Count(back)==4);
    }
    static void Paint()
    {
        using var r=Open(Source(style:Pen(gap:3,width:4,alpha:128)with{Transform=new(1,.2,.3,1,0,0)}));var body=Body(Pdf(r));Eq(body.Contains("1 0.2 0.3 1 0 0 cm",StringComparison.Ordinal));Eq(body.Contains(" rg",StringComparison.Ordinal));Eq(body.Split('\n').Count(x=>x=="f")==1);Eq(Count(r)==27);
        var raw=Encoding.Latin1.GetString(Pdf(r));Eq(raw.Contains("/ca "+OfdXml.Number(128d/255)+" /CA",StringComparison.Ordinal));
        using var clip=Open(Source(style:Pen()with{Clips=ClipSet.Polygon(PathData.Parse("M 0 0 L 50 0 L 50 80 L 0 80 C"))}));Eq(Pdf(clip).Length>500);
    }
    static void Scopes()
    {
        var d=New();var t=d.AddTemplate();t.AddPath(PathData.Parse("M 10 20 L 90 20"),new(0,0,100,80),true,false,style:Pen());var c=d.AddComposite(40,20,b=>b.AddPath(PathData.Parse("M 2 8 L 32 8"),new(0,0,40,20),true,false,style:Pen(gap:6)));d.AddPage().UseTemplate(t.Id).AddComposite(c,new(10,25,60,30)).AddBlock(b=>b.AddPath(PathData.Parse("M 4 60 L 88 60"),new(0,0,100,80),true,false,style:Pen()));using var r=Open(d.BuildPackage());Eq(Pdf(r).Length>500);
        using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,2).RotatePage(2,90).Build());Eq(e.GetPageCount()==2);_=Pdf(e);using var m=Open(OfdMerger.Build([new(r),new(e)]));Eq(m.GetPageCount()==3);_=Pdf(m);
    }
    static void Refusals()
    {
        foreach(var p in new[]{Source("M 0 0 Q 2 4 8 0"),Source(fill:true),Source(style:Pen()with{Cap="Square"}),Source(style:Pen()with{DashPattern=[0,3,1,2]}),Source(style:Pen(width:0)),Source("M 4 8 L 4 8")}){using var r=Open(p);Refuse(()=>Pdf(r));}
        var d=New();var f=d.AddEmbeddedFont("Owned",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var pen=d.AddDrawingParameters(lineWidth:1,cap:"Round",dashPattern:[0,2]);d.AddPage().AddPaintedText("A",new(0,0,100,80),f,10,true,false,style:new(DrawParameter:pen));using(var r=Open(d.BuildPackage()))Refuse(()=>Pdf(r));
        var path=OfdXml.Element("Path",new System.Xml.Linq.XAttribute("Stroke",true),new System.Xml.Linq.XAttribute("Fill",false),new System.Xml.Linq.XAttribute("Cap","Round"),new System.Xml.Linq.XAttribute("DashPattern","0 2"),OfdXml.Element("AbbreviatedData","M 0 0 L 30 0"));using var clip=Open(Source(style:Pen()with{Clips=new ClipSet(OfdXml.Element("Clips",OfdXml.Element("Clip",OfdXml.Element("Area",path))))}));Refuse(()=>Pdf(clip));
    }
    static void Budgets()
    {
        using var dense=Open(Source(style:Pen(gap:.0001)));using var stream=new MemoryStream();stream.Write([7,8]);stream.Position=1;Refuse(()=>PdfExporter.WriteWithOptions(dense,stream,Mode));Eq(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8}));
        var folded="M 0 0 "+string.Concat(Enumerable.Repeat("L 0 0.0000000000000001 L 0 0 ",50))+"L 5 0";using var stall=Open(Source(folded,Pen(1,gap:6)));Refuse(()=>Pdf(stall));
        using var r=Open(Source());Refuse(()=>PdfExporter.WriteWithOptions(r,stream,new(){RoundDots=(PdfRoundDotMode)77}));Eq(stream.Position==1&&stream.ToArray().SequenceEqual(new byte[]{7,8}));
    }
}
