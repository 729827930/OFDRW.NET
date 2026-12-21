using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Graphics;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

namespace Ofdrw.Converter;

/// <summary>Zero-based page index or export occurrence for fixed safe PNG entry names.</summary>
public enum ImageIndexBase { Page, Sequence }
public sealed record CanvasPngOptions(int DocumentIndex=0,IReadOnlyList<int>? PageIndexes=null,double PixelsPerMillimeter=2,int Rotation=0,ImageIndexBase IndexBase=ImageIndexBase.Page,int MaxTotalPixels=4*1024*1024,int MaxOutputBytes=32*1024*1024)
{
    /// <summary>Opaque RGB8 background; null and nonopaque values explicitly
    /// refuse. The existing positional constructor/deconstruction stays intact.</summary>
    public Rgba? Background {get;init;}=new Rgba(255,255,255);
    /// <summary>Opt-in visual StampAnnot/SESeal picture composition on signed OFDs without signature verification.</summary>
    public bool FlattenSignatures {get;init;}
    /// <summary>Explicitly omit document CustomTags XML when rendering static raster output.</summary>
    public bool OmitCustomTags {get;init;}
}
public sealed record PngPageInfo(int PageIndex,int Width,int Height,int Rotation,double PixelsPerMillimeter,uint PixelsPerMeter,string EntryName,int Bytes,string SHA256);
/// <summary>Owned encoded bytes; GetPngBytes returns a fresh caller-owned copy.</summary>
public sealed class ExportedPngPage
{
    public PngPageInfo Info {get;}
    public Rgba Background {get;}
    private readonly byte[] bytes;
    internal ExportedPngPage(PngPageInfo info,byte[] bytes,Rgba background){Info=info;this.bytes=bytes;Background=background;}
    public byte[] GetPngBytes()=>(byte[])bytes.Clone();
    internal void WriteTo(Stream stream)=>stream.Write(bytes);
}

/// <summary>Bounded opaque RGB PNG adaptation of CanvasImageExporter. Null/empty selection
/// means all pages; explicit zero-based order and repeats are retained. PAGE collisions reject.
/// Opaque RGB8 background, quarter-turns and pHYs only; no JPEG/BMP encoder, transparency,
/// arbitrary filename patterns or unlimited budgets. Does not own the reader.</summary>
public static class CanvasPngExporter
{
    public static IReadOnlyList<ExportedPngPage> Build(OfdReader reader,CanvasPngOptions? options=null)
    {
        var o=options??new();var plan=CanvasPageRaster.Plan(reader,o,"PNG",".png");
        var pages=new List<ExportedPngPage>();long encoded=0;
        foreach(var p in plan.Pages)
        {
            var(pixels,width,height)=CanvasPageRaster.Render(reader,p,o,plan.Background,plan.Stamps);
            var bytes=PngEncoder.EncodeRgb(width,height,pixels,plan.Density);encoded+=bytes.Length;
            if(encoded+65536>o.MaxOutputBytes)throw new InvalidDataException("PNG encoded output budget exceeded.");
            pages.Add(new(new(p.Page,width,height,o.Rotation,o.PixelsPerMillimeter,plan.Density,p.Name,bytes.Length,Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()),bytes,plan.Background));
        }
        return pages.AsReadOnly();
    }
    /// <summary>Build complete output before touching the caller's stream. I/O failure during
    /// the final write may leave partial bytes; the stream remains caller-owned.</summary>
    public static void WriteArchive(OfdReader reader,Stream target,CanvasPngOptions? options=null)
    {ArgumentNullException.ThrowIfNull(target);var bytes=Archive(reader,options);target.Write(bytes);}
    /// <summary>Atomic no-overwrite archive in an existing directory; no parent creation.</summary>
    public static void WriteArchive(OfdReader reader,string path,CanvasPngOptions? options=null)
    {
        var destination=Path.GetFullPath(path);if(File.Exists(destination)||Directory.Exists(destination))throw new IOException("PNG archive target already exists.");
        var bytes=Archive(reader,options);var temporary=Path.Combine(Path.GetDirectoryName(destination)!,".ofdrw-png-"+Guid.NewGuid().ToString("N")+".tmp");
        try{using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(bytes);File.Move(temporary,destination,false);}finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    private static byte[] Archive(OfdReader reader,CanvasPngOptions? options)
    {
        var o=options??new();var pages=Build(reader,o);var background=o.Background!.Value;
        const string snapshotScope="Opaque raster snapshots; not searchable text, links, attachments, authentication or redaction";
        var manifest=background==new Rgba(255,255,255)
            ?JsonSerializer.SerializeToUtf8Bytes(new{Schema="OFDRW.NET.PNG/1",DocumentIndex=o.DocumentIndex,Pages=pages.Select(p=>p.Info).ToArray(),Scope=snapshotScope})
            :JsonSerializer.SerializeToUtf8Bytes(new{Schema="OFDRW.NET.PNG/1",DocumentIndex=o.DocumentIndex,BackgroundRGB=new[]{(int)background.Red,(int)background.Green,(int)background.Blue},Pages=pages.Select(p=>p.Info).ToArray(),Scope=snapshotScope});
        long estimated=manifest.Length+65536;foreach(var page in pages)estimated+=page.Info.Bytes;if(estimated>o.MaxOutputBytes)throw new InvalidDataException("PNG archive output budget exceeded before archive creation.");
        using var output=new MemoryStream();using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
        {
            ZipArchiveEntry Entry(string name){var e=zip.CreateEntry(name,CompressionLevel.NoCompression);e.LastWriteTime=new DateTimeOffset(1980,1,1,0,0,0,TimeSpan.Zero);return e;}
            using(var stream=Entry("manifest.json").Open())stream.Write(manifest);
            foreach(var page in pages){using var stream=Entry(page.Info.EntryName).Open();page.WriteTo(stream);}
        }
        if(output.Length>o.MaxOutputBytes)throw new InvalidDataException("PNG archive output byte budget exceeded.");return PortableZip.Normalize(output.ToArray());
    }
}
