using System.Text.Json;
using Ofdrw.Imaging;
using Ofdrw.Writer;
using Ofdrw.Core;
internal static class Group4TiffTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Group4 TIFF all terminating makeup mode and independent libTIFF pixels are exact",Pixels),
        ("Group4 TIFF malformed mode run EOFB padding options and row counts refuse",Malformed),
        ("Group4 TIFF every truncated strip/container prefix refuses",Truncation),
        ("Group4 TIFF byte pixel work entry strip boundaries and ownership",Budgets),
        ("Group4 TIFF compressed white rows do not bypass output or workspace limits",Amplification),
        ("Group4 TIFF failed registration preserves identity",Register),
        ("Group4 TIFF shared static codebooks decode concurrently without shared state",Concurrent)
    ];
    static string Root=>Path.Combine(AppContext.BaseDirectory,"Fixtures","Group4Tiff");
    static byte[] B(string n)=>File.ReadAllBytes(Path.Combine(Root,n+".tif"));
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Same(byte[]a,byte[]b){if(!a.SequenceEqual(b))throw new Exception("Exact bytes differ");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected refusal");}
    static void Pixels()
    {
        using var c=JsonDocument.Parse(File.ReadAllText(Path.Combine(Root,"cases.json")));
        foreach(var v in c.RootElement.GetProperty("cases").EnumerateArray())
        {var n=v.GetProperty("name").GetString()!;var b=B(n);var snapshot=b.ToArray();var d=TiffDecoder.Decode(b);var png=PngImage.Decode(File.ReadAllBytes(Path.Combine(Root,n+".png")));Eq(png.Width,d.Width);Eq(png.Height,d.Height);Same(png.Rgba,d.Rgba);Same(b,snapshot);}
    }
    static void Malformed(){foreach(var p in Directory.GetFiles(Root,"bad-*.tif"))Refuse(()=>TiffDecoder.Decode(File.ReadAllBytes(p)));}
    static void Truncation()
    {foreach(var name in new[]{"main","vertical--3","black-at-origin","run-black-5120"}){var b=B(name);for(var i=0;i<b.Length;i++){var v=b.AsSpan(0,i).ToArray();Refuse(()=>TiffDecoder.Decode(v));}}}
    static void Budgets()
    {
        foreach(var name in new[]{"main","ii-p0-w257","mm-p1-w17"})
        {
            var b=B(name);var d=TiffDecoder.Decode(b);var limits=new TiffDecodeLimits(MaxBytes:b.Length,MaxPixels:d.Width*d.Height,MaxWork:d.WorkUnits);Same(d.Rgba,TiffDecoder.Decode(b,limits).Rgba);
            Refuse(()=>TiffDecoder.Decode(b,limits with{MaxWork=d.WorkUnits-1}));Refuse(()=>TiffDecoder.Decode(b,limits with{MaxBytes=b.Length-1}));Refuse(()=>TiffDecoder.Decode(b,limits with{MaxPixels=d.Width*d.Height-1}));Refuse(()=>TiffDecoder.Decode(b,limits with{MaxStrips=1}));Refuse(()=>TiffDecoder.Decode(b,limits with{MaxEntries=1}));
            d.Rgba.AsSpan().Clear();Eq((byte)255,TiffDecoder.Decode(b).Rgba[3]);
        }
    }
    static void Amplification()
    {
        var b=B("run-white-5120");var d=TiffDecoder.Decode(b);if(d.WorkUnits<6L*d.Width*d.Height+8L*(d.Width+2))throw new Exception("Uncharged pixel or transition workspace");
        Refuse(()=>TiffDecoder.Decode(b,new(MaxWork:6L*d.Width*d.Height)));
    }
    static void Register()
    {
        var d=new FixedDocumentBuilder(new("owned-group4"),new(0,0,50,40));Refuse(()=>d.AddEncodedImage(B("bad-options-extension"),"TIFF"));
        var clean=new FixedDocumentBuilder(new("owned-group4"),new(0,0,50,40));Eq(clean.AddEncodedImage(B("main"),"TIFF"),d.AddEncodedImage(B("main"),"tif"));
    }
    static void Concurrent()
    {var b=B("mm-p1-w513");var expected=TiffDecoder.Decode(b).Rgba;Parallel.For(0,16,_=>Same(expected,TiffDecoder.Decode(b).Rgba));}
}
