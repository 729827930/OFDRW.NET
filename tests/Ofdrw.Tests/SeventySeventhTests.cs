using System.Text.Json;
using Ofdrw.Imaging;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Writer;
internal static class SeventySeventhTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("TIFF planar RGB component-major strips II MM raw PackBits match independent samples",Pixels),
        ("TIFF planar malformed count overlap missing plane row crossing and predictor refuse",Malformed),
        ("TIFF planar exact aggregate strips work pixels and all truncations are bounded",Budgets),
        ("TIFF planar caller bytes and decoded arrays remain isolated",Isolation),
        ("TIFF planar failed image registration retains next resource identity",Register),
        ("TIFF planar image assets text table and manual page break generate deterministic OFD",Flow)
    ];
    static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures","PlanarTiff");
    static byte[] B(string n="main")=>File.ReadAllBytes(Path.Combine(Root,n+".tif"));
    static void Same(byte[]a,byte[]b){if(!a.SequenceEqual(b))throw new Exception("Bytes differ");}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected refusal");}
    static void Pixels(){using var j=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root,"cases.json")));foreach(var v in j.RootElement.GetProperty("cases").EnumerateArray()){var d=TiffDecoder.Decode(B(v.GetProperty("name").GetString()!));Eq(v.GetProperty("width").GetInt32(),d.Width);Eq(v.GetProperty("height").GetInt32(),d.Height);Same(Convert.FromHexString(v.GetProperty("rgbaHex").GetString()!),d.Rgba);}}
    static void Malformed(){foreach(var p in Directory.GetFiles(Root,"bad-*.tif"))Refuse(()=>TiffDecoder.Decode(File.ReadAllBytes(p)));}
    static void Budgets(){var b=B();var d=TiffDecoder.Decode(b);TiffDecoder.Decode(b,new(MaxBytes:b.Length,MaxPixels:6,MaxStrips:6,MaxWork:d.WorkUnits));foreach(var l in new[]{new TiffDecodeLimits(MaxBytes:b.Length-1),new(MaxPixels:5),new(MaxStrips:5),new(MaxWork:d.WorkUnits-1),new(MaxEntries:2)})Refuse(()=>TiffDecoder.Decode(b,l));for(var n=0;n<b.Length;n++){var shortInput=b.AsSpan(0,n).ToArray();Refuse(()=>TiffDecoder.Decode(shortInput));}Refuse(()=>TiffDecoder.Decode(B("ii-1"),new(MaxStrips:8)));}
    static void Isolation(){var b=B();var snapshot=b.ToArray();var d=TiffDecoder.Decode(b);d.Rgba.AsSpan().Clear();Eq((byte)20,TiffDecoder.Decode(b).Rgba[0]);Same(b,snapshot);var asset=new FlowImageAsset(b);b.AsSpan().Clear();Eq(3,asset.PixelWidth);}
    static void Register(){var f=new FixedDocumentBuilder(new("owned-planar77"),new(0,0,20,20));Refuse(()=>f.AddEncodedImage(B("bad-shared-plane"),"TIFF"));var actual=f.AddEncodedImage(B(),"tif");var g=new FixedDocumentBuilder(new("owned-planar77"),new(0,0,20,20));Eq(g.AddEncodedImage(B(),"TIFF"),actual);}
    static void Flow(){var f=new FlowDocument(new(40,40,2,2,2,2),new("owned-planar-flow77"));f.AddFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));var asset=new FlowImageAsset(B());f.AddImage(B(),10);f.AddPageBreak();f.AddStyledTable([new[]{new FlowTableCell(""){Content=[new(Text:"中文"),new(Image:new(asset,10,10))]}}],[1],new(1,3),padding:0,repeatHeader:false);using var a=new MemoryStream();using var b=new MemoryStream();var result=f.Build();Eq(2,result.PageCount);result.Package.Write(a);f.Build().Package.Write(b);Same(a.ToArray(),b.ToArray());}
}
