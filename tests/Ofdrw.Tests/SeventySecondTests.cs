using Ofdrw.Imaging;
using Ofdrw.Layout;
using Ofdrw.Writer;
using Ofdrw.Core;
internal static class SeventySecondTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("TIFF II MM Gray RGB multi-strip gaps and reverse physical order match independent pixels",Pixels),
        ("TIFF malformed unsupported compression invalid orientation ICC and IFD cycles refuse",Malformed),
        ("TIFF all truncations and hostile count dimension offset arithmetic refuse",Truncation),
        ("TIFF exact byte pixel entry strip work budgets and caller ownership",Budgets),
        ("TIFF failed registration preserves identity and aliases normalize",Register),
        ("TIFF shared cell image snapshots and standalone flow retain source",Flow)
    ];
    static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures","Tiff");
    static byte[] B(string name="main.tif")=>File.ReadAllBytes(Path.Combine(Root,name));
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Same(byte[]a,byte[]b){if(!a.SequenceEqual(b))throw new Exception("Pixels/bytes differ");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected explicit refusal");}
    static void Pixels(){foreach(var p in Directory.GetFiles(Root,"*.tif").Where(p=>!Path.GetFileName(p).StartsWith("bad-",StringComparison.Ordinal))){var a=TiffDecoder.Decode(File.ReadAllBytes(p));var b=PngImage.Decode(File.ReadAllBytes(Path.ChangeExtension(p,".srgb.png")));Eq(b.Width,a.Width);Eq(b.Height,a.Height);Same(b.Rgba,a.Rgba);}}
    static void Malformed(){foreach(var p in Directory.GetFiles(Root,"bad-*.tif").Where(p=>Path.GetFileName(p)!="bad-orientation.tif"))Refuse(()=>TiffDecoder.Decode(File.ReadAllBytes(p)));var rotated=TiffDecoder.Decode(B("bad-orientation.tif"));Eq(2,rotated.Width);Eq(3,rotated.Height);var original=TiffDecoder.Decode(B());Same(new[]{3,0,4,1,5,2}.SelectMany(i=>original.Rgba.Skip(i*4).Take(4)).ToArray(),rotated.Rgba);}
    static void Truncation()
    {
        var b=B();for(var n=0;n<b.Length;n++){var v=b.AsSpan(0,n).ToArray();Refuse(()=>TiffDecoder.Decode(v));}
        foreach(var at in new[]{4,10+4,10+8}){var v=b.ToArray();v.AsSpan(at,4).Fill(255);Refuse(()=>TiffDecoder.Decode(v));}
    }
    static void Budgets()
    {
        var b=B();var snapshot=b.ToArray();var good=TiffDecoder.Decode(b);TiffDecoder.Decode(b,new(MaxBytes:b.Length,MaxPixels:6,MaxWork:good.WorkUnits));
        foreach(var l in new[]{new TiffDecodeLimits(MaxBytes:b.Length-1),new(MaxPixels:5),new(MaxWork:good.WorkUnits-1),new(MaxEntries:1),new(MaxStrips:0),new(MaxPixels:4194305),new(MaxEntries:257)})Refuse(()=>TiffDecoder.Decode(b,l));
        Same(b,snapshot);good.Rgba[0]=0;Eq((byte)20,TiffDecoder.Decode(b).Rgba[0]);
    }
    static void Register()
    {
        Eq("TIFF",EncodedImageFormat.Normalize("tif"));Eq("TIFF",EncodedImageFormat.Detect(B()));var d=new FixedDocumentBuilder(new("owned-tiff72"),new(0,0,30,20));Refuse(()=>d.AddEncodedImage(B("bad-compression.tif"),"TIFF"));var id=d.AddEncodedImage(B(),"tif");var clean=new FixedDocumentBuilder(new("owned-tiff72"),new(0,0,30,20));Eq(clean.AddEncodedImage(B(),"TIFF"),id);Refuse(()=>d.AddEncodedImage(B(),"PNG"));
    }
    static void Flow()
    {
        var b=B();var asset=new FlowImageAsset(b);b.AsSpan().Clear();Eq(3,asset.PixelWidth);Eq(2,asset.PixelHeight);var f=new FlowDocument(new(40,40,2,2,2,2),new("owned-tiff-flow72"));f.AddImage(B(),width:10);Eq(1,f.Build().PageCount);
        var cell=new FlowTableCell(""){Image=new(asset,10,10)};f.AddFont("Owned licensed CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));f.AddStyledTable([new[]{cell}],[1],new(1,3));Eq(1,f.Build().PageCount);
    }
}
