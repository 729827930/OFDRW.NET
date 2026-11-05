using System.Buffers.Binary;
using System.IO.Compression;

namespace Ofdrw.Imaging;

public sealed partial record PngImage
{
    // PNG3 section8 reduced-image extraction: (firstX,firstY,stepX,stepY).
    private static readonly (int X,int Y,int Dx,int Dy)[] Adam7=[(0,0,8,8),(4,0,8,8),(0,4,4,8),(2,0,4,4),(0,2,2,4),(1,0,2,2),(0,1,1,2)];
    private static PngImage DecodeAdam7(MemoryStream compressed,int width,int height,int channels,int depth,int type,byte[]? palette,byte[]? transparency)
    {
        static int Count(int extent,int first,int step)=>extent<=first?0:(extent-first+step-1)/step;
        var passes=new (int Width,int Height,int Stride)[7];long rawBytes=0,decodedBytes=0,pixels=0;
        for(var pass=0;pass<7;pass++)
        {
            var p=Adam7[pass];var w=Count(width,p.X,p.Dx);var h=Count(height,p.Y,p.Dy);
            if(w==0||h==0)continue; // No filter byte or row for an empty reduced image.
            var stride=checked((int)(((long)w*channels*depth+7)/8));passes[pass]=(w,h,stride);
            checked{pixels+=(long)w*h;decodedBytes+=(long)stride*h;rawBytes+=(long)(stride+1)*h;}
        }
        // Each pixel occurs once. Packed-row rounding is bounded by the stored bytes per sample,
        // and each nonempty row owns at least one pixel. Even all pass buffers held
        // simultaneously stay inside the original PNG raw+decoded+RGBA envelope.
        var total=(long)width*height;
        if(pixels!=total||decodedBytes>total*channels*(depth==16?2:1)||rawBytes>total*(channels*(depth==16?2:1)+1))throw new InvalidDataException("PNG Adam7 scanline admission disagrees with pixel bound.");
        if(depth==16)AdmitWideScanlines(rawBytes,decodedBytes);
        var raw=new byte[checked((int)rawBytes)];compressed.Position=0;
        using(var z=new ZLibStream(compressed,CompressionMode.Decompress,true))
        {z.ReadExactly(raw);if(z.ReadByte()!=-1)throw new InvalidDataException("PNG decompressed byte limit exceeded.");}
        var rgba=new byte[checked(width*height*4)];var offset=0;var bpp=Math.Max(1,(channels*depth+7)/8);
        for(var pass=0;pass<7;pass++)
        {
            var(w,h,stride)=passes[pass];if(w==0||h==0)continue;
            var p=Adam7[pass];var decoded=new byte[checked(stride*h)];
            for(var y=0;y<h;y++)
            {
                var filter=raw[offset++];if(filter>4)throw new InvalidDataException("Unknown PNG filter.");
                for(var x=0;x<stride;x++)
                {
                    var left=x>=bpp?decoded[y*stride+x-bpp]:0;var up=y>0?decoded[(y-1)*stride+x]:0;var ul=y>0&&x>=bpp?decoded[(y-1)*stride+x-bpp]:0;
                    var predictor=filter switch{0=>0,1=>left,2=>up,3=>(left+up)/2,_=>Paeth(left,up,ul)};
                    decoded[y*stride+x]=unchecked((byte)(raw[offset++]+predictor));
                }
                var row=decoded.AsSpan(y*stride,stride);
                for(var x=0;x<w;x++)
                {
                    var wideDestination=((p.Y+y*p.Dy)*width+p.X+x*p.Dx)*4;
                    if(depth==16){WidePixel(row.Slice(x*channels*2,channels*2),type,transparency,rgba.AsSpan(wideDestination,4));continue;}
                    var sample=depth==8?row[x*channels]:(row[x*depth/8]>>(8-depth-(x*depth&7)))&((1<<depth)-1);
                    var s=x*channels;byte r,g,b,a=255;var mask=(1<<depth)-1;
                    if(type==3){if(sample>=palette!.Length/3)throw new InvalidDataException("PNG palette index out of range.");r=palette[sample*3];g=palette[sample*3+1];b=palette[sample*3+2];if(transparency!=null&&sample<transparency.Length)a=transparency[sample];}
                    else if(type is 0 or 4){r=g=b=(byte)(sample*255/mask);if(type==4)a=row[s+1];else if(transparency!=null&&(BinaryPrimitives.ReadUInt16BigEndian(transparency)&mask)==sample)a=0;}
                    else{r=row[s];g=row[s+1];b=row[s+2];if(type==6)a=row[s+3];else if(transparency!=null&&(BinaryPrimitives.ReadUInt16BigEndian(transparency)&255)==r&&(BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(2))&255)==g&&(BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(4))&255)==b)a=0;}
                    var d=((p.Y+y*p.Dy)*width+p.X+x*p.Dx)*4;rgba[d]=r;rgba[d+1]=g;rgba[d+2]=b;rgba[d+3]=a;
                }
            }
        }
        if(offset!=raw.Length)throw new InvalidDataException("PNG Adam7 scanline extent disagrees.");
        return new(width,height,rgba);
    }
}
