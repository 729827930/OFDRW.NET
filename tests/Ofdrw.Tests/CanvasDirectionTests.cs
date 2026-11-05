using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Tool;
internal static class CanvasDirectionTests
{
    internal static readonly(string,Action)[] Cases=[("Canvas all sixteen directions and alignments expose bounded scalar positions",Matrix),
        ("Canvas direction spacing state snapshots and invalid setters are atomic",State),
        ("Canvas direction bounds and work failures consume attempts without painting",Limits),
        ("Canvas supplementary scalar and spacing have no fake trailing character",Scalars),
        ("Canvas directed text survives template composite edit merge and PDF",Pipeline)];
    static CanvasFontAsset Font()=>new("Owned",SyntheticFont.Create(supplementary:0x20000));
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Near(double a,double b){if(Math.Abs(a-b)>1e-10)throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static void Matrix()
    {
        var rows=new List<object>();var f=Font();
        foreach(var r in new[]{0,90,180,270})foreach(var c in new[]{0,90,180,270})foreach(var a in Enum.GetValues<CanvasTextAlignment>())
        {
            var v=new VectorCanvas(new(0,0,100,100));v.SetTextDirection(r,c).SetTextLetterSpacing(.5).SetTextAlign(a).FillText("A中B",f,4,50,50);var p=v.BuildDrawing().Single().Text!;
            Eq(r,p.ReadDirection);Eq(c,p.CharDirection);Eq(2,p.DeltaX.Count);Eq(2,p.DeltaY.Count);
            if(r is 0 or 180)Eq(true,p.DeltaY.All(x=>x==0));else Eq(true,p.DeltaX.All(x=>x==0));
            Near(r%180==c%180?10.2:13,p.Advance);
            rows.Add(new{read=r,character=c,align=a.ToString(),size=4,spacing=.5,widths=new[]{2.4,4,2.8},p.Origin,p.Advance,p.DeltaX,p.DeltaY});
        }
        var root=Path.Combine(Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR")??"artifacts","canvas-directions");Directory.CreateDirectory(root);File.WriteAllText(Path.Combine(root,"matrix.json"),JsonSerializer.Serialize(rows));
    }
    static void State()
    {
        var v=new VectorCanvas(new(0,0,100,100));var f=Font();v.SetTextDirection(90,270).SetTextLetterSpacing(.5).Save().SetTextDirection(180,90).SetTextLetterSpacing(1).FillText("AB",f,4,50,50).Restore().FillText("AB",f,4,50,50);
        var p=v.BuildDrawing();Eq(180,p[0].Text!.ReadDirection);Eq(90,p[1].Text!.ReadDirection);Near(.5,v.TextLetterSpacing);
        Refuse<ArgumentOutOfRangeException>(()=>v.SetTextDirection(0,45));Eq(90,v.TextReadDirection);Eq(270,v.TextCharDirection);
        Refuse<ArgumentOutOfRangeException>(()=>v.SetTextLetterSpacing(double.NaN));Near(.5,v.TextLetterSpacing);
        v.SetTextLetterSpacing(-3);Near(0,v.TextLetterSpacing);Eq(270,p[1].Text!.CharDirection);
    }
    static void Limits()
    {
        var f=Font();var v=new VectorCanvas(new(0,0,100,100),null,new(),new(MaxWork:10));v.SetTextDirection(90).FillText(" ",f,4,0,0);
        Refuse<InvalidDataException>(()=>v.FillText("A",f,4,20,20));Eq(0,v.TextUsage.PaintedTexts);Eq(0,v.TextUsage.Fonts);Eq(2,v.TextUsage.Attempts);
        var b=new VectorCanvas(new(0,0,100,100));b.SetTextDirection(90).SetTransform(new(1,0,0,2,0,0));Refuse<ArgumentOutOfRangeException>(()=>b.FillText("A",f,4,0,500000));Eq(0,b.TextUsage.PaintedTexts);
        b.SetTransform(AffineMatrix.Identity).SetTextLetterSpacing(1000000);Refuse<ArgumentOutOfRangeException>(()=>b.FillText("AB",f,4,0,0));Eq(0,b.TextUsage.PaintedTexts);
    }
    static void Scalars()
    {
        var v=new VectorCanvas(new(0,0,100,100));v.SetTextDirection(90).SetTextLetterSpacing(.5).FillText("A\U00020000中",Font(),4,20,20);var p=v.BuildDrawing().Single().Text!;
        Eq(3,v.TextUsage.Scalars);Eq(2,p.DeltaY.Count);Near(13,p.Advance);Near(4.5,p.DeltaY[0]);Eq("A\U00020000中",p.Value);
        var one=new VectorCanvas(new(0,0,100,100));one.SetTextDirection(180).SetTextLetterSpacing(10).FillText("A",Font(),4,20,20);Near(2.4,one.BuildDrawing().Single().Text!.Advance);
    }
    static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    static void Pipeline()
    {
        var v=new VectorCanvas(new(0,0,80,80));var f=new CanvasFontAsset("Owned CJK",FourthTests.CjkBytes);
        v.SetTextDirection(90).SetTextLetterSpacing(.5).FillText("中文测试",f,4,20,20);var d=new FixedDocumentBuilder(new("direction224"),new(0,0,80,80));v.DrawTo(d.AddPage());var id=d.AddComposite(80,80,b=>v.DrawToComposite(b));var t=d.AddTemplate();t.AddComposite(id,new(0,0,80,80));d.AddPage().UseTemplate(t.Id);
        using var r=Open(d.BuildPackage());using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,5)).RotatePage(1,90).DuplicatePage(1,2).Build());using var m=Open(OfdMerger.Build([new(r),new(e)]));Eq(5,m.GetPageCount());_=PdfExporter.Build(m);_=PageRasterizer.Render(m,1,80,80);
    }
}
