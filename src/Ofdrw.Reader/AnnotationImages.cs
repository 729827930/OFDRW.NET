using Ofdrw.Core;

namespace Ofdrw.Reader;

public sealed record AnnotationImageInfo(int Width,int Height,string PartPath);

public sealed partial class OfdReader
{
    private readonly Dictionary<string,(AnnotationImageInfo Info,string Format)> annotationImages=new(StringComparer.Ordinal);
    private long annotationImageBytes,annotationImagePixels,annotationDecodeWork;
    /// <summary>Actually validates the selected document's supported PNG/JPEG/BMP/static GIF/TIFF resource under shared reader budgets. No mutable decoded pixels escape.</summary>
    public AnnotationImageInfo GetAnnotationImageInfo(OfdId resourceId,int documentIndex=0)
    {EnsureOpen();return ValidateAnnotationImage(resourceId,GetResources(documentIndex));}
    private AnnotationImageInfo ValidateAnnotationImage(OfdId id,ResourceCatalog catalog)
    {
        resourceBudget.Visit(1);var resource=catalog.Get(id);if(resource.Descriptor.Kind!=ResourceKind.MultiMedia)throw new InvalidDataException("Image annotation resource must be MultiMedia.");
        var descriptor=resource.Descriptor.ToXml();PathAnnotation.Check(descriptor,"ID Type Format","MediaFile");PathAnnotation.Check(descriptor.RequireElement("MediaFile"),"","",true);var media=catalog.GetMedia(id);
        // Declaration checks precede every cache lookup, including aliases of already decoded bytes.
        var declared=media.Format;
        // Reject long unknown declarations by length before any normalization can scan/allocate their contents.
        if(!media.Type.Equals("Image",StringComparison.OrdinalIgnoreCase)||declared!=null&&declared.Length!=3&&declared.Length!=4)
            throw new NotSupportedException("Image annotations require selected PNG/JPEG/BMP/GIF/TIFF Image resources.");
        var format=Ofdrw.Imaging.EncodedImageFormat.Normalize(declared);
        var path=resource.DataPath??throw new InvalidDataException("Image annotation lacks a MediaFile.");
        if(annotationImages.TryGetValue(path,out var old)){Ofdrw.Imaging.EncodedImageFormat.Validate(format,old.Format);return old.Info;}
        const long maximumBytes=32*1024*1024,maximumPixels=8*1024*1024;var remaining=maximumBytes-annotationImageBytes;
        if(remaining<=0||annotationImagePixels>=maximumPixels)throw new InvalidDataException("Reader annotation image byte/pixel budget exhausted.");
        var data=ReadPart(path,Math.Min(16*1024*1024,remaining));annotationImageBytes+=data.Length;
        var actual=Ofdrw.Imaging.EncodedImageFormat.Detect(data);Ofdrw.Imaging.EncodedImageFormat.Validate(format,actual);
        var maxPixels=(int)Math.Min(4*1024*1024,maximumPixels-annotationImagePixels);int width,height;
        if(actual=="PNG"){var decoded=Ofdrw.Imaging.PngImage.Decode(data,maxPixels);width=decoded.Width;height=decoded.Height;}
        else
        {
            var allowance=128L*1024*1024-annotationDecodeWork;if(allowance<=0)throw new InvalidDataException("Reader annotation raster decode work budget exhausted.");
            // One shared non-PNG reservation. A failed decode consumes the entire remainder;
            // changing codec or referencing another part cannot reset that reader allowance.
            annotationDecodeWork+=allowance;long used;
            switch(actual)
            {
                case"JPEG":{var d=Ofdrw.Imaging.JpegDecoder.Decode(data,new(MaxBytes:16*1024*1024,MaxPixels:maxPixels,MaxCoefficientBytes:32*1024*1024,MaxWork:allowance));width=d.Width;height=d.Height;used=d.WorkUnits;break;}
                case"BMP":{var d=Ofdrw.Imaging.BmpDecoder.Decode(data,new(MaxBytes:16*1024*1024,MaxPixels:maxPixels,MaxWork:allowance));width=d.Width;height=d.Height;used=d.WorkUnits;break;}
                case"GIF":{var d=Ofdrw.Imaging.GifDecoder.Decode(data,new(MaxBytes:16*1024*1024,MaxPixels:maxPixels,MaxWork:allowance));width=d.Width;height=d.Height;used=d.WorkUnits;break;}
                case"TIFF":{var d=Ofdrw.Imaging.TiffDecoder.Decode(data,new(MaxBytes:16*1024*1024,MaxPixels:maxPixels,MaxWork:allowance));width=d.Width;height=d.Height;used=d.WorkUnits;break;}
                default:throw new NotSupportedException("Image annotation codec is unsupported.");
            }
            annotationDecodeWork-=allowance-used;
        }
        annotationImagePixels+=(long)width*height;var result=new AnnotationImageInfo(width,height,path);annotationImages.Add(path,(result,actual));return result;
    }
}
