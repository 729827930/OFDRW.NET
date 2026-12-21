/*
 * Licensed to the Apache Software Foundation (ASF) under one or more
 * contributor license agreements. See the NOTICE file distributed with
 * this work for additional information regarding copyright ownership.
 * The ASF licenses this file to You under the Apache License, Version 2.0
 * (the "License"); you may not use this file except in compliance with
 * the License. You may obtain a copy of the License at
 * https://www.apache.org/licenses/LICENSE-2.0
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 *
 * Modified C# adaptation: OFDRW.NET contributors, 2026.
 * Original behavior: OFDRW TrueTypeCollection.java, author John Hewson.
 * Added bounded validation, standalone extraction and checksum reconstruction.
 */
using System.Buffers.Binary;
using System.Text;

namespace Ofdrw.Font;

public sealed record FontCollectionLimits(int MaxBytes=32*1024*1024,int MaxFaces=64,
    int MaxTablesPerFace=256,int MaxTableRecords=4096,long MaxExpandedBytes=64*1024*1024,long MaxWork=512*1024*1024);

/// <summary>Bounded unsigned TTC1/2 with explicit zero-based face selection. Shared tables use
/// absolute file offsets. No automatic name/family fallback, signature preservation or variable-font instancing.</summary>
public sealed class SfntFontCollection
{
    private sealed record Table(string Tag,int Offset,int Length,uint Checksum);
    private sealed record Face(uint Signature,Table[] Tables,int Size);
    private readonly byte[] bytes;
    private readonly Face[] faces;
    private readonly FontCollectionLimits limits;
    private readonly Action<long>? aggregateCharge;
    private readonly Dictionary<int,SfntFont> fonts=[];
    private long work,expanded;
    public int Count=>faces.Length;
    /// <summary>Validated canonical standalone size; does not allocate or select a face.</summary>
    public int GetFaceLength(int index)
    {if(index<0||index>=faces.Length)throw new ArgumentOutOfRangeException(nameof(index));return faces[index].Size;}
    public uint Version{get;}
    private SfntFontCollection(ReadOnlySpan<byte> data,FontCollectionLimits limits,Action<long>? aggregateCharge=null)
    {
        Validate(limits);this.limits=limits;this.aggregateCharge=aggregateCharge;
        if(data.Length>limits.MaxBytes)throw new InvalidDataException("Font collection byte budget exceeded.");
        if(data.Length<12)throw new InvalidDataException("Truncated font collection header.");
        bytes=data.ToArray();
        if(U32(0)!=0x74746366)throw new NotSupportedException("Expected TTC/OTC ttcf signature.");
        Version=U32(4);if(Version is not(0x10000 or 0x20000))throw new NotSupportedException("Only TTC header versions1.0 and2.0 are supported.");
        var count=U32(8);if(count<1||count>limits.MaxFaces)throw new InvalidDataException("Font collection face count budget exceeded or zero.");
        var header=12+(int)count*4+(Version==0x20000?12:0);Range(0,header);
        if(Version==0x20000&&(U32(header-12)!=0||U32(header-8)!=0||U32(header-4)!=0))throw new NotSupportedException("Signed or nonzero DSIG collection headers cannot be extracted without invalidating signatures.");
        faces=new Face[count];var directories=new List<(int Start,int End)>{(0,header)};var offsets=new HashSet<int>();var records=0;long total=0;
        for(var i=0;i<faces.Length;i++)
        {
            Charge(12);var offset=Offset(U32(12+i*4));Range(offset,12);
            if(offset%4!=0||offset<header||!offsets.Add(offset))throw new InvalidDataException("Invalid/duplicate collection face directory offset.");
            var signature=U32(offset);if(signature is not(0x10000 or 0x4f54544f))throw new NotSupportedException("Collection face requires TrueType or OpenType/CFF SFNT.");
            var num=U16(offset+4);if(num==0||num>limits.MaxTablesPerFace||num>limits.MaxTableRecords-records)throw new InvalidDataException("Collection table-record budget exceeded.");records+=num;Range(offset,12+num*16);directories.Add((offset,offset+12+num*16));
            var tables=new Table[num];var tags=new HashSet<string>();long size=12+16L*num;
            for(var j=0;j<num;j++)
            {
                Charge(16);var at=offset+12+j*16;var tag=Encoding.ASCII.GetString(bytes,at,4);
                if(bytes.AsSpan(at,4).ContainsAnyExceptInRange((byte)0x20,(byte)0x7e)||!tags.Add(tag))throw new InvalidDataException("Invalid/duplicate collection table tag.");
                if(tag=="DSIG")throw new NotSupportedException("Font signature tables cannot be extracted as a still-valid signed font.");
                var start=Offset(U32(at+8));var length=Offset(U32(at+12));Range(start,length);
                if(start<header||start%4!=0)throw new InvalidDataException("Invalid collection table offset/alignment.");
                tables[j]=new(tag,start,length,U32(at+4));size+=((long)length+3)&~3L;
            }
            if(size>limits.MaxBytes||size>limits.MaxExpandedBytes-total)throw new InvalidDataException("Collection aggregate standalone expansion budget exceeded before extraction.");total+=size;faces[i]=new(signature,tables.OrderBy(t=>t.Tag,StringComparer.Ordinal).ToArray(),(int)size);
        }
        var metadata=directories.OrderBy(d=>d.Start).ToArray();for(var i=1;i<metadata.Length;i++)if(metadata[i].Start<metadata[i-1].End)throw new InvalidDataException("Overlapping collection metadata directories.");
        var extents=faces.SelectMany(f=>f.Tables).Where(t=>t.Length>0).OrderBy(t=>t.Offset).ThenBy(t=>t.Length).ToArray();
        Table? prior=null;
        foreach(var t in extents)
        {
            foreach(var m in metadata){Charge(1);if(t.Offset<m.End&&(long)t.Offset+t.Length>m.Start)throw new InvalidDataException("Collection table overlaps metadata.");}
            if(prior!=null&&(long)prior.Offset+prior.Length>t.Offset)
            {if(prior.Offset!=t.Offset||prior.Length!=t.Length||prior.Tag!=t.Tag||prior.Checksum!=t.Checksum)throw new InvalidDataException("Partially overlapping or incompatible shared collection tables.");continue;}
            Charge(t.Length);if(Sum(bytes.AsSpan(t.Offset,t.Length),t.Tag=="head")!=t.Checksum)throw new InvalidDataException("Collection table checksum mismatch: "+t.Tag);prior=t;
        }
        // Zero-length tables also must not point into metadata, even though they have no payload.
        foreach(var t in faces.SelectMany(f=>f.Tables).Where(t=>t.Length==0))
        {Charge(metadata.Length+1);if(t.Checksum!=0||metadata.Any(m=>t.Offset>=m.Start&&t.Offset<m.End))throw new InvalidDataException("Invalid empty collection table.");}
    }
    private static void Validate(FontCollectionLimits l)
    {
        if(l.MaxBytes is<1 or>128*1024*1024||l.MaxFaces is<1 or>256||l.MaxTablesPerFace is<1 or>256||l.MaxTableRecords is<1 or>65536||l.MaxExpandedBytes is<1 or>512*1024*1024||l.MaxWork is<1 or>2147483648)throw new ArgumentOutOfRangeException(nameof(l));
    }
    private void Charge(long n){if(n<0||n>limits.MaxWork-work)throw new InvalidDataException("Font collection work budget exceeded.");aggregateCharge?.Invoke(n);work+=n;}
    private void Reserve(long n){if(n<0||n>limits.MaxExpandedBytes-expanded)throw new InvalidDataException("Font collection cumulative extraction/copy budget exceeded.");expanded+=n;}
    private static int Offset(uint n)=>n>int.MaxValue?throw new InvalidDataException("Font collection offset/length overflow."):(int)n;
    private void Range(int offset,int length){if(offset<0||length<0||(long)offset+length>bytes.Length)throw new InvalidDataException("Truncated font collection extent.");}
    private uint U32(int at)=>BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at,4));
    private ushort U16(int at)=>BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at,2));
    private static uint Sum(ReadOnlySpan<byte> data,bool head=false)
    {
        uint sum=0;for(var i=0;i<data.Length;i+=4)
        {if(head&&i==8)continue;uint value=0;for(var j=0;j<4;j++)value=(value<<8)|(i+j<data.Length?data[i+j]:0u);sum=unchecked(sum+value);}return sum;
    }
    public static SfntFontCollection Load(ReadOnlySpan<byte> data,FontCollectionLimits? limits=null)=>new(data,limits??new());
    /// <summary>Also charges every collection validation/copy operation to a caller aggregate budget,
    /// including failed loads and extractions. The callback must reject before exceeding its limit.</summary>
    public static SfntFontCollection Load(ReadOnlySpan<byte> data,FontCollectionLimits? limits,Action<long> aggregateCharge)
    {ArgumentNullException.ThrowIfNull(aggregateCharge);return new(data,limits??new(),aggregateCharge);}
    /// <summary>Caller retains stream ownership. Reads from its current position, with actual byte bounds.</summary>
    public static SfntFontCollection Load(Stream input,FontCollectionLimits? limits=null)
    {
        var l=limits??new();Validate(l);return Load(SfntFont.ReadBoundedBytes(input,new(MaxBytes:l.MaxBytes)),l);
    }
    /// <summary>Returns an owned standalone copy with canonical offsets, zero padding and new SFNT
    /// checksums. Only head.checksumAdjustment changes inside source table payloads. No signature is retained.
    /// Paired bounded COLR0/CPAL0 metadata is validated before copying; this does not validate every glyph
    /// or enable color rendering. Actual color-base outlines remain unsupported.</summary>
    public byte[] ExtractFace(int index)=>ExtractFace(index,stripBitmapTables:false);
    public byte[] ExtractFace(int index,bool stripBitmapTables)
    {
        if(index<0||index>=faces.Length)throw new ArgumentOutOfRangeException(nameof(index));var face=faces[index];
        if(face.Tables.Any(t=>new[]{"fvar","CFF2","SVG ","CBDT","CBLC","sbix"}.Contains(t.Tag)))throw new NotSupportedException("Variable/CFF2/SVG/bitmap collection faces are outside plain-outline extraction support.");
        if(!stripBitmapTables&&face.Tables.Any(t=>new[]{"EBDT","EBLC","EBSC"}.Contains(t.Tag)))throw new NotSupportedException("Variable/CFF2/SVG/bitmap collection faces are outside plain-outline extraction support.");
        var tables=stripBitmapTables?face.Tables.Where(t=>t.Tag is not("EBDT" or "EBLC" or "EBSC")).ToArray():face.Tables;
        if(stripBitmapTables&&!tables.Any(t=>t.Tag is "glyf" or "CFF "))throw new NotSupportedException("Bitmap-only collection face has no vector outlines.");
        var colr=tables.FirstOrDefault(t=>t.Tag=="COLR");var cpal=tables.FirstOrDefault(t=>t.Tag=="CPAL");
        if(colr!=null||cpal!=null)
        {
            Charge(tables.Length+6L);var maxp=tables.FirstOrDefault(t=>t.Tag=="maxp");
            if(maxp==null||maxp.Length<6)throw new InvalidDataException("Collection color metadata requires maxp glyph count.");
            _=SfntFont.ValidateColourMetadata(bytes,colr==null?null:(colr.Offset,colr.Length),cpal==null?null:(cpal.Offset,cpal.Length),U16(maxp.Offset+4),false,Charge);
        }
        var outSize=stripBitmapTables?checked(12+16*tables.Length+(int)tables.Sum(t=>((long)t.Length+3)&~3L)):face.Size;
        Charge(4L*outSize);Reserve(outSize);var output=new byte[outSize];var span=output.AsSpan();
        void Word(int at,ushort value)=>BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(at,2),value);
        void Long(int at,uint value)=>BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(at,4),value);
        Long(0,face.Signature);Word(4,(ushort)tables.Length);var power=1;ushort selector=0;while(power*2<=tables.Length){power*=2;selector++;}Word(6,(ushort)(16*power));Word(8,selector);Word(10,(ushort)(16*tables.Length-16*power));
        var cursor=12+16*tables.Length;var head=-1;
        for(var j=0;j<tables.Length;j++)
        {
            var t=tables[j];var at=12+16*j;Encoding.ASCII.GetBytes(t.Tag,span.Slice(at,4));bytes.AsSpan(t.Offset,t.Length).CopyTo(span.Slice(cursor,t.Length));
            if(t.Tag=="head"){if(t.Length<54)throw new InvalidDataException("Truncated collection head table.");head=cursor;Long(head+8,0);}
            Long(at+4,Sum(span.Slice(cursor,t.Length)));Long(at+8,(uint)cursor);Long(at+12,(uint)t.Length);cursor=(cursor+t.Length+3)&~3;
        }
        if(head<0)throw new InvalidDataException("Collection face has no head table.");Long(head+8,unchecked(0xb1b0afba-Sum(span)));return output;
    }
    public SfntFont GetFont(int index)
    {
        if(index<0||index>=faces.Length)throw new ArgumentOutOfRangeException(nameof(index));
        if(fonts.TryGetValue(index,out var old))return old;var data=ExtractFace(index);Reserve(data.Length);Charge(data.Length);var font=SfntFont.Load(data,new(MaxBytes:limits.MaxBytes,MaxTables:limits.MaxTablesPerFace));fonts.Add(index,font);return font;
    }
    public SfntFont GetFont(int index,bool stripBitmapTables)
    {
        if(!stripBitmapTables)return GetFont(index);
        if(index<0||index>=faces.Length)throw new ArgumentOutOfRangeException(nameof(index));
        var data=ExtractFace(index,stripBitmapTables:true);Reserve(data.Length);Charge(data.Length);
        return SfntFont.Load(data,new(MaxBytes:limits.MaxBytes,MaxTables:limits.MaxTablesPerFace));
    }
    /// <summary>Strips optional screen-size bitmap tables (EBDT/EBLC/EBSC) from a standalone SFNT
    /// when vector outlines (glyf or CFF) are present. Returns a copy unchanged if no such tables exist.</summary>
    public static byte[] StripOptionalBitmapTables(ReadOnlySpan<byte> sfntData)
    {
        if(sfntData.Length<12)return sfntData.ToArray();
        var signature=BinaryPrimitives.ReadUInt32BigEndian(sfntData);
        if(signature is not(0x00010000 or 0x4f54544f or 0x74727565))return sfntData.ToArray();
        var numTables=BinaryPrimitives.ReadUInt16BigEndian(sfntData[4..]);
        if(numTables==0||12+16*numTables>sfntData.Length)return sfntData.ToArray();
        var all=new List<Table>(numTables);var hasBitmap=false;var hasOutline=false;
        for(var i=0;i<numTables;i++)
        {
            var at=12+16*i;var tag=Encoding.ASCII.GetString(sfntData.Slice(at,4));
            var csum=BinaryPrimitives.ReadUInt32BigEndian(sfntData[(at+4)..]);
            var off=(int)BinaryPrimitives.ReadUInt32BigEndian(sfntData[(at+8)..]);
            var len=(int)BinaryPrimitives.ReadUInt32BigEndian(sfntData[(at+12)..]);
            if(off<0||len<0||(long)off+len>sfntData.Length)return sfntData.ToArray();
            if(tag is "EBDT" or "EBLC" or "EBSC")hasBitmap=true;
            if(tag is "glyf" or "CFF ")hasOutline=true;
            all.Add(new(tag,off,len,csum));
        }
        if(!hasBitmap)return sfntData.ToArray();
        if(!hasOutline)throw new NotSupportedException("Bitmap-only font has no vector outlines.");
        var kept=all.Where(t=>t.Tag is not("EBDT" or "EBLC" or "EBSC")).OrderBy(t=>t.Tag,StringComparer.Ordinal).ToArray();
        var outSize=checked(12+16*kept.Length+(int)kept.Sum(t=>((long)t.Length+3)&~3L));
        var output=new byte[outSize];var span=output.AsSpan();
        BinaryPrimitives.WriteUInt32BigEndian(span,signature);
        BinaryPrimitives.WriteUInt16BigEndian(span[4..],(ushort)kept.Length);
        var power=1;ushort selector=0;while(power*2<=kept.Length){power*=2;selector++;}
        BinaryPrimitives.WriteUInt16BigEndian(span[6..],(ushort)(16*power));
        BinaryPrimitives.WriteUInt16BigEndian(span[8..],selector);
        BinaryPrimitives.WriteUInt16BigEndian(span[10..],(ushort)(16*kept.Length-16*power));
        var cursor=12+16*kept.Length;var head=-1;
        for(var j=0;j<kept.Length;j++)
        {
            var t=kept[j];var at=12+16*j;Encoding.ASCII.GetBytes(t.Tag,span.Slice(at,4));
            sfntData.Slice(t.Offset,t.Length).CopyTo(span.Slice(cursor,t.Length));
            if(t.Tag=="head"){if(t.Length<54)throw new InvalidDataException("Truncated head table.");head=cursor;BinaryPrimitives.WriteUInt32BigEndian(span[(head+8)..],0);}
            BinaryPrimitives.WriteUInt32BigEndian(span[(at+4)..],Sum(span.Slice(cursor,t.Length)));
            BinaryPrimitives.WriteUInt32BigEndian(span[(at+8)..],(uint)cursor);
            BinaryPrimitives.WriteUInt32BigEndian(span[(at+12)..],(uint)t.Length);
            cursor=(cursor+t.Length+3)&~3;
        }
        if(head<0)throw new InvalidDataException("Font has no head table.");
        BinaryPrimitives.WriteUInt32BigEndian(span[(head+8)..],unchecked(0xb1b0afba-Sum(span)));
        return output;
    }
}
