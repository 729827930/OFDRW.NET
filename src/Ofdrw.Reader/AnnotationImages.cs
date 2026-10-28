using Ofdrw.Core;

namespace Ofdrw.Reader;

public sealed record AnnotationImageInfo(int Width,int Height,string PartPath);

public sealed partial class OfdReader
{
    private readonly Dictionary<string,AnnotationImageInfo> annotationImages=new(StringComparer.Ordinal);
    private long annotationImageBytes,annotationImagePixels;
    /// <summary>Actually validates the selected document's PNG resource under shared reader budgets. No mutable decoded pixels escape.</summary>
    public AnnotationImageInfo GetAnnotationImageInfo(OfdId resourceId,int documentIndex=0)
    {EnsureOpen();return ValidateAnnotationImage(resourceId,GetResources(documentIndex));}
    private AnnotationImageInfo ValidateAnnotationImage(OfdId id,ResourceCatalog catalog)
    {
        resourceBudget.Visit(1);var resource=catalog.Get(id);if(resource.Descriptor.Kind!=ResourceKind.MultiMedia)throw new InvalidDataException("Image annotation resource must be MultiMedia.");
        var descriptor=resource.Descriptor.ToXml();PathAnnotation.Check(descriptor,"ID Type Format","MediaFile");PathAnnotation.Check(descriptor.RequireElement("MediaFile"),"","",true);var media=catalog.GetMedia(id);
        // Declaration checks precede every cache lookup, including aliases of already decoded bytes.
        if(!media.Type.Equals("Image",StringComparison.OrdinalIgnoreCase)||media.Format is{}format&&!format.Equals("PNG",StringComparison.OrdinalIgnoreCase))throw new NotSupportedException("Image annotations support PNG Image resources only.");
        var path=resource.DataPath??throw new InvalidDataException("Image annotation lacks a MediaFile.");if(annotationImages.TryGetValue(path,out var old))return old;
        const long maximumBytes=32*1024*1024,maximumPixels=8*1024*1024;var remaining=maximumBytes-annotationImageBytes;
        if(remaining<=0||annotationImagePixels>=maximumPixels)throw new InvalidDataException("Reader annotation image byte/pixel budget exhausted.");
        var data=ReadPart(path,Math.Min(16*1024*1024,remaining));annotationImageBytes+=data.Length;
        var decoded=Ofdrw.Imaging.PngImage.Decode(data,(int)Math.Min(4*1024*1024,maximumPixels-annotationImagePixels));annotationImagePixels+=(long)decoded.Width*decoded.Height;
        var result=new AnnotationImageInfo(decoded.Width,decoded.Height,path);annotationImages.Add(path,result);return result;
    }
}
