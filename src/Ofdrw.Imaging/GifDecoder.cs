namespace Ofdrw.Imaging;

public sealed record GifDecodeLimits(int MaxBytes=32*1024*1024,int MaxPixels=4*1024*1024,long MaxWork=64*1024*1024,int MaxSubBlocks=65536);
public sealed record GifDecodedImage(int Width,int Height,byte[] Rgba,long WorkUnits);

/// <summary>Managed bounded GIF87a/89a: exactly one complete-canvas palette image,
/// global/local palette, optional noninteractive transparency, interlace and LZW.
/// Animation, partial canvases, nonzero aspect, plain text and application extensions
/// are refused. Invisible pixels retain palette RGB and alpha0. No first-frame fallback.</summary>
public static class GifDecoder
{
    public static GifDecodedImage Decode(ReadOnlySpan<byte> bytes,GifDecodeLimits? limits=null)
    {
        limits??=new();
        if(limits.MaxBytes<=0||limits.MaxBytes>32*1024*1024||limits.MaxPixels<=0||limits.MaxPixels>4*1024*1024||limits.MaxWork<=0||limits.MaxSubBlocks<=0||limits.MaxSubBlocks>65536)throw new ArgumentOutOfRangeException(nameof(limits));
        if(bytes.Length>limits.MaxBytes)throw new InvalidDataException("GIF input byte budget exceeded.");
        if(bytes.Length<14||!bytes[..6].SequenceEqual("GIF87a"u8)&&!bytes[..6].SequenceEqual("GIF89a"u8))throw new InvalidDataException("Invalid or truncated GIF header.");
        var modern=bytes[4]=='9';var at=6;long work=0;Charge(ref work,bytes.Length,limits.MaxWork);
        var width=Word(bytes,ref at);var height=Word(bytes,ref at);var pixels=(long)width*height;
        if(width==0||height==0||pixels>limits.MaxPixels)throw new InvalidDataException("GIF dimensions or pixel budget invalid.");
        var packed=Read(bytes,ref at);var background=Read(bytes,ref at);var aspect=Read(bytes,ref at);
        if(aspect!=0)throw new NotSupportedException("Non-square GIF pixel aspect is unsupported.");
        if(!modern&&(packed&8)!=0)throw new InvalidDataException("GIF87a reserved screen flag.");
        byte[]? global=(packed&128)!=0?Palette(bytes,ref at,1<<((packed&7)+1)):null;
        if(global!=null&&background>=global.Length/3)throw new InvalidDataException("GIF global background index exceeds its palette.");
        byte[]? compressed=null;byte[]? palette=null;var minimum=0;var interlaced=false;var transparent=-1;var control=false;var image=false;var blocks=0;var terminated=false;
        while(at<bytes.Length)
        {
            var marker=Read(bytes,ref at);
            if(marker==0x3b)
            {if(!image||control||at!=bytes.Length)throw new InvalidDataException("GIF requires one image, no pending control and exact final trailer.");terminated=true;break;}
            if(marker==0x21)
            {
                if(!modern)throw new NotSupportedException("GIF87a extensions requiring89a are unsupported.");
                var label=Read(bytes,ref at);
                if(label==0xf9)
                {
                    if(image||control)throw new NotSupportedException("Duplicate or trailing GIF graphic control is unsupported.");
                    if(Read(bytes,ref at)!=4)throw new InvalidDataException("GIF graphic control size must be4.");
                    var flags=Read(bytes,ref at);_=Word(bytes,ref at);var index=Read(bytes,ref at);
                    if((flags&0xe0)!=0)throw new InvalidDataException("GIF graphic control reserved flags.");
                    if((flags&2)!=0||((flags>>2)&7)>1)throw new NotSupportedException("Interactive or restoring GIF graphic control is unsupported.");
                    if(Read(bytes,ref at)!=0)throw new InvalidDataException("Missing GIF graphic control terminator.");
                    transparent=(flags&1)!=0?index:-1;control=true;
                }
                else if(label==0xfe){_=SubBlocks(bytes,ref at,ref blocks,limits,false);}
                else throw new NotSupportedException("GIF application, plain-text and unknown extensions are unsupported.");
                continue;
            }
            if(marker!=0x2c)throw new InvalidDataException("Unknown GIF block marker.");
            if(image)throw new NotSupportedException("Animated or multiple-frame GIF is unsupported; no first-frame fallback.");
            var left=Word(bytes,ref at);var top=Word(bytes,ref at);var iw=Word(bytes,ref at);var ih=Word(bytes,ref at);var flagsImage=Read(bytes,ref at);
            if(left!=0||top!=0||iw!=width||ih!=height)throw new NotSupportedException("Only a complete GIF logical canvas is supported.");
            if((flagsImage&0x18)!=0||!modern&&(flagsImage&0x20)!=0)throw new InvalidDataException("GIF image reserved flags.");
            interlaced=(flagsImage&0x40)!=0;palette=(flagsImage&128)!=0?Palette(bytes,ref at,1<<((flagsImage&7)+1)):global;
            if(palette==null)throw new InvalidDataException("GIF image requires a local or global palette.");
            if(transparent>=palette.Length/3)throw new InvalidDataException("GIF transparent index exceeds selected palette.");
            minimum=Read(bytes,ref at);if(minimum is <2 or >8)throw new InvalidDataException("GIF LZW minimum code size must be2..8.");
            compressed=SubBlocks(bytes,ref at,ref blocks,limits,true);image=true;control=false;
        }
        if(!terminated||compressed==null||palette==null)throw new InvalidDataException("Truncated GIF image/trailer.");
        // All blocks are validated before output allocation or LZW traversal.
        Charge(ref work,pixels*5,limits.MaxWork);var rgba=new byte[checked((int)pixels*4)];var prefix=new int[4096];var suffix=new byte[4096];var stack=new byte[4096];
        var clear=1<<minimum;var eoi=clear+1;var next=clear+2;var size=minimum+1;var previous=-1;var bit=0;var output=0;var row=0;var x=0;var pass=0;var first=true;var ended=false;
        for(var i=0;i<clear;i++)suffix[i]=(byte)i;
        int[] starts=[0,4,2,1];int[] steps=[8,8,4,2];
        while(true)
        {
            Charge(ref work,size+1,limits.MaxWork);if((long)bit+size>(long)compressed.Length*8)throw new InvalidDataException("Truncated GIF LZW code or missing end code.");
            var code=0;for(var b=0;b<size;b++){code|=((compressed[(bit+b)>>3]>>((bit+b)&7))&1)<<b;}bit+=size;
            if(first&&code!=clear)throw new InvalidDataException("GIF LZW must start with a clear code.");first=false;
            if(code==clear){next=clear+2;size=minimum+1;previous=-1;continue;}
            if(code==eoi){if(output!=pixels||(bit+7)/8!=compressed.Length)throw new InvalidDataException("GIF output length or trailing LZW payload mismatch.");ended=true;break;}
            if(code>next||code==next&&previous<0||code>=4096)throw new InvalidDataException("Invalid GIF LZW dictionary code.");
            var current=code;var count=0;var special=code==next;
            if(special)current=previous;
            while(current>=clear)
            {
                Charge(ref work,1,limits.MaxWork);
                if(current<clear+2||current>=next||count>=4095||prefix[current]>=current)throw new InvalidDataException("Invalid or cyclic GIF dictionary chain.");
                stack[count++]=suffix[current];current=prefix[current];
            }
            if(current<0||current>=clear)throw new InvalidDataException("Invalid GIF literal.");
            var leading=(byte)current;stack[count++]=leading;
            var emitted=count+(special?1:0);if((long)output+emitted>pixels)throw new InvalidDataException("GIF LZW output exceeds declared pixels.");
            for(var j=count-1;j>=-1;j--)
            {
                if(j<0&&!special)break;var index=j>=0?stack[j]:leading;
                if(index>=palette.Length/3)throw new InvalidDataException("GIF decoded index exceeds selected palette.");
                var target=(row*width+x)*4;rgba[target]=palette[index*3];rgba[target+1]=palette[index*3+1];rgba[target+2]=palette[index*3+2];rgba[target+3]=index==transparent?(byte)0:(byte)255;output++;
                if(++x==width)
                {
                    x=0;if(!interlaced)row++;
                    else{row+=steps[pass];while(row>=height&&pass<3){pass++;row=starts[pass];}}
                }
            }
            if(previous>=0&&next<4096)
            {prefix[next]=previous;suffix[next]=leading;next++;if(next==1<<size&&size<12)size++;}
            previous=code;
        }
        if(!ended)throw new InvalidDataException("Missing GIF end code.");return new(width,height,rgba,work);
    }
    private static void Charge(ref long work,long units,long limit)
    {if(units<0||units>limit-work)throw new InvalidDataException("GIF decode work budget exceeded.");work+=units;}
    private static byte Read(ReadOnlySpan<byte> bytes,ref int at)
    {if(at>=bytes.Length)throw new InvalidDataException("Truncated GIF block.");return bytes[at++];}
    private static int Word(ReadOnlySpan<byte> bytes,ref int at)
    {var lo=Read(bytes,ref at);return lo|(Read(bytes,ref at)<<8);}
    private static byte[] Palette(ReadOnlySpan<byte> bytes,ref int at,int count)
    {var size=count*3;if(size>bytes.Length-at)throw new InvalidDataException("Truncated GIF palette.");var table=bytes.Slice(at,size).ToArray();at+=size;return table;}
    private static byte[] SubBlocks(ReadOnlySpan<byte> bytes,ref int at,ref int blocks,GifDecodeLimits limits,bool retain)
    {
        using var data=retain?new MemoryStream():null;
        while(true)
        {
            var length=Read(bytes,ref at);if(length==0)break;
            if(++blocks>limits.MaxSubBlocks)throw new InvalidDataException("GIF sub-block count budget exceeded.");
            if(length>bytes.Length-at)throw new InvalidDataException("Truncated GIF sub-block.");
            if(retain)data!.Write(bytes.Slice(at,length));at+=length;
        }
        return data?.ToArray()??[];
    }
}
