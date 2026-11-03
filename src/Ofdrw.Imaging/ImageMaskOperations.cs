namespace Ofdrw.Imaging;

/// <summary>Bounded pixel subset of pinned reader ImageUtils. These explicit operations
/// create independent RGBA buffers, never edit the input or claim document redaction.
/// No encoding, colour management, resampling, JBIG2 or image metadata preservation.</summary>
public static class ImageMaskOperations
{
    public const int MaxPixels=4*1024*1024;
    /// <summary>Original integer luminance approximation, without floating rounding.</summary>
    public static int Gray(byte red,byte green,byte blue)=>(red*19595+green*38469+blue*7472)>>16;
    private static void Validate(PngImage image,int maxPixels)
    {
        if(maxPixels is<1 or>MaxPixels)throw new ArgumentOutOfRangeException(nameof(maxPixels));
        ArgumentNullException.ThrowIfNull(image);ArgumentNullException.ThrowIfNull(image.Rgba);
        var pixels=(long)image.Width*image.Height;
        if(image.Width<=0||image.Height<=0||pixels>maxPixels||image.Rgba.LongLength!=pixels*4)
            throw new InvalidDataException("RGBA dimensions, pixel bound or exact buffer length are invalid.");
    }
    /// <summary>Keep source RGBA when integer(maskRGBsum/3)>244; otherwise write RGBA0.
    /// Mask alpha is deliberately ignored, matching ImageUtils.renderMask. Different
    /// dimensions return an independent, unchanged source pixel copy (no resampling).
    /// Each input is at most maxPixels; combined input is at most twice that bound.</summary>
    public static PngImage ApplyMask(PngImage image,PngImage mask,int maxPixels=MaxPixels)
    {
        Validate(image,maxPixels);Validate(mask,maxPixels);
        if(image.Width!=mask.Width||image.Height!=mask.Height)return new(image.Width,image.Height,image.Rgba.ToArray());
        var output=new byte[image.Rgba.Length];
        for(var at=0;at<output.Length;at+=4)
            if((mask.Rgba[at]+mask.Rgba[at+1]+mask.Rgba[at+2])/3>244)
                image.Rgba.AsSpan(at,4).CopyTo(output.AsSpan(at,4));
        return new(image.Width,image.Height,output);
    }
    /// <summary>Keep original RGBA only when Gray(B,G,R)&lt;threshold; equality clears.
    /// B/R swap intentionally preserves pinned ImageUtils.renderMask's getRGB extraction.
    /// Threshold is explicitly0..255. Output owns all pixels, including the empty result.
    /// Alpha of retained pixels is unchanged; removed pixels have all four channels0.</summary>
    public static PngImage ClearWhiteBackground(PngImage image,int threshold=245,int maxPixels=MaxPixels)
    {
        if(threshold is<0 or>255)throw new ArgumentOutOfRangeException(nameof(threshold));
        Validate(image,maxPixels);var output=new byte[image.Rgba.Length];
        for(var at=0;at<output.Length;at+=4)
            if(Gray(image.Rgba[at+2],image.Rgba[at+1],image.Rgba[at])<threshold)
                image.Rgba.AsSpan(at,4).CopyTo(output.AsSpan(at,4));
        return new(image.Width,image.Height,output);
    }
}
