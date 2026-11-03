using Ofdrw.Imaging;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Png=Ofdrw.Imaging.PngImage;

internal static class ImageMaskTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Image gray exact integer weights and white threshold equality retain original RGBA",Threshold),
        ("Image mask integer mean244 clears mean245 keeps and mask alpha is ignored",Mask),
        ("Image mask size mismatch returns independent unchanged copy without resampling",Mismatch),
        ("Image masking rejects malformed dimensions buffers thresholds and lowered pixel budgets",Bounds),
        ("Image white removal and mask compose into real OFD native PDF edit merge without mutating inputs",Document)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Bytes(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("RGBA differs");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static void Threshold()
    {
        Eq(76,ImageMaskOperations.Gray(255,0,0));Eq(149,ImageMaskOperations.Gray(0,255,0));Eq(29,ImageMaskOperations.Gray(0,0,255));Eq(255,ImageMaskOperations.Gray(255,255,255));
        byte[] source=[244,244,244,81,245,245,245,193,10,20,30,0,255,255,255,255];var image=new Png(4,1,source);var keep=source.ToArray();
        Bytes([244,244,244,81,0,0,0,0,10,20,30,0,0,0,0,0],ImageMaskOperations.ClearWhiteBackground(image).Rgba);
        Bytes(new byte[16],ImageMaskOperations.ClearWhiteBackground(image,0).Rgba);
        Bytes([244,244,244,81,245,245,245,193,10,20,30,0,0,0,0,0],ImageMaskOperations.ClearWhiteBackground(image,255).Rgba);Bytes(keep,source);
        // Original renderMask names the low B byte r and high R byte b.
        Bytes([255,0,0,255,0,0,0,0],ImageMaskOperations.ClearWhiteBackground(new(2,1,[255,0,0,255,0,0,255,255]),50).Rgba);
    }
    static void Mask()
    {
        var image=new Png(4,1,[10,20,30,77,40,50,60,99,70,80,90,111,100,110,120,0]);
        var mask=new Png(4,1,[244,244,244,255,245,245,245,0,255,240,239,255,255,240,240,0]);
        var result=ImageMaskOperations.ApplyMask(image,mask);Bytes([0,0,0,0,40,50,60,99,0,0,0,0,100,110,120,0],result.Rgba);
        result.Rgba[4]=255;Eq((byte)40,image.Rgba[4]);Eq((byte)245,mask.Rgba[4]);
    }
    static void Mismatch()
    {
        var image=new Png(2,1,[1,2,3,4,5,6,7,8]);var mask=new Png(1,2,new byte[8]);var result=ImageMaskOperations.ApplyMask(image,mask);
        Eq(2,result.Width);Eq(1,result.Height);Bytes(image.Rgba,result.Rgba);result.Rgba[0]=99;Eq((byte)1,image.Rgba[0]);
        Refuse<InvalidDataException>(()=>ImageMaskOperations.ApplyMask(image,new(1,1,new byte[3])));
    }
    static void Bounds()
    {
        var one=new Png(1,1,[0,0,0,255]);
        Refuse<ArgumentNullException>(()=>ImageMaskOperations.ClearWhiteBackground(null!));Refuse<ArgumentNullException>(()=>ImageMaskOperations.ApplyMask(one,null!));
        Refuse<InvalidDataException>(()=>ImageMaskOperations.ClearWhiteBackground(new(0,1,[])));Refuse<InvalidDataException>(()=>ImageMaskOperations.ClearWhiteBackground(new(-1,-1,new byte[4])));
        Refuse<InvalidDataException>(()=>ImageMaskOperations.ClearWhiteBackground(new(1,1,new byte[5])));Refuse<ArgumentNullException>(()=>ImageMaskOperations.ClearWhiteBackground(new(1,1,null!)));
        Refuse<InvalidDataException>(()=>ImageMaskOperations.ClearWhiteBackground(new(2,1,new byte[8]),maxPixels:1));
        Refuse<ArgumentOutOfRangeException>(()=>ImageMaskOperations.ClearWhiteBackground(one,-1));Refuse<ArgumentOutOfRangeException>(()=>ImageMaskOperations.ClearWhiteBackground(one,256));
        Refuse<ArgumentOutOfRangeException>(()=>ImageMaskOperations.ApplyMask(one,one,0));Refuse<ArgumentOutOfRangeException>(()=>ImageMaskOperations.ApplyMask(one,one,ImageMaskOperations.MaxPixels+1));
        Refuse<InvalidDataException>(()=>ImageMaskOperations.ApplyMask(one,new(2,1,new byte[8]),1));
    }
    static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static void Document()
    {
        var original=new Png(2,1,[255,255,255,255,200,0,0,255]);var filtered=ImageMaskOperations.ClearWhiteBackground(original);
        var d=new FixedDocumentBuilder(new("mask-unit"),new(0,0,80,60));var id=d.AddRgbaImage(filtered.Width,filtered.Height,filtered.Rgba);d.AddPage().AddPath(PathData.Parse("M 0 0 L 80 0 L 80 60 L 0 60 C"),new(0,0,80,60),false,true,fillColor:new(20,160,70)).AddImage(id,new(10,10,40,20));
        using var r=Open(d.BuildPackage());var pixels=PageRasterizer.Render(r,1,320,240);var a=(80*320+80)*3;Bytes([20,160,70],pixels[a..(a+3)]);var b=(80*320+160)*3;Bytes([200,0,0],pixels[b..(b+3)]);Eq(true,PdfExporter.Build(r).Length>500);
        using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,3)).RotatePage(1,90).DuplicatePage(1,2).Build());Eq(2,e.GetPageCount());Eq(240*320*3,PageRasterizer.Render(e,1,240,320).Length);
        using var m=Open(OfdMerger.Build([new(r),new(e)]));Eq(3,m.GetPageCount());Eq(true,PdfExporter.Build(m).Length>500);Eq((byte)255,original.Rgba[0]);
    }
}
