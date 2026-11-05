using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class CanvasClipTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Canvas clip captures affine polygon independently of later paint CTM and immutable snapshots",Capture),
        ("Canvas clip replaces rather than intersects and Save Restore restores clip path and null state",State),
        ("Canvas empty short collinear and overflowing clip attempts refuse without replacing prior region",Refusals),
        ("Canvas clipping counts failed calls stored clip commands saved states and repeated writer work",Budgets),
        ("Canvas polygon holes and template clips survive native PDF rotation duplication and merge",Output)
    ];
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; got {actual}");}
    static void Refuse<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder package){using var s=new MemoryStream();package.Write(s);s.Position=0;return OfdReader.Open(s);}
    static PolygonClip Region(CanvasPathPaint p)=>p.Style.Clips!.Compile(p.Boundary,p.Style.Transform);
    static void Capture()
    {
        var c=new VectorCanvas(new(10,15,80,60));c.SetTransform(new(1,.25,.5,1,2,1)).Rect(0,0,20,20).Clip();
        c.SetTransform(new(2,0,0,2,40,0)).FillRect(-50,-50,100,100);var p=c.Build().Single();
        Eq(false,p.Style.Clips!.TransformWithObject);Eq(true,Region(p).Contains(new(27,28.5)));Eq(false,Region(p).Contains(new(60,30)));
        c.BeginPath().Rect(60,40,5,5).Clip().Fill();Eq(true,Region(p).Contains(new(27,28.5)));
        p.Style.Clips.ToXml().RemoveAll();Eq(true,Region(p).Contains(new(27,28.5)));
    }
    static void State()
    {
        var c=new VectorCanvas(new(0,0,80,60));c.Clip().Save().Rect(0,0,10,10).Clip().Fill().Save();
        c.BeginPath().Rect(30,0,10,10).Clip().Fill().Restore().Fill().Restore().FillRect(50,0,10,10);
        var p=c.Build();Eq(4,p.Count);Eq(true,Region(p[1]).Contains(new(35,5)));Eq(false,Region(p[1]).Contains(new(5,5)));
        Eq(true,Region(p[2]).Contains(new(5,5)));Eq("M 0 0 L 10 0 L 10 10 L 0 10 C",p[2].Path.ToString());Eq(null,p[3].Style.Clips);
    }
    static void Refusals()
    {
        var c=new VectorCanvas(new(0,0,80,60));c.Rect(0,0,10,10).Clip();
        c.BeginPath();Refuse<NotSupportedException>(()=>c.Clip());
        c.MoveTo(1,1).LineTo(2,2);Refuse<NotSupportedException>(()=>c.Clip());
        c.BeginPath().MoveTo(1,1).LineTo(1,1).LineTo(2,2);Refuse<NotSupportedException>(()=>c.Clip());
        c.BeginPath().MoveTo(1,1).LineTo(2,2).LineTo(3,3);Refuse<NotSupportedException>(()=>c.Clip());
        // The former curved-path Unsupported assertion is superseded by the same-input
        // positive geometry/pixel checks in CanvasCurveClipTests; invalid paths still refuse.
        c.BeginPath().Rect(0,0,10,10).MoveTo(2,2).LineTo(3,3);Refuse<NotSupportedException>(()=>c.Clip());
        c.SetTransform(new(10000,0,0,1,0,0)).BeginPath().Rect(200,0,10,10);Refuse<ArgumentOutOfRangeException>(()=>c.Clip());
        c.SetTransform(AffineMatrix.Identity).FillRect(0,0,80,60);var p=c.Build().Single();Eq(true,Region(p).Contains(new(5,5)));Eq(false,Region(p).Contains(new(20,20)));
        // Open contours use filled-path implicit closure, as in OFD/PDF.
        new VectorCanvas(new(0,0,20,20)).MoveTo(1,1).LineTo(10,1).LineTo(1,10).Clip().FillRect(0,0,20,20);
    }
    static void Budgets()
    {
        var ops=new VectorCanvas(new(0,0,10,10),new(MaxOperations:2));ops.BeginPath();Refuse<NotSupportedException>(()=>ops.Clip());Refuse<InvalidDataException>(()=>ops.Build());
        var stored=new VectorCanvas(new(0,0,10,10),new(MaxStoredPaintCommands:9));stored.Rect(0,0,5,5).Clip();Refuse<InvalidDataException>(()=>stored.Fill());Eq(0,stored.Usage.PaintedPaths);
        var exact=new VectorCanvas(new(0,0,10,10),new(MaxStoredPaintCommands:10));exact.Rect(0,0,5,5).Clip().Fill();Eq(10,exact.Usage.StoredPaintCommands);
        var work=new VectorCanvas(new(0,0,10,10),new(MaxWork:100));work.Rect(0,0,5,5);Refuse<InvalidDataException>(()=>work.Clip());Eq(0,work.Usage.PaintedPaths);
        var d=new FixedDocumentBuilder(new("clip-budget"),new(0,0,20,20));var page=d.AddPage();var append=new VectorCanvas(new(0,0,10,10),new(MaxWork:25000));append.Rect(0,0,5,5).Clip().Fill().DrawTo(page);
        Refuse<InvalidDataException>(()=>append.DrawTo(page));using var r=Open(d.BuildPackage());Eq(1,r.GetPage(1).Structure.Blocks);
    }
    static void Output()
    {
        var d=new FixedDocumentBuilder(new("clip-template"),new(0,0,80,60));var t=d.AddTemplate("clipped");
        var c=new VectorCanvas(new(10,15,60,40));c.Rect(0,0,60,40).MoveTo(20,10).LineTo(20,30).LineTo(40,30).LineTo(40,10).ClosePath().Clip();
        c.SetFillColor(new(200,0,0)).FillRect(-5,-5,80,60).DrawTo(t);d.AddPage().UseTemplate(t.Id);d.AddPage().UseTemplate(t.Id);
        using var s=Open(d.BuildPackage());var pixels=PageRasterizer.Render(s,1,320,240);
        void At(int x,int y,byte red,byte green,byte blue){var n=(y*320+x)*3;Eq(red,pixels[n]);Eq(green,pixels[n+1]);Eq(blue,pixels[n+2]);}
        At(60,80,200,0,0);At(160,140,255,255,255);At(20,80,255,255,255);Eq(true,PdfExporter.Build(s).Length>500);
        using var e=Open(new OfdEditor(s,modificationDate:new(2026,11,3)).RotatePage(1,90).DuplicatePage(1,3).Build());Eq(3,e.GetPageCount());var rotated=PageRasterizer.Render(e,1,240,320);Eq(240*320*3,rotated.Length);
        foreach(var(x,y)in new[]{(60,80),(160,140),(20,80)})for(var channel=0;channel<3;channel++)Eq(pixels[(y*320+x)*3+channel],rotated[(x*240+239-y)*3+channel]);
        using var m=Open(OfdMerger.Build([new(s),new(e,Pages:[1])]));Eq(3,m.GetPageCount());Eq(true,PdfExporter.Build(m).Length>500);Eq(pixels.Length,PageRasterizer.Render(m,1,320,240).Length);
    }
}
