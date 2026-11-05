using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Converter;
using Ofdrw.Imaging;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using PngImage = Ofdrw.Imaging.PngImage;

internal static class HundredFourteenthTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Image pages normalize BMP row order and reserved BGRX into exact opaque PNG",Bmp),
        ("Image pages preserve static GIF transparency palette RGB and interlace pixels",Gif),
        ("Image pages normalize selected endian compressed and planar TIFF pixels",Tiff),
        ("Image normalization caches source bytes and charges distinct encodings separately",Duplicates),
        ("Image normalization exact work pixel input and generated-byte bounds refuse short limits",Bounds),
        ("Image conversion refuses unsupported animation orientation profiles and damaged compression",Refusals),
        ("Original PNG JPEG payload trace JSON and positional record contracts remain stable",Legacy),
        ("Normalized pages retain resource pixels through PDF rendering editing and merge",Workflow)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Image bytes differ");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is ArgumentException or IOException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected explicit image refusal");}
    static byte[] Fixture(string dir,string name)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures",dir,name));
    static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    static byte[] Stored(ImageConversionResult r,int page=1){using var reader=Open(r.Package);return reader.GetPageResources(page).ReadImageData(r.Pages[page-1].ResourceId);}
    static ImageConversionResult Check(byte[] input,string format,byte[] rgba,int width,int height)
    {
        var original=input.ToArray();var r=ImageConverter.Build([new(input)]);var p=r.Pages.Single();var png=Stored(r);var decoded=PngImage.Decode(png);
        Eq("PNG",p.Format);Eq(format,p.InputFormat);Eq(Convert.ToHexString(SHA256.HashData(input)),p.InputEncodedSHA256);Eq(Convert.ToHexString(SHA256.HashData(png)),p.EncodedSHA256);
        Eq(width,decoded.Width);Eq(height,decoded.Height);Same(rgba,decoded.Rgba);Same(original,input);Eq((long)png.Length,r.TranscodedBytes);return r;
    }
    static void Bmp(){foreach(var top in new[]{false,true})foreach(var bits in new[]{24,32}){var b=SixtyFirstTests.Bmp(bits:bits,top:top);var d=BmpDecoder.Decode(b);Check(b,"BMP",d.Rgba,d.Width,d.Height);Eq(true,d.Rgba.Where((_,i)=>i%4==3).All(x=>x==255));}}
    static void Gif(){foreach(var name in new[]{"transparent89","interlaced89","local89","dictionary89"}){var b=Fixture("Gif",name+".gif");var d=GifDecoder.Decode(b);Check(b,"GIF",d.Rgba,d.Width,d.Height);if(name=="transparent89")Eq(true,d.Rgba.Where((_,i)=>i%4==3).Any(x=>x==0));}}
    static void Tiff(){foreach(var(dir,name)in new[]{("Tiff","main.tif"),("Tiff","mm-p1-2.tif"),("PlanarTiff","mm-32773.tif"),("LzwTiff","ii-p2-pred2.tif"),("DeflateTiff","ii-c8-p2-pred2.tif")}){var b=Fixture(dir,name);var d=TiffDecoder.Decode(b);Check(b,"TIFF",d.Rgba,d.Width,d.Height);}}
    static void Duplicates()
    {
        var b=SixtyFirstTests.Bmp();var once=ImageConverter.Build([new(b)]);var twice=ImageConverter.Build([new(b),new(b)]);Eq(once.DecodeWork,twice.DecodeWork);Eq(once.TranscodedBytes,twice.TranscodedBytes);Eq(once.Pages[0].ResourceId,twice.Pages[1].ResourceId);Eq(2L*b.Length,twice.InputBytes);Eq(12L,twice.InputPixels);
        var other=SixtyFirstTests.Bmp(top:true);var both=ImageConverter.Build([new(b),new(other)]);Same(Stored(both),Stored(both,2));Eq(2*once.TranscodedBytes,both.TranscodedBytes);Eq(2,both.Pages.Select(x=>x.ResourceId).Distinct().Count());
    }
    static void Bounds()
    {
        var b=SixtyFirstTests.Bmp();var good=ImageConverter.Build([new(b)]);var exact=new ImageConversionLimits(1,b.Length,6,good.DecodeWork){MaxTranscodedBytes=(int)good.TranscodedBytes};Eq(good.DecodeWork,ImageConverter.Build([new(b)],new(Limits:exact)).DecodeWork);
        foreach(var l in new[]{exact with{MaxDecodeWork=good.DecodeWork-1},exact with{MaxPixels=5},exact with{MaxInputBytes=b.Length-1},exact with{MaxTranscodedBytes=(int)good.TranscodedBytes-1},exact with{MaxTranscodedBytes=0}})Reject(()=>ImageConverter.Build([new(b)],new(Limits:l)));
        Reject(()=>ImageConverter.Build([new(b),new(SixtyFirstTests.Bmp(top:true))],new(Limits:new(){MaxTranscodedBytes=(int)good.TranscodedBytes})));
        Eq(good.TranscodedBytes,ImageConverter.Build([new(b),new(b)],new(Limits:new(){MaxTranscodedBytes=(int)good.TranscodedBytes})).TranscodedBytes);
    }
    static void Refusals()
    {
        foreach(var dir in new[]{"Gif","Tiff","LzwTiff","DeflateTiff","PlanarTiff"})foreach(var p in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory,"Fixtures",dir),"bad-*"))
            if(Path.GetExtension(p)is".gif"or".tif")
            {
                if(dir=="Tiff"&&Path.GetFileName(p)=="bad-orientation.tif")
                {
                    var normalized=ImageConverter.Build([new(File.ReadAllBytes(p))]);Eq(2,normalized.Pages[0].PixelWidth);Eq(3,normalized.Pages[0].PixelHeight);
                    var original=TiffDecoder.Decode(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/Tiff/main.tif")));
                    Same(new[]{3,0,4,1,5,2}.SelectMany(i=>original.Rgba.Skip(i*4).Take(4)).ToArray(),PngImage.Decode(Stored(normalized)).Rgba);
                }
                else Reject(()=>ImageConverter.Build([new(File.ReadAllBytes(p))]));
            }
        var bmp=SixtyFirstTests.Bmp();bmp[30]=1;Reject(()=>ImageConverter.Build([new(bmp)]));
    }
    static void Legacy()
    {
        var png=PngEncoder.EncodeRgba(1,1,[20,30,40,0]);var jpeg=JpegFixture.Create();var r=ImageConverter.Build([new(png),new(jpeg)]);Same(png,Stored(r));Same(jpeg,Stored(r,2));Eq(0L,r.TranscodedBytes);
        var json=JsonSerializer.Serialize(r.Pages);Eq(false,json.Contains("InputFormat"));Eq(false,json.Contains("InputEncodedSHA256"));
        var (max,bytes,pixels,work)=new ImageConversionLimits();Eq(64,max);Eq(32*1024*1024,bytes);Eq(16L*1024*1024,pixels);Eq(512L*1024*1024,work);
        var (page,id,format,w,h,box,sha)=r.Pages[0];Eq(1,page);Eq("PNG",format);Eq(1,w);Eq(1,h);Eq(Convert.ToHexString(SHA256.HashData(png)),sha);
        var (package,pages,inputBytes,inputPixels,decodeWork)=r;Eq(2,pages.Count);Eq((long)png.Length+jpeg.Length,inputBytes);Eq(r.InputPixels,inputPixels);Eq(r.DecodeWork,decodeWork);
    }
    static void Workflow()
    {
        var converted=ImageConverter.Build([new(SixtyFirstTests.Bmp()),new(Fixture("Gif","transparent89.gif"))],new(30,20,1));using var source=Open(converted.Package);using var edit=Open(new OfdEditor(source,modificationDate:new(2026,11,2)).DuplicatePage(1,3).RotatePage(3,90).Build());
        using var merged=Open(OfdMerger.Build([new(source),new(edit)]));Eq(5,merged.GetPageCount());Same(PageRasterizer.Render(source,1,60,40),PageRasterizer.Render(merged,3,60,40));Eq(true,PdfExporter.Build(merged).AsSpan().StartsWith("%PDF-1.7"u8));Eq(0,merged.ExtractText().Count);
    }
}
