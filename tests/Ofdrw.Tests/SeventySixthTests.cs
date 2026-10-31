using System.Text.Json;
using Ofdrw.Imaging;
using Ofdrw.Layout;
using Ofdrw.Writer;
using Ofdrw.Core;
internal static class SeventySixthTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("TIFF PackBits independent corpus Gray RGB II MM strips and row controls match RGBA",Pixels),
        ("TIFF PackBits row crossing truncated literal repeat empty and surplus strips refuse",Malformed),
        ("TIFF PackBits all truncations and hostile offset lengths fail without crash",Truncations),
        ("TIFF PackBits exact byte pixel strip and work budgets refuse atomically",Budgets),
        ("TIFF PackBits no-op floods are charged and compressed counts never bypass pixel caps",Noops),
        ("TIFF PackBits failed writer registration preserves resource identity and caller bytes",Register),
        ("TIFF PackBits flows through shared cells paragraph images and repeated builds",Flow)
    ];
    static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures","PackBitsTiff");
    static byte[] B(string n="main")=>File.ReadAllBytes(Path.Combine(Root,n+".tif"));
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Same(byte[]a,byte[]b){if(!a.SequenceEqual(b))throw new Exception("Bytes differ");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected refusal");}
    static void Pixels()
    {
        using var d=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root,"cases.json")));foreach(var c in d.RootElement.GetProperty("cases").EnumerateArray())
        {var n=c.GetProperty("name").GetString()!;var a=TiffDecoder.Decode(B(n));var expected=Convert.FromHexString(c.GetProperty("displayRGBAHex").GetString()!);Eq(c.GetProperty("width").GetInt32(),a.Width);Eq(c.GetProperty("height").GetInt32(),a.Height);Same(expected,a.Rgba);Same(TiffDecoder.Decode(B(n+"-raw")).Rgba,a.Rgba);}
    }
    static void Malformed(){foreach(var p in Directory.GetFiles(Root,"bad-*.tif"))Refuse(()=>TiffDecoder.Decode(File.ReadAllBytes(p)));}
    static void Truncations()
    {
        var b=B();for(var n=0;n<b.Length;n++){var v=b.AsSpan(0,n).ToArray();Refuse(()=>TiffDecoder.Decode(v));}
        var hostile=b.ToArray();hostile.AsSpan(4,4).Fill(255);Refuse(()=>TiffDecoder.Decode(hostile));
    }
    static void Budgets()
    {
        var b=B();var decoded=TiffDecoder.Decode(b);TiffDecoder.Decode(b,new(MaxBytes:b.Length,MaxPixels:6,MaxStrips:2,MaxWork:decoded.WorkUnits));
        foreach(var l in new[]{new TiffDecodeLimits(MaxBytes:b.Length-1),new(MaxPixels:5),new(MaxStrips:1),new(MaxEntries:2),new(MaxWork:decoded.WorkUnits-1)})Refuse(()=>TiffDecoder.Decode(b,l));
        var snapshot=b.ToArray();decoded.Rgba[0]=0;Eq((byte)20,TiffDecoder.Decode(b).Rgba[0]);Same(b,snapshot);
    }
    static void Noops()
    {
        // Malformed no-output data consumes controls and must reach a bounded refusal.
        var b=B("noop-flood");var complete=TiffDecoder.Decode(b);Eq(true,complete.WorkUnits>b.Length+32768);Refuse(()=>TiffDecoder.Decode(b,new(MaxWork:b.Length+1000)));
        var valid=TiffDecoder.Decode(B("noop-mix"));Eq(129,valid.Width);Eq(true,valid.WorkUnits>B("noop-mix").Length+129*4);
        var bomb=B("repeat128");Refuse(()=>TiffDecoder.Decode(bomb,new(MaxPixels:127)));
    }
    static void Register()
    {
        var b=B();var before=b.ToArray();var f=new FixedDocumentBuilder(new("owned-packbits76"),new(0,0,30,30));Refuse(()=>f.AddEncodedImage(B("bad-row-cross-repeat"),"TIFF"));var id=f.AddEncodedImage(b,"tif");var clean=new FixedDocumentBuilder(new("owned-packbits76"),new(0,0,30,30));Eq(clean.AddEncodedImage(b,"TIFF"),id);Same(b,before);
    }
    static void Flow()
    {
        var b=B();var asset=new FlowImageAsset(b);b.AsSpan().Clear();Eq(3,asset.PixelWidth);var f=new FlowDocument(new(40,40,2,2,2,2),new("owned-packbits-flow76"));f.AddFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));f.AddImage(B(),10);f.AddPageBreak();f.AddStyledTable([new[]{new FlowTableCell(""){Content=[new(Text:"A"),new(Image:new(asset,10,10))]}}],[1],new(1,3),padding:0,repeatHeader:false);var r=f.Build();Eq(2,r.PageCount);using var a=new MemoryStream();using var c=new MemoryStream();r.Package.Write(a);f.Build().Package.Write(c);Same(a.ToArray(),c.ToArray());
    }
}
