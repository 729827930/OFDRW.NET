using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;

internal static class CanvasClipCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=3)throw new ArgumentException("create-clipped-canvas new.ofd licensed-cjk.otf");
        using var input=File.OpenRead(args[2]);var font=SfntFont.ReadBoundedBytes(input,new(MaxBytes:16*1024*1024));
        var d=new FixedDocumentBuilder(new("canvas-clip132",Title:"中文多边形裁剪",CreationDate:new(2026,11,3)),new(0,0,150,120));var f=d.AddEmbeddedFont("Owned CJK",font);
        var first=d.AddPage().AddText("中文绘制测试",new(10,2,120,10),f,4,y:6);
        var c=new VectorCanvas(new(10,15,80,60));c.SetFillColor(new(30,70,220)).FillRect(0,0,80,60).Save();
        c.Translate(5,4).BeginPath().MoveTo(0,0).LineTo(45,0).LineTo(0,40).ClosePath().Clip();
        c.SetTransform(AffineMatrix.Identity).SetFillColor(new(220,30,40)).FillRect(0,0,80,60).Save();
        c.BeginPath().Rect(55,5,15,20).Clip().SetFillColor(new(20,160,70)).FillRect(0,0,80,60);
        c.Restore().SetFillColor(new(130,50,190)).FillRect(5,25,15,10).Save();
        c.BeginPath().Rect(10,8,25,20).Clip().SetTransform(new(1,.25,.5,1,2,1)).SetFillColor(new(240,200,20)).FillRect(-100,-100,300,300);
        c.Restore().SetLineWidth(2).BeginPath().MoveTo(0,40).LineTo(80,40).Stroke();
        c.Restore().SetFillColor(new(0,0,0)).FillRect(70,50,5,5).DrawTo(first);
        var template=d.AddTemplate("NonZero polygon hole");var holes=new VectorCanvas(new(20,20,60,40));
        holes.Rect(0,0,60,40).MoveTo(20,10).LineTo(20,30).LineTo(40,30).LineTo(40,10).ClosePath().Clip();
        holes.SetFillColor(new(20,170,190)).FillRect(-10,-10,100,100).DrawTo(template);
        d.AddPage().UseTemplate(template.Id).AddText("中文测试",new(10,2,120,10),f,4,y:6);
        d.AddPage().UseTemplate(template.Id).AddText("中文",new(10,2,120,10),f,4,y:6);
        d.BuildPackage().Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
}
