using System.Buffers.Binary;
using System.Text;

namespace Ofdrw.Font;

public sealed record CffSubsetLimits(int MaxInputBytes=32*1024*1024,int MaxGlyphs=65535);

/// <summary>Result of a same-length CFF glyph cull: unused charstrings become endchar padding,
/// glyph IDs/count, all CFF offsets and the outer OTF table length stay unchanged.</summary>
public sealed record CffSubsetResult(byte[] FontBytes,int GlyphCount,int KeptGlyphs,int RemovedGlyphs,int OriginalBytes,int NewBytes,bool Changed);

/// <summary>First bounded CFF subset stage: standalone OpenType/CFF (OTTO) fonts only. Parses the CFF
/// header/INDEXes/Top DICT to find CharStrings, replaces unused entries with same-length endchar
/// padding, keeps used charstrings byte-exact and rewrites sfnt table checksums/head adjustment.
/// CFF2, raw CFF, TTC payloads, CID/charset changes, glyph renumbering and cmap pruning are out of scope.</summary>
public static class CffSubsetter
{
    private sealed record Table(string Tag,int Offset,int Length);

    public static CffSubsetResult Cull(ReadOnlySpan<byte> font,IEnumerable<ushort> usedGlyphs,CffSubsetLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(usedGlyphs);limits??=new();
        if(limits.MaxInputBytes is <1 or >64*1024*1024||limits.MaxGlyphs is <1 or >65535)throw new ArgumentOutOfRangeException(nameof(limits));
        if(font.Length<12||font.Length>limits.MaxInputBytes)throw new InvalidDataException("CFF/OTF input byte limit exceeded or truncated.");
        if(BinaryPrimitives.ReadUInt32BigEndian(font)!=0x4f54544fu)throw new NotSupportedException("CFF culling requires standalone OTTO sfnt bytes; TTC/raw CFF/TrueType refuse.");
        var numTables=BinaryPrimitives.ReadUInt16BigEndian(font[4..]);
        if(numTables is <1 or >512||12+16*numTables>font.Length)throw new InvalidDataException("OTF table directory is invalid.");
        var tables=new Dictionary<string,Table>(StringComparer.Ordinal);var records=new List<(string Tag,uint Checksum,Table Table)>();
        for(var i=0;i<numTables;i++)
        {
            var at=12+16*i;var tag=Encoding.ASCII.GetString(font.Slice(at,4));var checksum=BinaryPrimitives.ReadUInt32BigEndian(font[(at+4)..]);var offset=(int)BinaryPrimitives.ReadUInt32BigEndian(font[(at+8)..]);var length=(int)BinaryPrimitives.ReadUInt32BigEndian(font[(at+12)..]);
            if(offset<0||length<0||(long)offset+length>font.Length)throw new InvalidDataException("OTF table extent is invalid.");
            var table=new Table(tag,offset,length);if(!tables.TryAdd(tag,table))throw new InvalidDataException("Duplicate OTF table tag.");records.Add((tag,checksum,table));
        }
        if(!tables.TryGetValue("CFF ",out var cff))throw new NotSupportedException("OTF font has no CFF table.");
        if(!tables.TryGetValue("maxp",out var maxp)||maxp.Length<6)throw new NotSupportedException("OTF font requires maxp for CFF culling.");
        var glyphCount=BinaryPrimitives.ReadUInt16BigEndian(font[(maxp.Offset+4)..]);if(glyphCount<1||glyphCount>limits.MaxGlyphs)throw new InvalidDataException("CFF glyph count is outside the bounded limit.");
        var cffData=font.Slice(cff.Offset,cff.Length).ToArray();var charStrings=FindCharStrings(cffData,glyphCount);
        var keep=new bool[glyphCount];keep[0]=true;var used=new HashSet<ushort>();foreach(var glyph in usedGlyphs){if(glyph>=glyphCount)throw new InvalidDataException("Used glyph ID is outside the CFF glyph count.");keep[glyph]=true;used.Add(glyph);}
        var changed=false;
        for(var i=0;i<glyphCount;i++)
        {
            if(keep[i])continue;var(start,end)=charStrings[i];var length=end-start;if(length<=0)continue;
            cffData[start]=0x0e;for(var j=1;j<length;j++)cffData[start+j]=0;changed=true;
        }
        if(!changed)return new(font.ToArray(),glyphCount,keep.Count(v=>v),glyphCount-keep.Count(v=>v),font.Length,font.Length,false);
        var output=RewriteSfnt(font,records,cffData);
        return new(output,glyphCount,keep.Count(v=>v),glyphCount-keep.Count(v=>v),font.Length,output.Length,true);
    }

    private static (int Start,int End)[] FindCharStrings(ReadOnlySpan<byte> cff,int glyphCount)
    {
        if(cff.Length<4)throw new InvalidDataException("CFF header is truncated.");
        var major=cff[0];if(major!=1)throw new NotSupportedException("Only CFF version 1 (not CFF2) is supported.");var hdrSize=cff[2];if(hdrSize<4||hdrSize>cff.Length)throw new InvalidDataException("CFF header size is invalid.");
        int at=hdrSize;var name=ReadIndex(cff,at,out at);_=name;
        var topDicts=ReadIndex(cff,at,out at);if(topDicts.Count<1)throw new InvalidDataException("CFF Top DICT INDEX is empty.");
        var strings=ReadIndex(cff,at,out at);_=strings;var globalSubr=ReadIndex(cff,at,out at);_=globalSubr;
        var dictStart=topDicts[0].Start;var dictEnd=topDicts[0].End;var offset=FindDictOperator(cff,dictStart,dictEnd,17)??throw new InvalidDataException("CFF Top DICT has no CharStrings offset.");
        var entries=ReadIndex(cff,offset,out _);if(entries.Count!=glyphCount)throw new InvalidDataException("CFF CharStrings count differs from maxp glyph count.");
        var result=new (int,int)[entries.Count];for(var i=0;i<entries.Count;i++)result[i]=entries[i];return result;
    }

    private static List<(int Start,int End)> ReadIndex(ReadOnlySpan<byte> cff,int offset,out int next)
    {
        if(offset<0||offset+2>cff.Length)throw new InvalidDataException("CFF INDEX header is truncated.");
        var count=BinaryPrimitives.ReadUInt16BigEndian(cff[offset..]);if(count==0){next=offset+2;return [];}
        if(offset+3>cff.Length)throw new InvalidDataException("CFF INDEX offSize is missing.");var offSize=cff[offset+2];if(offSize is <1 or >4)throw new InvalidDataException("CFF INDEX offSize is invalid.");
        var offsetsAt=offset+3;var dataAt=checked(offsetsAt+(count+1)*offSize);if(dataAt>cff.Length)throw new InvalidDataException("CFF INDEX offsets exceed the table.");
        var offsets=new int[count+1];for(var i=0;i<=count;i++){var value=0;for(var b=0;b<offSize;b++)value=checked((value<<8)|cff[offsetsAt+i*offSize+b]);offsets[i]=value;}
        if(offsets[0]!=1)throw new InvalidDataException("CFF INDEX first offset must be1.");
        var result=new List<(int,int)>(count);
        for(var i=0;i<count;i++){if(offsets[i]<1||offsets[i+1]<offsets[i])throw new InvalidDataException("CFF INDEX offsets are not monotonic.");var start=checked(dataAt+offsets[i]-1);var end=checked(dataAt+offsets[i+1]-1);if(start<dataAt||end>cff.Length)throw new InvalidDataException("CFF INDEX entry exceeds the table.");result.Add((start,end));}
        next=checked(dataAt+offsets[count]-1);return result;
    }

    private static int? FindDictOperator(ReadOnlySpan<byte> dict,int start,int end,int wanted)
    {
        var operands=new List<double>();var at=start;
        while(at<end)
        {
            var b=dict[at++];
            if(b>=32&&b<=246)operands.Add(b-139);
            else if(b>=247&&b<=250){if(at>=end)throw new InvalidDataException("CFF DICT number is truncated.");operands.Add((b-247)*256+dict[at++]+108);}
            else if(b>=251&&b<=254){if(at>=end)throw new InvalidDataException("CFF DICT number is truncated.");operands.Add(-(b-251)*256-dict[at++]-108);}
            else if(b==28){if(at+1>=end)throw new InvalidDataException("CFF DICT int16 is truncated.");operands.Add(BinaryPrimitives.ReadInt16BigEndian(dict[at..]));at+=2;}
            else if(b==29){if(at+3>=end)throw new InvalidDataException("CFF DICT int32 is truncated.");operands.Add(BinaryPrimitives.ReadInt32BigEndian(dict[at..]));at+=4;}
            else if(b==30){var done=false;while(at<end&&!done){var nib=dict[at++];done=(nib&0x0f)==0x0f||(nib>>4)==0x0f;}operands.Add(0);}
            else if(b==255){if(at+3>=end)throw new InvalidDataException("CFF DICT fixed number is truncated.");operands.Add(BinaryPrimitives.ReadInt32BigEndian(dict[at..])/65536d);at+=4;}
            else
            {
                int op=b;if(b==12){if(at>=end)throw new InvalidDataException("CFF DICT escaped operator is truncated.");op=1200+dict[at++];}
                if(op==wanted){if(operands.Count<1)return null;var value=operands[^1];if(value<0||value>int.MaxValue||Math.Abs(value-Math.Round(value))>1e-9)return null;return (int)Math.Round(value);}
                operands.Clear();
            }
        }
        return null;
    }

    private static byte[] RewriteSfnt(ReadOnlySpan<byte> font,List<(string Tag,uint Checksum,Table Table)> records,byte[] cffData)
    {
        var count=records.Count;var offsets=new int[count];var lengths=new int[count];var checksums=new uint[count];var datas=new byte[count][];
        var outLength=12+16*count;
        for(var i=0;i<count;i++)
        {
            var data=records[i].Tag=="CFF "?cffData:font.Slice(records[i].Table.Offset,records[i].Table.Length).ToArray();
            if(records[i].Tag=="head"){if(data.Length<54)throw new InvalidDataException("OTF head table is too short.");data[8]=data[9]=data[10]=data[11]=0;}
            datas[i]=data;lengths[i]=data.Length;checksums[i]=Sum(data);offsets[i]=outLength;outLength=checked(outLength+((data.Length+3)&~3));
        }
        var output=new byte[outLength];BinaryPrimitives.WriteUInt32BigEndian(output,0x4f54544fu);BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4),checked((ushort)count));
        var power=1;var selector=0;while(power*2<=count){power*=2;selector++;}BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(6),checked((ushort)(power*16)));BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(8),checked((ushort)selector));BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(10),checked((ushort)(count*16-power*16)));
        var headOffset=-1;
        for(var i=0;i<count;i++)
        {
            var at=12+16*i;Encoding.ASCII.GetBytes(records[i].Tag,output.AsSpan(at,4));BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at+4),checksums[i]);BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at+8),checked((uint)offsets[i]));BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at+12),checked((uint)lengths[i]));datas[i].CopyTo(output.AsSpan(offsets[i]));if(records[i].Tag=="head")headOffset=offsets[i];
        }
        if(headOffset<0)throw new InvalidDataException("OTF head table is missing.");
        var adjustment=unchecked(0xB1B0AFBAu-Sum(output));BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(headOffset+8),adjustment);return output;
    }

    private static uint Sum(ReadOnlySpan<byte> data)
    {
        uint sum=0;var i=0;for(;i+4<=data.Length;i+=4)sum=unchecked(sum+BinaryPrimitives.ReadUInt32BigEndian(data[i..]));if(i<data.Length){Span<byte> tail=stackalloc byte[4];data[i..].CopyTo(tail);sum=unchecked(sum+BinaryPrimitives.ReadUInt32BigEndian(tail));}return sum;
    }
}
