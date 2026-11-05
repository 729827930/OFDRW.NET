using System.Buffers.Binary;

namespace Ofdrw.Imaging;

/// <summary>Decoded upright pixels plus original encoded-frame metadata. SourceInfo dimensions precede orientation.</summary>
public sealed record JpegOrientedImage(int Width,int Height,byte[] Rgba,long WorkUnits,int Orientation,JpegImageInfo SourceInfo);

/// <summary>Explicit bounded EXIF IFD0 pixel permutation on the existing managed JPEG decoder.
/// No resampling, metadata-DPI, thumbnails, XMP orientation or privacy/redaction guarantee.</summary>
public static class JpegExifDecoder
{
    public static JpegOrientedImage Decode(ReadOnlySpan<byte> bytes,JpegDecodeLimits? limits=null)
    {
        limits??=new();
        if(limits.MaxBytes<=0||limits.MaxPixels<=0||limits.MaxCoefficientBytes<=0||limits.MaxWork<=0||limits.MaxScans<=0)throw new ArgumentOutOfRangeException(nameof(limits));
        if(bytes.Length>limits.MaxBytes)throw new InvalidDataException("JPEG orientation input byte limit exceeded.");
        // Processing units, not an exact CPU/RSS claim. Reserve the extra full marker/metadata scan,
        // bounded directory entries and optional private input copy before doing any of them.
        var metadataWork=checked(bytes.Length*8L+65536);
        if(metadataWork>=limits.MaxWork)throw new InvalidDataException("JPEG orientation metadata work limit exceeded before scan.");
        var m=JpegImageInfo.ReadForOrientation(bytes);var pixels=(long)m.Info.Width*m.Info.Height;
        if(pixels>limits.MaxPixels)throw new InvalidDataException("JPEG orientation pixel limit exceeded before decode.");
        var permutationWork=m.Orientation==1?0:pixels*8;
        if(permutationWork>=limits.MaxWork-metadataWork)throw new InvalidDataException("JPEG orientation permutation work limit exceeded before decode.");
        byte[]? neutral=null;
        if(m.Orientation!=1)
        {
            // Only this private validated tag is neutralized for the unchanged decoder. It is never
            // exposed/stored as JPEG. Original caller bytes and other EXIF rejection rules stay intact.
            neutral=bytes.ToArray();if(m.Little)BinaryPrimitives.WriteUInt16LittleEndian(neutral.AsSpan(m.ValueOffset),1);else BinaryPrimitives.WriteUInt16BigEndian(neutral.AsSpan(m.ValueOffset),1);
        }
        var d=JpegDecoder.Decode(neutral is null?bytes:neutral,limits with{MaxWork=limits.MaxWork-metadataWork-permutationWork});
        var work=metadataWork+permutationWork+d.WorkUnits;
        if(m.Orientation==1)return new(d.Width,d.Height,d.Rgba,work,1,m.Info);
        var width=m.Orientation>=5?d.Height:d.Width;var height=m.Orientation>=5?d.Width:d.Height;var rgba=new byte[d.Rgba.Length];
        for(var y=0;y<d.Height;y++)for(var x=0;x<d.Width;x++)
        {
            var(xx,yy)=m.Orientation switch{2=>(d.Width-1-x,y),3=>(d.Width-1-x,d.Height-1-y),4=>(x,d.Height-1-y),5=>(y,x),6=>(d.Height-1-y,x),7=>(d.Height-1-y,d.Width-1-x),8=>(y,d.Width-1-x),_=>throw new InvalidDataException("Invalid validated JPEG orientation.")};
            d.Rgba.AsSpan((y*d.Width+x)*4,4).CopyTo(rgba.AsSpan((yy*width+xx)*4,4));
        }
        return new(width,height,rgba,work,m.Orientation,m.Info);
    }
}
