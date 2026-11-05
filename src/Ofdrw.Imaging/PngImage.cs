using System.Buffers.Binary;
using System.IO.Compression;

namespace Ofdrw.Imaging;

/// <summary>Bounded non-interlaced/Adam7 PNG: 1/2/4/8-bit gray/indexed and8/16-bit gray/RGB with optional alpha.16-bit samples reduce by high byte. Explicit sRGB with canonical companions is accepted without sample conversion; bounded RGB matrix/TRC ICC conversion; no general color management.</summary>
public sealed partial record PngImage(int Width, int Height, byte[] Rgba)
{
    public static PngImage Decode(ReadOnlySpan<byte> bytes,int maxPixels=4*1024*1024)
    {
        if(maxPixels is <1 or >4*1024*1024)throw new ArgumentOutOfRangeException(nameof(maxPixels));
        if(bytes.Length>32*1024*1024 || bytes.Length<8 || !bytes[..8].SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))throw new NotSupportedException("Only bounded PNG images are supported.");
        var at=8;var width=0;var height=0;var channels=0;var depth=0;var type=-1;var interlace=0;var done=false;var dataStarted=false;var dataEnded=false;var srgb=false;var gamma=false;var chroma=false;var canonicalGamma=true;var canonicalChroma=true;IccRgbProfile? profile=null;byte[]? palette=null;byte[]? transparency=null;
        using var compressed=new MemoryStream();
        while(at<bytes.Length)
        {
            if(bytes.Length-at<12)throw new InvalidDataException("Truncated PNG chunk.");var size=BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);if(size>int.MaxValue || size>bytes.Length-at-12)throw new InvalidDataException("Invalid PNG chunk extent.");var length=(int)size;var tag=bytes.Slice(at+4,4);var data=bytes.Slice(at+8,length);var crc=BinaryPrimitives.ReadUInt32BigEndian(bytes[(at+8+length)..]);
            if(Crc(bytes.Slice(at+4,length+4))!=crc)throw new InvalidDataException("PNG chunk CRC mismatch.");var name=System.Text.Encoding.ASCII.GetString(tag);at+=length+12;
            if(width==0 && name!="IHDR")throw new InvalidDataException("PNG IHDR must be first.");
            if(dataStarted && name!="IDAT")dataEnded=true;
            switch(name)
            {
                case "IHDR":
                    if(width!=0 || length!=13)throw new InvalidDataException("Invalid/duplicate PNG IHDR.");
                    var w=BinaryPrimitives.ReadUInt32BigEndian(data);var h=BinaryPrimitives.ReadUInt32BigEndian(data[4..]);if(w==0||h==0||w>4*1024*1024||h>4*1024*1024||(long)w*h>maxPixels)throw new InvalidDataException("PNG pixel limit exceeded.");width=(int)w;height=(int)h;type=data[9];
                    depth=data[8];interlace=data[12];if(data[10]!=0||data[11]!=0||interlace>1)throw new NotSupportedException("PNG requires standard compression/filter and interlace0 or Adam7.");
                    channels=type switch{0=>1,2=>3,3=>1,4=>2,6=>4,_=>throw new NotSupportedException("Unsupported PNG color type.")};
                    if(type==0?depth is not(1 or 2 or 4 or 8 or 16):type==3?depth is not(1 or 2 or 4 or 8):depth is not(8 or 16))throw new NotSupportedException("PNG sample depth is unsupported for this color type.");break;
                case "PLTE":if(palette!=null||transparency!=null||dataStarted||type is 0 or 4||length==0||length%3!=0||length>768||type==3&&length/3>1<<depth)throw new InvalidDataException("Invalid PNG palette.");palette=data.ToArray();break;
                case "tRNS":
                    if(transparency!=null||dataStarted||type is 4 or 6||type==3&&palette==null)throw new InvalidDataException("Invalid PNG transparency order/type.");
                    if(type==0&&length!=2||type==2&&length!=6||type==3&&length>palette!.Length/3)throw new InvalidDataException("Invalid PNG transparency extent.");
                    transparency=data.ToArray();break;
                case "sRGB":
                    if(srgb||profile!=null||palette!=null||dataStarted||length!=1||data[0]>3)throw new InvalidDataException("PNG sRGB requires one intent0..3 byte, once before PLTE/IDAT.");
                    srgb=true;break;
                case "gAMA":
                    if(gamma||palette!=null||dataStarted||length!=4)throw new InvalidDataException("PNG gAMA requires four bytes, once before PLTE/IDAT.");
                    if(BinaryPrimitives.ReadUInt32BigEndian(data)==0)throw new InvalidDataException("PNG gAMA must be positive.");
                    canonicalGamma=BinaryPrimitives.ReadUInt32BigEndian(data)==45455;
                    gamma=true;break;
                case "cHRM":
                    if(chroma||palette!=null||dataStarted||length!=32)throw new InvalidDataException("PNG cHRM requires32bytes, once before PLTE/IDAT.");
                    ReadOnlySpan<uint> canonical=[31270,32900,64000,33000,30000,60000,15000,6000];
                    for(var i=0;i<canonical.Length;i++)if(BinaryPrimitives.ReadUInt32BigEndian(data[(i*4)..])!=canonical[i])canonicalChroma=false;
                    chroma=true;break;
                case "IDAT":
                    if(dataEnded||type==3&&palette==null)throw new InvalidDataException("PNG IDAT requires consecutive chunks and any indexed palette first.");
                    // All color declarations precede image data. Canonical gamma
                    // alone is not the exact sRGB transfer function: require the
                    // explicit higher-precedence declaration before copying IDAT.
                    if(profile==null&&(!canonicalGamma||!canonicalChroma))throw new NotSupportedException("PNG supports only canonical sRGB companions without an accepted ICC profile.");
                    if(profile==null&&(gamma||chroma)&&!srgb)throw new NotSupportedException("PNG gAMA/cHRM requires an explicit sRGB declaration; general color conversion is unsupported.");
                    dataStarted=true;compressed.Write(data);break;
                case "IEND":if(length!=0||!dataStarted||at!=bytes.Length)throw new InvalidDataException("Invalid PNG end.");done=true;break;
                // These chunks affect interpretation and cannot be silently ignored.
                case "iCCP":
                    if(profile!=null||srgb||palette!=null||dataStarted)throw new InvalidDataException("PNG iCCP must occur once before PLTE/IDAT and without sRGB.");
                    if(type is 0 or 4||depth==16)throw new NotSupportedException("PNG ICC conversion supports RGB/RGBA8 and indexed samples only.");
                    profile=ReadIcc(data);break;
                case "cICP": case "mDCV": case "cLLI": case "acTL": case "fcTL": case "fdAT":throw new NotSupportedException($"PNG {name} processing is unsupported.");
                default:if((tag[0]&32)==0)throw new NotSupportedException($"Unknown critical PNG chunk {name}.");break;
            }
            if(done)break;
        }
        if(!done)throw new InvalidDataException("PNG lacks IEND.");
        if(type==3 && (palette==null||transparency?.Length>palette.Length/3))throw new InvalidDataException("Invalid PNG indexed palette/transparency.");
        if(transparency!=null && (type==0?transparency.Length!=2:type==2?transparency.Length!=6:type!=3))throw new InvalidDataException("Invalid PNG tRNS.");
        if(interlace==1){var image=DecodeAdam7(compressed,width,height,channels,depth,type,palette,transparency);profile?.ConvertRgba(image.Rgba);return image;}
        var stride=checked((int)(((long)width*channels*depth+7)/8));var filterBytes=Math.Max(1,(channels*depth+7)/8);if(depth==16)AdmitWideScanlines((long)(stride+1)*height,(long)stride*height);var raw=new byte[checked((stride+1)*height)];compressed.Position=0;
        using(var z=new ZLibStream(compressed,CompressionMode.Decompress,true)){z.ReadExactly(raw);if(z.ReadByte()!=-1)throw new InvalidDataException("PNG decompressed byte limit exceeded.");}
        var decoded=new byte[stride*height];
        for(var y=0;y<height;y++)
        {
            var filter=raw[y*(stride+1)];if(filter>4)throw new InvalidDataException("Unknown PNG filter.");
            for(var x=0;x<stride;x++)
            {
                var left=x>=filterBytes?decoded[y*stride+x-filterBytes]:0;var up=y>0?decoded[(y-1)*stride+x]:0;var ul=y>0&&x>=filterBytes?decoded[(y-1)*stride+x-filterBytes]:0;
                var predictor=filter switch{0=>0,1=>left,2=>up,3=>(left+up)/2,_=>Paeth(left,up,ul)};decoded[y*stride+x]=unchecked((byte)(raw[y*(stride+1)+1+x]+predictor));
            }
        }
        var rgba=new byte[width*height*4];
        for(var i=0;i<width*height;i++)
        {
            var s=i*channels;var d=i*4;
            if(depth==16){WidePixel(decoded.AsSpan(s*2,channels*2),type,transparency,rgba.AsSpan(d,4));continue;}
            var mask=(1<<depth)-1;var sample=depth==8?decoded[s]:(decoded[(i/width)*stride+((i%width)*depth/8)]>>(8-depth-((i%width)*depth&7)))&mask;byte r,g,b,a=255;
            if(type==3){var index=sample;if(index>=palette!.Length/3)throw new InvalidDataException("PNG palette index out of range.");r=palette[index*3];g=palette[index*3+1];b=palette[index*3+2];if(transparency!=null&&index<transparency.Length)a=transparency[index];}
            else if(type is 0 or 4){r=g=b=(byte)(sample*255/mask);if(type==4)a=decoded[s+1];else if(transparency!=null&&(BinaryPrimitives.ReadUInt16BigEndian(transparency)&mask)==sample)a=0;}
            else{r=decoded[s];g=decoded[s+1];b=decoded[s+2];if(type==6)a=decoded[s+3];else if(transparency!=null&&(BinaryPrimitives.ReadUInt16BigEndian(transparency)&255)==r&&(BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(2))&255)==g&&(BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(4))&255)==b)a=0;}
            rgba[d]=r;rgba[d+1]=g;rgba[d+2]=b;rgba[d+3]=a;
        }
        profile?.ConvertRgba(rgba);
        return new(width,height,rgba);
    }
    private static int Paeth(int a,int b,int c){var p=a+b-c;var x=Math.Abs(p-a);var y=Math.Abs(p-b);var z=Math.Abs(p-c);return x<=y&&x<=z?a:y<=z?b:c;}
    private static uint Crc(ReadOnlySpan<byte> data){uint crc=0xffffffff;foreach(var b in data){crc^=b;for(var i=0;i<8;i++)crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0);}return ~crc;}
}
