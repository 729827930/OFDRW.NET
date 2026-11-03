using System.Buffers.Binary;

namespace Ofdrw.Imaging;

public sealed record BmpEncodeLimits(int MaxPixels=4*1024*1024,int MaxOutputBytes=32*1024*1024,long MaxWork=64*1024*1024);

/// <summary>Opaque RGB8 to Windows BMP BITMAPINFOHEADER40, BI_RGB24, bottom-up BGR,
/// DWORD rows with zero padding. No alpha, palette, RLE, ICC, profile or quantization.</summary>
public static class BmpEncoder
{
    public static byte[] EncodeRgb(int width,int height,ReadOnlySpan<byte> rgb,int pixelsPerMeter=0,BmpEncodeLimits? limits=null)
    {
        var l=limits??new();if(l.MaxPixels is<1 or>4*1024*1024||l.MaxOutputBytes is<1 or>32*1024*1024||l.MaxWork is<1 or>64*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        if(width<1||height<1||pixelsPerMeter<0)throw new ArgumentOutOfRangeException(nameof(width),"Positive BMP dimensions and nonnegative density required.");
        var pixels=(long)width*height;if(pixels>l.MaxPixels)throw new InvalidDataException("BMP encode pixel budget exceeded.");
        if(pixels*3!=rgb.Length)throw new ArgumentException("BMP requires exactly width*height*3 RGB bytes.",nameof(rgb));
        var stride=((long)width*3+3)&~3L;var image=stride*height;var length=54+image;
        if(length>l.MaxOutputBytes||length+rgb.Length>l.MaxWork)throw new InvalidDataException("BMP encode output/work budget exceeded before allocation.");
        var output=new byte[(int)length];output[0]=(byte)'B';output[1]=(byte)'M';
        void U(int at,uint value)=>BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(at,4),value);
        void S(int at,ushort value)=>BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(at,2),value);
        U(2,(uint)length);U(10,54);U(14,40);U(18,(uint)width);U(22,(uint)height);S(26,1);S(28,24);U(34,(uint)image);U(38,(uint)pixelsPerMeter);U(42,(uint)pixelsPerMeter);
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {var src=(y*width+x)*3;var dst=54+(int)((height-1-y)*stride)+x*3;output[dst]=rgb[src+2];output[dst+1]=rgb[src+1];output[dst+2]=rgb[src];}
        return output;
    }
}
