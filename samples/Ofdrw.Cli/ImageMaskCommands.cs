using System.Globalization;
using Ofdrw.Imaging;
using Ofdrw.Writer;
using Ofdrw.Core;
using Ofdrw.Font;

internal static class ImageMaskCommands
{
    private static byte[] Read(string path)
    {
        using var f=File.OpenRead(path);if(f.Length>32*1024*1024)throw new InvalidDataException("Image input exceeds32MiB.");
        var b=new byte[(int)f.Length];f.ReadExactly(b);if(f.ReadByte()!=-1)throw new InvalidDataException("Image input grew during read.");return b;
    }
    private static string NewPath(string path)
    {var p=Path.GetFullPath(path);if(File.Exists(p)||Directory.Exists(p))throw new IOException("Image destination already exists.");return p;}
    private static void Write(string path,byte[] bytes)
    {
        var temporary=Path.Combine(Path.GetDirectoryName(path)!,".ofdrw-image-"+Guid.NewGuid().ToString("N")+".tmp");var created=false;
        try
        {
            using(var f=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){created=true;f.Write(bytes);f.Flush(true);}
            File.Move(temporary,path,false);
        }
        finally{if(created&&File.Exists(temporary))File.Delete(temporary);}
    }
    internal static int Run(string[] args)
    {
        if(args[0]=="create-image-mask-sample")return Sample(args);
        if(args[0]=="image-mask")
        {
            if(args.Length!=4)throw new ArgumentException("image-mask input.png mask.png new.png");
            var target=NewPath(args[3]);var image=PngImage.Decode(Read(args[1]));var mask=PngImage.Decode(Read(args[2]));var r=ImageMaskOperations.ApplyMask(image,mask);Write(target,PngEncoder.EncodeRgba(r.Width,r.Height,r.Rgba));
        }
        else
        {
            if(args.Length is<3 or>4)throw new ArgumentException("image-clear-white input.png new.png [0..255 threshold=245]");
            var target=NewPath(args[2]);var threshold=args.Length==4?int.Parse(args[3],NumberStyles.None,CultureInfo.InvariantCulture):245;
            if(threshold is<0 or>255)throw new ArgumentOutOfRangeException(nameof(threshold));
            var r=ImageMaskOperations.ClearWhiteBackground(PngImage.Decode(Read(args[1])),threshold);Write(target,PngEncoder.EncodeRgba(r.Width,r.Height,r.Rgba));
        }
        Console.WriteLine("Wrote image pixels; metadata is not preserved.");return 0;
    }
    private static int Sample(string[] args)
    {
        if(args.Length!=5)throw new ArgumentException("create-image-mask-sample licensed-cjk.otf new.ofd before.png after.png");
        NewPath(args[2]);using var font=File.OpenRead(args[1]);var bytes=SfntFont.ReadBoundedBytes(font,new(MaxBytes:16*1024*1024));
        var d=new FixedDocumentBuilder(new("image-mask133",Title:"图片去白背景",CreationDate:new(2026,11,3)),new(0,0,150,120));var f=d.AddEmbeddedFont("Owned CJK",bytes);
        var before=d.AddEncodedImage(Read(args[3]),"PNG");var after=d.AddEncodedImage(Read(args[4]),"PNG");
        var page=d.AddPage();Background(page);page.AddText("中文绘制测试",new(10,2,120,10),f,4,y:6).AddImage(before,new(10,20,60,20)).AddImage(after,new(80,20,60,20));
        var template=d.AddTemplate("processed image");Background(template);template.AddImage(after,new(20,20,60,20));
        d.AddPage().UseTemplate(template.Id).AddText("中文测试",new(10,2,120,10),f,4,y:6);
        d.AddPage().UseTemplate(template.Id).AddText("中文",new(10,2,120,10),f,4,y:6);
        d.BuildPackage().Write(args[2]);return 0;
    }
    private static void Background(FixedPageBuilder page)=>page.AddPath(PathData.Parse("M 0 0 L 150 0 L 150 120 L 0 120 C"),new(0,0,150,120),false,true,fillColor:new(30,70,220));
}
