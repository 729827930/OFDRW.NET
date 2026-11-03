using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;

internal static class CanvasReuseCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=4)throw new ArgumentException("create-reusable-canvas new.ofd image.png licensed-cjk.otf");
        using var input=File.OpenRead(args[2]);var asset=new FlowImageAsset(ImageConverter.ReadInput(input));
        using var font=File.OpenRead(args[3]);var bytes=SfntFont.ReadBoundedBytes(font,new(MaxBytes:16*1024*1024));
        var d=new FixedDocumentBuilder(new("canvas-reuse147",Title:"中文复用画布",CreationDate:new(2026,11,3)),new(0,0,100,90));var f=d.AddEmbeddedFont("Owned CJK",bytes);
        void Caption(FixedPageBuilder page)=>page.AddPositionedText("中文绘制测试",new(5,2,90,10),f,4,new(0,6),[4,4,4,4,4],[0,0,0,0,0]);
        var c=new VectorCanvas(new(3,14,30,24));
        c.SetFillColor(new(30,70,220)).FillRect(0,0,30,24).Save().Translate(2,2)
            .BeginPath().Rect(0,0,18,14).Clip().SetGlobalAlpha(.5).DrawImage(asset,new(1,1,16,12))
            .SetFillColor(new(20,180,70)).FillRect(6,4,3,2).Restore();
        var first=d.AddPage();Caption(first);first.AddBlock(block=>c.DrawToBlock(block));
        var unit=d.AddComposite(40,45,v=>c.DrawToComposite(v));
        var nested=d.AddComposite(45,50,v=>v.AddComposite(unit,new(2,3,40,45)));
        var template=d.AddTemplate("Reusable mixed canvas");template.AddComposite(nested,new(10,12,45,50));
        var second=d.AddPage().UseTemplate(template.Id);Caption(second);
        var third=d.AddPage();Caption(third);third.AddComposite(unit,new(10,12,40,45)).AddComposite(unit,new(55,12,40,45));
        d.BuildPackage().Write(args[1]);Console.WriteLine("Created3 pages with nested canvas groups and reusable vector resources; no group opacity, auto-fit or signature authentication.");return 0;
    }
}
