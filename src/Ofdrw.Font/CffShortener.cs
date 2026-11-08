using System.Buffers.Binary;
using System.Text;

namespace Ofdrw.Font;

/// <summary>First non-CID CFF CharStrings INDEX rebuild: unused charstrings become a single
/// endchar (0x0E), the INDEX offsets/table are rebuilt and Top DICT absolute offsets (charset,
/// Encoding, CharStrings, Private) are re-encoded for the new layout. CID-keyed CFF, CFF2 and
/// raw CFF refuse. Real payload shortening only; glyph IDs/order and used charstrings are kept.</summary>
public static class CffShortener
{
    private sealed record Table(string Tag,int Offset,int Length);

    public static CffSubsetResult Shorten(ReadOnlySpan<byte> font,IEnumerable<ushort> usedGlyphs,CffSubsetLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(usedGlyphs);limits??=new();
        if(font.Length<12||font.Length>limits.MaxInputBytes)throw new InvalidDataException("CFF/OTF input byte limit exceeded or truncated.");
        if(BinaryPrimitives.ReadUInt32BigEndian(font)!=0x4f54544fu)throw new NotSupportedException("CFF shortening requires standalone OTTO sfnt bytes; TTC/raw CFF refuse.");
        var records=ReadSfnt(font);var cff=records.Single(r=>r.Tag=="CFF ").Table;var maxp=records.Single(r=>r.Tag=="maxp").Table;
        var glyphCount=BinaryPrimitives.ReadUInt16BigEndian(font[(maxp.Offset+4)..]);if(glyphCount<1||glyphCount>limits.MaxGlyphs)throw new InvalidDataException("CFF glyph count is outside the bounded limit.");
        var keep=new bool[glyphCount];keep[0]=true;foreach(var glyph in usedGlyphs){if(glyph>=glyphCount)throw new InvalidDataException("Used glyph ID is outside the CFF glyph count.");keep[glyph]=true;}
        var cffData=font.Slice(cff.Offset,cff.Length).ToArray();
        if(cffData.Length<4)throw new InvalidDataException("CFF header is truncated.");
        var hdrSize=cffData[2];if(hdrSize<4||hdrSize>cffData.Length)throw new InvalidDataException("CFF header size is invalid.");
        int at=hdrSize;var nameStart=at;var name=ReadIndex(cffData,at,out at);var nameEnd=at;var topStart=at;var top=ReadIndex(cffData,at,out at);var topEnd=at;var strStart=at;var strings=ReadIndex(cffData,at,out at);var strEnd=at;var gStart=at;var global=ReadIndex(cffData,at,out at);var dataStart=at;
        if(top.Count!=1)throw new NotSupportedException("CFF shortening requires exactly one Top DICT.");
        var dict=cffData[top[0].Start..top[0].End];var offsets=new Dictionary<int,int>();ParseTopDict(dict,offsets);
        var cid=offsets.ContainsKey(1230)||offsets.ContainsKey(1236)||offsets.ContainsKey(1237);
        var fdArrayOffset=0;var fdArrayEnd=0;List<(int Start,int End)>? fdDicts=null;
        if(cid)
        {
            if(!offsets.TryGetValue(1236,out fdArrayOffset)||!offsets.TryGetValue(1237,out _))throw new NotSupportedException("CID CFF requires both FDArray and FDSelect offsets.");
            fdDicts=ReadIndex(cffData,fdArrayOffset,out fdArrayEnd);if(fdDicts.Count<1)throw new InvalidDataException("CID CFF FDArray INDEX is empty.");
        }
        if(!offsets.TryGetValue(17,out var csOffset))throw new InvalidDataException("CFF Top DICT has no CharStrings offset.");
        var entries=ReadIndex(cffData,csOffset,out var csEnd);if(entries.Count!=glyphCount)throw new InvalidDataException("CFF CharStrings count differs from maxp glyph count.");
        if(cid&&fdArrayOffset<csEnd)throw new NotSupportedException("CID CFF layout with FDArray before CharStrings is unsupported.");
        var newCs=BuildIndex(Enumerable.Range(0,glyphCount).Select(i=>{if(!keep[i])return new byte[]{0x0e};var e=entries[i];return cffData[e.Start..e.End];}).ToList());
        var oldCsLength=csEnd-csOffset;var csDelta=newCs.Length-oldCsLength;var oldTopLength=topEnd-topStart;var topDelta=0;var fdDelta=0;byte[] newTopIndex=Array.Empty<byte>();var newFdArray=Array.Empty<byte>();
        for(var iteration=0;iteration<8;iteration++)
        {
            var dt=topDelta;var df=fdDelta;
            int Map(int oldPos){if(oldPos<0)throw new InvalidDataException("CFF negative offset.");if(oldPos<dataStart)throw new InvalidDataException("CFF offset points before the data area.");if(oldPos>csOffset&&oldPos<csEnd)throw new InvalidDataException("CFF offset points inside CharStrings.");return oldPos+dt+(oldPos>=csEnd?csDelta:0)+(cid&&oldPos>=fdArrayEnd?df:0);}
            var patchedTop=PatchTopDict(dict,Map);var candidateTop=BuildIndex([patchedTop]);
            var candidateTopDelta=candidateTop.Length-oldTopLength;var candidateFdDelta=0;
            if(cid)
            {
                var patchedFds=new List<byte[]>(fdDicts!.Count);foreach(var entry in fdDicts)patchedFds.Add(PatchTopDict(cffData.AsSpan(entry.Start,entry.End-entry.Start).ToArray(),Map));
                var candidateFd=BuildIndex(patchedFds);candidateFdDelta=candidateFd.Length-(fdArrayEnd-fdArrayOffset);newFdArray=candidateFd;
            }
            newTopIndex=candidateTop;
            if(candidateTopDelta==topDelta&&candidateFdDelta==fdDelta)break;
            topDelta=candidateTopDelta;fdDelta=candidateFdDelta;
        }
        using var output=new MemoryStream();output.Write(cffData,0,hdrSize);output.Write(cffData,nameStart,nameEnd-nameStart);
        output.Write(newTopIndex);output.Write(cffData,strStart,strEnd-strStart);output.Write(cffData,gStart,globalEnd(cffData,gStart,global)-gStart);
        output.Write(cffData,dataStart,csOffset-dataStart);output.Write(newCs);
        if(cid){output.Write(cffData,csEnd,fdArrayOffset-csEnd);output.Write(newFdArray);output.Write(cffData,fdArrayEnd,cffData.Length-fdArrayEnd);}
        else output.Write(cffData,csEnd,cffData.Length-csEnd);
        var shortened=output.ToArray();
        var result=RewriteSfnt(font,records,shortened);
        return new(result,glyphCount,keep.Count(v=>v),glyphCount-keep.Count(v=>v),font.Length,result.Length,true);
    }

    private static int globalEnd(ReadOnlySpan<byte> cff,int start,List<(int Start,int End)> entries)=>entries.Count==0?start+2:entries[^1].End;
    private static List<(string Tag,uint Checksum,Table Table)> ReadSfnt(ReadOnlySpan<byte> font)
    {
        var count=BinaryPrimitives.ReadUInt16BigEndian(font[4..]);if(count is <1 or >512||12+16*count>font.Length)throw new InvalidDataException("OTF table directory is invalid.");
        var records=new List<(string,uint,Table)>();for(var i=0;i<count;i++){var at=12+16*i;var tag=Encoding.ASCII.GetString(font.Slice(at,4));var checksum=BinaryPrimitives.ReadUInt32BigEndian(font[(at+4)..]);var offset=(int)BinaryPrimitives.ReadUInt32BigEndian(font[(at+8)..]);var length=(int)BinaryPrimitives.ReadUInt32BigEndian(font[(at+12)..]);if(offset<0||length<0||(long)offset+length>font.Length)throw new InvalidDataException("OTF table extent is invalid.");records.Add((tag,checksum,new Table(tag,offset,length)));}return records;
    }
    private static List<(int Start,int End)> ReadIndex(ReadOnlySpan<byte> cff,int offset,out int next)
    {
        if(offset<0||offset+2>cff.Length)throw new InvalidDataException("CFF INDEX header is truncated.");
        var count=BinaryPrimitives.ReadUInt16BigEndian(cff[offset..]);if(count==0){next=offset+2;return [];}
        if(offset+3>cff.Length)throw new InvalidDataException("CFF INDEX offSize is missing.");var offSize=cff[offset+2];if(offSize is <1 or >4)throw new InvalidDataException("CFF INDEX offSize is invalid.");
        var offsetsAt=offset+3;var dataAt=checked(offsetsAt+(count+1)*offSize);if(dataAt>cff.Length)throw new InvalidDataException("CFF INDEX offsets exceed the table.");
        var offsets=new int[count+1];for(var i=0;i<=count;i++){var value=0;for(var b=0;b<offSize;b++)value=checked((value<<8)|cff[offsetsAt+i*offSize+b]);offsets[i]=value;}
        if(offsets[0]!=1)throw new InvalidDataException("CFF INDEX first offset must be1.");
        var result=new List<(int,int)>(count);for(var i=0;i<count;i++){if(offsets[i]<1||offsets[i+1]<offsets[i])throw new InvalidDataException("CFF INDEX offsets are not monotonic.");var start=checked(dataAt+offsets[i]-1);var end=checked(dataAt+offsets[i+1]-1);if(start<dataAt||end>cff.Length)throw new InvalidDataException("CFF INDEX entry exceeds the table.");result.Add((start,end));}
        next=checked(dataAt+offsets[count]-1);return result;
    }
    private static void ParseTopDict(ReadOnlySpan<byte> dict,Dictionary<int,int> values)
    {
        var operands=new List<int>();var at=0;
        while(at<dict.Length){var b=dict[at++];if(b>=32&&b<=246)operands.Add(b-139);else if(b>=247&&b<=250){if(at>=dict.Length)throw new InvalidDataException("CFF DICT number is truncated.");operands.Add((b-247)*256+dict[at++]+108);}else if(b>=251&&b<=254){if(at>=dict.Length)throw new InvalidDataException("CFF DICT number is truncated.");operands.Add(-(b-251)*256-dict[at++]-108);}else if(b==28){if(at+1>=dict.Length)throw new InvalidDataException("CFF DICT int16 is truncated.");operands.Add(BinaryPrimitives.ReadInt16BigEndian(dict[at..]));at+=2;}else if(b==29){if(at+3>=dict.Length)throw new InvalidDataException("CFF DICT int32 is truncated.");operands.Add(BinaryPrimitives.ReadInt32BigEndian(dict[at..]));at+=4;}else if(b==30){var done=false;while(at<dict.Length&&!done){var nib=dict[at++];done=(nib&0x0f)==0x0f||(nib>>4)==0x0f;}operands.Add(0);}else if(b==255){if(at+3>=dict.Length)throw new InvalidDataException("CFF DICT fixed number is truncated.");operands.Add((int)(BinaryPrimitives.ReadInt32BigEndian(dict[at..])/65536d));at+=4;}else{int op=b;if(b==12){if(at>=dict.Length)throw new InvalidDataException("CFF DICT escaped operator is truncated.");op=1200+dict[at++];}values[op]=operands.Count>0?operands[^1]:0;operands.Clear();}}
    }
    private static byte[] PatchTopDict(ReadOnlySpan<byte> dict,Func<int,int> map)
    {
        using var output=new MemoryStream();var operands=new List<byte[]>();var at=0;
        while(at<dict.Length)
        {
            var b=dict[at];
            if(b>=32&&b<=246||b==28||b==29||b==30||b==255||b>=247&&b<=254)
            {
                var start=at;
                if(b>=32&&b<=246)at++;
                else if(b>=247&&b<=254)at+=2;
                else if(b==28)at+=3;
                else if(b==29)at+=5;
                else if(b==30){at++;while(at<dict.Length){var nib=dict[at++];if((nib&0x0f)==0x0f||(nib>>4)==0x0f)break;}}
                else at+=5;
                if(at>dict.Length)throw new InvalidDataException("CFF DICT operand is truncated.");operands.Add(dict[start..at].ToArray());continue;
            }
            int op=b;at+=b==12?2:1;if(b==12&&at>dict.Length)throw new InvalidDataException("CFF DICT operator is truncated.");if(b==12)op=1200+dict[at-1];
            if(op is 15 or 16 or 17 or 18 or 1236 or 1237)
            {
                var index=op==18?operands.Count-1:operands.Count-1;if(index>=0){var value=Decode(operands[index]);if(value is null)throw new NotSupportedException("CFF shortening requires integer offsets.");var mapped=(op==16&&value<=1)||((op==15||op==17)&&value.Value<=1)||(op==18&&value.Value<=1)?value.Value:map(value.Value);operands[index]=Encode(mapped);}
            }
            foreach(var operand in operands)output.Write(operand);if(b==12)output.WriteByte(12);output.WriteByte(b==12?(byte)(op-1200):(byte)op);operands.Clear();
        }
        foreach(var operand in operands)output.Write(operand);return output.ToArray();
    }
    private static int? Decode(byte[] raw)
    {
        if(raw.Length==1){var b=raw[0];if(b>=32&&b<=246)return b-139;}
        if(raw.Length==2&&raw[0]>=247&&raw[0]<=250)return (raw[0]-247)*256+raw[1]+108;
        if(raw.Length==2&&raw[0]>=251&&raw[0]<=254)return -(raw[0]-251)*256-raw[1]-108;
        if(raw.Length==3&&raw[0]==28)return BinaryPrimitives.ReadInt16BigEndian(raw.AsSpan(1));
        if(raw.Length==5&&raw[0]==29)return BinaryPrimitives.ReadInt32BigEndian(raw.AsSpan(1));
        return null;
    }
    private static byte[] Encode(int value)
    {
        if(value is >=-107 and <=107)return [(byte)(value+139)];
        if(value is >=108 and <=1131){var v=value-108;return [(byte)(247+v/256),(byte)(v%256)];}
        if(value is >=-1131 and <=-108){var v=-value-108;return [(byte)(251+v/256),(byte)(v%256)];}
        if(value is >=short.MinValue and <=short.MaxValue)return [28,(byte)((ushort)value>>8),(byte)value];
        return [29,(byte)((uint)value>>24),(byte)((uint)value>>16),(byte)((uint)value>>8),(byte)value];
    }
    private static byte[] BuildIndex(IReadOnlyList<byte[]> items)
    {
        var offsets=new int[items.Count+1];var total=1;for(var i=0;i<items.Count;i++){offsets[i]=total;total=checked(total+items[i].Length);}offsets[items.Count]=total;
        var offSize=offsets[^1] switch{<=0xff=>1,<=0xffff=>2,<=0xffffff=>3,_=>4};using var output=new MemoryStream();Span<byte> two=stackalloc byte[2];BinaryPrimitives.WriteUInt16BigEndian(two,(ushort)items.Count);output.Write(two);output.WriteByte((byte)offSize);
        for(var i=0;i<offsets.Length;i++){for(var shift=(offSize-1)*8;shift>=0;shift-=8)output.WriteByte((byte)(offsets[i]>>shift));}
        foreach(var item in items)output.Write(item);return output.ToArray();
    }
    private static byte[] RewriteSfnt(ReadOnlySpan<byte> font,List<(string Tag,uint Checksum,Table Table)> records,byte[] cffData)
    {
        var count=records.Count;var offsets=new int[count];var lengths=new int[count];var checksums=new uint[count];var datas=new byte[count][];var outLength=12+16*count;
        for(var i=0;i<count;i++){var data=records[i].Tag=="CFF "?cffData:font.Slice(records[i].Table.Offset,records[i].Table.Length).ToArray();if(records[i].Tag=="head"){if(data.Length<54)throw new InvalidDataException("OTF head table is too short.");data[8]=data[9]=data[10]=data[11]=0;}datas[i]=data;lengths[i]=data.Length;checksums[i]=Sum(data);offsets[i]=outLength;outLength=checked(outLength+((data.Length+3)&~3));}
        var output=new byte[outLength];BinaryPrimitives.WriteUInt32BigEndian(output,0x4f54544fu);BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4),checked((ushort)count));
        var power=1;var selector=0;while(power*2<=count){power*=2;selector++;}BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(6),checked((ushort)(power*16)));BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(8),checked((ushort)selector));BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(10),checked((ushort)(count*16-power*16)));
        var headOffset=-1;for(var i=0;i<count;i++){var at=12+16*i;Encoding.ASCII.GetBytes(records[i].Tag,output.AsSpan(at,4));BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at+4),checksums[i]);BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at+8),checked((uint)offsets[i]));BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at+12),checked((uint)lengths[i]));datas[i].CopyTo(output.AsSpan(offsets[i]));if(records[i].Tag=="head")headOffset=offsets[i];}
        if(headOffset<0)throw new InvalidDataException("OTF head table is missing.");var adjustment=unchecked(0xB1B0AFBAu-Sum(output));BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(headOffset+8),adjustment);return output;
    }
    private static uint Sum(ReadOnlySpan<byte> data){uint sum=0;var i=0;for(;i+4<=data.Length;i+=4)sum=unchecked(sum+BinaryPrimitives.ReadUInt32BigEndian(data[i..]));if(i<data.Length){Span<byte> tail=stackalloc byte[4];data[i..].CopyTo(tail);sum=unchecked(sum+BinaryPrimitives.ReadUInt32BigEndian(tail));}return sum;}
}
