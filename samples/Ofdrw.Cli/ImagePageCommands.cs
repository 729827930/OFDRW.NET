using System.Globalization;
using System.Text.Json;
using Ofdrw.Converter;

internal static class ImagePageCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length<3)throw new ArgumentException("convert-images new.ofd image.png-jpeg-bmp-gif-tiff [more...] [--page W H] [--ppm N] [--normalize-png] [--apply-jpeg-exif-orientation] [--expand-tiff-pages]");
        var files=new List<string>();var i=2;while(i<args.Length&&!args[i].StartsWith("--",StringComparison.Ordinal)){if(files.Count>=64)throw new InvalidDataException("At most64 image pages.");files.Add(args[i++]);}if(files.Count==0)throw new ArgumentException("Explicit images required.");var width=210d;var height=297d;var ppm=15d;var seen=new HashSet<string>(StringComparer.Ordinal);
        double Number(){if(i>=args.Length||!double.TryParse(args[i++],NumberStyles.Float,CultureInfo.InvariantCulture,out var v)||!double.IsFinite(v))throw new ArgumentException("Finite image geometry required.");return v;}
        var normalizePng=false;var applyOrientation=false;var expandTiff=false;
        while(i<args.Length){var option=args[i++];if(!seen.Add(option))throw new ArgumentException("Duplicate image option.");if(option=="--page"){width=Number();height=Number();}else if(option=="--ppm")ppm=Number();else if(option=="--normalize-png")normalizePng=true;else if(option=="--apply-jpeg-exif-orientation")applyOrientation=true;else if(option=="--expand-tiff-pages")expandTiff=true;else throw new ArgumentException("Unknown image page option.");}
        if(width is<1 or>5000||height is<1 or>5000||ppm is<.01 or>1000)throw new ArgumentException("Invalid image page/PPM range.");
        var inputs=new List<ImagePageInput>();var total=0;
        foreach(var path in files){using var file=File.OpenRead(path);var raw=ImageConverter.ReadInput(file,Math.Min(16*1024*1024,32*1024*1024-total));total+=raw.Length;inputs.Add(new(raw));}
        var result=ImageConverter.Build(inputs,new(width,height,ppm){NormalizePng=normalizePng,ApplyJpegExifOrientation=applyOrientation,ExpandTiffPages=expandTiff});result.Package.Write(args[1]);
        var report=JsonSerializer.SerializeToNode(new{PageCount=result.Pages.Count,result.Pages,result.InputBytes,result.InputPixels,result.DecodeWork,Scope=result.TranscodedBytes==0?"PNG/JPEG raster coordinates, centered downscale-only fit; no OCR, EXIF rotation, signature authentication":"Selected static BMP/GIF/TIFF decoded to PNG, PNG/JPEG bytes retained; raster coordinates, no OCR, metadata orientation or signature authentication"})!;
        if(normalizePng){report["NormalizePng"]=true;report["Scope"]="Explicit supported PNG RGBA8 normalization preserves decoded code values, not source bytes or ancillary metadata; JPEG bytes retained; no color management, OCR or signature authentication";}
        if(applyOrientation){report["ApplyJpegExifOrientation"]=true;report["Scope"]="Explicit single JPEG EXIF IFD0 Orientation1..8; non1 pixel permutations stored as PNG. No resampling, metadata-DPI, OCR, privacy/redaction or signature authentication. PNG normalization remains separately selected.";}
        if(expandTiff){report["ExpandTiffPages"]=true;report["Scope"]="Explicit complete supported classic TIFF next-IFD chain in physical order, stored as RGBA8 PNG pages. PageNumber labels do not reorder pages. Original TIFF encoding/metadata is not retained; no OCR, signature authentication or general TIFF support. PNG/JPEG options remain independently selected.";}
        if(result.TranscodedBytes>0)report["TranscodedBytes"]=result.TranscodedBytes;Console.WriteLine(report.ToJsonString());return 0;
    }
}
