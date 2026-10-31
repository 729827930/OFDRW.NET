using System.Text.Json;
using Ofdrw.Imaging;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Writer;
internal static class NinetiethTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("TIFF zlib stored fixed dynamic fast/long Huffman overlap and independent encoders",Pixels),
        ("TIFF Deflate8/32946 predictor row resets II/MM chunky and planar samples",Prediction),
        ("TIFF Deflate malformed headers Adler symbols histories and exact boundaries refuse",Malformed),
        ("TIFF Deflate every main truncation and exact work/strip/pixel budgets",Budgets),
        ("TIFF Deflate input and output mutation remain isolated",Isolation),
        ("TIFF Deflate failed registration preserves next resource identity",Register),
        ("TIFF Deflate image and Chinese table flow create deterministic multipage package",Flow)
    ];
    static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures","DeflateTiff");
    static byte[] B(string name="main")=>File.ReadAllBytes(Path.Combine(Root,name+".tif"));
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte mismatch");}
    static void Equal<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected refusal");}
    static void Pixels(){using var j=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root,"cases.json")));foreach(var c in j.RootElement.GetProperty("cases").EnumerateArray()){var d=TiffDecoder.Decode(B(c.GetProperty("name").GetString()!));Equal(c.GetProperty("width").GetInt32(),d.Width);Equal(c.GetProperty("height").GetInt32(),d.Height);Same(Convert.FromHexString(c.GetProperty("displayRGBAHex").GetString()!),d.Rgba);}}
    static void Prediction(){foreach(var en in new[]{"ii","mm"})foreach(var comp in new[]{8,32946})foreach(var name in new[]{"p0","p1","p2","planar"})Same(TiffDecoder.Decode(B($"{en}-c{comp}-{name}-pred1")).Rgba,TiffDecoder.Decode(B($"{en}-c{comp}-{name}-pred2")).Rgba);foreach(var mode in new[]{"L","RGB"})Same(TiffDecoder.Decode(B("libtiff-"+mode+"-pred1")).Rgba,TiffDecoder.Decode(B("libtiff-"+mode+"-pred2")).Rgba);}
    static void Malformed(){foreach(var f in Directory.GetFiles(Root,"bad-*.tif"))Refuse(()=>TiffDecoder.Decode(File.ReadAllBytes(f)));}
    static void Budgets(){var b=B();var d=TiffDecoder.Decode(b);_=TiffDecoder.Decode(b,new(MaxBytes:b.Length,MaxPixels:6,MaxStrips:6,MaxWork:d.WorkUnits));foreach(var l in new[]{new TiffDecodeLimits(MaxBytes:b.Length-1),new(MaxPixels:5),new(MaxStrips:5),new(MaxWork:d.WorkUnits-1),new(MaxEntries:1)})Refuse(()=>TiffDecoder.Decode(b,l));for(var n=0;n<b.Length;n++){var prefix=b.AsSpan(0,n).ToArray();Refuse(()=>TiffDecoder.Decode(prefix));}}
    static void Isolation(){var b=B();var original=b.ToArray();var d=TiffDecoder.Decode(b);d.Rgba.AsSpan().Clear();Equal((byte)20,TiffDecoder.Decode(b).Rgba[0]);Same(b,original);var asset=new FlowImageAsset(b);b.AsSpan().Clear();Equal(3,asset.PixelWidth);}
    static void Register(){var f=new FixedDocumentBuilder(new("owned-deflate90"),new(0,0,20,20));foreach(var name in new[]{"bad-distance-before-history","bad-late-adler"})Refuse(()=>f.AddEncodedImage(B(name),"TIFF"));var actual=f.AddEncodedImage(B(),"tif");var other=new FixedDocumentBuilder(new("owned-deflate90"),new(0,0,20,20));Equal(other.AddEncodedImage(B(),"TIFF"),actual);}
    static void Flow(){var flow=new FlowDocument(new(40,40,2,2,2,2),new("owned-deflate-flow90"));flow.AddFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));var asset=new FlowImageAsset(B());flow.AddImage(B(),10);flow.AddPageBreak();flow.AddStyledTable([new[]{new FlowTableCell(""){Content=[new(Text:"中文"),new(Image:new(asset,10,10))]}}],[1],new(1,3),padding:0,repeatHeader:false);using var a=new MemoryStream();using var b=new MemoryStream();Equal(2,flow.Build().PageCount);flow.Build().Package.Write(a);flow.Build().Package.Write(b);Same(a.ToArray(),b.ToArray());}
}
