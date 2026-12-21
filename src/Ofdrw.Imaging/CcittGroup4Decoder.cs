namespace Ofdrw.Imaging;

/// <summary>Internal TIFF CCITT RLE, T.4 and basic T.6 strips. No transport or uncompressed extension.</summary>
internal static class CcittGroup4Decoder
{
    // Functional codeword/run mappings from TIFF6 Tables1/2 (printed45-47), also T.6 Tables2/3.
    // Original decoder code; no third-party codec source is included.
    private const string WhiteTerm="00110101 000111 0111 1000 1011 1100 1110 1111 10011 10100 00111 01000 001000 000011 110100 110101 101010 101011 0100111 0001100 0001000 0010111 0000011 0000100 0101000 0101011 0010011 0100100 0011000 00000010 00000011 00011010 00011011 00010010 00010011 00010100 00010101 00010110 00010111 00101000 00101001 00101010 00101011 00101100 00101101 00000100 00000101 00001010 00001011 01010010 01010011 01010100 01010101 00100100 00100101 01011000 01011001 01011010 01011011 01001010 01001011 00110010 00110011 00110100";
    private const string BlackTerm="0000110111 010 11 10 011 0011 0010 00011 000101 000100 0000100 0000101 0000111 00000100 00000111 000011000 0000010111 0000011000 0000001000 00001100111 00001101000 00001101100 00000110111 00000101000 00000010111 00000011000 000011001010 000011001011 000011001100 000011001101 000001101000 000001101001 000001101010 000001101011 000011010010 000011010011 000011010100 000011010101 000011010110 000011010111 000001101100 000001101101 000011011010 000011011011 000001010100 000001010101 000001010110 000001010111 000001100100 000001100101 000001010010 000001010011 000000100100 000000110111 000000111000 000000100111 000000101000 000001011000 000001011001 000000101011 000000101100 000001011010 000001100110 000001100111";
    private const string WhiteMake="11011 10010 010111 0110111 00110110 00110111 01100100 01100101 01101000 01100111 011001100 011001101 011010010 011010011 011010100 011010101 011010110 011010111 011011000 011011001 011011010 011011011 010011000 010011001 010011010 011000 010011011";
    private const string BlackMake="0000001111 000011001000 000011001001 000001011011 000000110011 000000110100 000000110101 0000001101100 0000001101101 0000001001010 0000001001011 0000001001100 0000001001101 0000001110010 0000001110011 0000001110100 0000001110101 0000001110110 0000001110111 0000001010010 0000001010011 0000001010100 0000001010101 0000001011010 0000001011011 0000001100100 0000001100101";
    private const string CommonMake="00000001000 00000001100 00000001101 000000010010 000000010011 000000010100 000000010101 000000010110 000000010111 000000011100 000000011101 000000011110 000000011111";
    private static readonly Dictionary<int,int> White=Codes(WhiteTerm,WhiteMake);
    private static readonly Dictionary<int,int> Black=Codes(BlackTerm,BlackMake);
    private static Dictionary<int,int> Codes(string term,string make)
    {
        var d=new Dictionary<int,int>();var t=term.Split(' ');var m=make.Split(' ');var c=CommonMake.Split(' ');
        if(t.Length!=64||m.Length!=27||c.Length!=13)throw new InvalidOperationException("Invalid fixed CCITT codebook.");
        void Add(string word,int value)=>d.Add((word.Length<<16)|Convert.ToInt32(word,2),value);
        for(var i=0;i<t.Length;i++)Add(t[i],i);
        for(var i=0;i<m.Length;i++)Add(m[i],64*(i+1));
        for(var i=0;i<c.Length;i++)Add(c[i],1792+64*i);
        return d;
    }
    internal static int DecodeStrip(ReadOnlySpan<byte> source,int width,int rows,uint photo,byte[] pixels,int output,int[] first,int[] second,ref long work,long maxWork,uint compression=4,uint t4Options=0,uint fillOrder=1,bool requireEofb=true)
    {
        var input=new Bits(source,ref work,maxWork,fillOrder==2);var reference=first;var current=second;var referenceCount=2;
        var hasReference=compression==4||(compression==3&&(t4Options&1)!=0);
        if(hasReference)reference[0]=reference[1]=width; // Every strip starts independently.
        for(var y=0;y<rows;y++)
        {
            var at=0;var black=false;var initial=true;var refIndex=0;var changes=0;
            var oneDimensional=compression==2;
            if(compression==3)
            {
                input.Eol((t4Options&4)!=0);
                oneDimensional=(t4Options&1)==0||input.Tag()!=0;
                if(y==0&&!oneDimensional)throw new InvalidDataException("Each T.4 strip must begin with a one-dimensional row.");
            }
            if(oneDimensional)
            {
                while(at<width)
                {
                    var run=input.Run(black,width-at);
                    if(run==0&&!initial)throw new InvalidDataException("CCITT zero run is allowed only for the initial white run.");
                    at+=run;if(hasReference)Append(current,ref changes,at,width,ref input);
                    Fill(pixels,ref output,run,black,photo);black=!black;initial=false;
                }
                if(compression==2)input.Align(false); // TIFF RLE ignores unused row-tail bits.
            }
            else while(at<width)
            {
                input.Charge(1);var mode=input.Mode();
                while(refIndex<referenceCount&& (reference[refIndex]<at||!initial&&reference[refIndex]==at)){input.Charge(1);refIndex++;}
                var b=refIndex;if((b&1)!=(black?1:0))b++;
                var b1=b<referenceCount?reference[b]:width;var b2=b+1<referenceCount?reference[b+1]:width;
                if(mode==4) // pass: current color continues through b2
                {
                    if(b2<=at)throw new InvalidDataException("CCITT pass mode does not advance.");
                    Fill(pixels,ref output,b2-at,black,photo);at=b2;
                }
                else if(mode==5) // horizontal: two alternating runs
                {
                    var one=input.Run(black,width-at);var mid=at+one;var two=input.Run(!black,width-mid);var end=mid+two;
                    if(end<=at)throw new InvalidDataException("CCITT horizontal mode does not advance.");
                    Append(current,ref changes,mid,width,ref input);Append(current,ref changes,end,width,ref input);
                    Fill(pixels,ref output,one,black,photo);Fill(pixels,ref output,two,!black,photo);at=end;
                }
                else // signed vertical displacement of a1 from b1
                {
                    var end=b1+mode;if(end<at||end>width)throw new InvalidDataException("CCITT vertical transition is outside the row.");
                    Append(current,ref changes,end,width,ref input);Fill(pixels,ref output,end-at,black,photo);at=end;black=!black;
                }
                initial=false;
            }
            if(hasReference)
            {
                current[changes++]=width;current[changes++]=width;
                (reference,current)=(current,reference);referenceCount=changes;
            }
        }
        // Deliberately strict TIFF subset: full row count, EOFB, then only the
        // minimum zero bits to the byte boundary. No early-white reconstruction.
        if(compression==4){if(requireEofb)input.End();else input.OptionalEnd();}else input.PlainEnd();return output;
    }
    private static void Append(int[] changes,ref int count,int position,int width,ref Bits input)
    {
        if(position==width)return;
        input.Charge(1);
        if(count>=width||count>0&&position<=changes[count-1])throw new InvalidDataException("CCITT changing elements do not increase.");
        changes[count++]=position;
    }
    private static void Fill(byte[] pixels,ref int output,int count,bool black,uint photo)
    {
        var v=(byte)((black==(photo==0))?0:255);
        for(var i=0;i<count;i++){pixels[output++]=v;pixels[output++]=v;pixels[output++]=v;pixels[output++]=255;}
    }
    private ref struct Bits(ReadOnlySpan<byte> data,ref long work,long limit,bool leastSignificantFirst)
    {
        private readonly ReadOnlySpan<byte> data=data;
        private ref long work=ref work;
        private readonly long limit=limit;
        private readonly bool leastSignificantFirst=leastSignificantFirst;
        private int position;
        internal void Charge(long n){if(n>limit-work)throw new InvalidDataException("TIFF decoding work budget exceeded.");work+=n;}
        private int Bit()
        {
            Charge(1);if(position/8>=data.Length)throw new InvalidDataException("CCITT strip is truncated.");
            var shift=leastSignificantFirst?position&7:7-(position&7);
            var value=(data[position>>3]>>shift)&1;position++;return value;
        }
        internal int Tag()=>Bit();
        internal void Eol(bool aligned)
        {
            if(aligned)
            {
                var fill=(8-((position+12)&7))&7;
                for(var i=0;i<fill;i++)if(Bit()!=0)throw new InvalidDataException("T.4 EOL fill bits must be zero.");
            }
            for(var i=0;i<12;i++)if(Bit()!=(i==11?1:0))throw new InvalidDataException("T.4 EOL is missing or malformed.");
        }
        internal void Align(bool requireZero)
        {while((position&7)!=0){var bit=Bit();if(requireZero&&bit!=0)throw new InvalidDataException("CCITT nonzero final padding is unsupported.");}}
        internal void PlainEnd()
        {
            Align(true);
            if(position/8!=data.Length)throw new InvalidDataException("CCITT surplus bytes or transport RTC are unsupported.");
        }
        internal int Mode()
        {
            if(Bit()!=0)return 0;
            if(Bit()!=0)return Bit()==0?-1:1;
            if(Bit()!=0)return 5;
            if(Bit()!=0)return 4;
            if(Bit()!=0)return Bit()==0?-2:2;
            if(Bit()!=0)return Bit()==0?-3:3;
            if(Bit()!=0)throw new NotSupportedException("CCITT T.6 extension/uncompressed mode is unsupported.");
            throw new InvalidDataException("Invalid CCITT mode or premature end-of-block.");
        }
        internal int Run(bool black,int maximum)
        {
            var total=0;var codes=black?Black:White;
            while(true)
            {
                var word=0;var length=0;var value=-1;
                while(length<13){word=(word<<1)|Bit();length++;if(codes.TryGetValue((length<<16)|word,out value))break;value=-1;}
                if(value<0)throw new InvalidDataException("Invalid CCITT run code.");
                if(value>maximum-total)throw new InvalidDataException("CCITT run exceeds declared row width.");
                total+=value;if(value<64)return total;
            }
        }
        internal void End()
        {
            for(var i=0;i<24;i++)if(Bit()!= (i%12==11?1:0))throw new InvalidDataException("CCITT EOFB is missing or malformed.");
            while((position&7)!=0)if(Bit()!=0)throw new InvalidDataException("CCITT nonzero final padding is unsupported.");
            if(position/8!=data.Length)throw new InvalidDataException("CCITT surplus bytes after EOFB are unsupported.");
        }
        internal void OptionalEnd()
        {
            // JBIG2 MMR (ITU-T T.88 §6.2.6): EOFB is optional; consume 24-bit EOFB when present, otherwise byte-align.
            var remainingBits=data.Length*8-position;
            if(remainingBits>=24)
            {
                var saved=position;var isEofb=true;
                for(var i=0;i<24;i++)if(Bit()!=(i%12==11?1:0)){isEofb=false;break;}
                if(!isEofb)position=saved;
            }
            while((position&7)!=0)if(Bit()!=0)throw new InvalidDataException("JBIG2 MMR nonzero final padding.");
        }
    }
}
