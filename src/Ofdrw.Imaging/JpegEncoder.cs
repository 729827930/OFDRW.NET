namespace Ofdrw.Imaging;

public sealed record JpegEncodeLimits(int MaxPixels=4*1024*1024,int MaxBytes=32*1024*1024,long MaxWork=1024L*1024*1024);
public sealed record JpegEncodedImage(int Width,int Height,byte[] Bytes,long WorkUnits);
/// <summary>Original bounded RGB8 JFIF baseline encoder, 4:4:4, one Huffman scan.
/// Lossy even at quality100. No profiles, alpha, metadata copying, progressive,
/// subsampling, optimized Huffman tables or byte parity with other encoders.</summary>
public static class JpegEncoder
{
    private static ReadOnlySpan<int> ZigZag=>[0,1,8,16,9,2,3,10,17,24,32,25,18,11,4,5,12,19,26,33,40,48,41,34,27,20,13,6,7,14,21,28,35,42,49,56,57,50,43,36,29,22,15,23,30,37,44,51,58,59,52,45,38,31,39,46,53,60,61,54,47,55,62,63];
    // Functional example quantization values, observed independently in libjpeg quality50.
    private static ReadOnlySpan<byte> Luma=>[16,11,10,16,24,40,51,61,12,12,14,19,26,58,60,55,14,13,16,24,40,57,69,56,14,17,22,29,51,87,80,62,18,22,37,56,68,109,103,77,24,35,55,64,81,104,113,92,49,64,78,87,103,121,120,101,72,92,95,98,112,100,103,99];
    private static ReadOnlySpan<byte> Chroma=>[17,18,24,47,99,99,99,99,18,21,26,66,99,99,99,99,24,26,56,99,99,99,99,99,47,66,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99,99];
    private static readonly double[,] Basis=MakeBasis();
    private static double[,] MakeBasis(){var b=new double[8,8];for(var x=0;x<8;x++)for(var u=0;u<8;u++)b[x,u]=u==0?1:Math.Cos((2*x+1)*u*Math.PI/16);return b;}
    /// <summary>Conservative processing counter reserved before allocation; not time or memory measurement.</summary>
    public static long GetWorkReservation(int width,int height)
    {
        if(width is<1 or>65535||height is<1 or>65535||(long)width*height>4*1024*1024)throw new ArgumentException("JPEG work geometry exceeds the bounded RGB subset.");
        return checked((long)width*height*3+(long)((width+7)/8)*((height+7)/8)*14000+4096);
    }
    public static byte[] EncodeRgb(int width,int height,ReadOnlySpan<byte> rgb,int quality=92,int densityDpi=0,JpegEncodeLimits? limits=null)=>EncodeRgbWithWork(width,height,rgb,quality,densityDpi,limits).Bytes;
    public static JpegEncodedImage EncodeRgbWithWork(int width,int height,ReadOnlySpan<byte> rgb,int quality=92,int densityDpi=0,JpegEncodeLimits? limits=null)
    {
        var l=limits??new();
        if(l.MaxPixels is<1 or>4*1024*1024||l.MaxBytes is<1 or>32*1024*1024||l.MaxWork is<1 or>1024L*1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        if(width is<1 or>65535||height is<1 or>65535||quality is<1 or>100||densityDpi is<0 or>65535)throw new ArgumentException("JPEG requires positive16-bit dimensions, quality1..100 and DPI0..65535.");
        var pixels=(long)width*height;if(pixels>l.MaxPixels||pixels*3!=rgb.Length)throw new InvalidDataException("JPEG RGB input dimensions/byte or pixel budget mismatch.");
        var across=(width+7)/8;var down=(height+7)/8;
        // Conservative processing reservation: padded RGB conversion, 3 separable
        // DCTs, quantization/run coding, entropy bits and headers. Not CPU/RSS units.
        var work=GetWorkReservation(width,height);
        if(work>l.MaxWork)throw new InvalidDataException("JPEG encode work budget exceeded before workspace/output allocation.");
        var scale=quality<50?5000/quality:200-2*quality;var q0=new byte[64];var q1=new byte[64];
        for(var i=0;i<64;i++){q0[i]=(byte)Math.Clamp((Luma[i]*scale+50)/100,1,255);q1[i]=(byte)Math.Clamp((Chroma[i]*scale+50)/100,1,255);}
        using var output=new Buffer(l.MaxBytes);output.Marker(0xd8);
        byte[] jfif=[74,70,73,70,0,1,2,(byte)(densityDpi==0?0:1),(byte)((densityDpi==0?1:densityDpi)>>8),(byte)(densityDpi==0?1:densityDpi),(byte)((densityDpi==0?1:densityDpi)>>8),(byte)(densityDpi==0?1:densityDpi),0,0];output.Segment(0xe0,jfif);
        var quant=new byte[130];quant[0]=0;quant[65]=1;for(var i=0;i<64;i++){quant[i+1]=q0[ZigZag[i]];quant[i+66]=q1[ZigZag[i]];}output.Segment(0xdb,quant);
        byte[] frame=[8,(byte)(height>>8),(byte)height,(byte)(width>>8),(byte)width,3,1,0x11,0,2,0x11,1,3,0x11,1];output.Segment(0xc0,frame);
        // Original deliberately simple canonical trees: DC categories0..11 have
        // length4; all162 AC symbols length8. Both leave all-one codes unused.
        var tables=new byte[208];tables[0]=0;tables[4]=12;for(var i=0;i<12;i++)tables[17+i]=(byte)i;
        tables[29]=0x10;tables[37]=162;tables[46]=0;tables[47]=0xf0;var symbol=48;
        for(var run=0;run<16;run++)for(var size=1;size<=10;size++)tables[symbol++]=(byte)((run<<4)|size);
        output.Segment(0xc4,tables);output.Segment(0xda,[3,1,0,2,0,3,0,0,63,0]);
        var entropy=new Bits(output);var planes=new double[192];var temporary=new double[64];var coefficients=new int[64];var previous=new int[3];
        for(var by=0;by<down;by++)for(var bx=0;bx<across;bx++)
        {
            for(var y=0;y<8;y++)for(var x=0;x<8;x++)
            {
                var at=(Math.Min(height-1,by*8+y)*width+Math.Min(width-1,bx*8+x))*3;var r=rgb[at];var g=rgb[at+1];var b=rgb[at+2];var p=y*8+x;
                // Exact rational JFIF conversion before rounding: floating point
                // coefficients can turn an exact x.5 into x.49999999999999.
                planes[p]=Sample(299*r+587*g+114*b,1000)-128;
                planes[64+p]=Sample(-1687*r-3313*g+5000*b+1280000,10000)-128;
                planes[128+p]=Sample(5000*r-4187*g-813*b+1280000,10000)-128;
            }
            for(var component=0;component<3;component++)
            {
                var quantization=component==0?q0:q1;
                for(var y=0;y<8;y++)for(var u=0;u<8;u++){double sum=0;for(var x=0;x<8;x++)sum+=planes[component*64+y*8+x]*Basis[x,u];temporary[y*8+u]=sum;}
                // Keep DC normalization exactly1/8, rather than multiplying two
                // rounded sqrt factors and biasing an exact half quantization.
                for(var v=0;v<8;v++)for(var u=0;u<8;u++){double sum=0;for(var y=0;y<8;y++)sum+=temporary[y*8+u]*Basis[y,v];var normalization=u==0&&v==0?.125:u==0||v==0?1/(4*Math.Sqrt(2)):.25;coefficients[v*8+u]=(int)Math.Round(sum*normalization/quantization[v*8+u],MidpointRounding.AwayFromZero);}
                var difference=coefficients[0]-previous[component];previous[component]=coefficients[0];var count=Category(difference);
                if(count>11)throw new InvalidDataException("JPEG DC coefficient exceeds baseline category.");entropy.Put(count,4);entropy.Amplitude(difference,count);
                var zeros=0;
                for(var k=1;k<64;k++)
                {
                    var value=coefficients[ZigZag[k]];if(value==0){zeros++;continue;}
                    while(zeros>=16){entropy.Put(1,8);zeros-=16;}
                    count=Category(value);if(count>10)throw new InvalidDataException("JPEG AC coefficient exceeds baseline category.");
                    entropy.Put(2+zeros*10+count-1,8);entropy.Amplitude(value,count);zeros=0;
                }
                if(zeros>0)entropy.Put(0,8);
            }
        }
        entropy.Finish();output.Marker(0xd9);return new(width,height,output.Bytes(),work);
    }
    private static int Sample(int numerator,int denominator)=>Math.Clamp((numerator+denominator/2)/denominator,0,255);
    private static int Category(int value){var n=Math.Abs(value);var count=0;while(n!=0){count++;n>>=1;}return count;}
    private sealed class Bits(Buffer output)
    {
        private uint bits;private int used;
        internal void Put(int value,int count)
        {
            if(count==0)return;bits=(bits<<count)|(uint)(value&((1<<count)-1));used+=count;
            while(used>=8){used-=8;var b=(byte)(bits>>used);output.Byte(b);if(b==255)output.Byte(0);}
            bits&=(1u<<used)-1;
        }
        internal void Amplitude(int value,int count)=>Put(value<0?value+(1<<count)-1:value,count);
        internal void Finish(){if(used!=0)Put((1<<(8-used))-1,8-used);}
    }
    private sealed class Buffer(int maximum):IDisposable
    {
        private readonly MemoryStream stream=new(Math.Min(maximum,4096));
        internal void Byte(byte b)
        {
            if(stream.Length==maximum)throw new InvalidDataException("JPEG encoded byte budget exceeded.");
            if(stream.Length==stream.Capacity)stream.Capacity=Math.Min(maximum,Math.Max(stream.Capacity+1,stream.Capacity*2));
            stream.WriteByte(b);
        }
        internal void Marker(byte code){Byte(255);Byte(code);}
        internal void Segment(byte marker,ReadOnlySpan<byte> payload){Marker(marker);var n=payload.Length+2;Byte((byte)(n>>8));Byte((byte)n);foreach(var b in payload)Byte(b);}
        internal byte[] Bytes()=>stream.ToArray();
        public void Dispose()=>stream.Dispose();
    }
}
