using Ofdrw.Core;

namespace Ofdrw.Tool;

/// <summary>Explicit policy for an existing ImageObject ImageMask. No inferred/drop/resampling policy.</summary>
public enum ImageReplacementMaskMode { Reject, PreserveBinary }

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
    /// remain in the normal page-composition pipeline. This overload refuses explicit ImageMask; PNG alpha is supported.
    /// Not redaction; original bytes may remain.
    /// Templates/Composite interiors and mixed pieces require materialize/reopen first.
    /// Failed calls consume the image attempt allowance, and failed decodes consume input allowance.</summary>
    public OfdEditor ReplaceImage(int number,OfdId objectId,ReadOnlySpan<byte> image)
        => ReplaceImage(number,objectId,image,ImageReplacementMaskMode.Reject);

    /// <summary>PreserveBinary requires an existing, same-size, opaque black/white PNG mask.
    /// Retains its resource reference/bytes; validates the new PNG/JPEG and mask together.
    /// Mask reads count against the cumulative attempted encoded-byte budget, even on failure.
    /// No soft mask, resampling, implicit fallback or redaction.</summary>
    public OfdEditor ReplaceImage(int number,OfdId objectId,ReadOnlySpan<byte> image,ImageReplacementMaskMode maskMode)
    {
        if(imageAttempts>=limits.MaxReplacementImageAttempts)throw new InvalidDataException("Image replacement attempt limit exceeded.");imageAttempts++;
        if(operations>=limits.MaxOperations)throw new InvalidDataException("Editor operation limit exceeded.");
        if(!Enum.IsDefined(maskMode))throw new ArgumentOutOfRangeException(nameof(maskMode));
        var selected=SelectObject(number,objectId);if(selected.Object.Kind!="ImageObject")throw new NotSupportedException("Image replacement requires a direct ImageObject.");
        if(selected.Object.Substitution!=null)throw new NotSupportedException("Object image replacement with Substitution needs an explicit alternate editing policy.");
        var mask=selected.Object.ImageMask;
        if(mask!=null&&maskMode==ImageReplacementMaskMode.Reject)throw new NotSupportedException("Object replacement with ImageMask requires explicit PreserveBinary; no mask is silently dropped.");
        if(mask==null&&maskMode==ImageReplacementMaskMode.PreserveBinary)throw new ArgumentException("PreserveBinary requires an existing ImageMask.",nameof(maskMode));
        var composition=Composition(selected.Page);if(composition.Pieces.Count!=1)throw new NotSupportedException("Image selection on mixed pieces requires Build/reopen first.");
        if(image.Length<1||image.Length>limits.MaxReplacementImageBytes||image.Length>limits.MaxReplacementImageBytesTotal-imageAttemptBytes)throw new InvalidDataException("Replacement image input budget exceeded.");imageAttemptBytes+=image.Length;
        if(image.Length>limits.MaxReplacementImageBytesTotal-imageAcceptedBytes)throw new InvalidDataException("Replacement image retained byte budget exceeded.");
        string format;int width,height;
        if(mask is{}maskId)
        {
            var source=selected.Page.Reader;var resources=source.GetPageResources(selected.Page.Number,selected.Page.Document);
            var media=resources.GetMedia(maskId);
            if(!media.Type.Equals("Image",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("ImageMask must reference an image resource.");
            Ofdrw.Imaging.EncodedImageFormat.Validate(Ofdrw.Imaging.EncodedImageFormat.Normalize(media.Format),"PNG");
            var path=resources.Get(maskId).DataPath??throw new InvalidDataException("ImageMask requires embedded bytes.");
            var length=source.GetPartLength(path);
            if(length<1||length>limits.MaxReplacementImageBytes||length>limits.MaxReplacementImageBytesTotal-imageAttemptBytes)throw new InvalidDataException("Replacement mask input budget exceeded.");
            imageAttemptBytes+=length;
            var bytes=source.ReadPart(path,limits.MaxReplacementImageBytes);
            var decoded=Ofdrw.Imaging.BinaryImageMaskDecoder.Decode(image,bytes,new(MaxBytes:limits.MaxReplacementImageBytes,MaxPixels:limits.MaxReplacementImagePixels,MaxWork:64*1024*1024));
            format=decoded.SourceFormat;width=decoded.Image.Width;height=decoded.Image.Height;
        }
        else if(image.StartsWith(new byte[]{255,216}))
        {var d=Ofdrw.Imaging.JpegDecoder.Decode(image,new(MaxBytes:limits.MaxReplacementImageBytes,MaxPixels:limits.MaxReplacementImagePixels,MaxCoefficientBytes:32*1024*1024,MaxWork:32*1024*1024));format="JPEG";width=d.Width;height=d.Height;}
        else{var d=Ofdrw.Imaging.PngImage.Decode(image,limits.MaxReplacementImagePixels);format="PNG";width=d.Width;height=d.Height;}
        var value=new ObjectImageReplacement(image.ToArray(),format,width,height);var changed=composition.ReplaceImage(selected.Ordinal,value);
        ApplyComposition(selected.Index,selected.Page,changed,selected.Count+1);imageAcceptedBytes+=image.Length;return this;
    }
}
