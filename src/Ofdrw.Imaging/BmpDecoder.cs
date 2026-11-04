using System.Buffers.Binary;

namespace Ofdrw.Imaging;

public sealed record BmpDecodeLimits(int MaxBytes=32*1024*1024,int MaxPixels=4*1024*1024,long MaxWork=64*1024*1024);
public sealed record BmpDecodedImage(int Width,int Height,byte[] Rgba,long WorkUnits);

/// <summary>Managed Windows BMP: 40-byte BITMAPINFOHEADER, BI_RGB, 24-bit BGR or
/// 32-bit BGRX, or 1/4/8-bit indexed RGBQUAD, positive width, either row order,
/// DWORD row padding. BGRX and palette colours are opaque.
/// No masks, profiles, gaps, trailing bytes, RLE, CORE/V4/V5 or alpha extension.</summary>
public static class BmpDecoder
{
    private static uint U(ReadOnlySpan<byte> bytes,int at)=>BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(at,4));
    public static BmpDecodedImage Decode(ReadOnlySpan<byte> bytes,BmpDecodeLimits? limits=null)
    {
        limits??=new();
        if(limits.MaxBytes<=0||limits.MaxPixels<=0||limits.MaxPixels>4*1024*1024||limits.MaxWork<=0)throw new ArgumentOutOfRangeException(nameof(limits));
        if(bytes.Length>limits.MaxBytes)throw new InvalidDataException("BMP input byte budget exceeded.");
        if(bytes.Length<54||bytes[0]!='B'||bytes[1]!='M')throw new InvalidDataException("Invalid or truncated BMP header.");
        // All length calculations use wide integers, before allocation or pixel traversal.
        if(U(bytes,2)!=(uint)bytes.Length||BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(6,4))!=0)throw new InvalidDataException("Invalid BMP file size or reserved fields.");
        if(U(bytes,14)!=40)throw new NotSupportedException("Only BMP BITMAPINFOHEADER (40 bytes) is implemented.");
        var width=BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(18,4));var signedHeight=BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(22,4));
        if(width<=0||signedHeight==0||signedHeight==int.MinValue||BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(26,2))!=1)throw new InvalidDataException("Invalid BMP dimensions or planes.");
        var bits=BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(28,2));
        if(bits is not(1 or 4 or 8 or 24 or 32)||U(bytes,30)!=0)throw new NotSupportedException("Only uncompressed 1/4/8-bit indexed, 24-bit BGR and opaque 32-bit BGRX BMP are implemented.");
        var indexed=bits<=8;var colours=0;
        if(indexed)
        {
            var used=U(bytes,46);var maximum=1u<<bits;
            if(used>maximum)throw new InvalidDataException("BMP palette exceeds bit-depth index range.");
            colours=(int)(used==0?maximum:used);
            if(U(bytes,50)>(uint)colours)throw new InvalidDataException("BMP important colour count exceeds palette.");
        }
        else if(U(bytes,46)!=0||U(bytes,50)!=0)throw new NotSupportedException("Direct-colour BMP optimization palettes are unsupported.");
        var pixelOffset=54+colours*4;
        if(U(bytes,10)!=(uint)pixelOffset)throw new NotSupportedException("BMP palette must immediately follow the DIB; gaps or alternate pixel offsets are unsupported.");
        var height=Math.Abs(signedHeight);var pixels=(long)width*height;
        if(pixels>limits.MaxPixels)throw new InvalidDataException("BMP decoded pixel budget exceeded.");
        var stride=(((long)width*bits+31)/32)*4;var size=stride*height;
        if(size+pixelOffset!=bytes.Length||U(bytes,34)!=0&&U(bytes,34)!=size)throw new InvalidDataException("BMP palette/pixel extent or image size does not match payload.");
        var work=bytes.Length+pixels*4;
        if(work>limits.MaxWork)throw new InvalidDataException("BMP decode work budget exceeded.");
        for(var i=0;i<colours;i++)if(bytes[54+i*4+3]!=0)throw new NotSupportedException("BMP RGBQUAD reserved bytes must be zero; palette alpha extensions are unsupported.");
        var rgba=new byte[checked((int)pixels*4)];var step=bits/8;
        for(var y=0;y<height;y++)
        {
            var row=pixelOffset+(int)(stride*(signedHeight>0?height-1-y:y));
            for(var x=0;x<width;x++)
            {
                var src=row+x*step;var dst=(y*width+x)*4;
                if(indexed)
                {
                    var index=bits==8?bytes[row+x]:(bytes[row+x*bits/8]>>(8-bits-(x*bits&7)))&((1<<bits)-1);
                    if(index>=colours)throw new InvalidDataException("BMP pixel index exceeds the declared palette.");
                    src=54+index*4;
                }
                rgba[dst]=bytes[src+2];rgba[dst+1]=bytes[src+1];rgba[dst+2]=bytes[src];rgba[dst+3]=255;
            }
        }
        return new(width,height,rgba,work);
    }
}
