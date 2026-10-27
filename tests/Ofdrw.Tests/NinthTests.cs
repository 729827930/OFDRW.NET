using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class NinthTests
{
    public static readonly (string Name,Action Run)[] Cases=
    [
        ("eightfold coverage retains fractional narrow filled geometry",Coverage),
        ("raster tiles preserve global phase across text images alpha and clips",Seams),
        ("odd and extreme aspect outputs retain bounded tile behavior",Aspect),
        ("drawing work is charged across all tiles without partial output",Budget),
        ("native filled endpoint arcs cover ellipses holes and degenerate radii",Arcs),
        ("retained small-text layouts and fractional phases create reusable fixtures",Fixtures)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    private static OfdReader Open(FixedDocumentBuilder d){using var m=new MemoryStream();d.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static PathData Rect(double x,double y,double w,double h)=>new([new("M",x,y),new("L",x+w,y),new("L",x+w,y+h),new("L",x,y+h),new("C")]);
    private static void Coverage()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new Box(0,0,1,1));d.AddPage().AddPath(Rect(.1,0,.4,1),new(0,0,1,1),stroke:false,fill:true,fillColor:new(0,0,0));using var r=Open(d);
        // Exact area is40% black: eight samples are within1/16 of the analytic coverage.
        // The former four-sample result128 had25 levels of error; no biased threshold/rounding is used.
        var pixels=PageRasterizer.Render(r,1,1,1);Equal(true,pixels.All(v=>Math.Abs(v-153)<=16));Equal((byte)159,pixels[0]);
    }
    private static FixedDocumentBuilder SeamDocument(Box physical)
    {
        var d=new FixedDocumentBuilder(defaultPageBox:physical);var f=d.AddEmbeddedFont("Licensed seam test",Font);var image=d.AddRgbImage(2,1,[255,0,0,0,255,0]);var p=d.AddPage();
        p.AddPath(Rect(0,0,28,20),new(500.125,248.375,28,20),stroke:false,fill:true,fillColor:new(0,40,220),style:new(Alpha:128));
        p.AddImage(image,new(505.25,252.125,19.5,10.25),new(Alpha:171));
        p.AddText("中文AV",new(498,242,40,35),f,8,x:1.375,y:17.625,style:new(Clips:ClipSet.Polygon(Rect(10.1875,8.0625,18.5,18.125)),Alpha:201));
        return d;
    }
    private static void Seams()
    {
        using var whole=Open(SeamDocument(new(0,0,1023,513)));using var crop=Open(SeamDocument(new(498,245,40,30)));
        var a=PageRasterizer.Render(whole,1,1023,513);var b=PageRasterizer.Render(crop,1,40,30);
        for(var y=0;y<30;y++)for(var x=0;x<40;x++)for(var c=0;c<3;c++)Equal(b[(y*40+x)*3+c],a[((y+245)*1023+x+498)*3+c]);
    }
    private static void Aspect()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,1,1));d.AddPage();using var r=Open(d);
        foreach(var(w,h)in new[]{(1,1024*1024),(1024*1024,1),(513,511)}){var pixels=PageRasterizer.Render(r,1,w,h);Equal(w*h*3,pixels.Length);Equal(true,pixels.All(v=>v==255));}
    }
    private static void Budget()
    {
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,513,513));var p=d.AddPage();for(var i=0;i<4;i++)p.AddPath(Rect(0,0,513,513),new(0,0,513,513),stroke:false,fill:true,fillColor:new(0,0,0));using var r=Open(d);
        Throws<InvalidDataException>(()=>PageRasterizer.Render(r,1,513,513));
        d.Write(Path.Combine(ThirdTests.AssetDirectory,"raster-work-limit.ofd"),overwrite:true);
        var empty=new FixedDocumentBuilder();empty.AddPage();using var ok=Open(empty);Equal(true,PageRasterizer.Render(ok,1,1,1).All(v=>v==255));
        var tiny=new FixedDocumentBuilder(defaultPageBox:new(0,0,1e-300,1));tiny.AddPage().AddPath(Rect(0,0,1,1),new(0,0,1,1),stroke:false,fill:true);using var invalid=Open(tiny);Throws<InvalidDataException>(()=>PageRasterizer.Render(invalid,1,4,4));
    }
    private static FixedDocumentBuilder ArcDocument()
    {
        var d=new FixedDocumentBuilder(new("0123456789ab8def8abc0123456789ab"),new(0,0,80,60));var p=d.AddPage();
        p.AddPath(PathData.Parse("M 8 20 A 12 8 0 0 1 32 20 A 12 8 0 0 1 8 20 C"),new(0,0,80,60),stroke:false,fill:true,fillColor:new(0,0,0));
        p.AddPath(PathData.Parse("M 40 32 A 12 16 0 1 0 64 32 A 12 16 0 1 0 40 32 C M 47 32 A 5 7 0 0 1 57 32 A 5 7 0 0 1 47 32 C"),new(0,0,80,60),stroke:false,fill:true,fillColor:new(0,0,0),evenOdd:true);
        var angle=35*Math.PI/180;var dx=12*Math.Cos(angle);var dy=12*Math.Sin(angle);
        p.AddPath(new PathData([new("M",20-dx,46-dy),new("A",12,6,35,0,1,20+dx,46+dy),new("A",12,6,35,0,1,20-dx,46-dy),new("C")]),new(0,0,80,60),stroke:false,fill:true,fillColor:new(0,0,0));
        return d;
    }
    private static void Arcs()
    {
        var d=ArcDocument();using var r=Open(d);var rgb=PageRasterizer.Render(r,1,800,600);byte At(int x,int y)=>rgb[(y*800+x)*3];
        Equal((byte)0,At(200,200));Equal((byte)255,At(80,120));Equal((byte)255,At(520,320));Equal((byte)0,At(420,320));
        d.Write(Path.Combine(ThirdTests.AssetDirectory,"raster-arcs.ofd"),overwrite:true);
        var zero=new FixedDocumentBuilder(defaultPageBox:new(0,0,4,4));zero.AddPage().AddPath(PathData.Parse("M 0 0 A 0 1 0 0 0 4 0 L 4 4 L 0 4 C"),new(0,0,4,4),stroke:false,fill:true,fillColor:new(0,0,0));using var z=Open(zero);Equal(true,PageRasterizer.Render(z,1,4,4).All(v=>v==0));
    }
    private static void Fixtures()
    {
        var text=string.Concat(Enumerable.Repeat("中文自动排版。字体决定换行，文字不能丢失。",7))+"\nMeasured words wrap automatically without coordinates.\n\nAB\n";
        foreach(var(name,width)in new[]{("narrow",45d),("wide",75d)})
        {
            var flow=new FlowDocument(new(width,60,4,5,4,5),new("0123456789ab8def8abc0123456789ab"));var f=flow.AddFont("Audited own review fixture",Font);flow.AddParagraph(text,new(f,Size:5,FirstLineIndent:6,After:0));var result=flow.Build();Equal(name=="narrow"?5:3,result.PageCount);Equal(text,string.Concat(result.Lines.Select(l=>l.Text+(l.HardBreak?"\n":""))));result.Package.Write(Path.Combine(ThirdTests.AssetDirectory,"raster-"+name+".ofd"),overwrite:true);
        }
        var phases=new FixedDocumentBuilder(new("0123456789ab8def8abc0123456789ab"),new(0,0,100,60));var font=phases.AddEmbeddedFont("Licensed fractional phases",Font);var page=phases.AddPage();
        for(var i=0;i<4;i++)page.AddText("中文自动排版。AV office",new(0,0,100,60),font,4,x:4+i*.025,y:10.013+i*10.025);
        phases.Write(Path.Combine(ThirdTests.AssetDirectory,"raster-phases.ofd"),overwrite:true);
    }
    private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action run)where T:Exception{try{run();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
