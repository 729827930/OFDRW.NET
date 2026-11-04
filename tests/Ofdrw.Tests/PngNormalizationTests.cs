using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Core;
using Ofdrw.Writer;
using PngImage=Ofdrw.Imaging.PngImage;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class PngNormalizationTests
{
    internal static readonly(string,Action)[] Cases=[
        ("PNG normalization is explicit; legacy constructor deconstruction bytes ID and JSON remain compatible",Legacy),
        ("PNG normalization keeps all authored sample and alpha values through RGBA8 resources",Pixels),
        ("PNG normalization budgets unique encoding while counting ordered repeated image occurrences",Budgets),
        ("PNG normalization distinguishes source identities and never aliases caller-owned bytes",Identity),
        ("PNG normalization refuses unsupported or malformed later inputs before package creation",Refusals),
        ("PNG normalization preserves native PDF and edited merged output for gray tRNS",Pipeline)
    ];
    static byte[] Input(string name)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","PngAdam7",name+".png"));
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static byte[] Stored(ImageConversionResult r,int page=1){using var reader=Open(r.Package);return reader.GetPageResources(page).ReadImageData(r.Pages[page-1].ResourceId);}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Expected exact bytes");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is ArgumentException or IOException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected normalization refusal");}
    static ImageConversionOptions Options=>new(17,9,1){NormalizePng=true};
    static void Legacy()
    {
        var old=new ImageConversionOptions(17,9,1);var(w,h,ppm,limits)=old;Eq(17d,w);Eq(9d,h);Eq(1d,ppm);Eq(null,limits);Eq(false,old.NormalizePng);
        Eq(false,JsonSerializer.Serialize(old).Contains("NormalizePng"));Eq(true,JsonSerializer.Serialize(Options).Contains("\"NormalizePng\":true"));
        var b=Input("t0-d2");var a=ImageConverter.Build([new(b)],old);var c=ImageConverter.Build([new(b)],old with{NormalizePng=false});Same(b,Stored(a));Same(Bytes(a.Package),Bytes(c.Package));Eq(0L,a.TranscodedBytes);Eq(null,a.Pages[0].InputFormat);Eq(null,a.Pages[0].InputEncodedSHA256);
        var json=JsonSerializer.Serialize(a);Eq(false,json.Contains("InputFormat"));Eq(false,json.Contains("InputEncodedSHA256"));Eq(false,json.Contains("TranscodedBytes"));
        var jpeg=JpegFixture.Create();var j=ImageConverter.Build([new(jpeg)],Options);Same(jpeg,Stored(j));Eq(0L,j.TranscodedBytes);Eq(null,j.Pages[0].InputFormat);
    }
    static void Pixels()
    {
        using var d=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","PngAdam7","manifest.json")));
        foreach(var row in d.RootElement.GetProperty("cases").EnumerateArray())
        {
            var b=Input(row.GetProperty("name").GetString()!);var r=ImageConverter.Build([new(b)],Options);var png=Stored(r);var expected=row.GetProperty("rgba").EnumerateArray().Select(x=>x.GetByte()).ToArray();Same(expected,PngImage.Decode(png).Rgba);Eq((byte)8,png[24]);Eq((byte)6,png[25]);Eq((byte)0,png[28]);Eq("PNG",r.Pages[0].InputFormat);Eq(Convert.ToHexString(SHA256.HashData(b)),r.Pages[0].InputEncodedSHA256);Eq(Convert.ToHexString(SHA256.HashData(png)),r.Pages[0].EncodedSHA256);Eq((long)png.Length,r.TranscodedBytes);
        }
    }
    static void Budgets()
    {
        var b=Input("t0-d2");var once=ImageConverter.Build([new(b)],Options);var twice=ImageConverter.Build([new(b),new(b)],Options);Eq(once.DecodeWork,twice.DecodeWork);Eq(once.TranscodedBytes,twice.TranscodedBytes);Eq(2L*b.Length,twice.InputBytes);Eq(306L,twice.InputPixels);Eq(twice.Pages[0].ResourceId,twice.Pages[1].ResourceId);
        var exact=new ImageConversionLimits(2,b.Length*2,306,once.DecodeWork){MaxTranscodedBytes=(int)once.TranscodedBytes};Eq(once.DecodeWork,ImageConverter.Build([new(b),new(b)],Options with{Limits=exact}).DecodeWork);
        foreach(var l in new[]{exact with{MaxDecodeWork=once.DecodeWork-1},exact with{MaxPixels=305},exact with{MaxInputBytes=b.Length*2-1},exact with{MaxTranscodedBytes=(int)once.TranscodedBytes-1}})Reject(()=>ImageConverter.Build([new(b),new(b)],Options with{Limits=l}));
        var plain=Input("t0-d2-plain");Reject(()=>ImageConverter.Build([new(b),new(plain)],Options with{Limits=new(){MaxTranscodedBytes=(int)once.TranscodedBytes}}));
    }
    static void Identity()
    {
        var b=Input("t0-d2");var snapshot=b.ToArray();var plain=Input("t0-d2-plain");var r=ImageConverter.Build([new(b),new(plain),new(b)],Options);Same(snapshot,b);Same(Stored(r),Stored(r,2));Eq(2,r.Pages.Select(x=>x.ResourceId).Distinct().Count());Eq(r.Pages[0].ResourceId,r.Pages[2].ResourceId);Eq(false,r.Pages[0].InputEncodedSHA256==r.Pages[1].InputEncodedSHA256);
        var before=Stored(r);b.AsSpan().Clear();Same(before,Stored(r));var legacy=ImageConverter.Build([new(snapshot)],new(17,9,1));Eq(false,Bytes(legacy.Package).SequenceEqual(Bytes(ImageConverter.Build([new(snapshot)],Options).Package)));Same(before,Stored(ImageConverter.Build([new(snapshot)],Options)));
        var rgba=new byte[]{17,17,17,0,255,255,255,255};var hidden=PngEncoder.EncodeRgba(2,1,rgba);Same(rgba,PngImage.Decode(Stored(ImageConverter.Build([new(hidden)],Options))).Rgba);
    }
    static void Refusals()
    {
        var b=Input("t0-d2");var bad=b.ToArray();bad[^1]^=1;Reject(()=>ImageConverter.Build([new(b),new(bad)],Options));Reject(()=>ImageConverter.Build([new(b)],Options with{Limits=new(MaxDecodeWork:b.Length*8L+153*16)}));
        Reject(()=>ImageConverter.Build([new(b,18,9)],Options));Reject(()=>ImageConverter.Build([new(b,17,null)],Options));
    }
    static void Pipeline()
    {
        var b=Input("t0-d2");var info=new DocumentInfo("png-normalization153");using var original=Open(ImageConverter.Build([new(b)],new(17,9,1),info).Package);using var normalized=Open(ImageConverter.Build([new(b)],Options,info).Package);Same(PageRasterizer.Render(original,1,68,36),PageRasterizer.Render(normalized,1,68,36));Same(PdfExporter.Build(original),PdfExporter.Build(normalized));
        using var edited=Open(new OfdEditor(normalized,modificationDate:new(2026,11,4)).DuplicatePage(1,2).RotatePage(2,90).Build());using var merged=Open(OfdMerger.Build([new(original),new(edited)]));Eq(3,merged.GetPageCount());_=PdfExporter.Build(merged);
    }
}
