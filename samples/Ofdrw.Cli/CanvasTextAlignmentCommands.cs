using System.Text;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;

internal static class CanvasTextAlignmentCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is<3 or>4||args.Length==4&&args[3]!="--position-control")throw new ArgumentException("create-aligned-canvas new.ofd caller-licensed-font [--position-control]");
        using var input=File.OpenRead(args[2]);var bytes=SfntFont.ReadBoundedBytes(input,new(MaxBytes:16*1024*1024));var font=new CanvasFontAsset("Owned form CJK",bytes);var metrics=SfntFont.Load(bytes);var control=args.Length==4;
        var c=new VectorCanvas(new(10,15,80,60));c.SetFillColor(new(240,244,250)).FillRect(0,0,80,60).SetFillColor(new(20,30,70));
        void Text(string text,CanvasTextAlignment align,double x,double y)
        {
            if(control)
            {
                var width=0d;foreach(var cp in text.EnumerateRunes())width+=metrics.GetGlyphMetrics(metrics.GetGlyphId(cp.Value)).AdvanceWidth/(double)metrics.UnitsPerEm*4;
                x-=align is CanvasTextAlignment.End or CanvasTextAlignment.Right?width:align==CanvasTextAlignment.Center?width/2:0;
                c.SetTextAlign(CanvasTextAlignment.Start);
            }
            else c.SetTextAlign(align);
            c.FillText(text,font,4,x,y);
        }
        Text("Start 中文",CanvasTextAlignment.Start,4,8);Text("Left 中文",CanvasTextAlignment.Left,4,15);
        Text("Center 中文测试",CanvasTextAlignment.Center,40,22);Text("End 表单 123",CanvasTextAlignment.End,75,29);Text("Right 表单 123",CanvasTextAlignment.Right,75,36);
        c.SetTextAlign(CanvasTextAlignment.Center).Save();Text("Save 中文",CanvasTextAlignment.Right,75,43);c.Restore();
        if(control)Text("Restore 中文",CanvasTextAlignment.Center,40,50);else c.FillText("Restore 中文",font,4,40,50);
        c.Save().SetTransform(new(1,.25,.5,1,5,45)).BeginPath().Rect(0,0,35,12).Clip();Text("CTM 中文",CanvasTextAlignment.Center,20,8);c.Restore();
        var d=new FixedDocumentBuilder(new("canvas-align151",Title:"中文表单水平对齐",CreationDate:new(2026,11,4)),new(0,0,100,90));
        c.DrawTo(d.AddPage());var vector=d.AddComposite(100,90,b=>c.DrawToComposite(b));var template=d.AddTemplate("Aligned form canvas");template.AddComposite(vector,new(0,0,100,90));d.AddPage().UseTemplate(template.Id);
        d.BuildPackage().Write(args[1]);Console.WriteLine("Created2 explicitly-fonted horizontal-alignment pages; advance alignment, no BiDi or ink-bound alignment.");return 0;
    }
}
