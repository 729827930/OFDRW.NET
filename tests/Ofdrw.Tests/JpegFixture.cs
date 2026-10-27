using System.Buffers.Binary;

/// <summary>Authored minimal JPEGs with DC=AC=0, one-symbol Huffman tables and exact padding/restart bytes.</summary>
internal static class JpegFixture
{
    internal static byte[] Create(bool progressive=false,int width=8,int height=8,int components=1,int restartInterval=0,bool nonInterleaved=false,byte sampling=17)
    {
        using var output=new MemoryStream();output.Write([255,216]);
        void Segment(int marker,byte[] data){output.WriteByte(255);output.WriteByte((byte)marker);Span<byte> size=stackalloc byte[2];BinaryPrimitives.WriteUInt16BigEndian(size,(ushort)(data.Length+2));output.Write(size);output.Write(data);}
        Segment(219,new byte[]{0}.Concat(Enumerable.Repeat((byte)1,64)).ToArray());
        var frame=new byte[6+components*3];frame[0]=8;BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(1),(ushort)height);BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(3),(ushort)width);frame[5]=(byte)components;for(var i=0;i<components;i++){frame[6+i*3]=(byte)(i+1);frame[7+i*3]=sampling;}
        Segment(progressive?194:192,frame);var tables=new byte[36];tables[1]=1;tables[18]=16;tables[19]=1;Segment(196,tables);
        if(restartInterval>0){var dri=new byte[2];BinaryPrimitives.WriteUInt16BigEndian(dri,(ushort)restartInterval);Segment(221,dri);}
        var count=((width+7)/8)*((height+7)/8);
        void Scan(int[] ids,int ss,int se,int bitsPerMcu)
        {
            var header=new byte[1+ids.Length*2+3];header[0]=(byte)ids.Length;for(var i=0;i<ids.Length;i++)header[1+i*2]=(byte)ids[i];header[^3]=(byte)ss;header[^2]=(byte)se;Segment(218,header);
            var value=0;var bits=0;var restart=0;
            void Emit(){output.WriteByte((byte)value);if(value==255)output.WriteByte(0);value=bits=0;}
            void Bit(int bit){value=(value<<1)|bit;if(++bits==8)Emit();}
            void Align(){if(bits>0)while(bits!=0)Bit(1);}
            for(var mcu=0;mcu<count;mcu++)
            {
                if(mcu>0&&restartInterval>0&&mcu%restartInterval==0){Align();output.Write([255,(byte)(208+restart++%8)]);}
                for(var i=0;i<bitsPerMcu;i++)Bit(0);
            }
            Align();
        }
        var ids=Enumerable.Range(1,components).ToArray();
        if(progressive){Scan(ids,0,0,components);foreach(var id in ids)Scan([id],1,63,1);}else if(nonInterleaved){foreach(var id in ids)Scan([id],0,63,2);}else Scan(ids,0,63,components*2);
        output.Write([255,217]);return output.ToArray();
    }
    internal static int EntropyOffset(byte[] jpeg)
    {
        var at=2;while(at<jpeg.Length){var marker=jpeg[at+1];var length=BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(at+2));at+=2+length;if(marker==218)return at;}throw new Exception("No scan.");
    }
}
