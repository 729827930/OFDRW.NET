using System.Buffers.Binary;
namespace Ofdrw.Imaging;

public sealed record TiffDecodeLimits(int MaxBytes=32*1024*1024,int MaxPixels=4*1024*1024,long MaxWork=64*1024*1024,int MaxEntries=128,int MaxStrips=4096);
public sealed record TiffDecodedImage(int Width,int Height,byte[] Rgba,long WorkUnits);
/// <summary>Selected classic TIFF bilevel1/Gray8/Gray16/GrayAlpha8/RGB8/RGBA8(straight alpha) and1/2/4/8-bit palette RGB: one IFD, raw, row-separated PackBits, modern MSB/early-change LZW, zlib Deflate or bilevel CCITT,
/// chunky or RGB/RGBA component-plane strips, either byte order. Orientation1..8 is normalized to top-left pixels. Unsupported tags refuse.
/// Decode admits one IFD; DecodeDocument explicitly traverses a bounded page chain.
/// Not complete Baseline TIFF; other compression, tiles, ICC, associated alpha and other extra channels refuse.</summary>
public static partial class TiffDecoder
{
    // TIFF6 photo0/1 is linear. Display/PDF RGB uses8-bit sRGB, not raw linear samples.
    // Full256-value IEC/W3C curve quantization is fixed; no per-platform Math.Pow path.
    private static ReadOnlySpan<byte> LinearGrayToSrgb => [0,13,22,28,34,38,42,46,50,53,56,59,61,64,66,69,71,73,75,77,79,81,83,85,86,88,90,92,93,95,96,98,99,101,102,104,105,106,108,109,110,112,113,114,115,117,118,119,120,121,122,124,125,126,127,128,129,130,131,132,133,134,135,136,137,138,139,140,141,142,143,144,145,146,147,148,148,149,150,151,152,153,154,155,155,156,157,158,159,159,160,161,162,163,163,164,165,166,167,167,168,169,170,170,171,172,173,173,174,175,175,176,177,178,178,179,180,180,181,182,182,183,184,185,185,186,187,187,188,189,189,190,190,191,192,192,193,194,194,195,196,196,197,197,198,199,199,200,200,201,202,202,203,203,204,205,205,206,206,207,208,208,209,209,210,210,211,212,212,213,213,214,214,215,215,216,216,217,218,218,219,219,220,220,221,221,222,222,223,223,224,224,225,226,226,227,227,228,228,229,229,230,230,231,231,232,232,233,233,234,234,235,235,236,236,237,237,238,238,238,239,239,240,240,241,241,242,242,243,243,244,244,245,245,246,246,246,247,247,248,248,249,249,250,250,251,251,251,252,252,253,253,254,254,255,255];
    public static TiffDecodedImage Decode(ReadOnlySpan<byte> bytes,TiffDecodeLimits? limits=null)=>new Parser(bytes,limits??new()).Decode();
    private readonly record struct Field(ushort Type,uint Count,int At);
    private ref struct Parser
    {
        private readonly ReadOnlySpan<byte> bytes;private readonly TiffDecodeLimits limits;private bool little;private long work;
        private uint[]? colorMap;private int paletteBits,paletteWidth;private bool gray16;
        private readonly Dictionary<ushort,Field> fields;private readonly List<(int Start,int End)> ranges;
        public uint NextIfd {get;private set;}
        public uint CurrentIfd {get;private set;}
        public int? PageNumber {get;private set;}
        public int? DeclaredPages {get;private set;}
        public Parser(ReadOnlySpan<byte>b,TiffDecodeLimits l,List<(int Start,int End)>? sharedRanges=null){bytes=b;limits=l;little=false;work=0;colorMap=null;paletteBits=paletteWidth=0;gray16=false;fields=[];ranges=sharedRanges??[];NextIfd=CurrentIfd=0;PageNumber=DeclaredPages=null;}
        private void Charge(long n){if(n<0||n>limits.MaxWork-work)throw new InvalidDataException("TIFF decoding work budget exceeded.");work+=n;}
        private int Range(uint at,long count)
        {if(at>int.MaxValue||count<0||count>bytes.Length||(long)at+count>bytes.Length)throw new InvalidDataException("TIFF range is truncated or outside input.");return(int)at;}
        private ushort U16(int at)=>little?BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(at,2)):BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(at,2));
        private uint U32(int at)=>little?BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(at,4)):BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(at,4));
        private uint[] Numbers(ushort tag,uint? fallback=null,int maximum=4096,bool shortsOnly=false)
        {
            if(!fields.TryGetValue(tag,out var f))return fallback is{}v?[v]:throw new InvalidDataException($"Required TIFF tag {tag} is missing.");
            if(f.Type!=3&&(shortsOnly||f.Type!=4)||f.Count==0||f.Count>maximum)throw new InvalidDataException("TIFF numeric tag type/count is invalid or exceeds budget.");
            Charge(4L*f.Count);var a=new uint[(int)f.Count];for(var i=0;i<a.Length;i++)a[i]=f.Type==3?U16(f.At+i*2):U32(f.At+i*4);return a;
        }
        private uint One(ushort tag,uint? fallback=null,bool shortsOnly=false)=>Numbers(tag,fallback,1,shortsOnly)[0];
        public TiffDecodedImage Decode(uint? selectedIfd=null,bool document=false)
        {
            if(limits.MaxBytes is <=0 or >32*1024*1024||limits.MaxPixels is <=0 or >4*1024*1024||limits.MaxWork<=0||limits.MaxEntries is <=0 or >256||limits.MaxStrips is <=0 or >4096)throw new ArgumentOutOfRangeException(nameof(limits));
            if(bytes.Length>limits.MaxBytes)throw new InvalidDataException("TIFF input byte budget exceeded.");Charge(selectedIfd.HasValue?8:bytes.Length);
            if(bytes.Length<8||!(bytes[..2].SequenceEqual("II"u8)||bytes[..2].SequenceEqual("MM"u8)))throw new InvalidDataException("Invalid TIFF header.");
            little=bytes[0]=='I';if(U16(2)==43)throw new NotSupportedException("BigTIFF is unsupported.");if(U16(2)!=42)throw new InvalidDataException("Invalid classic TIFF version.");
            var ifd=Range(selectedIfd??U32(4),2);if(ifd<8||(ifd&1)!=0)throw new InvalidDataException("Invalid TIFF IFD offset.");
            CurrentIfd=(uint)ifd;
            var entries=U16(ifd);if(entries==0||entries>limits.MaxEntries)throw new InvalidDataException("TIFF IFD entry budget exceeded.");
            Range((uint)ifd,2L+entries*12L+4);if(!selectedIfd.HasValue)ranges.Add((0,8));ranges.Add((ifd,ifd+2+entries*12+4));
            NextIfd=U32(ifd+2+entries*12);
            if(!document&&NextIfd!=0)throw new NotSupportedException("TIFF additional IFDs require explicit document decoding.");
            ushort previous=0;
            for(var i=0;i<entries;i++)
            {
                Charge(16);var at=ifd+2+i*12;var tag=U16(at);var type=U16(at+2);var count=U32(at+4);
                if(i>0&&tag<=previous)throw new InvalidDataException("TIFF tags must be sorted and unique.");previous=tag;
                var unit=type switch{1 or 2=>1,3=>2,4=>4,5=>8,_=>throw new NotSupportedException("TIFF field type is unsupported.")};
                var length=(long)count*unit;if(count==0)throw new InvalidDataException("Empty TIFF field.");var value=at+8;
                if(length>4){var offset=U32(value);value=Range(offset,length);if((value&1)!=0)throw new InvalidDataException("TIFF field value offset must be word-aligned.");ranges.Add((value,checked(value+(int)length)));}
                fields.Add(tag,new(type,count,value));
            }
            foreach(var (tag,f)in fields)
            {
                if(document&&tag==297)continue;
                if(tag is 254 or 255 or 256 or 257 or 258 or 259 or 262 or 266 or 273 or 274 or 277 or 278 or 279 or 280 or 281 or 284 or 292 or 293 or 296 or 317 or 320 or 338 or 339)continue;
                if(tag is 269 or 270 or 271 or 272 or 285 or 305 or 306 or 315 or 316 or 33432)
                {if(f.Type!=2||bytes[f.At+(int)f.Count-1]!=0)throw new InvalidDataException("Invalid TIFF descriptive ASCII field.");continue;}
                if(tag is 282 or 283)
                {if(f.Type!=5||f.Count!=1||U32(f.At+4)==0)throw new InvalidDataException("Invalid TIFF resolution rational.");continue;}
                throw new NotSupportedException($"TIFF interpretation/extension tag {tag} is unsupported.");
            }
            var subfile=One(254,0);var oldSubfile=One(255,1);
            if(document)
            {
                if(fields.TryGetValue(254,out var ns)&&ns.Type!=4||fields.TryGetValue(255,out var os)&&os.Type!=3)throw new InvalidDataException("TIFF document subfile declarations require LONG254/SHORT255.");
                if(subfile is not(0 or 2)||oldSubfile is not(1 or 3))throw new NotSupportedException("TIFF document decoding refuses reduced images, masks and unknown subfile flags.");
                if(fields.ContainsKey(297)){var numbers=Numbers(297,null,2,true);if(numbers.Length!=2)throw new InvalidDataException("TIFF PageNumber requires two SHORT values.");PageNumber=(int)numbers[0];DeclaredPages=(int)numbers[1];if(DeclaredPages!=0&&PageNumber>=DeclaredPages)throw new InvalidDataException("TIFF declared page number is outside its declared total.");}
            }
            else if(subfile!=0||oldSubfile!=1)throw new NotSupportedException("TIFF subfiles are unsupported.");
            var compression=One(259,1,true);var planar=One(284,1,true);
            var predictor=One(317,1,true);var orientation=One(274,1,true);
            if(orientation is <1 or >8)throw new InvalidDataException("TIFF Orientation must be one SHORT in1..8.");
            var fax=compression is 2 or 3 or 4;var fillOrder=One(266,1,true);
            if(compression is not(1 or 2 or 3 or 4 or 5 or 8 or 32946 or 32773)||fillOrder is not(1 or 2)||fillOrder==2&&!fax||planar is not(1 or 2)||predictor is not(1 or 2)||predictor==2&&compression is not(5 or 8 or 32946))throw new NotSupportedException("Selected TIFF raw/PackBits/LZW/Deflate/CCITT, chunky/component-plane layout required.");
            uint t4Options=0;
            if(fields.TryGetValue(292,out var t4))
            {
                if(compression!=3||t4.Type!=4||t4.Count!=1)throw new NotSupportedException("TIFF T4Options must be one LONG on Group3 only.");
                t4Options=One(292);if((t4Options&~5u)!=0)throw new NotSupportedException("Only T.4 one-/two-dimensional coding and minimal EOL byte fill are supported.");
            }
            if(fields.TryGetValue(293,out var t6)&&(compression!=4||t6.Type!=4||t6.Count!=1||One(293)!=0))throw new NotSupportedException("TIFF T6Options must be LONG zero on Group4 only.");
            var units=One(296,2,true);if(units is <1 or >3)throw new InvalidDataException("Invalid TIFF resolution unit.");
            var x=One(256);var y=One(257);if(x==0||y==0||x>limits.MaxPixels||y>limits.MaxPixels||(long)x*y>limits.MaxPixels)throw new InvalidDataException("TIFF pixel/dimension budget exceeded.");
            var photo=One(262,null,true);var samples=One(277,1,true);if(!(photo is 0 or 1&&samples is 1 or 2||photo==2&&samples is 3 or 4||photo==3&&samples==1))throw new NotSupportedException("Only TIFF unsigned bilevel/Gray8/Gray16/RGB8/RGBA8 or bounded palette RGB is supported.");
            if(planar==2&&photo!=2)throw new NotSupportedException("Only RGB8/RGBA8 component-plane TIFF is supported.");
            var alpha=photo==2&&samples==4||photo is 0 or 1&&samples==2;
            if(alpha){if(One(338,null,true)!=2)throw new NotSupportedException("Alpha TIFF requires one unassociated alpha ExtraSamples=2; no premultiplication guessing.");}
            else if(fields.ContainsKey(338))throw new NotSupportedException("ExtraSamples requires supported RGBA TIFF; no extra channel is discarded.");
            var bits=Numbers(258,1,4,true);var bilevel=photo!=3&&samples==1&&bits.Length==1&&bits[0]==1;
            gray16=photo is 0 or 1&&samples==1&&bits.Length==1&&bits[0]==16;
            if(bits.Length!=samples||(photo==3?bits[0] is not(1 or 2 or 4 or 8):!bilevel&&!gray16&&bits.Any(v=>v!=8)))throw new NotSupportedException("Only TIFF bilevel1,Gray16,8-bit components or1/2/4/8-bit palette indices are supported.");
            if(fax&&!bilevel)throw new NotSupportedException("TIFF CCITT requires bilevel components.");
            if((bilevel||photo==3&&bits[0]<8)&&predictor!=1)throw new NotSupportedException("Packed TIFF horizontal prediction is unsupported.");
            if(photo==3)
            {
                paletteBits=(int)bits[0];paletteWidth=(int)x;
                var entriesInMap=3*(1<<paletteBits);
                colorMap=Numbers(320,null,entriesInMap,true);
                if(colorMap.Length!=entriesInMap)throw new InvalidDataException("TIFF ColorMap requires exactly three full SHORT planes.");
            }
            else if(fields.ContainsKey(320))throw new NotSupportedException("TIFF ColorMap is supported only for palette photometric interpretation.");
            var format=Numbers(339,1,4,true);if((fields.ContainsKey(339)?format.Length!=samples:format.Length!=1)||format.Any(v=>v!=1))throw new NotSupportedException("Only TIFF unsigned integer samples are supported.");
            foreach(var(tag,expected)in new[]{((ushort)280,0u),((ushort)281,photo==3?(1u<<paletteBits)-1:bilevel?1u:gray16?65535u:255u)})if(fields.ContainsKey(tag)){var values=Numbers(tag,null,4,true);if(values.Length!=samples||values.Any(v=>v!=expected))throw new NotSupportedException("Selected TIFF requires full-range sample statistics.");}
            // Every scanline begins at a byte boundary, independently of its strip.
            // Byte order does not reverse pixel bits for FillOrder=1.
            var scanlineBytes=checked((int)(photo==3?((long)x*paletteBits+7)/8:bilevel?((long)x+7)/8:(long)x*(gray16?2:planar==2?1:samples)));
            var rows=One(278,uint.MaxValue);if(rows==0)throw new InvalidDataException("TIFF RowsPerStrip must be positive.");
            var stripsPerPlane=((long)y+rows-1)/rows;var stripCount=stripsPerPlane*(planar==2?samples:1);if(stripCount>limits.MaxStrips)throw new InvalidDataException("TIFF aggregate strip count budget exceeded.");
            var offsets=Numbers(273,null,limits.MaxStrips);var counts=Numbers(279,null,limits.MaxStrips);if(offsets.Length!=stripCount||counts.Length!=stripCount)throw new InvalidDataException("TIFF strip count disagrees with image geometry.");
            for(var i=0;i<offsets.Length;i++)
            {
                Charge(8);var n=Math.Min((long)rows,(long)y-(i%stripsPerPlane)*(long)rows)*scanlineBytes;
                if(compression==1&&counts[i]!=n)throw new InvalidDataException("TIFF uncompressed strip byte count disagrees with geometry.");
                if(counts[i]==0)throw new InvalidDataException("TIFF strip data cannot be empty.");
                var start=Range(offsets[i],counts[i]);ranges.Add((start,checked(start+(int)counts[i])));
            }
            Charge(ranges.Count*(document?32L:16L));ranges.Sort((a,b)=>a.Start.CompareTo(b.Start));for(var i=1;i<ranges.Count;i++)if(ranges[i].Start<ranges[i-1].End)throw new NotSupportedException("TIFF overlapping/shared structural, metadata or strip ranges are unsupported.");
            // Reserve all output writes, including the separate alpha traversal,
            // before allocating/scattering any new planar output.
            Charge((long)x*y*(gray16?14:bilevel||photo==3?6:planar==2?5:4));
            // Reserve one extra RGBA read/write permutation before either output allocation.
            // Orientation1 retains its existing allocation and work count.
            if(orientation!=1)Charge((long)x*y*8);var pixels=new byte[checked((int)((long)x*y*4))];var output=0;
            if(fax)
            {
                var hasReference=compression==4||compression==3&&(t4Options&1)!=0;
                Charge((hasReference?8L*(x+2L):0)+4096);var first=hasReference?new int[checked((int)x+2)]:[];var second=hasReference?new int[checked((int)x+2)]:[];
                for(var i=0;i<offsets.Length;i++)
                    output=CcittGroup4Decoder.DecodeStrip(bytes.Slice((int)offsets[i],(int)counts[i]),(int)x,(int)Math.Min((long)rows,(long)y-i*(long)rows),photo,pixels,output,first,second,ref work,limits.MaxWork,compression,t4Options,fillOrder);
                return Oriented((int)x,(int)y,pixels,orientation);
            }
            if(compression is 8 or 32946)
            {
                var components=planar==2?1:(int)samples;var rowBytes=scanlineBytes;
                var maximumRows=(int)Math.Min(rows,y);var maximumDecoded=checked(rowBytes*maximumRows);
                Charge(ZlibInflater.Workspace.AllocationWork+maximumDecoded);
                var workspace=new ZlibInflater.Workspace();var decoded=new byte[maximumDecoded];
                for(var i=0;i<offsets.Length;i++)
                {
                    var firstRow=(i%stripsPerPlane)*(long)rows;var stripRows=(int)Math.Min((long)rows,y-firstRow);
                    var raw=decoded.AsSpan(0,checked(rowBytes*stripRows));
                    ZlibInflater.Inflate(bytes.Slice((int)offsets[i],(int)counts[i]),raw,workspace,ref work,limits.MaxWork);
                    if(planar==2)output=checked((int)(firstRow*x*4)+(int)(i/stripsPerPlane));
                    for(var r=0;r<stripRows;r++)
                    {
                        var row=raw.Slice(r*rowBytes,rowBytes);
                        if(predictor==2)UndoHorizontal(row,components);
                        WriteRow(row,components,photo,pixels,ref output,planar==2,bilevel?(int)x:0);
                    }
                }
                if(planar==2&&!alpha)for(var at=3;at<pixels.Length;at+=4)pixels[at]=255;
                return Oriented((int)x,(int)y,pixels,orientation);
            }
            if(compression==5)
            {
                // One bounded workspace per image. A strip resets its logical dictionary,
                // never the predictor state of a different row or component plane.
                var components=planar==2?1:(int)samples;var rowBytes=scanlineBytes;
                Charge(16*1024L+rowBytes);var table=new LzwTable();var row=new byte[rowBytes];
                for(var i=0;i<offsets.Length;i++)
                {
                    var firstRow=(i%stripsPerPlane)*(long)rows;
                    if(planar==2)output=checked((int)(firstRow*x*4)+(int)(i/stripsPerPlane));
                    LzwStrip((int)offsets[i],(int)counts[i],(int)Math.Min((long)rows,y-firstRow),row,components,photo,pixels,ref output,table,planar==2,predictor==2,bilevel?(int)x:0);
                }
                if(planar==2&&!alpha)for(var at=3;at<pixels.Length;at+=4)pixels[at]=255;
                return Oriented((int)x,(int)y,pixels,orientation);
            }
            if(planar==2)
            {
                var row=compression==32773?new byte[(int)x]:[];
                for(var i=0;i<offsets.Length;i++)
                {
                    var firstRow=(i%stripsPerPlane)*(long)rows;var component=(int)(i/stripsPerPlane);
                    output=checked((int)(firstRow*x*4)+component);
                    if(compression==32773)
                        PackBitsStrip((int)offsets[i],(int)counts[i],(int)Math.Min((long)rows,y-firstRow),row,1,2,pixels,ref output,true);
                    else
                        for(var at=(int)offsets[i];at<(long)offsets[i]+counts[i];at++){pixels[output]=bytes[at];output+=4;}
                }
                if(!alpha)for(var at=3;at<pixels.Length;at+=4)pixels[at]=255;
                return Oriented((int)x,(int)y,pixels,orientation);
            }
            if(compression==32773)
            {
                if(bilevel||photo==3||gray16)Charge(scanlineBytes);var row=new byte[scanlineBytes];
                for(var i=0;i<offsets.Length;i++)
                {
                    var stripRows=(int)Math.Min((long)rows,(long)y-i*(long)rows);
                    PackBitsStrip((int)offsets[i],(int)counts[i],stripRows,row,(int)samples,photo,pixels,ref output,false,bilevel?(int)x:0);
                }
                return Oriented((int)x,(int)y,pixels,orientation);
            }
            if(bilevel||photo==3||gray16)
            {
                for(var i=0;i<offsets.Length;i++)for(var source=(int)offsets[i];source<(long)offsets[i]+counts[i];source+=scanlineBytes)
                    WriteRow(bytes.Slice(source,scanlineBytes),1,photo,pixels,ref output,false,bilevel?(int)x:0);
                return Oriented((int)x,(int)y,pixels,orientation);
            }
            for(var i=0;i<offsets.Length;i++)for(var source=(int)offsets[i];source<(long)offsets[i]+counts[i];source+=(int)samples)
            {
                if(samples>=3){pixels[output++]=bytes[source];pixels[output++]=bytes[source+1];pixels[output++]=bytes[source+2];}
                else{var raw=photo==0?(byte)(255-bytes[source]):bytes[source];var v=LinearGrayToSrgb[raw];pixels[output++]=v;pixels[output++]=v;pixels[output++]=v;}
                pixels[output++]=alpha?bytes[source+(int)samples-1]:(byte)255;
            }
            return Oriented((int)x,(int)y,pixels,orientation);
        }
        private TiffDecodedImage Oriented(int sourceWidth,int sourceHeight,byte[] pixels,uint orientation)
        {
            if(orientation==1)return new(sourceWidth,sourceHeight,pixels,work);
            var width=orientation>=5?sourceHeight:sourceWidth;var height=orientation>=5?sourceWidth:sourceHeight;
            var result=new byte[pixels.Length]; // work and both bounded buffers reserved before decoding
            for(var y=0;y<sourceHeight;y++)for(var x=0;x<sourceWidth;x++)
            {
                var(dx,dy)=orientation switch
                {
                    2=>(sourceWidth-1-x,y),3=>(sourceWidth-1-x,sourceHeight-1-y),4=>(x,sourceHeight-1-y),
                    5=>(y,x),6=>(sourceHeight-1-y,x),7=>(sourceHeight-1-y,sourceWidth-1-x),8=>(y,sourceWidth-1-x),
                    _=>throw new InvalidDataException("Invalid validated TIFF Orientation.")
                };
                pixels.AsSpan((y*sourceWidth+x)*4,4).CopyTo(result.AsSpan((dy*width+dx)*4,4));
            }
            return new(width,height,result,work);
        }
        private void LzwStrip(int start,int count,int rowCount,byte[] row,int samples,uint photo,byte[] pixels,ref int output,LzwTable table,bool plane,bool predicted,int packedWidth=0)
        {
            if(count>=2&&bytes[start]==0&&(bytes[start+1]&1)!=0)throw new NotSupportedException("Old bit-reversed TIFF LZW is unsupported.");
            var bits=new LzwBits(bytes.Slice(start,count));var width=9;var next=258;var previous=-1;var rowsDone=0;var column=0;
            Charge(1);if(bits.Code(width)!=256)throw new InvalidDataException("TIFF LZW strip must start with ClearCode.");
            while(true)
            {
                Charge(1);var code=bits.Code(width);
                if(code==256){width=9;next=258;previous=-1;continue;}
                if(code==257)
                {
                    if(rowsDone!=rowCount||column!=0)throw new InvalidDataException("TIFF LZW ended before the declared strip size.");
                    bits.RequireEnd();return;
                }
                if(previous<0&&code>=256||code>next||next==4096)throw new InvalidDataException("Invalid TIFF LZW code or uncleared full dictionary.");
                var special=code==next;var walk=special?previous:code;var length=0;
                while(walk>=256)
                {
                    Charge(1);if(walk>=next||length>=4095||table.Prefix[walk]>=walk)throw new InvalidDataException("Invalid TIFF LZW dictionary chain.");
                    table.Stack[length++]=table.Suffix[walk];walk=table.Prefix[walk];
                }
                var first=(byte)walk;table.Stack[length++]=first;
                for(var k=length-1;k>=0;k--)LzwByte(table.Stack[k],row,samples,photo,pixels,ref output,plane,predicted,rowCount,ref rowsDone,ref column,packedWidth);
                if(special)LzwByte(first,row,samples,photo,pixels,ref output,plane,predicted,rowCount,ref rowsDone,ref column,packedWidth);
                if(previous>=0)
                {
                    table.Prefix[next]=(ushort)previous;table.Suffix[next]=first;next++;
                    if(width<12&&next==(1<<width)-1)width++;
                }
                previous=code;
            }
        }
        private void LzwByte(byte value,byte[] row,int samples,uint photo,byte[] pixels,ref int output,bool plane,bool predicted,int rowCount,ref int rowsDone,ref int column,int packedWidth)
        {
            Charge(1);if(rowsDone>=rowCount)throw new InvalidDataException("TIFF LZW contains surplus decoded bytes.");row[column++]=value;
            if(column!=row.Length)return;
            if(predicted)UndoHorizontal(row,samples);
            WriteRow(row,samples,photo,pixels,ref output,plane,packedWidth);column=0;rowsDone++;
        }
        private ushort Sample16(ReadOnlySpan<byte> value)=>little?BinaryPrimitives.ReadUInt16LittleEndian(value):BinaryPrimitives.ReadUInt16BigEndian(value);
        private void UndoHorizontal(Span<byte> row,int samples)
        {
            if(!gray16){Charge(row.Length-samples);for(var i=samples;i<row.Length;i++)row[i]=unchecked((byte)(row[i]+row[i-samples]));return;}
            // TIFF Predictor2 adds complete unsigned samples modulo2^16, not bytes.
            // Gray16 has one component; each scanline starts with a literal sample.
            Charge(4L*(row.Length/2-1));
            for(var i=2;i<row.Length;i+=2){var value=unchecked((ushort)(Sample16(row.Slice(i,2))+Sample16(row.Slice(i-2,2))));if(little)BinaryPrimitives.WriteUInt16LittleEndian(row.Slice(i,2),value);else BinaryPrimitives.WriteUInt16BigEndian(row.Slice(i,2),value);}
        }
        private void WriteRow(ReadOnlySpan<byte> row,int samples,uint photo,byte[] pixels,ref int output,bool plane,int packedWidth=0)
        {
            if(gray16)
            {
                for(var i=0;i<row.Length;i+=2)
                {
                    var value=Sample16(row.Slice(i,2));if(photo==0)value=(ushort)(65535-value);
                    var v=Gray16ToSrgb(value);pixels[output++]=v;pixels[output++]=v;pixels[output++]=v;pixels[output++]=255;
                }
                return;
            }
            if(colorMap!=null)
            {
                var count=1<<paletteBits;var mask=count-1;
                for(var x=0;x<paletteWidth;x++)
                {
                    var index=(row[x*paletteBits/8]>>(8-paletteBits-(x*paletteBits%8)))&mask;
                    // ColorMap stores three 16-bit RGB planes, not grayscale
                    // intensities. Match the existing RGBA8 high-byte policy.
                    pixels[output++]=(byte)(colorMap[index]>>8);
                    pixels[output++]=(byte)(colorMap[count+index]>>8);
                    pixels[output++]=(byte)(colorMap[2*count+index]>>8);
                    pixels[output++]=255;
                }
                return;
            }
            if(packedWidth>0)
            {
                for(var x=0;x<packedWidth;x++)
                {
                    var bit=(row[x>>3]>>(7-(x&7)))&1;var v=(byte)((photo==0?1-bit:bit)*255);
                    pixels[output++]=v;pixels[output++]=v;pixels[output++]=v;pixels[output++]=255;
                }
                return;
            }
            if(plane){foreach(var value in row){pixels[output]=value;output+=4;}return;}
            for(var x=0;x<row.Length;x+=samples)
            {
                if(samples>=3){pixels[output++]=row[x];pixels[output++]=row[x+1];pixels[output++]=row[x+2];}
                else{var raw=photo==0?(byte)(255-row[x]):row[x];var v=LinearGrayToSrgb[raw];pixels[output++]=v;pixels[output++]=v;pixels[output++]=v;}
                pixels[output++]=samples is 2 or 4?row[x+samples-1]:(byte)255;
            }
        }
        private void PackBitsStrip(int start,int count,int rowCount,byte[] row,int samples,uint photo,byte[] pixels,ref int output,bool componentPlane=false,int packedWidth=0)
        {
            var at=start;var end=start+count;
            for(var y=0;y<rowCount;y++)
            {
                var written=0;
                while(written<row.Length)
                {
                    if(at==end)throw new InvalidDataException("TIFF PackBits row is truncated.");
                    Charge(1);var token=unchecked((sbyte)bytes[at++]);
                    if(token==-128)continue;
                    var length=token>=0?token+1:1-token;
                    if(length>row.Length-written)throw new InvalidDataException("TIFF PackBits run crosses a row boundary.");
                    Charge(length);
                    if(token>=0)
                    {
                        if(length>end-at)throw new InvalidDataException("TIFF PackBits literal is truncated.");
                        bytes.Slice(at,length).CopyTo(row.AsSpan(written));at+=length;
                    }
                    else
                    {
                        if(at==end)throw new InvalidDataException("TIFF PackBits repeat value is truncated.");
                        row.AsSpan(written,length).Fill(bytes[at++]);
                    }
                    written+=length;
                }
                WriteRow(row,samples,photo,pixels,ref output,componentPlane,packedWidth);
            }
            // A no-op has no output and is legal anywhere. Extra data-bearing
            // controls after the last complete row are never silently discarded.
            while(at<end){Charge(1);if(bytes[at++]!=128)throw new InvalidDataException("TIFF PackBits strip contains surplus decoded data.");}
        }
    }
    private sealed class LzwTable
    {
        internal readonly ushort[] Prefix=new ushort[4096];
        internal readonly byte[] Suffix=new byte[4096];
        internal readonly byte[] Stack=new byte[4096];
    }
    private ref struct LzwBits(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> data=data;
        private int position=0,remaining=0;
        private uint buffer=0;
        internal int Code(int width)
        {
            while(remaining<width)
            {
                if(position==data.Length)throw new InvalidDataException("TIFF LZW code/EOI is truncated.");
                buffer=(buffer<<8)|data[position++];remaining+=8;
            }
            remaining-=width;var code=(int)(buffer>>remaining);buffer&=(1u<<remaining)-1;return code;
        }
        internal readonly void RequireEnd()
        {if(position!=data.Length||buffer!=0)throw new InvalidDataException("TIFF LZW permits only zero bits to the final byte after EOI; trailing data is unsupported.");}
    }
}
