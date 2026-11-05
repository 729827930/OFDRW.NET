using Ofdrw.Core;

namespace Ofdrw.Tool;

internal sealed record ObjectImageReplacement(byte[] Bytes,string Format,int Width,int Height);

public sealed partial class OfdEditor
{
    private int imageAttempts;
    private long imageAttemptBytes,imageAcceptedBytes;
    private static void ValidateImageLimits(EditLimits limits)
    {
        if(limits.MaxReplacementImageBytes is<1 or>8*1024*1024||limits.MaxReplacementImagePixels is<1 or>4*1024*1024||limits.MaxReplacementImageAttempts is<1 or>32||limits.MaxReplacementImageBytesTotal is<1 or>32L*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
    }
    /// <summary>Replace one original direct host ImageObject's resource with private PNG/JPEG bytes.
    /// Other uses of the old resource retain it. Existing geometry, clips and appearance
    /// remain in the normal page-composition pipeline. Explicit ImageMask is refused; PNG alpha is supported.
    /// Not redaction; original bytes may remain.
    /// Templates/Composite interiors and mixed pieces require materialize/reopen first.
    /// Failed calls consume the image attempt allowance, and failed decodes consume input allowance.</summary>
    public OfdEditor ReplaceImage(int number,OfdId objectId,ReadOnlySpan<byte> image)
    {
        if(imageAttempts>=limits.MaxReplacementImageAttempts)throw new InvalidDataException("Image replacement attempt limit exceeded.");imageAttempts++;
        if(operations>=limits.MaxOperations)throw new InvalidDataException("Editor operation limit exceeded.");
        var selected=SelectObject(number,objectId);if(selected.Object.Kind!="ImageObject")throw new NotSupportedException("Image replacement requires a direct ImageObject.");
        if(selected.Object.Substitution!=null)throw new NotSupportedException("Object image replacement with Substitution needs an explicit alternate editing policy.");
        if(selected.Object.ToXml().Attribute("ImageMask")!=null)throw new NotSupportedException("Object replacement with an explicit ImageMask is not supported; no mask is silently dropped.");
        var composition=Composition(selected.Page);if(composition.Pieces.Count!=1)throw new NotSupportedException("Image selection on mixed pieces requires Build/reopen first.");
        if(image.Length<1||image.Length>limits.MaxReplacementImageBytes||image.Length>limits.MaxReplacementImageBytesTotal-imageAttemptBytes)throw new InvalidDataException("Replacement image input budget exceeded.");imageAttemptBytes+=image.Length;
        if(image.Length>limits.MaxReplacementImageBytesTotal-imageAcceptedBytes)throw new InvalidDataException("Replacement image retained byte budget exceeded.");
        string format;int width,height;
        if(image.StartsWith(new byte[]{255,216}))
        {var d=Ofdrw.Imaging.JpegDecoder.Decode(image,new(MaxBytes:limits.MaxReplacementImageBytes,MaxPixels:limits.MaxReplacementImagePixels,MaxCoefficientBytes:32*1024*1024,MaxWork:32*1024*1024));format="JPEG";width=d.Width;height=d.Height;}
        else{var d=Ofdrw.Imaging.PngImage.Decode(image,limits.MaxReplacementImagePixels);format="PNG";width=d.Width;height=d.Height;}
        var value=new ObjectImageReplacement(image.ToArray(),format,width,height);var changed=composition.ReplaceImage(selected.Ordinal,value);
        ApplyComposition(selected.Index,selected.Page,changed,selected.Count+1);imageAcceptedBytes+=image.Length;return this;
    }
}
