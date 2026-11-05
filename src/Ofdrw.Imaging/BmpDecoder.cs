using System.Buffers.Binary;

namespace Ofdrw.Imaging;

public sealed record BmpDecodeLimits(int MaxBytes=32*1024*1024,int MaxPixels=4*1024*1024,long MaxWork=64*1024*1024);
public sealed record BmpDecodedImage(int Width,int Height,byte[] Rgba,long WorkUnits);

/// <summary>Managed Windows BMP: 40-byte BITMAPINFOHEADER, BI_RGB, 24-bit BGR or
/// 32-bit BGRX, 16-bit RGB555, or 1/4/8-bit indexed RGBQUAD. Also selected
/// BI_BITFIELDS RGB555/RGB565 (16-bit) and RGB888 (32-bit) masks. Positive width,
/// either row order, DWORD row padding. Reserved bits are ignored; all output is opaque.
/// RLE4/RLE8 accept complete bottom-up rows with encoded/absolute runs and explicit end marker.
/// No RLE deltas/omitted pixels, arbitrary masks, profiles, gaps, trailing bytes, CORE/V4/V5 or alpha extension.</summary>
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
        var compression=U(bytes,30);var masks=compression==3;var rgb565=false;
        var rle=compression==1&&bits==8||compression==2&&bits==4;
        if(!(compression==0&&bits is 1 or 4 or 8 or 16 or 24 or 32||masks&&bits is 16 or 32||rle))throw new NotSupportedException("Only selected classic RGB, bitfield RGB, or RLE4/RLE8 BMP are implemented.");
        if(rle&&signedHeight<0)throw new NotSupportedException("RLE BMP requires bottom-up rows.");
        if(masks)
        {
            if(bytes.Length<66)throw new InvalidDataException("Truncated BMP RGB masks.");
            var red=U(bytes,54);var green=U(bytes,58);var blue=U(bytes,62);
            rgb565=bits==16&&red==0xf800&&green==0x7e0&&blue==0x1f;
            if(!(rgb565||bits==16&&red==0x7c00&&green==0x3e0&&blue==0x1f||bits==32&&red==0xff0000&&green==0xff00&&blue==0xff))throw new NotSupportedException("Only standard RGB555/RGB565/RGB888 BMP masks are supported; arbitrary or alpha masks refuse.");
        }
        var indexed=bits<=8;var colours=0;
        if(indexed)
        {
            var used=U(bytes,46);var maximum=1u<<bits;
            if(used>maximum)throw new InvalidDataException("BMP palette exceeds bit-depth index range.");
            colours=(int)(used==0?maximum:used);
            if(U(bytes,50)>(uint)colours)throw new InvalidDataException("BMP important colour count exceeds palette.");
        }
        else if(U(bytes,46)!=0||U(bytes,50)!=0)throw new NotSupportedException("Direct-colour BMP optimization palettes are unsupported.");
        var pixelOffset=54+(masks?12:colours*4);
        if(U(bytes,10)!=(uint)pixelOffset)throw new NotSupportedException("BMP palette must immediately follow the DIB; gaps or alternate pixel offsets are unsupported.");
        var height=Math.Abs(signedHeight);var pixels=(long)width*height;
        if(pixels>limits.MaxPixels)throw new InvalidDataException("BMP decoded pixel budget exceeded.");
        if(rle)
        {
            if(pixelOffset>bytes.Length||U(bytes,34)!=(uint)(bytes.Length-pixelOffset))throw new InvalidDataException("RLE BMP image size must match its exact payload.");
            var rleWork=bytes.Length*2L+pixels*8;
            if(rleWork>limits.MaxWork)throw new InvalidDataException("BMP decode work budget exceeded.");
            for(var i=0;i<colours;i++)if(bytes[54+i*4+3]!=0)throw new NotSupportedException("BMP RGBQUAD reserved bytes must be zero; palette alpha extensions are unsupported.");
            // Validate all commands, indices and exact coverage before allocating
            // RGBA. Re-run the same checked parser to write without an index copy.
            ParseRle(bytes,pixelOffset,width,height,bits,colours,Span<byte>.Empty);
            var decoded=new byte[checked((int)pixels*4)];
            ParseRle(bytes,pixelOffset,width,height,bits,colours,decoded);
            return new(width,height,decoded,rleWork);
        }
        var stride=(((long)width*bits+31)/32)*4;var size=stride*height;
        if(size+pixelOffset!=bytes.Length||U(bytes,34)!=0&&U(bytes,34)!=size)throw new InvalidDataException("BMP palette/pixel extent or image size does not match payload.");
        // Additional component extraction/scaling is reserved before allocation.
        // This is a bounded processing counter, not exact CPU or process RSS.
        var work=bytes.Length+pixels*(bits==16?12:4);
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
                if(bits==16)
                {
                    var word=BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(src,2));
                    rgba[dst]=(byte)(((word>>(rgb565?11:10))&31)*255/31);
                    rgba[dst+1]=(byte)(((word>>5)&(rgb565?63:31))*255/(rgb565?63:31));
                    rgba[dst+2]=(byte)((word&31)*255/31);rgba[dst+3]=255;
                }
                else{rgba[dst]=bytes[src+2];rgba[dst+1]=bytes[src+1];rgba[dst+2]=bytes[src];rgba[dst+3]=255;}
            }
        }
        return new(width,height,rgba,work);
    }

    private static void ParseRle(ReadOnlySpan<byte> bytes,int cursor,int width,int height,int bits,int colours,Span<byte> rgba)
    {
        var x=0;var y=0;
        while(true)
        {
            if(bytes.Length-cursor<2)throw new InvalidDataException("RLE BMP lacks a complete command/end marker.");
            var count=(int)bytes[cursor++];var value=(int)bytes[cursor++];
            if(count==0&&value==0)
            {
                if(y>=height||x!=width)throw new InvalidDataException("RLE BMP requires a complete row before end-of-line.");
                x=0;y++;continue;
            }
            if(count==0&&value==1)
            {
                if(!((y==height&&x==0)||(y==height-1&&x==width))||cursor!=bytes.Length)
                    throw new InvalidDataException("RLE BMP incomplete image or trailing data.");
                return;
            }
            if(count==0&&value==2)throw new NotSupportedException("RLE BMP deltas and omitted pixels are unsupported.");
            var absolute=count==0;var amount=absolute?value:count;
            if(y>=height||amount>width-x)throw new InvalidDataException("RLE BMP run exceeds its row.");
            var packed=absolute?(bits==8?amount:(amount+1)/2):0;
            var padded=packed+(packed&1);
            if(bytes.Length-cursor<padded)throw new InvalidDataException("Truncated RLE BMP absolute run.");
            if(padded!=packed&&bytes[cursor+packed]!=0)throw new InvalidDataException("RLE BMP absolute padding must be zero.");
            for(var i=0;i<amount;i++)
            {
                var index=absolute?(bits==8?bytes[cursor+i]:(bytes[cursor+i/2]>>(i%2==0?4:0))&15):(bits==8?value:(value>>(i%2==0?4:0))&15);
                if(index>=colours)throw new InvalidDataException("BMP pixel index exceeds the declared palette.");
                if(!rgba.IsEmpty)
                {
                    var src=54+index*4;var dst=((height-1-y)*width+x+i)*4;
                    rgba[dst]=bytes[src+2];rgba[dst+1]=bytes[src+1];rgba[dst+2]=bytes[src];rgba[dst+3]=255;
                }
            }
            x+=amount;cursor+=padded;
        }
    }
}
