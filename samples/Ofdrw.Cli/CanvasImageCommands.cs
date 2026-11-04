using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Layout;
using Ofdrw.Writer;

internal static class CanvasImageCommands
{
    private sealed record PixelPlan(int X,int Y,int Width,int Height);
    private sealed record BoxPlan(double X,double Y,double Width,double Height);
    private sealed record MatrixPlan(double A,double B,double C,double D,double E,double F);
    private sealed record Plan(PixelPlan? Source=null,BoxPlan? Destination=null,MatrixPlan? Transform=null,double Alpha=1,BoxPlan? Clip=null);
    private static Box Frame(BoxPlan p)=>new(p.X,p.Y,p.Width,p.Height);
    internal static int Run(string[] args)
    {
        if(args.Length!=5)throw new ArgumentException("create-image-canvas new.ofd image.png|jpg|bmp|gif|tif plan.json licensed-cjk.otf");
        using var planFile=File.OpenRead(args[3]);if(planFile.Length>65536)throw new InvalidDataException("Image canvas plan exceeds64KiB.");var json=new byte[(int)planFile.Length];planFile.ReadExactly(json);if(planFile.ReadByte()!=-1)throw new InvalidDataException("Image canvas plan grew.");
        var p=JsonSerializer.Deserialize<Plan>(json,new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,AllowDuplicateProperties=false,MaxDepth=8})??throw new JsonException("Image canvas plan cannot be null.");
        if(!double.IsFinite(p.Alpha)||p.Alpha<0||p.Alpha>1)throw new ArgumentException("Image canvas alpha must be0..1.");
        using var imageFile=File.OpenRead(args[2]);var data=ImageConverter.ReadInput(imageFile);var asset=new FlowImageAsset(data);
        var sourcePixels=p.Source is{}src?new ImagePixelBox(src.X,src.Y,src.Width,src.Height):new(0,0,asset.PixelWidth,asset.PixelHeight);
        using var fontFile=File.OpenRead(args[4]);var font=SfntFont.ReadBoundedBytes(fontFile,new(MaxBytes:16*1024*1024));
        var d=new FixedDocumentBuilder(new("canvas-images145",Title:"中文图片绘制",CreationDate:new(2026,11,3)),new(0,0,100,90));var f=d.AddEmbeddedFont("Owned CJK",font);
        void Caption(FixedPageBuilder page)=>page.AddPositionedText("中文绘制测试",new(5,2,90,10),f,4,new(0,6),[4,4,4,4,4],[0,0,0,0,0]);
        var first=d.AddPage();Caption(first);var c=new VectorCanvas(new(10,15,80,60));
        c.SetFillColor(new(30,70,220)).FillRect(0,0,80,60).Save().SetTransform(p.Transform is{}m?new(m.A,m.B,m.C,m.D,m.E,m.F):AffineMatrix.Identity);
        if(p.Clip is{}clip)c.BeginPath().Rect(clip.X,clip.Y,clip.Width,clip.Height).Clip();
        c.SetGlobalAlpha(p.Alpha).DrawImage(asset,sourcePixels,p.Destination is{}b?Frame(b):new(4,4,24,20));
        c.SetFillColor(new(20,180,70)).FillRect(4,4,6,4).Restore().DrawImage(asset,new(50,35,12,10)).DrawTo(first);
        var template=d.AddTemplate("Shared cropped canvas");var t=new VectorCanvas(new(10,15,80,60));
        t.BeginPath().Rect(8,6,48,30).Clip().SetGlobalAlpha(.75).DrawImage(asset,sourcePixels,new(8,6,48,30)).DrawTo(template);
        var second=d.AddPage().UseTemplate(template.Id);Caption(second);
        d.BuildPackage().Write(args[1]);Console.WriteLine("Created bounded raster source crop canvas with PNG paint snapshots; no OCR, redaction or signature authentication.");return 0;
    }
}
