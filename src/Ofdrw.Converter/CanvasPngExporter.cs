using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Graphics;
using Ofdrw.Core;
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
        ArgumentNullException.ThrowIfNull(reader);var o=options??new();var count=o.PageIndexes?.Count??0;
        if(o.Background is not{}background||background.Alpha!=255)throw new NotSupportedException("PNG export currently supports only opaque RGB8 backgrounds; transparency is unsupported.");
        if(count is<0 or>32||o.DocumentIndex<0||o.Rotation is not(0 or 90 or 180 or 270)||!Enum.IsDefined(o.IndexBase)||!double.IsFinite(o.PixelsPerMillimeter)||o.PixelsPerMillimeter is<.001 or>1000||o.MaxTotalPixels is<1 or>4*1024*1024||o.MaxOutputBytes is<1 or>32*1024*1024)throw new ArgumentException("Invalid bounded PNG export options.");
        var selection=new int[count];for(var i=0;i<count;i++)selection[i]=o.PageIndexes![i];
        reader.RequireUnrestrictedPermissions(o.DocumentIndex,"PNG page export");var pageCount=reader.GetPageCount(o.DocumentIndex);
        if(reader.Root.Documents[o.DocumentIndex].Signatures!=null)throw new NotSupportedException("Signed OFD PNG export requires signature appearance handling.");
        if(selection.Length==0){if(pageCount>32)throw new InvalidDataException("PNG export occurrence limit32 exceeded.");selection=Enumerable.Range(0,pageCount).ToArray();}
        if(selection.Any(p=>p<0||p>=pageCount))throw new ArgumentOutOfRangeException(nameof(options),"PNG page index outside selected document.");
        if(reader.GetDocument(o.DocumentIndex).CustomTags!=null)throw new NotSupportedException("PNG snapshots cannot preserve document business tags; export requires an untagged source.");
        var density=(uint)Math.Round(o.PixelsPerMillimeter*1000,MidpointRounding.AwayFromZero);
        var plan=new List<(int Page,int Width,int Height,string Name)>();var names=new HashSet<string>(StringComparer.Ordinal);long totalPixels=0;
        for(var i=0;i<selection.Length;i++)
        {
            var size=PageRasterizer.SizeAtPixelsPerMillimeter(reader.GetPageBox(selection[i]+1,o.DocumentIndex),o.PixelsPerMillimeter);
            totalPixels+=(long)size.Width*size.Height;if(totalPixels>o.MaxTotalPixels)throw new InvalidDataException("PNG aggregate pixel budget exceeded before rendering.");
            var name="page-"+(o.IndexBase==ImageIndexBase.Page?selection[i]:i).ToString(System.Globalization.CultureInfo.InvariantCulture)+".png";
            if(!names.Add(name))throw new ArgumentException("Duplicate PAGE filename; use Sequence naming to retain repeated pages.");plan.Add((selection[i],size.Width,size.Height,name));
        }
        var pages=new List<ExportedPngPage>();long encoded=0;
        foreach(var p in plan)
        {
            var pixels=PageRasterizer.RenderAtPixelsPerMillimeterOnBackground(reader,p.Page+1,o.PixelsPerMillimeter,background,o.DocumentIndex);var width=p.Width;var height=p.Height;
            if(o.Rotation!=0)
            {
                var rotated=new byte[pixels.Length];var outputWidth=o.Rotation is 90 or 270?height:width;
                for(var y=0;y<height;y++)for(var x=0;x<width;x++)
                {
                    var(dx,dy)=o.Rotation switch{90=>(height-1-y,x),180=>(width-1-x,height-1-y),_=>(y,width-1-x)};
                    pixels.AsSpan((y*width+x)*3,3).CopyTo(rotated.AsSpan((dy*outputWidth+dx)*3,3));
                }
                pixels=rotated;if(o.Rotation is 90 or 270)(width,height)=(height,width);
            }
            var bytes=PngEncoder.EncodeRgb(width,height,pixels,density);encoded+=bytes.Length;
            // Reserve more than the bounded manifest and ZIP headers before accumulating pages.
            if(encoded+65536>o.MaxOutputBytes)throw new InvalidDataException("PNG encoded output budget exceeded.");
            pages.Add(new(new(p.Page,width,height,o.Rotation,o.PixelsPerMillimeter,density,p.Name,bytes.Length,Convert.ToHexStringLower(SHA256.HashData(bytes))),bytes,background));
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
        if(output.Length>o.MaxOutputBytes)throw new InvalidDataException("PNG archive output byte budget exceeded.");return output.ToArray();
    }
}
