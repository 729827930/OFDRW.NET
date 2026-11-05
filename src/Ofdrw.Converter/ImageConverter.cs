using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Buffers.Binary;
using System.Text.Json.Serialization;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Writer;

namespace Ofdrw.Converter;

public sealed record ImagePageInput(ReadOnlyMemory<byte> Bytes,double? Width=null,double? Height=null);
public sealed record ImageConversionLimits(int MaxImages=64,int MaxInputBytes=32*1024*1024,long MaxPixels=16*1024*1024,long MaxDecodeWork=512L*1024*1024)
{
    /// <summary>Sum of generated PNG bytes per unique source asset, before output/dedup. Not a process-memory limit.</summary>
    public int MaxTranscodedBytes {get;init;}=32*1024*1024;
}
public sealed record ImageConversionOptions(double PageWidth=210,double PageHeight=297,double PixelsPerMillimeter=15,ImageConversionLimits? Limits=null)
{
    /// <summary>Explicitly re-encode supported PNGs as RGBA8, preserving decoded code values, not ancillary metadata or source bytes. Default false.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool NormalizePng {get;init;}
    /// <summary>Explicitly permute JPEG pixels by a single EXIF IFD0 Orientation1..8. Non1 outputs PNG. Default false.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool ApplyJpegExifOrientation {get;init;}
    /// <summary>Explicitly import every supported TIFF next-IFD page, in physical chain order. Default false.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool ExpandTiffPages {get;init;}
}
public sealed record ImagePlacement(int PageNumber,OfdId ResourceId,string Format,int PixelWidth,int PixelHeight,Box Boundary,string EncodedSHA256)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? InputFormat {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? InputEncodedSHA256 {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? AppliedExifOrientation {get;init;}
    /// <summary>Zero-based caller input index, reported for explicit expanded conversion.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? SourceInputIndex {get;init;}
    /// <summary>One-based physical TIFF IFD order, not the optional zero-based PageNumber tag.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public int? TiffPageNumber {get;init;}
}
public sealed record ImageConversionResult(OfdPackageBuilder Package,IReadOnlyList<ImagePlacement> Pages,long InputBytes,long InputPixels,long DecodeWork)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public long TranscodedBytes {get;init;}
}

/// <summary>Full decoding before output, original PNG/JPEG bytes by default and selected static BMP/GIF/TIFF to RGBA8 PNG.
/// NormalizePng explicitly selects RGBA8 PNG resources; it is not color management or a reference-decoder repair.
/// One centered image per page. Explicit ExpandTiffPages imports the full supported TIFF page chain.
/// Transcoded resources retain decoded pixels, not source encoding or metadata.
/// Natural pixel/ppm extent only shrinks to fit both axes; explicit Width/Height must both fit.
/// TIFF Orientation1..8 is normalized by its shared decoder. JPEG encoded orientation by default; explicit ApplyJpegExifOrientation only. No metadata-DPI, OCR or Java mutable API parity.</summary>
public static partial class ImageConverter
{
    private sealed record Asset(byte[] InputBytes,byte[] Bytes,string Format,int Width,int Height,string StoredSHA256,string? InputFormat,int? AppliedOrientation);
    public static byte[] ReadInput(Stream source,int maxBytes=16*1024*1024)
    {
        ArgumentNullException.ThrowIfNull(source);if(maxBytes is<0 or>16*1024*1024)throw new ArgumentOutOfRangeException(nameof(maxBytes));using var output=new MemoryStream();var buffer=new byte[8192];
        while(true){var n=source.Read(buffer,0,(int)Math.Min(buffer.Length,maxBytes-output.Length+1));if(n==0)break;if(n>maxBytes-output.Length)throw new InvalidDataException("Image input byte budget exceeded.");output.Write(buffer,0,n);}return output.ToArray();
    }
    public static ImageConversionResult Build(IReadOnlyList<ImagePageInput> inputs,ImageConversionOptions? options=null,DocumentInfo? info=null)
    {
        ArgumentNullException.ThrowIfNull(inputs);var o=options??new();var l=o.Limits??new();var n=inputs.Count;
        if(l.MaxImages is<1 or>64||l.MaxInputBytes is<1 or>32*1024*1024||l.MaxPixels is<1 or>16*1024*1024||l.MaxDecodeWork is<1 or>512L*1024*1024||l.MaxTranscodedBytes is<1 or>32*1024*1024||n<1||n>l.MaxImages)throw new ArgumentException("Invalid image conversion count/limits.");
        if(!double.IsFinite(o.PageWidth)||!double.IsFinite(o.PageHeight)||o.PageWidth is<1 or>5000||o.PageHeight is<1 or>5000||!double.IsFinite(o.PixelsPerMillimeter)||o.PixelsPerMillimeter is<.01 or>1000)throw new ArgumentException("Invalid image page geometry or PPM0.01..1000.");
        if(o.ExpandTiffPages)return BuildExpandedTiffs(inputs,o,info);
        var assets=new Dictionary<string,Asset>(StringComparer.Ordinal);var plan=new List<(string Key,Box Box)>();long bytes=0,pixels=0,work=0,transcoded=0;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new{o.PageWidth,o.PageHeight,o.PixelsPerMillimeter}));
        if(o.NormalizePng)hash.AppendData("NormalizePng:RGBA8:v1"u8);
        for(var i=0;i<n;i++)
        {
            var input=inputs[i]??throw new ArgumentException("Null image input.");if(input.Bytes.Length is<1 or>16*1024*1024||input.Bytes.Length>l.MaxInputBytes-bytes)throw new InvalidDataException("Image aggregate input bytes exceeded before copy.");bytes+=input.Bytes.Length;
            if(input.Width.HasValue!=input.Height.HasValue)throw new ArgumentException("Explicit image size requires both width and height.");
            if(input.Width is{}ew&&(!double.IsFinite(ew)||!double.IsFinite(input.Height!.Value)||ew<=0||input.Height<=0||ew>o.PageWidth||input.Height>o.PageHeight))throw new NotSupportedException("Explicit image extents must fit inside the page; no cropping or clamping.");
            var owned=input.Bytes.ToArray();var format=EncodedImageFormat.Detect(owned);
            var key=Convert.ToHexString(SHA256.HashData(owned));
            if(!assets.TryGetValue(key,out var asset))
            {
                if(owned.Length*8L>l.MaxDecodeWork-work)throw new InvalidDataException("Image decode input-work budget exceeded.");work+=owned.Length*8L;int width,height;var stored=owned;var storedFormat=format;var storedHash=key;string? sourceFormat=null;int? appliedOrientation=null;
                void Normalize(int w,int h,byte[] rgba)
                {
                    // Bounded processing counter, not an exact CPU/RSS measurement. Charge before encoding.
                    var encodeReservation=(long)w*h*40+h*16L+4096;
                    if(encodeReservation>l.MaxDecodeWork-work)throw new InvalidDataException("Image PNG normalization work budget exceeded before encode.");
                    work+=encodeReservation;var png=PngEncoder.EncodeRgba(w,h,rgba);
                    if(png.Length>16*1024*1024||png.Length>l.MaxTranscodedBytes-transcoded)throw new InvalidDataException("Image normalized PNG part/aggregate byte budget exceeded.");
                    transcoded+=png.Length;stored=png;storedFormat="PNG";storedHash=Convert.ToHexString(SHA256.HashData(png));sourceFormat=format;
                }
                var remainingPixels=(int)Math.Min(4*1024*1024,l.MaxPixels-pixels);if(remainingPixels<1)throw new InvalidDataException("Image pixel budget exhausted before decode.");
                if(format=="PNG")
                {
                    if(owned.Length<24)throw new InvalidDataException("Truncated PNG header.");var wx=BinaryPrimitives.ReadUInt32BigEndian(owned.AsSpan(16));var hy=BinaryPrimitives.ReadUInt32BigEndian(owned.AsSpan(20));var px=(ulong)wx*hy;
                    if(wx==0||hy==0||px>(ulong)remainingPixels||px*16>(ulong)(l.MaxDecodeWork-work))throw new InvalidDataException("Image PNG pixel/work budget exceeded before decode.");
                    var image=PngImage.Decode(owned,remainingPixels);width=image.Width;height=image.Height;work+=(long)width*height*16;
                    if(o.NormalizePng)Normalize(width,height,image.Rgba);
                }
                else if(format=="JPEG")
                {
                    var limits=new JpegDecodeLimits(MaxBytes:16*1024*1024,MaxPixels:remainingPixels,MaxWork:l.MaxDecodeWork-work);
                    if(o.ApplyJpegExifOrientation)
                    {
                        var image=JpegExifDecoder.Decode(owned,limits);width=image.Width;height=image.Height;work+=image.WorkUnits;
                        if(image.Orientation!=1){Normalize(width,height,image.Rgba);appliedOrientation=image.Orientation;}
                    }
                    else{var image=JpegDecoder.Decode(owned,limits);width=image.Width;height=image.Height;work+=image.WorkUnits;}
                }
                else
                {
                    byte[] rgba;long decodedWork;
                    switch(format)
                    {
                        case"BMP":var bmp=BmpDecoder.Decode(owned,new(MaxBytes:16*1024*1024,MaxPixels:remainingPixels,MaxWork:l.MaxDecodeWork-work));width=bmp.Width;height=bmp.Height;rgba=bmp.Rgba;decodedWork=bmp.WorkUnits;break;
                        case"GIF":var gif=GifDecoder.Decode(owned,new(MaxBytes:16*1024*1024,MaxPixels:remainingPixels,MaxWork:l.MaxDecodeWork-work));width=gif.Width;height=gif.Height;rgba=gif.Rgba;decodedWork=gif.WorkUnits;break;
                        case"TIFF":var tiff=TiffDecoder.Decode(owned,new(MaxBytes:16*1024*1024,MaxPixels:remainingPixels,MaxWork:l.MaxDecodeWork-work));width=tiff.Width;height=tiff.Height;rgba=tiff.Rgba;decodedWork=tiff.WorkUnits;break;
                        default:throw new NotSupportedException("Unsupported image page source format.");
                    }
                    work+=decodedWork;
                    Normalize(width,height,rgba);
                }
                asset=new(owned,stored,storedFormat,width,height,storedHash,sourceFormat,appliedOrientation);assets.Add(key,asset);
            }
            else if(!owned.AsSpan().SequenceEqual(asset.InputBytes))throw new InvalidDataException("Image content hash collision.");
            var occurrence=(long)asset.Width*asset.Height;if(occurrence>l.MaxPixels-pixels)throw new InvalidDataException("Image aggregate occurrence pixel budget exceeded.");pixels+=occurrence;
            double widthMm,heightMm;
            if(input.Width is{}explicitWidth){widthMm=explicitWidth;heightMm=input.Height!.Value;}
            else{widthMm=asset.Width/o.PixelsPerMillimeter;heightMm=asset.Height/o.PixelsPerMillimeter;var scale=Math.Min(1,Math.Min(o.PageWidth/widthMm,o.PageHeight/heightMm));widthMm*=scale;heightMm*=scale;}
            var box=new Box((o.PageWidth-widthMm)/2,(o.PageHeight-heightMm)/2,widthMm,heightMm);box.Validate();if(box.X+box.Width<=box.X||box.Y+box.Height<=box.Y||box.Width*box.Height==0)throw new NotSupportedException("Image placement endpoints or determinant collapse at supported numeric precision.");plan.Add((key,box));hash.AppendData(Encoding.ASCII.GetBytes(key));hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(box));
        }
        var document=new FixedDocumentBuilder(info??new(Convert.ToHexString(hash.GetHashAndReset())[..32],Creator:"OFDRW.NET image pages"),new(0,0,o.PageWidth,o.PageHeight));var ids=new Dictionary<string,OfdId>(StringComparer.Ordinal);var trace=new List<ImagePlacement>();
        foreach(var p in plan){var asset=assets[p.Key];if(!ids.TryGetValue(p.Key,out var id)){id=document.AddEncodedImage(asset.Bytes,asset.Format);ids.Add(p.Key,id);}document.AddPage().AddImage(id,p.Box);trace.Add(new(trace.Count+1,id,asset.Format,asset.Width,asset.Height,p.Box,asset.StoredSHA256){InputFormat=asset.InputFormat,InputEncodedSHA256=asset.InputFormat is null?null:p.Key,AppliedExifOrientation=asset.AppliedOrientation});}
        return new(document.BuildPackage(),trace.AsReadOnly(),bytes,pixels,work){TranscodedBytes=transcoded};
    }
}
