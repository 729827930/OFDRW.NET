using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Layout;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Png=Ofdrw.Imaging.PngImage;

internal static class PngAdam7Tests
{
    internal static readonly(string,Action)[] Cases=[
        ("Adam7 all eleven supported color-depth combinations match authored RGBA and plain PNG",Pixels),
        ("Adam7 tiny empty passes and first-row filters2 3 4 reset reduced-image history",Small),
        ("Adam7 rejects missing surplus decompressed bytes unknown filters methods and CRC",Malformed),
        ("Adam7 palette index and unsupported interpretation chunks refuse before output",Interpretation),
        ("Adam7 caller-owned pixels and exact pixel conversion work limits remain bounded",Bounds),
        ("Adam7 image resources preserve original bytes through native PDF edit merge",Pipeline),
        ("Adam7 shared codec feeds canvas flow table and separate image annotation",Consumers)
    ];
    static string Dir=>Path.Combine(AppContext.BaseDirectory,"Fixtures","PngAdam7");
    static byte[] Input(string name)=>File.ReadAllBytes(Path.Combine(Dir,name+".png"));
    static JsonElement[] CasesJson(){using var d=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Dir,"manifest.json")));return d.RootElement.GetProperty("cases").EnumerateArray().Select(x=>x.Clone()).ToArray();}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Expected exact bytes");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is ArgumentException or IOException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected PNG refusal");}
    static void Check(JsonElement row)
    {var image=Png.Decode(Input(row.GetProperty("name").GetString()!));Eq(row.GetProperty("width").GetInt32(),image.Width);Eq(row.GetProperty("height").GetInt32(),image.Height);Same(row.GetProperty("rgba").EnumerateArray().Select(v=>v.GetByte()).ToArray(),image.Rgba);}
    static void Pixels()
    {foreach(var row in CasesJson().Where(r=>r.TryGetProperty("plainSHA256",out _))){Check(row);var name=row.GetProperty("name").GetString()!;Same(Png.Decode(Input(name)).Rgba,Png.Decode(Input(name+"-plain")).Rgba);}}
    static void Small(){foreach(var row in CasesJson().Where(r=>!r.TryGetProperty("plainSHA256",out _)))Check(row);}
    static List<(string Tag,byte[] Data)> Chunks(byte[] input)
    {var rows=new List<(string,byte[])>();for(var p=8;p<input.Length;){var n=BinaryPrimitives.ReadInt32BigEndian(input.AsSpan(p));rows.Add((System.Text.Encoding.ASCII.GetString(input,p+4,4),input.AsSpan(p+8,n).ToArray()));p+=n+12;}return rows;}
    static byte[] Pack(IEnumerable<(string Tag,byte[] Data)> rows)
    {
        using var s=new MemoryStream();s.Write([137,80,78,71,13,10,26,10]);Span<byte> n=stackalloc byte[4];
        foreach(var(tag,data)in rows){var t=System.Text.Encoding.ASCII.GetBytes(tag);BinaryPrimitives.WriteInt32BigEndian(n,data.Length);s.Write(n);s.Write(t);s.Write(data);uint crc=uint.MaxValue;foreach(var b in t.Concat(data)){crc^=b;for(var i=0;i<8;i++)crc=(crc&1)!=0?(crc>>1)^0xedb88320:crc>>1;}BinaryPrimitives.WriteUInt32BigEndian(n,~crc);s.Write(n);}return s.ToArray();
    }
    static byte[] RawChange(byte[] input,Func<byte[],byte[]> change)
    {
        var rows=Chunks(input);using var compressed=new MemoryStream(rows.Where(v=>v.Tag=="IDAT").SelectMany(v=>v.Data).ToArray());using var raw=new MemoryStream();using(var z=new ZLibStream(compressed,CompressionMode.Decompress,true))z.CopyTo(raw);using var data=new MemoryStream();using(var z=new ZLibStream(data,CompressionLevel.SmallestSize,true))z.Write(change(raw.ToArray()));var first=rows.FindIndex(v=>v.Tag=="IDAT");rows.RemoveAll(v=>v.Tag=="IDAT");rows.Insert(first,("IDAT",data.ToArray()));return Pack(rows);
    }
    static void Malformed()
    {
        var b=Input("tiny-1x1");Reject(()=>Png.Decode(RawChange(b,r=>r[..^1])));Reject(()=>Png.Decode(RawChange(b,r=>[..r,0])));Reject(()=>Png.Decode(RawChange(b,r=>{r[0]=5;return r;})));
        var rows=Chunks(b);rows[0].Data[12]=2;Reject(()=>Png.Decode(Pack(rows)));var bad=b.ToArray();bad[^1]^=1;Reject(()=>Png.Decode(bad));Reject(()=>Png.Decode(b[..^1]));
        var longImage=Input("t6-d8");Reject(()=>Png.Decode(RawChange(longImage,r=>r[..^1])));Reject(()=>Png.Decode(RawChange(longImage,r=>[..r,0])));
    }
    static void Interpretation()
    {
        var b=Input("t3-d2");var rows=Chunks(b);rows[rows.FindIndex(v=>v.Tag=="PLTE")].Data[0]=99;Eq((byte)99,Png.Decode(Pack(rows)).Rgba[0]);
        rows=Chunks(b);var p=rows.FindIndex(v=>v.Tag=="PLTE");rows[p]=("PLTE",rows[p].Data[..3]);rows.RemoveAll(v=>v.Tag=="tRNS");Reject(()=>Png.Decode(Pack(rows)));
        foreach(var tag in new[]{"gAMA","iCCP","acTL"}){rows=Chunks(b);rows.Insert(1,(tag,new byte[8]));Reject(()=>Png.Decode(Pack(rows)));}
        rows=Chunks(b);rows[0].Data[8]=16;Reject(()=>Png.Decode(Pack(rows)));
    }
    static void Bounds()
    {
        var b=Input("t6-d8");var snapshot=b.ToArray();Reject(()=>Png.Decode(b,152));var d=Png.Decode(b,153);d.Rgba.AsSpan().Clear();Same(snapshot,b);Eq(true,Png.Decode(b).Rgba.Any(v=>v!=0));
        var result=ImageConverter.Build([new(b)]);var l=new ImageConversionLimits(1,b.Length,153,result.DecodeWork);Eq(result.DecodeWork,ImageConverter.Build([new(b)],new(Limits:l)).DecodeWork);Reject(()=>ImageConverter.Build([new(b)],new(Limits:l with{MaxDecodeWork=result.DecodeWork-1})));Reject(()=>ImageConverter.Build([new(b)],new(Limits:l with{MaxPixels=152})));
        var rows=Chunks(b);BinaryPrimitives.WriteInt32BigEndian(rows[0].Data,4*1024*1024);BinaryPrimitives.WriteInt32BigEndian(rows[0].Data.AsSpan(4),2);Reject(()=>Png.Decode(Pack(rows)));
    }
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static void Pipeline()
    {
        var b=Input("t6-d8");var plain=Input("t6-d8-plain");var info=new DocumentInfo("png-adam7-pipeline152");var opts=new ImageConversionOptions(17,9,1);
        var a=ImageConverter.Build([new(b)],opts,info);var c=ImageConverter.Build([new(plain)],opts,info);using var r=Open(a.Package);using var control=Open(c.Package);Same(b,r.GetPageResources(1).ReadImageData(a.Pages[0].ResourceId));Same(PageRasterizer.Render(r,1,34,18),PageRasterizer.Render(control,1,34,18));Same(PdfExporter.Build(r),PdfExporter.Build(control));
        using var e=Open(new OfdEditor(r,modificationDate:new(2026,11,4)).DuplicatePage(1,2).RotatePage(2,90).Build());using var m=Open(OfdMerger.Build([new(r),new(e)]));Eq(3,m.GetPageCount());_=PdfExporter.Build(m);
    }
    static void Consumers()
    {
        var b=Input("t6-d8");var asset=new FlowImageAsset(b);var font=FourthTests.CjkBytes;var flow=new FlowDocument();var id=flow.AddFont("Owned",font);flow.AddImageBlock(asset,30,20).AddStyledTable([new[]{new FlowTableCell(""){Image=new(asset,15,10)}}],[1],new(id));using var r=Open(flow.Build().Package);_=PdfExporter.Build(r);
        var canvas=new VectorCanvas(new(0,0,40,30));canvas.DrawImage(asset,new(2,2,30,20));var d=new FixedDocumentBuilder(new("adam7-canvas152"));canvas.DrawTo(d.AddPage());using var host=Open(d.BuildPackage());var editor=new OfdAnnotationEditor(host,new(2026,11,4));editor.AddImage(1,new(new(40,40,20,15),255,"Owned",new(2026,11,4)),b);using var annotated=Open(editor.Build());Eq(17,annotated.GetAnnotationImageInfo(annotated.GetAnnotationAppearances().Single().Annotations.OfType<ImageAnnotation>().Single().ResourceId).Width);_=PdfExporter.Build(annotated,flattenAnnotations:true);
    }
}
