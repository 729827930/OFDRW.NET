using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;
using System.Globalization;

internal static class VectorCanvasCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(3 or 4))throw new ArgumentException("create-vector-canvas new.ofd licensed-cjk.otf [degrees]");
        var degrees=args.Length==4?double.Parse(args[3],NumberStyles.Float,CultureInfo.InvariantCulture):90d;
        using var input=File.OpenRead(args[2]);var font=SfntFont.ReadBoundedBytes(input,new(MaxBytes:16*1024*1024));
        var d=new FixedDocumentBuilder(new("vector-canvas131",Title:"中文矢量画布",CreationDate:new(2026,11,3)),new(0,0,150,120));var f=d.AddEmbeddedFont("Owned CJK",font);
        var first=d.AddPage().AddText("中文绘制测试",new(10,2,120,10),f,4,y:6);
        var c=new VectorCanvas(new(10,15,80,60));
        c.SetFillColor(new(30,70,220)).Rect(0,0,80,60).Fill();
        c.BeginPath().MoveTo(4,4).LineTo(20,4).LineTo(4,20).ClosePath().SetFillColor(new(220,30,40)).Fill();
        c.Save().Translate(30,0).SetFillColor(new(20,160,70)).Fill();
        c.BeginPath().Rect(0,30,20,20).SetFillColor(new(220,120,20)).Fill();
        c.Restore().SetFillColor(new(130,50,190)).Fill();
        c.SetFillColor(new(240,200,20)).FillRect(28,30,15,12).Stroke();
        c.BeginPath().MoveTo(52,35).QuadraticTo(65,20,74,42).CubicTo(74,55,52,55,52,35).ClosePath().SetFillColor(new(20,170,190)).Fill();
        c.SetFillColor(new(220,30,40)).FillRect(75,-10,20,20).DrawTo(first);
        var second=d.AddPage().AddText("中文测试",new(10,2,120,10),f,4,y:6);var other=new VectorCanvas(new(20,20,60,40));
        other.SetFillColor(new(0,0,200)).FillRect(0,0,60,40).Save().SetGlobalAlpha(.5).SetFillColor(new(200,0,0)).FillRect(10,10,20,20).Restore();
        other.SetTransform(new(1.5,.25,.5,1,4,3)).SetStrokeColor(new(0,0,0)).SetLineWidth(2).BeginPath().MoveTo(4,12).LineTo(24,12).Stroke();
        other.SetTransform(AffineMatrix.Identity).Translate(45,10).Rotate(degrees).SetFillColor(new(0,180,50)).FillRect(0,0,8,8).DrawTo(second);
        d.BuildPackage().Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
}
