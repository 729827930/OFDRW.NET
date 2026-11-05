using System.Buffers.Binary;

namespace Ofdrw.Imaging;

public sealed record BinaryImageMaskLimits(int MaxBytes=16*1024*1024,int MaxPixels=4*1024*1024,long MaxWork=128*1024*1024);
public sealed record BinaryMaskedImage(PngImage Image,string SourceFormat,long WorkUnits)
{
    /// <summary>Source, mask and result buffers, conservatively charged even when scratch is released.</summary>
    public long DecodedPixels => 3L*Image.Width*Image.Height;
}

/// <summary>Same-size binary PNG mask: opaque white retains the source RGBA, black clears it.
/// PNG/JPEG source only. No resampling, soft/colour mask, replacement image or colour guessing.</summary>
public static class BinaryImageMaskDecoder
{
    public static BinaryMaskedImage Decode(ReadOnlySpan<byte> source,ReadOnlySpan<byte> mask,BinaryImageMaskLimits? limits=null)
    {
        var l=limits??new();
        if(l.MaxBytes is<1 or>16*1024*1024||l.MaxPixels is<1 or>4*1024*1024||l.MaxWork<=0)throw new ArgumentOutOfRangeException(nameof(limits));
        if(source.Length>l.MaxBytes||mask.Length>l.MaxBytes)throw new InvalidDataException("Masked-image encoded byte limit exceeded.");
        long work=0;
        void Charge(long n){if(n<0||n>l.MaxWork-work)throw new InvalidDataException("Masked-image decode work budget exceeded.");work+=n;}
        Charge(8L*(source.Length+mask.Length));
        var format=EncodedImageFormat.Detect(source);
        if(format is not("PNG"or"JPEG"))throw new NotSupportedException("ImageMask requires PNG/JPEG source and a binary PNG mask.");
        var (mw,mh)=PngSize(mask);
        if(mask[24]>8)throw new NotSupportedException("Binary ImageMask does not accept16-bit masks.");
        int width,height;
        if(format=="PNG")(width,height)=PngSize(source);
        else{var info=JpegImageInfo.Read(source);width=info.Width;height=info.Height;}
        if(width!=mw||height!=mh)throw new InvalidDataException("ImageMask dimensions must exactly match the source; no resampling.");
        var pixels=(long)width*height;
        if(pixels>l.MaxPixels)throw new InvalidDataException("Masked-image pixel limit exceeded.");
        // Reserve before decoding/validating/copying the three pixel buffers.
        Charge(12*pixels);
        PngImage image;
        if(format=="PNG")image=PngImage.Decode(source,l.MaxPixels);
        else
        {
            var available=l.MaxWork-work;if(available<=0)throw new InvalidDataException("Masked-image JPEG work budget exhausted.");
            var jpeg=JpegDecoder.Decode(source,new(MaxBytes:l.MaxBytes,MaxPixels:l.MaxPixels,MaxCoefficientBytes:32*1024*1024,MaxWork:available));Charge(jpeg.WorkUnits);image=new(jpeg.Width,jpeg.Height,jpeg.Rgba);
        }
        var binary=PngImage.Decode(mask,l.MaxPixels);
        for(var i=0;i<binary.Rgba.Length;i+=4)
        {
            var v=binary.Rgba[i];
            if(v is not(0 or 255)||binary.Rgba[i+1]!=v||binary.Rgba[i+2]!=v||binary.Rgba[i+3]!=255)
                throw new NotSupportedException("ImageMask must contain only opaque exact black/white pixels.");
        }
        return new(ImageMaskOperations.ApplyMask(image,binary,l.MaxPixels),format,work);
    }
    private static (int Width,int Height) PngSize(ReadOnlySpan<byte> bytes)
    {
        if(bytes.Length<33||!bytes[..8].SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||BinaryPrimitives.ReadUInt32BigEndian(bytes[8..])!=13||!bytes.Slice(12,4).SequenceEqual("IHDR"u8))
            throw new NotSupportedException("ImageMask inputs require an ordinary PNG IHDR.");
        var w=BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]);var h=BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]);
        if(w==0||h==0||w>int.MaxValue||h>int.MaxValue)throw new InvalidDataException("Invalid masked-image PNG dimensions.");
        return((int)w,(int)h);
    }
}
