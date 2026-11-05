using System.Text.Json;
using Ofdrw.Imaging;
using Ofdrw.Layout;
using Ofdrw.Writer;
using Ofdrw.Core;
internal static class BilevelTiffTests
{
    internal static readonly (string Name,Action Run)[] Cases=[
        ("bilevel TIFF codecs bit order polarity defaults and padded rows match independent pixels",Pixels),
        ("bilevel TIFF unsupported and malformed packed strips refuse",Malformed),
        ("bilevel TIFF every truncated packed raw and compressed input refuses",Truncation),
        ("bilevel TIFF exact work input pixel strip entry limits and ownership",Budgets),
        ("bilevel TIFF expands per pixel under small compressed input budgets",Amplification),
        ("bilevel TIFF registration rejects without consuming identity and flow renders Chinese",Flow)
    ];
    static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures","BilevelTiff");
    static byte[] B(string name)=>File.ReadAllBytes(Path.Combine(Root,name+".tif"));
    static void Eq<T>(T x,T y){if(!Equals(x,y))throw new Exception($"Expected {x}, got {y}");}
    static void Same(byte[]x,byte[]y){if(!x.SequenceEqual(y))throw new Exception("Exact bytes differ");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected refusal");}
    static void Pixels()
    {
        using var c=JsonDocument.Parse(File.ReadAllText(Path.Combine(Root,"cases.json")));
        foreach(var v in c.RootElement.GetProperty("cases").EnumerateArray())
        {
            var n=v.GetProperty("name").GetString()!;var b=B(n);var before=b.ToArray();var d=TiffDecoder.Decode(b);var p=PngImage.Decode(File.ReadAllBytes(Path.Combine(Root,n+".png")));
            Eq(p.Width,d.Width);Eq(p.Height,d.Height);Same(p.Rgba,d.Rgba);Same(before,b);
        }
    }
    static void Malformed(){foreach(var p in Directory.GetFiles(Root,"bad-*.tif"))Refuse(()=>TiffDecoder.Decode(File.ReadAllBytes(p)));}
    static void Truncation()
    {
        foreach(var n in new[]{"ii-c1-p0-w9","mm-c32773-p1-w17","ii-c5-p1-w7","mm-c8-p0-w9"})
        {var b=B(n);for(var i=0;i<b.Length;i++){var truncated=b.AsSpan(0,i).ToArray();Refuse(()=>TiffDecoder.Decode(truncated));}}
    }
    static void Budgets()
    {
        foreach(var n in new[]{"main","ii-c32773-p1-w9","mm-c5-p0-w17","ii-c8-p0-w17","mm-c32946-p1-w1"})
        {
            var b=B(n);var d=TiffDecoder.Decode(b);var l=new TiffDecodeLimits(MaxBytes:b.Length,MaxPixels:d.Width*d.Height,MaxWork:d.WorkUnits);Same(d.Rgba,TiffDecoder.Decode(b,l).Rgba);
            Refuse(()=>TiffDecoder.Decode(b,l with{MaxWork=d.WorkUnits-1}));Refuse(()=>TiffDecoder.Decode(b,l with{MaxPixels=d.Width*d.Height-1}));Refuse(()=>TiffDecoder.Decode(b,l with{MaxBytes=b.Length-1}));
            Refuse(()=>TiffDecoder.Decode(b,l with{MaxEntries=1}));Refuse(()=>TiffDecoder.Decode(b,l with{MaxStrips=1}));
            d.Rgba.AsSpan().Clear();Eq((byte)255,TiffDecoder.Decode(b).Rgba[3]);
        }
    }
    static void Amplification()
    {
        var b=B("libtiff-tiff_adobe_deflate");var d=TiffDecoder.Decode(b);if(d.WorkUnits<6L*d.Width*d.Height)throw new Exception("Packed expansion not charged per pixel");
        Refuse(()=>TiffDecoder.Decode(b,new(MaxWork:5L*d.Width*d.Height)));
    }
    static void Flow()
    {
        var d=new FixedDocumentBuilder(new("owned-bilevel203"),new(0,0,40,30));Refuse(()=>d.AddEncodedImage(B("bad-fill2"),"TIFF"));
        var clean=new FixedDocumentBuilder(new("owned-bilevel203"),new(0,0,40,30));Eq(clean.AddEncodedImage(B("main"),"TIFF"),d.AddEncodedImage(B("main"),"tif"));
        var f=new FlowDocument(new(60,50,3,3,3,3),new("owned-bilevel-flow203"));var font=f.AddFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));
        f.AddImage(B("main"),width:27);Eq(1,f.Build().PageCount);var asset=new FlowImageAsset(B("main"));Eq(9,asset.PixelWidth);Eq(3,asset.PixelHeight);
    }
}
