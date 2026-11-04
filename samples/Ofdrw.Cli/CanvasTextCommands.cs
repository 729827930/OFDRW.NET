using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;

internal static class CanvasTextCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=4)throw new ArgumentException("create-text-canvas new.ofd licensed-cjk.otf image.png");
        using var input=File.OpenRead(args[2]);var bytes=SfntFont.ReadBoundedBytes(input,new(MaxBytes:16*1024*1024));var font=new CanvasFontAsset("Owned canvas CJK",bytes);
        using var imageFile=File.OpenRead(args[3]);var image=new FlowImageAsset(ImageConverter.ReadInput(imageFile));
        var c=new VectorCanvas(new(10,15,80,60));
        c.SetFillColor(new(240,244,250)).FillRect(0,0,80,60).DrawImage(image,new(4,32,24,18))
            .SetFillColor(new(20,30,70)).FillText("中文绘制测试",font,4,4,12).FillText("A<&>B",font,4,4,24)
            .Save().SetTransform(new(1,.25,.5,1,20,18)).BeginPath().Rect(0,0,40,18).Clip()
            .SetGlobalAlpha(.5).SetFillColor(new(20,120,60,160)).FillText("中文测试",font,5,2,10).Restore()
            .SetFillColor(new(80,20,110)).FillText("测试",font,4,52,45)
            .SetFillColor(new(20,180,70)).FillRect(5,14,4,3);
        var d=new FixedDocumentBuilder(new("canvas-text148",Title:"中文画布文字",CreationDate:new(2026,11,3)),new(0,0,100,90));
        c.DrawTo(d.AddPage());var vector=d.AddComposite(100,90,target=>c.DrawToComposite(target));
        var template=d.AddTemplate("Shared canvas text");template.AddComposite(vector,new(0,0,100,90));d.AddPage().UseTemplate(template.Id);
        d.BuildPackage().Write(args[1]);Console.WriteLine("Created2 explicit-font text/image/path canvas pages; plain Latin/Han only, no font fallback, shaping or signature authentication.");return 0;
    }
}
