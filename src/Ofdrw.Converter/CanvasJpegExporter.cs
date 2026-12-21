using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
namespace Ofdrw.Converter;

public sealed record CanvasJpegOptions(int DocumentIndex=0,IReadOnlyList<int>? PageIndexes=null,double PixelsPerMillimeter=2,int Rotation=0,ImageIndexBase IndexBase=ImageIndexBase.Page,int MaxTotalPixels=4*1024*1024,int MaxOutputBytes=32*1024*1024)
{
    /// <summary>Opaque RGB8 background; null and nonopaque values explicitly
    /// refuse. The existing positional constructor/deconstruction stays intact.</summary>
    public Rgba? Background {get;init;}=new Rgba(255,255,255);
    public int Quality {get;init;}=92;
    public long MaxEncodingWork {get;init;}=1024L*1024*1024;
    /// <summary>Opt-in visual StampAnnot/SESeal picture composition on signed OFDs without signature verification.</summary>
    public bool FlattenSignatures {get;init;}
    /// <summary>Explicitly omit document CustomTags XML when rendering static raster output.</summary>
    public bool OmitCustomTags {get;init;}
    internal CanvasPngOptions RasterOptions()=>new(DocumentIndex,PageIndexes,PixelsPerMillimeter,Rotation,IndexBase,MaxTotalPixels,MaxOutputBytes){Background=Background,FlattenSignatures=FlattenSignatures,OmitCustomTags=OmitCustomTags};
}
public sealed record JpegPageInfo(int PageIndex,int Width,int Height,int Rotation,double PixelsPerMillimeter,int DensityDpi,int Quality,string EntryName,int Bytes,string SHA256,long EncodingWork);
/// <summary>Owned encoded bytes; GetJpegBytes returns a fresh caller-owned copy.</summary>
public sealed class ExportedJpegPage
{
    public JpegPageInfo Info {get;}
    public Rgba Background {get;}
    private readonly byte[] bytes;
    internal ExportedJpegPage(JpegPageInfo info,byte[] bytes,Rgba background){Info=info;this.bytes=bytes;Background=background;}
    public byte[] GetJpegBytes()=>(byte[])bytes.Clone();
    internal void WriteTo(Stream stream)=>stream.Write(bytes);
}

/// <summary>Bounded lossy opaque JFIF baseline4:4:4 snapshots. Ordered zero-based
/// pages/repeats/quarter-turns, explicit quality and roundedDPI. Not searchable
/// text, authentication, links, attachments, color management or redaction.</summary>
public static class CanvasJpegExporter
{
    public static IReadOnlyList<ExportedJpegPage> Build(OfdReader reader,CanvasJpegOptions? options=null)
    {
        var o=options??new();
        if(o.Quality is<1 or>100||o.MaxEncodingWork is<1 or>1024L*1024*1024)throw new ArgumentException("JPEG quality1..100 and bounded encoding work required.");
        var raster=o.RasterOptions();var plan=CanvasPageRaster.Plan(reader,raster,"JPEG",".jpg");
        var dpi=(int)Math.Round(o.PixelsPerMillimeter*25.4,MidpointRounding.AwayFromZero);
        if(dpi is<1 or>65535)throw new NotSupportedException("JPEG physical density must round to1..65535DPI.");
        long plannedWork=0;
        foreach(var p in plan.Pages){plannedWork+=JpegEncoder.GetWorkReservation(p.Width,p.Height);if(plannedWork>o.MaxEncodingWork)throw new InvalidDataException("JPEG aggregate encoding work exceeded before rendering.");}
        if(65536L+502L*plan.Pages.Count>o.MaxOutputBytes)throw new InvalidDataException("JPEG conservative archive admission reserve exceeded before rendering.");
        var pages=new List<ExportedJpegPage>();long encoded=0,work=0;
        foreach(var p in plan.Pages)
        {
            var(pixels,width,height)=CanvasPageRaster.Render(reader,p,raster,plan.Background,plan.Stamps);
            var image=JpegEncoder.EncodeRgbWithWork(width,height,pixels,o.Quality,dpi,new(MaxBytes:(int)(o.MaxOutputBytes-65536-encoded),MaxWork:o.MaxEncodingWork-work));
            var bytes=image.Bytes;encoded+=bytes.Length;work+=image.WorkUnits;
            pages.Add(new(new(p.Page,width,height,o.Rotation,o.PixelsPerMillimeter,dpi,o.Quality,p.Name,bytes.Length,Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),image.WorkUnits),bytes,plan.Background));
        }
        return pages.AsReadOnly();
    }
    /// <summary>Build complete output before touching the caller's stream. I/O failure during
    /// the final write may leave partial bytes; the stream remains caller-owned.</summary>
    public static void WriteArchive(OfdReader reader,Stream target,CanvasJpegOptions? options=null)
    {ArgumentNullException.ThrowIfNull(target);var bytes=Archive(reader,options);target.Write(bytes);}
    /// <summary>Atomic no-overwrite archive in an existing directory; no parent creation.</summary>
    public static void WriteArchive(OfdReader reader,string path,CanvasJpegOptions? options=null)
    {
        var destination=Path.GetFullPath(path);if(File.Exists(destination)||Directory.Exists(destination))throw new IOException("JPEG archive target already exists.");
        var bytes=Archive(reader,options);var temporary=Path.Combine(Path.GetDirectoryName(destination)!,".ofdrw-jpeg-"+Guid.NewGuid().ToString("N")+".tmp");
        var ownsTemporary=false;
        try{using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){ownsTemporary=true;file.Write(bytes);}File.Move(temporary,destination,false);}finally{if(ownsTemporary&&File.Exists(temporary))File.Delete(temporary);}
    }
    private static byte[] Archive(OfdReader reader,CanvasJpegOptions? options)
    {
        var o=options??new();var pages=Build(reader,o);var background=o.Background!.Value;
        const string snapshotScope="Lossy JFIF baseline RGB-derived YCbCr 4:4:4 snapshots; even quality100 is lossy. Not searchable text, links, attachments, authentication, color management or redaction";
        var manifest=background==new Rgba(255,255,255)
            ?JsonSerializer.SerializeToUtf8Bytes(new{Schema="OFDRW.NET.JPEG/1",DocumentIndex=o.DocumentIndex,Quality=o.Quality,Lossy=true,Pages=pages.Select(p=>p.Info).ToArray(),Scope=snapshotScope})
            :JsonSerializer.SerializeToUtf8Bytes(new{Schema="OFDRW.NET.JPEG/1",DocumentIndex=o.DocumentIndex,Quality=o.Quality,Lossy=true,BackgroundRGB=new[]{(int)background.Red,(int)background.Green,(int)background.Blue},Pages=pages.Select(p=>p.Info).ToArray(),Scope=snapshotScope});
        long estimated=manifest.Length+65536;foreach(var page in pages)estimated+=page.Info.Bytes;if(estimated>o.MaxOutputBytes)throw new InvalidDataException("JPEG archive output budget exceeded before archive creation.");
        using var output=new MemoryStream();using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
        {
            ZipArchiveEntry Entry(string name){var e=zip.CreateEntry(name,CompressionLevel.NoCompression);e.LastWriteTime=new DateTimeOffset(1980,1,1,0,0,0,TimeSpan.Zero);return e;}
            using(var stream=Entry("manifest.json").Open())stream.Write(manifest);
            foreach(var page in pages){using var stream=Entry(page.Info.EntryName).Open();page.WriteTo(stream);}
        }
        if(output.Length>o.MaxOutputBytes)throw new InvalidDataException("JPEG archive output byte budget exceeded.");return PortableZip.Normalize(output.ToArray());
    }
}
