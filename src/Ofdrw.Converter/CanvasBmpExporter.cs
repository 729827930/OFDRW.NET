using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

public sealed record CanvasBmpOptions(int DocumentIndex=0,IReadOnlyList<int>? PageIndexes=null,double PixelsPerMillimeter=2,int Rotation=0,ImageIndexBase IndexBase=ImageIndexBase.Page,int MaxTotalPixels=4*1024*1024,int MaxOutputBytes=32*1024*1024)
{
    public Rgba? Background {get;init;}=new Rgba(255,255,255);
    /// <summary>Opt-in visual StampAnnot/SESeal picture composition on signed OFDs without signature verification.</summary>
    public bool FlattenSignatures {get;init;}
    /// <summary>Explicitly omit document CustomTags XML when rendering static raster output.</summary>
    public bool OmitCustomTags {get;init;}
    internal CanvasPngOptions RasterOptions()=>new(DocumentIndex,PageIndexes,PixelsPerMillimeter,Rotation,IndexBase,MaxTotalPixels,MaxOutputBytes){Background=Background,FlattenSignatures=FlattenSignatures,OmitCustomTags=OmitCustomTags};
}
public sealed record BmpPageInfo(int PageIndex,int Width,int Height,int Rotation,double PixelsPerMillimeter,uint PixelsPerMeter,string EntryName,int Bytes,string SHA256,int BitsPerPixel=24);
public sealed class ExportedBmpPage
{
    public BmpPageInfo Info {get;}
    public Rgba Background {get;}
    private readonly byte[] bytes;
    internal ExportedBmpPage(BmpPageInfo info,byte[] bytes,Rgba background){Info=info;this.bytes=bytes;Background=background;}
    public byte[] GetBmpBytes()=>(byte[])bytes.Clone();
    internal void WriteTo(Stream stream)=>stream.Write(bytes);
}
/// <summary>Bounded native RGB24 BMP snapshots: ceiling physical pixel size, explicit
/// ordered repeats/quarter-turns and opaque matte. Not searchable text, signature
/// handling, redaction, color management, transparency or full upstream API parity.</summary>
public static class CanvasBmpExporter
{
    public static IReadOnlyList<ExportedBmpPage> Build(OfdReader reader,CanvasBmpOptions? options=null)
    {
        var o=options??new();var raster=o.RasterOptions();var plan=CanvasPageRaster.Plan(reader,raster,"BMP",".bmp");
        long size=65536;var planned=new List<BmpPageInfo>();
        foreach(var p in plan.Pages)
        {
            var w=o.Rotation is 90 or 270?p.Height:p.Width;var h=o.Rotation is 90 or 270?p.Width:p.Height;
            var bytes=checked((int)(54+(((long)w*3+3)&~3L)*h));size+=bytes;
            planned.Add(new(p.Page,w,h,o.Rotation,o.PixelsPerMillimeter,plan.Density,p.Name,bytes,new string('0',64)));
            if(size>o.MaxOutputBytes)throw new InvalidDataException("BMP encoded output budget exceeded before rendering.");
        }
        // A real SHA256 is always64 lowercase ASCII hex characters, so the placeholder
        // gives the exact final metadata length without rendering or guessing a reserve.
        if(Manifest(planned,o).LongLength+size>o.MaxOutputBytes)throw new InvalidDataException("BMP manifest/output budget exceeded before rendering.");
        var pages=new List<ExportedBmpPage>();
        foreach(var p in plan.Pages)
        {
            var(pixels,width,height)=CanvasPageRaster.Render(reader,p,raster,plan.Background,plan.Stamps);
            var bytes=BmpEncoder.EncodeRgb(width,height,pixels,(int)plan.Density);
            pages.Add(new(new(p.Page,width,height,o.Rotation,o.PixelsPerMillimeter,plan.Density,p.Name,bytes.Length,Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()),bytes,plan.Background));
        }
        return pages.AsReadOnly();
    }
    /// <summary>Semantic failure writes nothing; final I/O may partially write. Caller owns stream.</summary>
    public static void WriteArchive(OfdReader reader,Stream target,CanvasBmpOptions? options=null)
    {ArgumentNullException.ThrowIfNull(target);var bytes=Archive(reader,options);target.Write(bytes);}
    /// <summary>Complete staging then atomic no-overwrite move in an existing directory.</summary>
    public static void WriteArchive(OfdReader reader,string path,CanvasBmpOptions? options=null)
    {
        var destination=Path.GetFullPath(path);if(File.Exists(destination)||Directory.Exists(destination))throw new IOException("BMP archive target already exists.");
        var bytes=Archive(reader,options);var temporary=Path.Combine(Path.GetDirectoryName(destination)!,".ofdrw-bmp-"+Guid.NewGuid().ToString("N")+".tmp");
        try{using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes);File.Move(temporary,destination,false);}finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    private static byte[] Manifest(IReadOnlyList<BmpPageInfo> pages,CanvasBmpOptions options)
    {
        var bg=options.Background!.Value;
        return JsonSerializer.SerializeToUtf8Bytes(new{Schema="OFDRW.NET.BMP/1",DocumentIndex=options.DocumentIndex,BackgroundRGB=new[]{(int)bg.Red,(int)bg.Green,(int)bg.Blue},Pages=pages,Scope="Opaque RGB24 BI_RGB raster snapshots; not searchable text, links, attachments, authentication or redaction"});
    }
    private static byte[] Archive(OfdReader reader,CanvasBmpOptions? options)
    {
        var o=options??new();var pages=Build(reader,o);var manifest=Manifest(pages.Select(p=>p.Info).ToArray(),o);
        if(manifest.Length+65536L+pages.Sum(p=>(long)p.Info.Bytes)>o.MaxOutputBytes)throw new InvalidDataException("BMP archive output budget exceeded before archive creation.");
        using var output=new MemoryStream();using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
        {
            ZipArchiveEntry Entry(string n){var e=zip.CreateEntry(n,CompressionLevel.NoCompression);e.LastWriteTime=new DateTimeOffset(1980,1,1,0,0,0,TimeSpan.Zero);return e;}
            using(var stream=Entry("manifest.json").Open())stream.Write(manifest);
            foreach(var page in pages){using var stream=Entry(page.Info.EntryName).Open();page.WriteTo(stream);}
        }
        if(output.Length>o.MaxOutputBytes)throw new InvalidDataException("BMP archive output byte budget exceeded.");return PortableZip.Normalize(output.ToArray());
    }
}
