using System.Buffers.Binary;
using System.Text;

namespace Ofdrw.Font;

public sealed record TtfSubsetLimits(int MaxInputBytes=32*1024*1024,int MaxGlyphs=65535);
public sealed record TtfSubsetOptions(bool PruneCmap=false,bool RenumberGlyphs=false);

/// <summary>Result of a bounded TrueType outline subset that preserves glyph IDs. Unused glyphs
/// become empty outlines; glyph order, cmap, hmtx, metrics and all other tables are unchanged.</summary>
public sealed record TtfSubsetResult(byte[] FontBytes,int GlyphCount,int KeptGlyphs,int RemovedGlyphs,int OriginalBytes,int NewBytes)
{
    public int SubsetGlyphCount {get;init;}
    public bool Renumbered {get;init;}
}

/// <summary>First bounded TrueType subset writer: keeps glyph IDs, copies every table except glyf/loca,
/// empties unused glyph outlines and rewrites directory checksums. Composite glyphs that must be retained
/// are refused (component closure is not implemented); CFF/collections are refused. This is not a general
/// font subsetter: cmap pruning, glyph renumbering, hinting rework, OS/2 recalc and PDF/A font rules are out of scope.</summary>
public static class TtfSubsetter
{
    private sealed record Table(string Tag,uint Checksum,int Offset,int Length);

    public static TtfSubsetResult Subset(ReadOnlySpan<byte> font,IEnumerable<ushort> usedGlyphs,TtfSubsetLimits? limits=null,TtfSubsetOptions? options=null)
    {
        ArgumentNullException.ThrowIfNull(usedGlyphs);limits??=new();options??=new();
        if(limits.MaxInputBytes is <1 or >64*1024*1024||limits.MaxGlyphs is <1 or >65535)throw new ArgumentOutOfRangeException(nameof(limits));
        if(font.Length<12)throw new InvalidDataException("TrueType font is truncated before the table directory.");
        if(font.Length>limits.MaxInputBytes)throw new InvalidDataException("TrueType subset input byte limit exceeded.");
        var version=BinaryPrimitives.ReadUInt32BigEndian(font);
        if(version==0x74746366)throw new NotSupportedException("TrueType collections are unsupported by this subset writer.");
        if(version!=0x00010000&&version!=0x74727565)throw new NotSupportedException("Only TrueType-outline sfnt fonts are supported; CFF/OTTO and other signatures refuse.");
        var numTables=BinaryPrimitives.ReadUInt16BigEndian(font[4..]);
        if(numTables is <1 or >512)throw new InvalidDataException("TrueType table count is outside1..512.");
        if(12+16*numTables>font.Length)throw new InvalidDataException("TrueType table directory exceeds the font bytes.");
        var tables=new Dictionary<string,Table>(StringComparer.Ordinal);
        for(var i=0;i<numTables;i++)
        {
            var at=12+16*i;var tag=Encoding.ASCII.GetString(font.Slice(at,4));
            if(tag.Any(c=>c is < ' ' or > '~'))throw new InvalidDataException("TrueType table tag is not printable ASCII.");
            var checksum=BinaryPrimitives.ReadUInt32BigEndian(font[(at+4)..]);var offset=(int)BinaryPrimitives.ReadUInt32BigEndian(font[(at+8)..]);var length=(int)BinaryPrimitives.ReadUInt32BigEndian(font[(at+12)..]);
            if(offset<0||length<0||(long)offset+length>font.Length)throw new InvalidDataException("TrueType table extent exceeds the font bytes.");
            if(!tables.TryAdd(tag,new(tag,checksum,offset,length)))throw new InvalidDataException("Duplicate TrueType table tag.");
        }
        foreach(var required in new[]{"glyf","loca","head","maxp","hmtx","cmap"})if(!tables.ContainsKey(required))throw new NotSupportedException("TrueType subset requires the glyf/loca/head/maxp/hmtx/cmap tables.");
        var head=tables["head"];if(head.Length<54)throw new InvalidDataException("TrueType head table is too short.");
        var locaFormat=BinaryPrimitives.ReadInt16BigEndian(font[(head.Offset+50)..]);
        if(locaFormat is not(0 or 1))throw new InvalidDataException("TrueType head.indexToLocFormat must be0 or1.");
        var maxp=tables["maxp"];if(maxp.Length<6)throw new InvalidDataException("TrueType maxp table is too short.");
        var glyphCount=BinaryPrimitives.ReadUInt16BigEndian(font[(maxp.Offset+4)..]);
        if(glyphCount<1||glyphCount>limits.MaxGlyphs)throw new InvalidDataException("TrueType glyph count is outside bounded subset limits.");
        var locaEntry=locaFormat==0?2:4;var loca=tables["loca"];if(loca.Length<(glyphCount+1)*locaEntry)throw new InvalidDataException("TrueType loca table is shorter than the glyph count requires.");
        var glyf=tables["glyf"];var offsets=new int[glyphCount+1];
        for(var i=0;i<=glyphCount;i++)
        {
            var at=loca.Offset+i*locaEntry;long value=locaFormat==0?BinaryPrimitives.ReadUInt16BigEndian(font[at..])*2L:BinaryPrimitives.ReadUInt32BigEndian(font[at..]);
            if(value<0||value>glyf.Length)throw new InvalidDataException("TrueType loca offset exceeds the glyf table.");
            offsets[i]=(int)value;
            if(i>0&&offsets[i]<offsets[i-1])throw new InvalidDataException("TrueType loca offsets are not monotonic.");
        }
        var used=new HashSet<ushort>();foreach(var glyph in usedGlyphs){if(glyph>=glyphCount)throw new InvalidDataException("Used glyph ID is outside the font glyph count.");used.Add(glyph);}
        if(used.Count>glyphCount)throw new InvalidDataException("Used glyph set exceeds the glyph count.");
        var keep=new bool[glyphCount];keep[0]=true;foreach(var glyph in used)keep[glyph]=true;
        // Composite closure: every component of a retained composite is retained too. Depth/cycles/components are bounded.
        var depth=new int[glyphCount];var queue=new Queue<ushort>();for(var i=0;i<glyphCount;i++)if(keep[i]){depth[i]=1;queue.Enqueue((ushort)i);}
        var componentsParsed=0;
        while(queue.Count>0)
        {
            var glyph=queue.Dequeue();var length=offsets[glyph+1]-offsets[glyph];if(length==0)continue;
            if(length<10)throw new InvalidDataException("Retained TrueType glyph data is shorter than its header.");
            var contours=BinaryPrimitives.ReadInt16BigEndian(font[(glyf.Offset+offsets[glyph])..]);
            if(contours>=0)continue;
            foreach(var component in CompositeComponents(font,glyf.Offset+offsets[glyph],length))
            {
                if(++componentsParsed>100000)throw new InvalidDataException("Composite component closure limit exceeded.");
                if(component>=glyphCount)throw new InvalidDataException("Composite component glyph ID is outside the font.");
                if(!keep[component]){depth[component]=depth[glyph]+1;if(depth[component]>8)throw new InvalidDataException("Composite component nesting exceeds the depth limit.");keep[component]=true;queue.Enqueue(component);}
                else if(depth[component]>=depth[glyph]+0&&component==glyph)throw new InvalidDataException("Composite glyph cycles are unsupported.");
            }
        }
        var records=new List<(string Tag,byte[] Data)>();var extra=new Dictionary<string,byte[]>(StringComparer.Ordinal);var outputGlyphCount=(int)glyphCount;
        if(options.RenumberGlyphs)
        {
            var newToOld=new List<ushort>();for(var i=0;i<glyphCount;i++)if(keep[i])newToOld.Add((ushort)i);var oldToNew=new Dictionary<ushort,ushort>();for(var i=0;i<newToOld.Count;i++)oldToNew[newToOld[i]]=(ushort)i;
            outputGlyphCount=newToOld.Count;
            using var glyfOut=new MemoryStream();var outOffsets=new int[outputGlyphCount+1];var glyphBuffer=new byte[4];
            for(var i=0;i<outputGlyphCount;i++){outOffsets[i]=checked((int)glyfOut.Length);var old=newToOld[i];var length=offsets[old+1]-offsets[old];if(length==0)continue;var glyphData=font.Slice(glyf.Offset+offsets[old],length).ToArray();if(BinaryPrimitives.ReadInt16BigEndian(glyphData)<0){var positions=new List<int>();var at=10;while(true){var flags=BinaryPrimitives.ReadUInt16BigEndian(glyphData.AsSpan(at));var glyphIndexAt=at+2;positions.Add(glyphIndexAt);var oldComponent=BinaryPrimitives.ReadUInt16BigEndian(glyphData.AsSpan(glyphIndexAt));if(!oldToNew.TryGetValue(oldComponent,out var newComponent))throw new InvalidDataException("Composite component is missing from the subset closure.");BinaryPrimitives.WriteUInt16BigEndian(glyphData.AsSpan(glyphIndexAt),newComponent);at+=4;if((flags&0x0001)!=0)at+=4;else at+=2;if((flags&0x0008)!=0)at+=2;if((flags&0x0040)!=0)at+=4;if((flags&0x0080)!=0)at+=8;if((flags&0x0020)==0)break;}}glyfOut.Write(glyphData);while((glyfOut.Length&3)!=0)glyfOut.WriteByte(0);}
            outOffsets[outputGlyphCount]=checked((int)glyfOut.Length);
            using var locaOut=new MemoryStream();foreach(var value in outOffsets){BinaryPrimitives.WriteUInt32BigEndian(glyphBuffer,(uint)value);locaOut.Write(glyphBuffer,0,4);}
            var maxpData=font.Slice(maxp.Offset,maxp.Length).ToArray();BinaryPrimitives.WriteUInt16BigEndian(maxpData.AsSpan(4),checked((ushort)outputGlyphCount));
            var hhea=tables["hhea"];if(hhea.Length<36)throw new InvalidDataException("TrueType hhea table is too short.");var longMetrics=BinaryPrimitives.ReadUInt16BigEndian(font[(hhea.Offset+34)..]);var hmtx=tables["hmtx"];if(longMetrics<1||longMetrics>glyphCount||hmtx.Length<4*longMetrics+2*(glyphCount-longMetrics))throw new InvalidDataException("TrueType hmtx metrics are invalid.");
            var hmtxData=new byte[4*outputGlyphCount];for(var i=0;i<outputGlyphCount;i++){var old=newToOld[i];ushort advance;short lsb;if(old<longMetrics){advance=BinaryPrimitives.ReadUInt16BigEndian(font[(hmtx.Offset+4*old)..]);lsb=BinaryPrimitives.ReadInt16BigEndian(font[(hmtx.Offset+4*old+2)..]);}else{advance=BinaryPrimitives.ReadUInt16BigEndian(font[(hmtx.Offset+4*(longMetrics-1))..]);lsb=BinaryPrimitives.ReadInt16BigEndian(font[(hmtx.Offset+4*longMetrics+2*(old-longMetrics))..]);}BinaryPrimitives.WriteUInt16BigEndian(hmtxData.AsSpan(4*i),advance);BinaryPrimitives.WriteInt16BigEndian(hmtxData.AsSpan(4*i+2),lsb);}
            var hheaData=font.Slice(hhea.Offset,hhea.Length).ToArray();BinaryPrimitives.WriteUInt16BigEndian(hheaData.AsSpan(34),checked((ushort)outputGlyphCount));
            var post=tables["post"];var postData=new byte[32];if(post.Length>=32)font.Slice(post.Offset+4,28).CopyTo(postData.AsSpan(4));BinaryPrimitives.WriteUInt32BigEndian(postData,0x00030000u);
            extra["glyf"]=glyfOut.ToArray();extra["loca"]=locaOut.ToArray();extra["maxp"]=maxpData;extra["hmtx"]=hmtxData;extra["hhea"]=hheaData;extra["post"]=postData;extra["cmap"]=RemapCmap(font,tables["cmap"],oldToNew);
            var headData=font.Slice(head.Offset,head.Length).ToArray();BinaryPrimitives.WriteInt16BigEndian(headData.AsSpan(50),1);extra["head"]=headData;
        }
        else
        {
            using var rebuiltGlyf=new MemoryStream();var newOffsets=new int[glyphCount+1];
            for(var i=0;i<glyphCount;i++){newOffsets[i]=checked((int)rebuiltGlyf.Length);var length=offsets[i+1]-offsets[i];if(!keep[i]||length==0)continue;rebuiltGlyf.Write(font.Slice(glyf.Offset+offsets[i],length));while((rebuiltGlyf.Length&3)!=0)rebuiltGlyf.WriteByte(0);}
            newOffsets[glyphCount]=checked((int)rebuiltGlyf.Length);
            using var rebuiltLoca=new MemoryStream();var locaBuffer=new byte[4];
            for(var i=0;i<=glyphCount;i++){var value=newOffsets[i];if(locaFormat==0){if((value&1)!=0||value/2>ushort.MaxValue)throw new NotSupportedException("Subset glyf offsets do not fit short loca format.");BinaryPrimitives.WriteUInt16BigEndian(locaBuffer,(ushort)(value/2));rebuiltLoca.Write(locaBuffer,0,2);}else{BinaryPrimitives.WriteUInt32BigEndian(locaBuffer,(uint)value);rebuiltLoca.Write(locaBuffer,0,4);}}
            extra["glyf"]=rebuiltGlyf.ToArray();extra["loca"]=rebuiltLoca.ToArray();
            if(options.PruneCmap)extra["cmap"]=PruneCmap(font,tables["cmap"],keep);
        }
        foreach(var table in tables.Values)
        {
            var data=extra.TryGetValue(table.Tag,out var replacedData)?replacedData:font.Slice(table.Offset,table.Length).ToArray();
            if(table.Tag=="head"){if(data.Length<54)throw new InvalidDataException("TrueType head table is too short.");data[8]=data[9]=data[10]=data[11]=0;}
            records.Add((table.Tag,data));
        }
        var outLength=12+16*records.Count;var offsetsOut=new int[records.Count];var checksums=new uint[records.Count];
        for(var i=0;i<records.Count;i++)
        {
            checksums[i]=Checksum(records[i].Data);offsetsOut[i]=outLength;outLength=checked(outLength+((records[i].Data.Length+3)&~3));
        }
        var output=new byte[outLength];BinaryPrimitives.WriteUInt32BigEndian(output,version);BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(4),checked((ushort)records.Count));
        var power=1;var selector=0;while(power*2<=records.Count){power*=2;selector++;}
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(6),checked((ushort)(power*16)));BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(8),checked((ushort)selector));BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(10),checked((ushort)(records.Count*16-power*16)));
        var headOffset=-1;
        for(var i=0;i<records.Count;i++)
        {
            var at=12+16*i;Encoding.ASCII.GetBytes(records[i].Tag,output.AsSpan(at,4));BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at+4),checksums[i]);BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at+8),checked((uint)offsetsOut[i]));BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at+12),checked((uint)records[i].Data.Length));
            records[i].Data.CopyTo(output.AsSpan(offsetsOut[i]));if(records[i].Tag=="head")headOffset=offsetsOut[i];
        }
        if(headOffset<0)throw new InvalidDataException("TrueType head table is missing.");
        var total=Checksum(output);var adjustment=unchecked(0xB1B0AFBAu-total);BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(headOffset+8),adjustment);
        var kept=keep.Count(v=>v);var removed=glyphCount-kept;
        return new(output,glyphCount,kept,removed,font.Length,output.Length){SubsetGlyphCount=outputGlyphCount,Renumbered=options.RenumberGlyphs};
    }

    private static byte[] RemapCmap(ReadOnlySpan<byte> font,Table cmap, IReadOnlyDictionary<ushort,ushort> oldToNew)
    {
        if(cmap.Length<4)throw new InvalidDataException("TrueType cmap table is truncated.");
        var baseOffset=cmap.Offset;var count=BinaryPrimitives.ReadUInt16BigEndian(font[(baseOffset+2)..]);
        if(count is <1 or >4096||4+8*count>cmap.Length)throw new InvalidDataException("TrueType cmap encoding records are invalid.");
        var records=new List<(ushort Platform,ushort Encoding,int Offset)>();
        for(var i=0;i<count;i++){var at=baseOffset+4+8*i;var platform=BinaryPrimitives.ReadUInt16BigEndian(font[at..]);var encoding=BinaryPrimitives.ReadUInt16BigEndian(font[(at+2)..]);var offset=(int)BinaryPrimitives.ReadUInt32BigEndian(font[(at+4)..]);if(offset<4||offset+2>cmap.Length)throw new InvalidDataException("TrueType cmap subtable offset is invalid.");records.Add((platform,encoding,offset));}
        var rebuilt=new Dictionary<int,byte[]>();
        foreach(var offset in records.Select(r=>r.Offset).Distinct())
        {
            var format=BinaryPrimitives.ReadUInt16BigEndian(font[(baseOffset+offset)..]);var mappings=new SortedDictionary<int,ushort>();
            if(format==4)
            {
                if(cmap.Length-offset<14)throw new InvalidDataException("TrueType cmap format4 subtable is truncated.");var length=BinaryPrimitives.ReadUInt16BigEndian(font[(baseOffset+offset+2)..]);var segCountX2=BinaryPrimitives.ReadUInt16BigEndian(font[(baseOffset+offset+6)..]);if(length<16||length>cmap.Length-offset||segCountX2<2||(segCountX2&1)!=0)throw new InvalidDataException("TrueType cmap format4 header is invalid.");var segCount=segCountX2/2;var o=baseOffset+offset;var endAt=o+14;var startAt=endAt+segCountX2+2;var deltaAt=startAt+segCountX2;var rangeAt=deltaAt+segCountX2;
                for(var i=0;i<segCount;i++){var end=BinaryPrimitives.ReadUInt16BigEndian(font[(endAt+2*i)..]);var start=BinaryPrimitives.ReadUInt16BigEndian(font[(startAt+2*i)..]);var delta=BinaryPrimitives.ReadInt16BigEndian(font[(deltaAt+2*i)..]);var range=BinaryPrimitives.ReadUInt16BigEndian(font[(rangeAt+2*i)..]);if(start>end)throw new InvalidDataException("TrueType cmap format4 segment order is invalid.");for(var cp=start;cp<=end&&cp!=0xFFFF;cp++){ushort oldGlyph;if(range==0)oldGlyph=(ushort)(cp+delta);else{var glyphAt=rangeAt+2*i+range+2*(cp-start);if(glyphAt+2>o+length)throw new InvalidDataException("TrueType cmap format4 glyph array is truncated.");oldGlyph=BinaryPrimitives.ReadUInt16BigEndian(font[glyphAt..]);}if(oldGlyph!=0&&oldToNew.TryGetValue(oldGlyph,out var ng))mappings[cp]=ng;}}
            }
            else if(format==12)
            {
                if(cmap.Length-offset<16)throw new InvalidDataException("TrueType cmap format12 subtable is truncated.");var length=(long)BinaryPrimitives.ReadUInt32BigEndian(font[(baseOffset+offset+4)..]);var groups=(int)BinaryPrimitives.ReadUInt32BigEndian(font[(baseOffset+offset+12)..]);if(length<16||length>cmap.Length-offset||groups<1||16L+12L*groups>length)throw new InvalidDataException("TrueType cmap format12 header is invalid.");
                for(var g=0;g<groups;g++){var at=baseOffset+offset+16+12*g;var start=(long)BinaryPrimitives.ReadUInt32BigEndian(font[at..]);var end=(long)BinaryPrimitives.ReadUInt32BigEndian(font[(at+4)..]);var glyph=(long)BinaryPrimitives.ReadUInt32BigEndian(font[(at+8)..]);if(start>end||end>0x10FFFF)throw new InvalidDataException("TrueType cmap format12 group range is invalid.");for(var cp=start;cp<=end;cp++){var gid=glyph+(cp-start);if(gid is <1 or >65535)continue;if(oldToNew.TryGetValue((ushort)gid,out var ng))mappings[(int)cp]=ng;}}
            }
            else throw new NotSupportedException("Glyph renumbering supports only cmap format4/12 subtables.");
            if(mappings.Count==0)throw new NotSupportedException("Glyph renumbering would empty a cmap subtable.");
            rebuilt.Add(offset,format==4?BuildFormat4Mappings(mappings):BuildFormat12Mappings(mappings));
        }
        using var output=new MemoryStream();var buffer=new byte[4];BinaryPrimitives.WriteUInt16BigEndian(buffer,0);output.Write(buffer,0,2);BinaryPrimitives.WriteUInt16BigEndian(buffer,(ushort)count);output.Write(buffer,0,2);
        foreach(var record in records){BinaryPrimitives.WriteUInt16BigEndian(buffer,record.Platform);output.Write(buffer,0,2);BinaryPrimitives.WriteUInt16BigEndian(buffer,record.Encoding);output.Write(buffer,0,2);BinaryPrimitives.WriteUInt32BigEndian(buffer,0);output.Write(buffer,0,4);}
        var offsets=new Dictionary<int,int>();foreach(var pair in rebuilt){while((output.Length&3)!=0)output.WriteByte(0);offsets.Add(pair.Key,checked((int)output.Length));output.Write(pair.Value);}
        var data=output.ToArray();for(var i=0;i<count;i++){var at=4+8*i;BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at+4),(uint)offsets[records[i].Offset]);}
        return data;
    }
    private static byte[] BuildFormat4Mappings(SortedDictionary<int,ushort> mappings)
    {
        var runs=new List<(int Start,int End,int Delta)>();foreach(var pair in mappings){var delta=unchecked((ushort)(pair.Value-pair.Key));if(runs.Count==0||pair.Key!=(runs[^1].End+1)||delta!=runs[^1].Delta)runs.Add((pair.Key,pair.Key,delta));else runs[^1]=(runs[^1].Start,pair.Key,runs[^1].Delta);}
        var total=runs.Count+1;var search=1;var selector=0;while(search*2<=total){search*=2;selector++;}var data=new byte[16+8*total];BinaryPrimitives.WriteUInt16BigEndian(data,4);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(2),(ushort)data.Length);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(6),(ushort)(total*2));BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(8),(ushort)(search*2));BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(10),(ushort)selector);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(12),(ushort)((total*2-search*2)*2));
        var endAt=14;var startAt=endAt+total*2+2;var deltaAt=startAt+total*2;for(var i=0;i<runs.Count;i++){BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(endAt+2*i),(ushort)runs[i].End);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(startAt+2*i),(ushort)runs[i].Start);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(deltaAt+2*i),(ushort)runs[i].Delta);}BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(endAt+2*runs.Count),0xFFFF);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(startAt+2*runs.Count),0xFFFF);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(deltaAt+2*runs.Count),1);return data;
    }
    private static byte[] BuildFormat12Mappings(SortedDictionary<int,ushort> mappings)
    {
        var runs=new List<(int Start,int End,int Glyph)>();foreach(var pair in mappings){if(runs.Count>0&&pair.Key==runs[^1].End+1&&pair.Value==runs[^1].Glyph+(pair.Key-runs[^1].Start))runs[^1]=(runs[^1].Start,pair.Key,runs[^1].Glyph);else runs.Add((pair.Key,pair.Key,pair.Value));}
        var data=new byte[16+12*runs.Count];BinaryPrimitives.WriteUInt16BigEndian(data,12);BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4),(uint)data.Length);BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(12),(uint)runs.Count);for(var i=0;i<runs.Count;i++){var at=16+12*i;BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at),(uint)runs[i].Start);BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at+4),(uint)runs[i].End);BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at+8),(uint)runs[i].Glyph);}return data;
    }
    private static List<ushort> CompositeComponents(ReadOnlySpan<byte> font,int offset,int length)
    {
        var result=new List<ushort>();var end=offset+length;var at=offset+10;
        while(true)
        {
            if(at+4>end)throw new InvalidDataException("TrueType composite glyph components are truncated.");
            var flags=BinaryPrimitives.ReadUInt16BigEndian(font[at..]);var glyph=BinaryPrimitives.ReadUInt16BigEndian(font[(at+2)..]);result.Add(glyph);at+=4;
            at+=(flags&0x0001)!=0?4:2;if((flags&0x0008)!=0)at+=2;if((flags&0x0040)!=0)at+=4;if((flags&0x0080)!=0)at+=8;
            if(at>end)throw new InvalidDataException("TrueType composite glyph transform bytes are truncated.");
            if((flags&0x0020)==0)break;
        }
        return result;
    }
    private static byte[] PruneCmap(ReadOnlySpan<byte> font,Table cmap, bool[] keep)
    {
        if(cmap.Length<4)throw new InvalidDataException("TrueType cmap table is truncated.");
        var baseOffset=cmap.Offset;var count=BinaryPrimitives.ReadUInt16BigEndian(font[(baseOffset+2)..]);
        if(count is <1 or >4096||4+8*count>cmap.Length)throw new InvalidDataException("TrueType cmap encoding records are invalid.");
        var records=new List<(ushort Platform,ushort Encoding,int Offset)>();
        for(var i=0;i<count;i++)
        {
            var at=baseOffset+4+8*i;var platform=BinaryPrimitives.ReadUInt16BigEndian(font[at..]);var encoding=BinaryPrimitives.ReadUInt16BigEndian(font[(at+2)..]);
            var offset=(int)BinaryPrimitives.ReadUInt32BigEndian(font[(at+4)..]);if(offset<4||offset+2>cmap.Length)throw new InvalidDataException("TrueType cmap subtable offset is invalid.");
            records.Add((platform,encoding,offset));
        }
        var pruned=new Dictionary<int,byte[]>();
        foreach(var offset in records.Select(r=>r.Offset).Distinct())
        {
            if(pruned.ContainsKey(offset))continue;
            var format=BinaryPrimitives.ReadUInt16BigEndian(font[(baseOffset+offset)..]);
            pruned.Add(offset,format switch{4=>PruneFormat4(font,baseOffset+offset,cmap.Length-offset,keep),12=>PruneFormat12(font,baseOffset+offset,cmap.Length-offset,keep),_=>throw new NotSupportedException("cmap pruning supports only format4/12 subtables.")});
        }
        using var output=new MemoryStream();var buffer=new byte[4];BinaryPrimitives.WriteUInt16BigEndian(buffer,0);output.Write(buffer,0,2);BinaryPrimitives.WriteUInt16BigEndian(buffer,(ushort)count);output.Write(buffer,0,2);
        foreach(var record in records){BinaryPrimitives.WriteUInt16BigEndian(buffer,record.Platform);output.Write(buffer,0,2);BinaryPrimitives.WriteUInt16BigEndian(buffer,record.Encoding);output.Write(buffer,0,2);BinaryPrimitives.WriteUInt32BigEndian(buffer,0);output.Write(buffer,0,4);}
        var offsets=new Dictionary<int,int>();
        foreach(var pair in pruned)
        {
            while((output.Length&3)!=0)output.WriteByte(0);offsets.Add(pair.Key,checked((int)output.Length));output.Write(pair.Value);
        }
        var data=output.ToArray();
        for(var i=0;i<count;i++)
        {
            var at=4+8*i;var newOffset=offsets[records[i].Offset];BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at+4),(uint)newOffset);
        }
        return data;
    }
    private static byte[] PruneFormat4(ReadOnlySpan<byte> font,int offset,int available,bool[] keep)
    {
        if(available<14)throw new InvalidDataException("TrueType cmap format4 subtable is truncated.");
        var length=BinaryPrimitives.ReadUInt16BigEndian(font[(offset+2)..]);var segCountX2=BinaryPrimitives.ReadUInt16BigEndian(font[(offset+6)..]);
        if(length<16||length>available||segCountX2<2||(segCountX2&1)!=0)throw new InvalidDataException("TrueType cmap format4 header is invalid.");
        var segCount=segCountX2/2;var endAt=offset+14;var startAt=endAt+segCountX2+2;var deltaAt=startAt+segCountX2;var rangeAt=deltaAt+segCountX2;
        if(rangeAt+segCountX2>offset+length)throw new InvalidDataException("TrueType cmap format4 arrays exceed the subtable.");
        var mappings=new SortedDictionary<int,ushort>();
        for(var i=0;i<segCount;i++)
        {
            var end=BinaryPrimitives.ReadUInt16BigEndian(font[(endAt+2*i)..]);var start=BinaryPrimitives.ReadUInt16BigEndian(font[(startAt+2*i)..]);
            var delta=BinaryPrimitives.ReadInt16BigEndian(font[(deltaAt+2*i)..]);var range=BinaryPrimitives.ReadUInt16BigEndian(font[(rangeAt+2*i)..]);
            if(start>end)throw new InvalidDataException("TrueType cmap format4 segment order is invalid.");
            for(var cp=start;cp<=end&&cp!=0xFFFF;cp++)
            {
                ushort glyph;
                if(range==0)glyph=(ushort)(cp+delta);
                else
                {
                    var glyphAt=rangeAt+2*i+range+2*(cp-start);if(glyphAt+2>offset+length)throw new InvalidDataException("TrueType cmap format4 glyph array is truncated.");
                    glyph=BinaryPrimitives.ReadUInt16BigEndian(font[glyphAt..]);
                }
                if(glyph!=0&&glyph<keep.Length&&keep[glyph])mappings[cp]=glyph;
            }
        }
        if(mappings.Count==0)throw new NotSupportedException("cmap pruning would empty a format4 subtable.");
        var runs=new List<(int Start,int End,int Delta)>();foreach(var pair in mappings)
        {
            var delta=unchecked((ushort)(pair.Value-pair.Key));
            if(runs.Count==0||pair.Key!=(runs[^1].End+1)||delta!=runs[^1].Delta)runs.Add((pair.Key,pair.Key,delta));
            else runs[^1]=(runs[^1].Start,pair.Key,runs[^1].Delta);
        }
        var total=runs.Count+1;var search=1;var selector=0;while(search*2<=total){search*=2;selector++;}var rangeShift=total*2-search*2;
        var data=new byte[16+8*total];BinaryPrimitives.WriteUInt16BigEndian(data,4);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(2),(ushort)data.Length);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(6),(ushort)(total*2));BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(8),(ushort)(search*2));BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(10),(ushort)selector);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(12),(ushort)(rangeShift*2));
        var endOffset=14;var startOffset=endOffset+total*2+2;var deltaOffset=startOffset+total*2;var rangeOffset=deltaOffset+total*2;
        for(var i=0;i<runs.Count;i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(endOffset+2*i),(ushort)runs[i].End);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(startOffset+2*i),(ushort)runs[i].Start);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(deltaOffset+2*i),(ushort)runs[i].Delta);
        }
        var terminator=runs.Count;BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(endOffset+2*terminator),0xFFFF);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(startOffset+2*terminator),0xFFFF);BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(deltaOffset+2*terminator),1);
        return data;
    }
    private static byte[] PruneFormat12(ReadOnlySpan<byte> font,int offset,int available,bool[] keep)
    {
        if(available<16)throw new InvalidDataException("TrueType cmap format12 subtable is truncated.");
        var length=(long)BinaryPrimitives.ReadUInt32BigEndian(font[(offset+4)..]);var groups=(int)BinaryPrimitives.ReadUInt32BigEndian(font[(offset+12)..]);
        if(length<16||length>available||groups<1||16L+12L*groups>length)throw new InvalidDataException("TrueType cmap format12 header is invalid.");
        var mappings=new SortedDictionary<int,ushort>();
        for(var g=0;g<groups;g++)
        {
            var at=offset+16+12*g;var start=(long)BinaryPrimitives.ReadUInt32BigEndian(font[at..]);var end=(long)BinaryPrimitives.ReadUInt32BigEndian(font[(at+4)..]);var glyph=(long)BinaryPrimitives.ReadUInt32BigEndian(font[(at+8)..]);
            if(start>end||end>0x10FFFF||end-start>0x10FFFF)throw new InvalidDataException("TrueType cmap format12 group range is invalid.");
            for(var cp=start;cp<=end;cp++)
            {
                var gid=glyph+(cp-start);if(gid is <1 or >65535)continue;if(gid<keep.Length&&keep[(int)gid])mappings[(int)cp]=(ushort)gid;
            }
        }
        if(mappings.Count==0)throw new NotSupportedException("cmap pruning would empty a format12 subtable.");
        var runs=new List<(int Start,int End,int Glyph)>();foreach(var pair in mappings){if(runs.Count>0&&pair.Key==runs[^1].End+1&&pair.Value==runs[^1].Glyph+(pair.Key-runs[^1].Start))runs[^1]=(runs[^1].Start,pair.Key,runs[^1].Glyph);else runs.Add((pair.Key,pair.Key,pair.Value));}
        var data=new byte[16+12*runs.Count];BinaryPrimitives.WriteUInt16BigEndian(data,12);BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4),(uint)data.Length);BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(12),(uint)runs.Count);
        for(var i=0;i<runs.Count;i++){var at=16+12*i;BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at),(uint)runs[i].Start);BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at+4),(uint)runs[i].End);BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at+8),(uint)runs[i].Glyph);}
        return data;
    }
    private static uint Checksum(ReadOnlySpan<byte> data)
    {
        uint sum=0;var i=0;
        for(;i+4<=data.Length;i+=4)sum=unchecked(sum+BinaryPrimitives.ReadUInt32BigEndian(data[i..]));
        if(i<data.Length){Span<byte> tail=stackalloc byte[4];data[i..].CopyTo(tail);sum=unchecked(sum+BinaryPrimitives.ReadUInt32BigEndian(tail));}
        return sum;
    }
}
