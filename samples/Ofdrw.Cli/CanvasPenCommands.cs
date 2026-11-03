using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;

internal static class CanvasPenCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=3)throw new ArgumentException("create-stroked-canvas new.ofd caller-licensed-cjk.otf");
        using var input=File.OpenRead(args[2]);var bytes=SfntFont.ReadBoundedBytes(input,new(MaxBytes:16*1024*1024));
        var doc=new FixedDocumentBuilder(new("canvas-pen136",Title:"中文虚线与笔样式",CreationDate:new(2026,11,3)),new(0,0,150,120));var font=doc.AddEmbeddedFont("Owned CJK",bytes);
        var first=doc.AddPage().AddText("中文绘制测试",new(10,2,120,10),font,4,y:6);var c=new VectorCanvas(new(10,15,120,90));
        var caps=new[]{CanvasLineCap.Butt,CanvasLineCap.Round,CanvasLineCap.Square};var colors=new[]{new RgbColor(220,30,40),new RgbColor(20,160,70),new RgbColor(30,70,220)};
        for(var i=0;i<3;i++)c.SetLineCap(caps[i]).SetStrokeColor(colors[i]).SetLineWidth(4).BeginPath().MoveTo(10,10+15*i).LineTo(30,10+15*i).Stroke();
        var joins=new[]{CanvasLineJoin.Miter,CanvasLineJoin.Round,CanvasLineJoin.Bevel};
        for(var i=0;i<3;i++)c.SetLineCap(CanvasLineCap.Butt).SetLineJoin(joins[i]).SetMiterLimit(10).SetStrokeColor(colors[i]).BeginPath().MoveTo(55,15+20*i).LineTo(65,5+20*i).LineTo(75,15+20*i).Stroke();
        c.SetLineJoin(CanvasLineJoin.Miter).SetMiterLimit(1).SetStrokeColor(new(130,50,190)).BeginPath().MoveTo(85,15).LineTo(95,5).LineTo(105,15).Stroke();
        c.SetStrokeColor(new(0,0,0)).SetLineWidth(2).SetLineDash([8,4],-3).BeginPath().MoveTo(5,65).LineTo(105,65).Stroke();
        c.SetLineDash([5,3,2],2).BeginPath().MoveTo(5,75).LineTo(105,75).Stroke().DrawTo(first);
        var second=doc.AddPage().AddText("中文测试",new(10,2,120,10),font,4,y:6);var d=new VectorCanvas(new(20,20,110,70));
        d.SetStrokeColor(new(0,0,0)).SetLineWidth(2).SetLineCap(CanvasLineCap.Round).SetLineJoin(CanvasLineJoin.Bevel).SetMiterLimit(2).SetLineDash([6,3],1).Save();
        d.SetLineCap(CanvasLineCap.Square).SetLineJoin(CanvasLineJoin.Miter).SetMiterLimit(8).SetLineDash([2,4],-2).BeginPath().MoveTo(5,10).LineTo(95,10).Stroke();
        d.Restore().BeginPath().MoveTo(5,25).LineTo(95,25).Stroke();
        d.SetLineDash([]).SetLineCap(CanvasLineCap.Butt).BeginPath().MoveTo(5,40).LineTo(95,40).Stroke();
        d.SetLineCap(CanvasLineCap.Round).SetLineDash([4,2],-1).SetTransform(new(1.5,.25,.5,1,4,3)).BeginPath().MoveTo(4,45).LineTo(45,45).Stroke().DrawTo(second);
        doc.BuildPackage().Write(args[1]);Console.WriteLine("Wrote "+Path.GetFullPath(args[1]));return 0;
    }
}
