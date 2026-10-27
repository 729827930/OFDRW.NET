using System.Buffers.Binary;

namespace Ofdrw.Imaging;

public sealed record JpegDecodeLimits(int MaxBytes=32*1024*1024,int MaxPixels=16*1024*1024,
    long MaxCoefficientBytes=96*1024*1024,long MaxWork=128*1024*1024,int MaxScans=256);
public sealed record JpegDecodedImage(int Width,int Height,byte[] Rgba,long WorkUnits,JpegImageInfo Info);

/// <summary>Original managed8-bit Huffman sequential/progressive DCT and selected RGB matrix/TRC ICC decoding.
/// No arithmetic/lossless/hierarchical/CMYK or general ICC LUT/HDR modes.</summary>
public static class JpegDecoder
{
    public static JpegDecodedImage Decode(ReadOnlySpan<byte> bytes,JpegDecodeLimits? limits=null)
    {
        limits??=new();
        if(limits.MaxBytes<=0||limits.MaxPixels<=0||limits.MaxCoefficientBytes<=0||limits.MaxWork<=0||limits.MaxScans<=0)throw new ArgumentOutOfRangeException(nameof(limits));
        if(bytes.Length>limits.MaxWork)throw new InvalidDataException("JPEG decode work limit exceeded before input copy.");
        if(bytes.Length>limits.MaxBytes)throw new InvalidDataException("JPEG input byte limit exceeded.");
        return new Decoder(bytes.ToArray(),limits).Decode();
    }
    private static readonly int[] ZigZag=[0,1,8,16,9,2,3,10,17,24,32,25,18,11,4,5,12,19,26,33,40,48,41,34,27,20,13,6,7,14,21,28,35,42,49,56,57,50,43,36,29,22,15,23,30,37,44,51,58,59,52,45,38,31,39,46,53,60,61,54,47,55,62,63];
    private static readonly double[,] Basis=CreateBasis();
    private static double[,] CreateBasis(){var b=new double[8,8];for(var x=0;x<8;x++)for(var u=0;u<8;u++)b[x,u]=u==0?1/Math.Sqrt(2):Math.Cos((2*x+1)*u*Math.PI/16);return b;}
    private sealed class Component(byte id,int h,int v,int quant)
    {
        internal readonly byte Id=id;
        internal readonly int H=h,V=v,QuantId=quant;
        internal int BlocksX,BlocksY,PaddedX,PaddedY,SampleWidth,SampleHeight,Predictor;
        internal int[] Coefficients=[];
        internal readonly int[] LowBit=Enumerable.Repeat(-1,64).ToArray();
        internal int[]? Quant;
        internal byte[] Plane=[];
    }
    private sealed class Huffman
    {
        private readonly int[] maximum=Enumerable.Repeat(-1,17).ToArray(),minimum=new int[17],start=new int[17];
        private readonly byte[] values;
        internal Huffman(ReadOnlySpan<byte> counts,ReadOnlySpan<byte> symbols)
        {
            values=symbols.ToArray();var code=0;var at=0;
            for(var length=1;length<=16;length++){var count=counts[length-1];if(count>0){minimum[length]=code;maximum[length]=code+count-1;start[length]=at;}at+=count;code=(code+count)<<1;}
        }
        internal int Read(Entropy input)
        {
            var code=0;
            for(var length=1;length<=16;length++){code=(code<<1)|input.Bit();if(maximum[length]>=0&&code>=minimum[length]&&code<=maximum[length])return values[start[length]+code-minimum[length]];}
            throw new InvalidDataException("Invalid JPEG Huffman entropy code.");
        }
    }
    private sealed class Entropy(byte[] bytes,int position,Action<long> charge)
    {
        internal int Position=position;
        private int value,remaining;
        internal int Bit()
        {
            charge(1);
            if(remaining==0)
            {
                if(Position>=bytes.Length)throw new InvalidDataException("Truncated JPEG entropy bits.");value=bytes[Position++];
                if(value==255)
                {
                    if(Position>=bytes.Length||bytes[Position++]!=0)throw new InvalidDataException("Unexpected JPEG marker inside required entropy data.");
                }
                remaining=8;
            }
            return(value>>--remaining)&1;
        }
        internal int Bits(int count){var result=0;for(var i=0;i<count;i++)result=(result<<1)|Bit();return result;}
        internal int Signed(int count)
        {
            if(count==0)return 0;var value=Bits(count);return value<(1<<(count-1))?value-((1<<count)-1):value;
        }
        private void Align()
        {
            if(remaining>0&&(value&((1<<remaining)-1))!=(1<<remaining)-1)throw new InvalidDataException("Invalid JPEG entropy padding bits.");remaining=0;
        }
        internal void Restart(int expected)
        {
            Align();if(Position>=bytes.Length||bytes[Position++]!=255)throw new InvalidDataException("Missing JPEG restart marker.");while(Position<bytes.Length&&bytes[Position]==255)Position++;
            if(Position>=bytes.Length||bytes[Position++]!=208+expected)throw new InvalidDataException("Wrong JPEG restart sequence.");
        }
        internal void Finish()
        {
            Align();if(Position>=bytes.Length||bytes[Position]!=255)throw new InvalidDataException("Excess JPEG entropy bytes or missing scan terminator.");
            var at=Position+1;while(at<bytes.Length&&bytes[at]==255)at++;
            if(at>=bytes.Length||bytes[at]is 0 or >=208 and <=215)throw new InvalidDataException("Unexpected JPEG scan-end marker.");
        }
    }
    private sealed class Decoder(byte[] bytes,JpegDecodeLimits limits)
    {
        private readonly Dictionary<int,int[]> quant=[];
        private readonly Dictionary<(int,int),Huffman> huffman=[];
        private readonly List<Component> components=[];
        private JpegImageInfo info=null!;
        private bool progressive;
        private int maxH,maxV,mcusX,mcusY,restartInterval,scans;
        private long work;
        private void Charge(long units){if(units<0||units>limits.MaxWork-work)throw new InvalidDataException("JPEG decode work limit exceeded.");work+=units;}
        internal JpegDecodedImage Decode()
        {
            Charge(bytes.Length);info=JpegImageInfo.Read(bytes);
            if((long)info.Width*info.Height>limits.MaxPixels)throw new InvalidDataException("JPEG decoded pixel limit exceeded.");
            var position=2;
            while(position<bytes.Length)
            {
                if(bytes[position++]!=255)throw new InvalidDataException("JPEG marker expected during decode.");while(position<bytes.Length&&bytes[position]==255)position++;
                if(position>=bytes.Length)throw new InvalidDataException("Truncated JPEG marker.");var marker=bytes[position++];if(marker==217)break;
                if(position+2>bytes.Length)throw new InvalidDataException("Truncated JPEG segment.");var length=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(position));if(length<2||length>bytes.Length-position)throw new InvalidDataException("Invalid JPEG decode segment extent.");var data=bytes.AsSpan(position+2,length-2);position+=length;Charge(length);
                switch(marker)
                {
                    case 192:case 194:Frame(data,marker==194);break;
                    case 219:Quantization(data);break;
                    case 196:Tables(data);break;
                    case 221:if(data.Length!=2)throw new InvalidDataException("Invalid JPEG restart interval segment.");restartInterval=BinaryPrimitives.ReadUInt16BigEndian(data);break;
                    case 218:var input=new Entropy(bytes,position,Charge);Scan(data,input);position=input.Position;break;
                    case 220:case 222:case 223:throw new NotSupportedException("JPEG DNL/hierarchical/EXP modes are unsupported.");
                }
            }
            if(components.Count==0||components.Any(c=>c.LowBit[0]<0))throw new InvalidDataException("JPEG component is missing its DC scan.");
            if(components.Any(c=>c.LowBit.Any(b=>b<0)))throw new NotSupportedException("Partial progressive spectral coverage is unsupported; all first-scan bands are required.");
            foreach(var component in components)Reconstruct(component);
            var rgba=new byte[checked(info.Width*info.Height*4)];
            for(var y=0;y<info.Height;y++)for(var x=0;x<info.Width;x++)
            {
                var a=Sample(components[0],x,y);double r,g,b;
                if(components.Count==1)r=g=b=a;
                else{var second=Sample(components[1],x,y);var third=Sample(components[2],x,y);if(info.ColorTransform==0){r=a;g=second;b=third;}else{var cb=second-128;var cr=third-128;r=a+1.402*cr;g=a-0.344136286*cb-0.714136286*cr;b=a+1.772*cb;}}
                var at=(y*info.Width+x)*4;rgba[at]=Byte(r);rgba[at+1]=Byte(g);rgba[at+2]=Byte(b);rgba[at+3]=255;
            }
            if(info.Profile is{}profile)profile.ConvertRgba(rgba);
            return new(info.Width,info.Height,rgba,work,info);
        }
        private void Frame(ReadOnlySpan<byte> data,bool progressive)
        {
            if(components.Count!=0)throw new InvalidDataException("Multiple JPEG frames are unsupported.");this.progressive=progressive;
            for(var i=0;i<data[5];i++){var at=6+3*i;components.Add(new(data[at],data[at+1]>>4,data[at+1]&15,data[at+2]));}
            maxH=components.Max(c=>c.H);maxV=components.Max(c=>c.V);
            mcusX=(info.Width+maxH*8-1)/(maxH*8);mcusY=(info.Height+maxV*8-1)/(maxV*8);long coefficientBytes=0;
            foreach(var c in components)
            {
                c.SampleWidth=(info.Width*c.H+maxH-1)/maxH;c.SampleHeight=(info.Height*c.V+maxV-1)/maxV;c.BlocksX=(c.SampleWidth+7)/8;c.BlocksY=(c.SampleHeight+7)/8;c.PaddedX=mcusX*c.H;c.PaddedY=mcusY*c.V;
                coefficientBytes+=(long)c.PaddedX*c.PaddedY*64*sizeof(int);
            }
            if(coefficientBytes>limits.MaxCoefficientBytes)throw new InvalidDataException("JPEG coefficient memory limit exceeded.");
            Charge(coefficientBytes/sizeof(int)+(long)info.Width*info.Height*((components.Count==1?2:components.Any(c=>c.H!=maxH||c.V!=maxV)?24:8)+(info.Profile==null?0:32)));
            foreach(var c in components)c.Coefficients=new int[checked(c.PaddedX*c.PaddedY*64)];
        }
        private void Quantization(ReadOnlySpan<byte> data)
        {
            for(var at=0;at<data.Length;)
            {
                var header=data[at++];var precision=header>>4;var id=header&15;var values=new int[64];
                for(var i=0;i<64;i++){values[ZigZag[i]]=precision==0?data[at++]:BinaryPrimitives.ReadUInt16BigEndian(data[at..]);if(precision!=0)at+=2;}
                quant[id]=values;
            }
        }
        private void Tables(ReadOnlySpan<byte> data)
        {
            for(var at=0;at<data.Length;)
            {
                var header=data[at++];var counts=data.Slice(at,16);at+=16;var count=0;foreach(var c in counts)count+=c;
                huffman[(header>>4,header&15)]=new(counts,data.Slice(at,count));at+=count;
            }
        }
        private void Scan(ReadOnlySpan<byte> data,Entropy input)
        {
            if(++scans>limits.MaxScans)throw new InvalidDataException("JPEG scan count limit exceeded.");var selected=new List<(Component C,int Dc,int Ac)>();
            for(var i=0;i<data[0];i++)
            {
                var id=data[1+2*i];var c=components.Single(c=>c.Id==id);selected.Add((c,data[2+2*i]>>4,data[2+2*i]&15));c.Predictor=0;
                if(!quant.TryGetValue(c.QuantId,out var table))throw new InvalidDataException("Missing JPEG quantization table.");if(c.Quant==null)c.Quant=(int[])table.Clone();else if(!c.Quant.SequenceEqual(table))throw new NotSupportedException("JPEG quantization changes within a component are unsupported.");
            }
            if(selected.Count>1&&selected.Sum(s=>s.C.H*s.C.V)>10)throw new NotSupportedException("JPEG interleaved MCU sampling exceeds10 blocks.");
            var ss=data[^3];var se=data[^2];var ah=data[^1]>>4;var al=data[^1]&15;
            foreach(var(c,_,_)in selected)
            {
                if(progressive&&ss>0&&c.LowBit[0]<0)throw new InvalidDataException("JPEG AC scan precedes DC.");
                for(var k=ss;k<=se;k++)if(ah==0?c.LowBit[k]>=0:al!=ah-1||c.LowBit[k]!=ah)throw new InvalidDataException("Invalid JPEG progressive/sequential scan order.");
            }
            var single=selected.Count==1;var count=single?selected[0].C.BlocksX*selected[0].C.BlocksY:mcusX*mcusY;var eob=0;var restart=0;
            for(var mcu=0;mcu<count;mcu++)
            {
                Charge(1);
                if(mcu>0&&restartInterval>0&&mcu%restartInterval==0)
                {
                    if(eob!=0)throw new InvalidDataException("JPEG EOB run crosses restart boundary.");input.Restart(restart++%8);foreach(var(c,_,_)in selected)c.Predictor=0;
                }
                foreach(var(c,dc,ac)in selected)
                {
                    var rows=single?1:c.V;var columns=single?1:c.H;
                    for(var v=0;v<rows;v++)for(var h=0;h<columns;h++)
                    {
                        var blockX=single?mcu%c.BlocksX:mcu%mcusX*c.H+h;var blockY=single?mcu/c.BlocksX:mcu/mcusX*c.V+v;var offset=(blockY*c.PaddedX+blockX)*64;
                        var block=c.Coefficients.AsSpan(offset,64);
                        if(!progressive)Sequential(block,c,dc,ac,input);
                        else if(ss==0){if(ah==0){var size=Table(0,dc).Read(input);if(size>11)throw new InvalidDataException("Invalid JPEG DC category.");c.Predictor=checked(c.Predictor+input.Signed(size));block[0]=CheckedCoefficient((long)c.Predictor<<al);}else block[0]=CheckedCoefficient(block[0]|(input.Bit()<<al));}
                        else if(ah==0)AcFirst(block,ss,se,al,ac,input,ref eob);
                        else AcRefine(block,ss,se,al,ac,input,ref eob);
                    }
                }
            }
            if(eob!=0)throw new InvalidDataException("JPEG EOB run exceeds scan blocks.");input.Finish();
            foreach(var(c,_,_)in selected)for(var k=ss;k<=se;k++)c.LowBit[k]=al;
        }
        private Huffman Table(int kind,int id)=>huffman.TryGetValue((kind,id),out var table)?table:throw new InvalidDataException("Missing JPEG Huffman decoding table.");
        private static int CheckedCoefficient(long value)=>Math.Abs(value)<=1<<24?(int)value:throw new InvalidDataException("JPEG coefficient magnitude limit exceeded.");
        private void Sequential(Span<int> block,Component c,int dc,int ac,Entropy input)
        {
            var size=Table(0,dc).Read(input);if(size>11)throw new InvalidDataException("Invalid JPEG DC category.");c.Predictor=checked(c.Predictor+input.Signed(size));block[0]=CheckedCoefficient(c.Predictor);var k=1;
            while(k<64)
            {
                var symbol=Table(1,ac).Read(input);var run=symbol>>4;var bits=symbol&15;if(bits==0){if(run==0)break;if(run!=15||k+16>64)throw new InvalidDataException("Invalid JPEG AC zero run.");k+=16;continue;}
                if(bits>10||k+run>=64)throw new InvalidDataException("Invalid JPEG AC coefficient run/category.");k+=run;block[ZigZag[k++]]=input.Signed(bits);
            }
        }
        private void AcFirst(Span<int> block,int ss,int se,int al,int table,Entropy input,ref int eob)
        {
            if(eob>0){eob--;return;}var k=ss;
            while(k<=se)
            {
                var symbol=Table(1,table).Read(input);var run=symbol>>4;var bits=symbol&15;
                if(bits==0){if(run<15){eob=(1<<run)+input.Bits(run)-1;return;}if(k+16>se+1)throw new InvalidDataException("JPEG progressive zero run exceeds band.");k+=16;continue;}
                if(bits>10||k+run>se)throw new InvalidDataException("Invalid JPEG progressive AC run/category.");k+=run;block[ZigZag[k++]]=CheckedCoefficient((long)input.Signed(bits)<<al);
            }
        }
        private void AcRefine(Span<int> block,int ss,int se,int al,int table,Entropy input,ref int eob)
        {
            var p=1<<al;var k=ss;
            if(eob==0)
            {
                while(k<=se)
                {
                    var symbol=Table(1,table).Read(input);var run=symbol>>4;var size=symbol&15;var fresh=0;
                    if(size==0){if(run<15){eob=(1<<run)+input.Bits(run);break;}run=16;}
                    else {if(size!=1)throw new InvalidDataException("Invalid JPEG AC refinement category.");fresh=input.Bit()==1?p:-p;}
                    while(k<=se)
                    {
                        var index=ZigZag[k];if(block[index]!=0){Refine(block,index,p,input);k++;}
                        else {if(run==0)break;run--;k++;if(run==0&&fresh==0)break;}
                    }
                    if(run!=0)throw new InvalidDataException("JPEG refinement zero run exceeds band.");
                    if(fresh!=0){if(k>se)throw new InvalidDataException("JPEG refinement insertion exceeds band.");block[ZigZag[k++]]=fresh;}
                }
            }
            if(eob>0){while(k<=se){var index=ZigZag[k++];if(block[index]!=0)Refine(block,index,p,input);}eob--;}
        }
        private static void Refine(Span<int> block,int index,int bit,Entropy input)
        {
            if(input.Bit()!=0&&(Math.Abs(block[index])&bit)==0)block[index]=CheckedCoefficient((long)block[index]+(block[index]>0?bit:-bit));
        }
        private void Reconstruct(Component c)
        {
            if(c.Quant==null)throw new InvalidDataException("JPEG component has no quantization table.");var stride=c.PaddedX*8;c.Plane=new byte[checked(stride*c.PaddedY*8)];
            for(var y=0;y<c.BlocksY;y++)for(var x=0;x<c.BlocksX;x++)Idct(c.Coefficients.AsSpan((y*c.PaddedX+x)*64,64),c.Quant,c.Plane,stride,x*8,y*8);
        }
        private void Idct(ReadOnlySpan<int> block,int[] q,byte[] target,int stride,int left,int top)
        {
            var dcOnly=true;for(var i=1;i<64;i++)if(block[i]!=0){dcOnly=false;break;}
            if(dcOnly){Charge(64);var value=Byte(128+block[0]*(double)q[0]/8);for(var y=0;y<8;y++)target.AsSpan((top+y)*stride+left,8).Fill(value);return;}
            Charge(1024);Span<double> temp=stackalloc double[64];
            for(var v=0;v<8;v++)for(var x=0;x<8;x++){double sum=0;for(var u=0;u<8;u++)sum+=Basis[x,u]*block[v*8+u]*q[v*8+u];temp[v*8+x]=sum;}
            for(var y=0;y<8;y++)for(var x=0;x<8;x++){double sum=0;for(var v=0;v<8;v++)sum+=Basis[y,v]*temp[v*8+x];target[(top+y)*stride+left+x]=Byte(128+sum/4);}
        }
        private double Sample(Component c,int x,int y)
        {
            if(c.H==maxH&&c.V==maxV)return c.Plane[y*c.PaddedX*8+x];
            // Narrow chroma rows use replication, avoiding undefined neighbor taps and matching common JPEG decoders.
            if(c.SampleWidth<=2)return c.Plane[Math.Min(y*c.V/maxV,c.SampleHeight-1)*c.PaddedX*8+Math.Min(x*c.H/maxH,c.SampleWidth-1)];
            var px=Math.Clamp((x+0.5)*c.H/maxH-0.5,0,c.SampleWidth-1);var py=Math.Clamp((y+0.5)*c.V/maxV-0.5,0,c.SampleHeight-1);var x0=(int)px;var y0=(int)py;var x1=Math.Min(x0+1,c.SampleWidth-1);var y1=Math.Min(y0+1,c.SampleHeight-1);var fx=px-x0;var fy=py-y0;var stride=c.PaddedX*8;
            return (c.Plane[y0*stride+x0]*(1-fx)+c.Plane[y0*stride+x1]*fx)*(1-fy)+(c.Plane[y1*stride+x0]*(1-fx)+c.Plane[y1*stride+x1]*fx)*fy;
        }
        private static byte Byte(double value)=>value<=0?(byte)0:value>=255?(byte)255:(byte)Math.Floor(value+0.5);
    }
}
