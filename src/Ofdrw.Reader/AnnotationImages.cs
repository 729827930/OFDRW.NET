using Ofdrw.Core;

namespace Ofdrw.Reader;

public sealed record AnnotationImageInfo(int Width,int Height,string PartPath);

public sealed partial class OfdReader
{
    private readonly Dictionary<string,(AnnotationImageInfo Info,string Format)> annotationImages=new(StringComparer.Ordinal);
    private long annotationImageBytes,annotationImagePixels,annotationJpegWork;
    /// <summary>Actually validates the selected document's PNG or bounded JPEG resource under shared reader budgets. No mutable decoded pixels escape.</summary>
    public AnnotationImageInfo GetAnnotationImageInfo(OfdId resourceId,int documentIndex=0)
    {EnsureOpen();return ValidateAnnotationImage(resourceId,GetResources(documentIndex));}
    private AnnotationImageInfo ValidateAnnotationImage(OfdId id,ResourceCatalog catalog)
    {
        resourceBudget.Visit(1);var resource=catalog.Get(id);if(resource.Descriptor.Kind!=ResourceKind.MultiMedia)throw new InvalidDataException("Image annotation resource must be MultiMedia.");
        var descriptor=resource.Descriptor.ToXml();PathAnnotation.Check(descriptor,"ID Type Format","MediaFile");PathAnnotation.Check(descriptor.RequireElement("MediaFile"),"","",true);var media=catalog.GetMedia(id);
        // Declaration checks precede every cache lookup, including aliases of already decoded bytes.
        var declared=media.Format;
        // Reject long unknown declarations by length before any normalization can scan/allocate their contents.
        if(!media.Type.Equals("Image",StringComparison.OrdinalIgnoreCase)||declared!=null&&
            !(declared.Length==3&&(declared.Equals("PNG",StringComparison.OrdinalIgnoreCase)||declared.Equals("JPG",StringComparison.OrdinalIgnoreCase))||declared.Length==4&&declared.Equals("JPEG",StringComparison.OrdinalIgnoreCase)))
            throw new NotSupportedException("Image annotations support PNG and bounded JPEG Image resources only.");
        var format=declared==null?null:declared.Equals("PNG",StringComparison.OrdinalIgnoreCase)?"PNG":"JPEG";
        var path=resource.DataPath??throw new InvalidDataException("Image annotation lacks a MediaFile.");
        if(annotationImages.TryGetValue(path,out var old)){Ofdrw.Imaging.EncodedImageFormat.Validate(format,old.Format);return old.Info;}
        const long maximumBytes=32*1024*1024,maximumPixels=8*1024*1024;var remaining=maximumBytes-annotationImageBytes;
        if(remaining<=0||annotationImagePixels>=maximumPixels)throw new InvalidDataException("Reader annotation image byte/pixel budget exhausted.");
        var data=ReadPart(path,Math.Min(16*1024*1024,remaining));annotationImageBytes+=data.Length;
        var actual=Ofdrw.Imaging.EncodedImageFormat.Detect(data);Ofdrw.Imaging.EncodedImageFormat.Validate(format,actual);
        var maxPixels=(int)Math.Min(4*1024*1024,maximumPixels-annotationImagePixels);int width,height;
        if(actual=="JPEG")
        {
            var work=128*1024*1024-annotationJpegWork;if(work<=0)throw new InvalidDataException("Reader annotation JPEG work budget exhausted.");
            // Reserve before decoding: failures consume their entire bounded allowance, so retries cannot amplify work.
            annotationJpegWork+=work;var decoded=Ofdrw.Imaging.JpegDecoder.Decode(data,new(MaxBytes:16*1024*1024,MaxPixels:maxPixels,MaxCoefficientBytes:32*1024*1024,MaxWork:work));annotationJpegWork-=work-decoded.WorkUnits;width=decoded.Width;height=decoded.Height;
        }
        else if(actual=="PNG"){var decoded=Ofdrw.Imaging.PngImage.Decode(data,maxPixels);width=decoded.Width;height=decoded.Height;}
        else throw new NotSupportedException("Image annotations support PNG and bounded JPEG only.");
        annotationImagePixels+=(long)width*height;var result=new AnnotationImageInfo(width,height,path);annotationImages.Add(path,(result,actual));return result;
    }
}
