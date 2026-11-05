using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;
internal static class CanvasDirectionCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=3)throw new ArgumentException("create-directed-canvas new.ofd caller-licensed-font");
        using var input=File.OpenRead(args[2]);var font=new CanvasFontAsset("Owned CJK",SfntFont.ReadBoundedBytes(input,new(MaxBytes:16*1024*1024)));
        var c=new VectorCanvas(new(0,0,160,160));c.SetFillColor(new(20,40,90)).SetTextLetterSpacing(.5).SetTextAlign(CanvasTextAlignment.Center);
        for(var row=0;row<4;row++)for(var col=0;col<4;col++)c.SetTextDirection(row*90,col*90).FillText("中文测试AB",font,3,20+col*40,20+row*40);
        var d=new FixedDocumentBuilder(new("canvas-directions224",Title:"中文四向文字表格",CreationDate:new(2026,11,5)),new(0,0,160,160));
        c.DrawTo(d.AddPage());var id=d.AddComposite(160,160,b=>c.DrawToComposite(b));var t=d.AddTemplate("Directed text");t.AddComposite(id,new(0,0,160,160));d.AddPage().UseTemplate(t.Id);d.BuildPackage().Write(args[1]);
        Console.WriteLine("Created2 directed canvas pages; scalar positions, not vertical shaping or BiDi.");return 0;
    }
}
