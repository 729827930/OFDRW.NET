using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class CanvasTextAlignmentTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Canvas horizontal aliases use full advance including the last scalar",Aliases),
        ("Canvas text alignment Save Restore and old paint snapshots stay independent",State),
        ("Canvas alignment occurs locally before CTM with fixed Boundary and captured clip",Transforms),
        ("Canvas shifted coordinate failures are atomic and valid near-boundary baselines are accepted",Bounds),
        ("Canvas alignment extra work is precharged and failed operations retain counters",Budgets),
        ("Canvas alignment default wire stays exact through text image template edit merge PDF",Pipeline)
    ];
    static readonly Box View=new(10,15,80,60);
    static CanvasFontAsset Font()=>new("Owned synthetic",SyntheticFont.Create(supplementary:0x20000));
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Near(double a,double b){if(Math.Abs(a-b)>1e-12)throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream(Bytes(b));return OfdReader.Open(s);}
    static CanvasTextPaint Paint(CanvasTextAlignment alignment,string text="A中B",double x=20)
    {var c=new VectorCanvas(View);c.SetTextAlign(alignment).FillText(text,Font(),4,x,12);return c.BuildDrawing().Single().Text!;}
    static void Aliases()
    {
        foreach(var align in Enum.GetValues<CanvasTextAlignment>())
        {
            var p=Paint(align);Near(9.2,p.Advance);Near(align is CanvasTextAlignment.End or CanvasTextAlignment.Right?10.8:align==CanvasTextAlignment.Center?15.4:20,p.Origin.X);Near(12,p.Origin.Y);
            Eq("2.4,4",string.Join(',',p.DeltaX));Eq(View,p.Boundary);
        }
        Near(17.6,Paint(CanvasTextAlignment.Right,"A").Origin.X);
        Near(7.2,Paint(CanvasTextAlignment.Right,"AB\U00020000中").Origin.X);
        var f=new CanvasFontAsset("Owned CJK",FourthTests.CjkBytes);var c=new VectorCanvas(View);c.SetTextAlign(CanvasTextAlignment.Right).FillText("A ",f,4,20,12);var p2=c.BuildDrawing().Single().Text!;Eq(1,p2.DeltaX.Count);Eq(true,p2.Advance>p2.DeltaX[0]);Near(20-p2.Advance,p2.Origin.X);
    }
    static void State()
    {
        var f=Font();var c=new VectorCanvas(View);Eq(CanvasTextAlignment.Start,c.TextAlignment);
        c.SetTextAlign(CanvasTextAlignment.Center).BeginPath().MoveTo(1,2).LineTo(3,4).Save()
            .SetTextAlign(CanvasTextAlignment.Right).FillText("A",f,4,20,12).Restore().FillText("A",f,4,20,20).Stroke();
        var p=c.BuildDrawing();Near(17.6,p[0].Text!.Origin.X);Near(18.8,p[1].Text!.Origin.X);Eq("M 1 2 L 3 4",p[2].Path!.Path.ToString());Eq(CanvasTextAlignment.Center,c.TextAlignment);
        c.SetTextAlign(CanvasTextAlignment.Left);Near(17.6,p[0].Text!.Origin.X);Near(18.8,p[1].Text!.Origin.X);
        c.Restore();Eq(CanvasTextAlignment.Left,c.TextAlignment);
    }
    static void Transforms()
    {
        var c=new VectorCanvas(View);c.SetTransform(new(1,.25,.5,1,4,3)).BeginPath().Rect(0,0,40,24).Clip().SetFillColor(new(20,70,130,128)).SetGlobalAlpha(.5).SetTextAlign(CanvasTextAlignment.Center).FillText("AB",Font(),4,10,12);
        var p=c.BuildDrawing().Single().Text!;Near(7.4,p.Origin.X);Near(12,p.Origin.Y);Eq(new AffineMatrix(1,.25,.5,1,4,3),p.Style.Transform!.Value);Eq((byte)127,p.Style.Alpha!.Value);Eq((byte)128,p.Style.FillColor!.Alpha);Eq(false,p.Style.Clips!.TransformWithObject);
        var d=new FixedDocumentBuilder(new("canvas-align-transform151"));c.DrawTo(d.AddPage());using var r=Open(d.BuildPackage());var hit=r.GetPageTextInRegion(1,new(0,0,200,200)).Single();Near(27.4,hit.Characters[0].Baseline.X);Near(31.85,hit.Characters[0].Baseline.Y);Eq("AB",hit.Text);
    }
    static void Bounds()
    {
        var f=Font();var c=new VectorCanvas(View);c.SetTextAlign(CanvasTextAlignment.Right).FillText("A",f,100,999999,12);Near(999939,c.BuildDrawing().Single().Text!.Origin.X);
        var n=new VectorCanvas(View);n.SetTextAlign(CanvasTextAlignment.Right);Refuse<ArgumentOutOfRangeException>(()=>n.FillText("A",f,100,-999999,12));Eq(0,n.TextUsage.PaintedTexts);Eq(0,n.TextUsage.Fonts);Eq(1,n.TextUsage.Scalars);Eq(CanvasTextAlignment.Right,n.TextAlignment);
        n.FillText("A",f,4,-1,12);Near(-3.4,n.BuildDrawing().Single().Text!.Origin.X);
        var w=new VectorCanvas(View);w.SetTransform(new(2,0,0,1,0,0)).SetTextAlign(CanvasTextAlignment.Center);Refuse<ArgumentOutOfRangeException>(()=>w.FillText("A",f,4,-500000,12));Eq(0,w.TextUsage.PaintedTexts);Eq(0,w.TextUsage.Fonts);
        var op=c.Usage.Operations;Refuse<ArgumentOutOfRangeException>(()=>c.SetTextAlign((CanvasTextAlignment)99));Eq(op+1,c.Usage.Operations);Eq(CanvasTextAlignment.Right,c.TextAlignment);
        c.FillText(" \r\n\t",f,4,0,0);Eq(1,c.TextUsage.PaintedTexts);
    }
    static void Budgets()
    {
        var f=Font();var c=new VectorCanvas(View,null,new(),new(MaxWork:10));c.SetTextAlign(CanvasTextAlignment.Center);Refuse<InvalidDataException>(()=>c.FillText("A",f,4,20,12));Eq(9L,c.TextUsage.Work);Eq(1,c.TextUsage.Scalars);Eq(1,c.TextUsage.Attempts);Eq(0,c.TextUsage.Fonts);Eq(0,c.TextUsage.PaintedTexts);
        var empty=new VectorCanvas(View,null,new(),new(MaxAttempts:1));empty.SetTextAlign(CanvasTextAlignment.Right).FillText(" ",f,4,0,0);Refuse<InvalidDataException>(()=>empty.FillText("A",f,4,0,0));Eq(0,empty.TextUsage.Fonts);
        var op=new VectorCanvas(View,new(MaxOperations:1));op.SetTextAlign(CanvasTextAlignment.Center);Refuse<InvalidDataException>(()=>op.SetTextAlign(CanvasTextAlignment.Right));Eq(CanvasTextAlignment.Center,op.TextAlignment);
    }
    static void Pipeline()
    {
        var f=Font();byte[] Build(bool explicitStart)
        {var c=new VectorCanvas(View);if(explicitStart)c.SetTextAlign(CanvasTextAlignment.Start);c.FillText("AB中",f,4,2,12);var d=new FixedDocumentBuilder(new("canvas-default151"));c.DrawTo(d.AddPage());return Bytes(d.BuildPackage());}
        Eq(true,Build(false).SequenceEqual(Build(true)));
        var v=new VectorCanvas(View);v.SetTextAlign(CanvasTextAlignment.Right).FillText("AB中",f,4,40,12);var d=new FixedDocumentBuilder(new("canvas-aligned-pipeline151"),new(0,0,100,90));v.DrawTo(d.AddPage());var id=d.AddComposite(100,90,b=>v.DrawToComposite(b));var t=d.AddTemplate();t.AddComposite(id,new(0,0,100,90));d.AddPage().UseTemplate(t.Id);
        using var r=Open(d.BuildPackage());using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).RotatePage(1,90).DuplicatePage(1,2).Build());using var m=Open(OfdMerger.Build([new(r),new(e)]));Eq(5,m.GetPageCount());_=PdfExporter.Build(m);_=PageRasterizer.Render(m,1,100,90);
    }
}
