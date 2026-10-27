using System.Buffers.Binary;
using System.Text;

/// <summary>Authored RGB matrix/linear-or-gamma curve profile; no third-party profile bytes.</summary>
internal static class IccFixture
{
    internal static byte[] Create(double gamma=1)
    {
        var data=new byte[312];void U32(int p,int v)=>BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(p),(uint)v);void Fixed(int p,double v)=>BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(p),(int)Math.Round(v*65536));void Sig(int p,string s)=>Encoding.ASCII.GetBytes(s).CopyTo(data,p);
        U32(0,data.Length);data[8]=4;Sig(12,"mntr");Sig(16,"RGB ");Sig(20,"XYZ ");Sig(36,"acsp");U32(64,1);Fixed(68,.9642);Fixed(72,1);Fixed(76,.8249);U32(128,7);
        var names=new[]{"wtpt","rXYZ","gXYZ","bXYZ","rTRC","gTRC","bTRC"};
        for(var i=0;i<7;i++){var row=132+i*12;Sig(row,names[i]);U32(row+4,i<4?216+i*20:296);U32(row+8,i<4?20:14);}
        var xyz=new[]{new[]{.9642,1,.8249},new[]{.4360747,.2225045,.0139322},new[]{.3850649,.7168786,.0971045},new[]{.1430804,.0606169,.7141733}};
        for(var i=0;i<4;i++){var at=216+i*20;Sig(at,"XYZ ");for(var j=0;j<3;j++)Fixed(at+8+j*4,xyz[i][j]);}
        Sig(296,"curv");U32(304,1);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(308),(ushort)Math.Round(gamma*256));return data;
    }
    internal static byte[] Jpeg(byte[] profile,bool split=false,bool duplicate=false,bool missing=false)
    {
        using var output=new MemoryStream();output.Write([255,216]);
        void Part(int seq,int total,byte[] bytes)
        {
            output.Write([255,226]);Span<byte> length=stackalloc byte[2];BinaryPrimitives.WriteUInt16BigEndian(length,(ushort)(bytes.Length+16));output.Write(length);output.Write("ICC_PROFILE\0"u8);output.WriteByte((byte)seq);output.WriteByte((byte)total);output.Write(bytes);
        }
        if(split){var half=profile.Length/2;Part(2,2,profile[half..]);if(!missing)Part(duplicate?2:1,2,profile[..half]);}else Part(1,1,profile);
        output.Write(JpegFixture.Create(components:3).AsSpan(2));return output.ToArray();
    }
}
