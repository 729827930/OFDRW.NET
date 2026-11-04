using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class VectorCanvasTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Canvas Save restores independent path colour transform alpha and pen while paints remain snapshots",State),
        ("Canvas transform composition and nonzero viewport preserve local source coordinates and source-space stroke",Transforms),
        ("Canvas path grammar handles multibranch curves rect reuse and explicit empty or unsupported cases",Grammar),
        ("Canvas failed attempts and saved or painted snapshots obey independent operation and storage work bounds",Budgets),
        ("Canvas draws one ordered block with exact opaque native pixels and real PDF text",Output),
        ("Canvas paint hierarchy composes with object ordering rotated pages and merge",Composition)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static void State()
    {
        var c=new VectorCanvas(new(10,15,50,40));c.MoveTo(1,2).LineTo(10,2).LineTo(1,10).ClosePath().SetFillColor(new(200,0,0)).Save();
        c.Translate(20,0).SetFillColor(new(0,200,0)).SetGlobalAlpha(.5).Fill();
        c.BeginPath().Rect(10,10,5,5).SetLineWidth(4).Stroke().Restore().Fill().Stroke();
        var p=c.Build();Eq(4,p.Count);Eq("M 1 2 L 10 2 L 1 10 C",p[0].Path.ToString());Eq(p[0].Path.ToString(),p[2].Path.ToString());Eq(new RgbColor(0,200,0),p[0].FillColor);Eq(new RgbColor(200,0,0),p[2].FillColor);Eq((byte)127,p[0].Style.Alpha!.Value);Eq((byte)255,p[2].Style.Alpha!.Value);Eq(.353,p[3].Style.LineWidth!.Value);Eq(AffineMatrix.Identity,p[2].Style.Transform!.Value);
        c.BeginPath().MoveTo(99,99);Eq("M 1 2 L 10 2 L 1 10 C",p[0].Path.ToString());
    }
    static void Transforms()
    {
        var c=new VectorCanvas(new(10,15,80,60));c.Translate(20,10).Scale(2,.5).Rect(1,3,4,6).Fill();var p=c.Build().Single();Eq(new AffineMatrix(2,0,0,.5,20,10),p.Style.Transform!.Value);Eq(new Point(22,11.5),p.Style.Transform.Value.Transform(new(1,3)));Eq(new Box(10,15,80,60),p.Boundary);Eq("M 1 3 L 5 3 L 5 9 L 1 9 C",p.Path.ToString());
        c.SetTransform(new(1.5,.25,.5,1,4,3)).SetLineWidth(2).BeginPath().MoveTo(4,12).LineTo(24,12).Stroke();var stroke=c.Build()[1];Eq(2d,stroke.Style.LineWidth!.Value);Eq(new Point(16,16),stroke.Style.Transform!.Value.Transform(new(4,12)));
        Refuse<NotSupportedException>(()=>c.SetTransform(default));Refuse<NotSupportedException>(()=>c.Scale(0,1));Refuse<ArgumentOutOfRangeException>(()=>c.Rotate(361));Eq(2,c.Build().Count);
        var doc=new FixedDocumentBuilder(new("canvas-parent-pen"),new(0,0,50,40));var parent=doc.AddDrawingParameters(lineWidth:5,cap:"Round",dashPattern:[8,4]);var page=doc.AddPage().SetDrawingParameters(parent);
        new VectorCanvas(new(10,10,30,20)).SetLineWidth(2).MoveTo(2,10).LineTo(28,10).Stroke().DrawTo(page);
        var later=doc.AddDrawingParameters(lineWidth:7,cap:"Square",join:"Bevel",dashPattern:[1,8]);page.SetDrawingParameters(later);
        using var r=Open(doc.BuildPackage());var pixels=PageRasterizer.Render(r,1,200,160);
        for(var x=50;x<150;x++){var at=(80*200+x)*3;Eq((byte)0,pixels[at]);Eq((byte)0,pixels[at+1]);Eq((byte)0,pixels[at+2]);}
    }
    static void Grammar()
    {
        var c=new VectorCanvas(new(0,0,40,40));c.Restore().ClosePath().Fill().Stroke().LineTo(1,1);Eq(0,c.Build().Count);
        c.BeginPath();Refuse<NotSupportedException>(()=>c.LineTo(1,1));Refuse<NotSupportedException>(()=>c.QuadraticTo(1,1,2,2));
        c.MoveTo(1,1).QuadraticTo(2,0,3,1).CubicTo(4,0,4,4,3,3).ClosePath();Refuse<NotSupportedException>(()=>c.LineTo(1,1));
        c.Save().FillRect(10,10,3,4).StrokeRect(15,10,3,4).Restore().Fill(true).Stroke();var p=c.Build();Eq(4,p.Count);Eq(true,p[2].EvenOdd);Eq(p[2].Path.ToString(),p[3].Path.ToString());
        c.MoveTo(5,5).LineTo(6,6).Stroke();Eq(6,c.Build().Last().Path.Commands.Count);
        Refuse<ArgumentOutOfRangeException>(()=>c.Rect(0,0,-1,2));Refuse<ArgumentOutOfRangeException>(()=>c.SetLineWidth(0));Refuse<ArgumentOutOfRangeException>(()=>c.SetGlobalAlpha(double.NaN));
    }
    static void Budgets()
    {
        var op=new VectorCanvas(new(0,0,10,10),new(MaxOperations:2));for(var n=0;n<2;n++)Refuse<ArgumentOutOfRangeException>(()=>op.MoveTo(double.NaN,0));Refuse<InvalidDataException>(()=>op.Build());
        var stack=new VectorCanvas(new(0,0,10,10),new(MaxSavedStates:1));stack.MoveTo(1,1).Save();Refuse<InvalidDataException>(()=>stack.Save());Eq(1,stack.Usage.SavedStates);
        var path=new VectorCanvas(new(0,0,10,10),new(MaxPathCommands:2));path.MoveTo(1,1).LineTo(2,2);Refuse<InvalidDataException>(()=>path.LineTo(3,3));Eq(2,path.Usage.CurrentCommands);
        var paint=new VectorCanvas(new(0,0,10,10),new(MaxPaints:1));paint.Rect(0,0,5,5).Fill();Refuse<InvalidDataException>(()=>paint.Stroke());Eq(1,paint.Build().Count);
        var stored=new VectorCanvas(new(0,0,10,10),new(MaxStoredPaintCommands:5));stored.Rect(0,0,5,5).Fill();Refuse<InvalidDataException>(()=>stored.Fill());Eq(1,stored.Build().Count);
        var work=new VectorCanvas(new(0,0,10,10),new(MaxWork:20));work.Rect(0,0,5,5);Refuse<InvalidDataException>(()=>work.Fill());Eq(0,work.Usage.PaintedPaths);
        Refuse<ArgumentOutOfRangeException>(()=>new VectorCanvas(default));Refuse<ArgumentOutOfRangeException>(()=>new VectorCanvas(new(0,0,10,10),new(MaxSavedStates:33)));
        var doc=new FixedDocumentBuilder(new("canvas-append-budget"),new(0,0,20,20));var page=doc.AddPage();var append=new VectorCanvas(new(0,0,10,10),new(MaxWork:15000));append.Rect(0,0,5,5).Fill().DrawTo(page);
        using(var once=Open(doc.BuildPackage()))Eq(1,once.GetPage(1).Structure.Blocks);
        Refuse<InvalidDataException>(()=>append.DrawTo(page));using(var unchanged=Open(doc.BuildPackage()))Eq(1,unchanged.GetPage(1).Structure.Blocks);
    }
    static OfdReader Source()
    {
        var d=new FixedDocumentBuilder(new("canvas-unit",Title:"中文画布"),new(0,0,80,60));var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var page=d.AddPage().AddText("A中",new(2,1,50,8),f,3,y:5);d.AddPage().AddText("B",new(2,1,50,8),f,3,y:5);
        new VectorCanvas(new(10,15,40,30)).SetFillColor(new(30,70,220)).FillRect(-5,-5,50,40).Save().Translate(5,5).SetFillColor(new(220,30,40)).FillRect(0,0,10,10).Restore().DrawTo(page);return Open(d.BuildPackage());
    }
    static void Output()
    {
        using var r=Source();var p=r.GetPage(1);Eq(1,p.Structure.Blocks);Eq(3,p.Structure.Objects);var pixels=PageRasterizer.Render(r,1,320,240);
        void At(int x,int y,byte red,byte green,byte blue){var n=(y*320+x)*3;Eq(red,pixels[n]);Eq(green,pixels[n+1]);Eq(blue,pixels[n+2]);}
        At(44,64,30,70,220);At(64,84,220,30,40);At(204,64,255,255,255);Eq(true,PdfExporter.Build(r).Length>1000);
        var c=new VectorCanvas(new(0,0,10,10));c.FillRect(0,0,5,5);Refuse<ArgumentNullException>(()=>c.DrawTo(null!));Eq(1,c.Build().Count);
    }
    static void Composition()
    {
        using var s=Source();var order=new OfdObjectOrderEditor(s);var group=order.GetContainers(1).Single(g=>g.Kind=="PageBlock");using var reordered=Open(order.Reorder(1,group.Id,group.Children.Reverse().ToArray()).Build());Eq(true,PdfExporter.Build(reordered).Length>1000);
        using var rotated=Open(new OfdEditor(s,modificationDate:new(2026,11,3)).RotatePage(1,90).DuplicatePage(1,3).Build());Eq(3,rotated.GetPageCount());Eq(240*320*3,PageRasterizer.Render(rotated,1,240,320).Length);
        using var merged=Open(OfdMerger.Build([new(s),new(rotated,Pages:[1])]));Eq(3,merged.GetPageCount());Eq(true,PdfExporter.Build(merged).Length>1000);
    }
}
