using System.Buffers.Binary;
using System.Text;
using Ofdrw.Font;
using Ofdrw.Writer;

internal static class FiftyFourthTests
{
    public static readonly (string Name,Action Run)[] Cases=
    [
        ("TTC independent faces survive snapshots and canonical standalone checksum repair",Faces),
        ("TTC malformed headers directories table extents and checksums fail repeatedly",Malformed),
        ("TTC v2 signatures unsupported formats and face indices remain explicit",Unsupported),
        ("TTC exact cross-face table sharing preserves independent extracted faces",Sharing),
        ("TTC aggregate copy work and writer face failures preserve bounded state",Budgets)
    ];
    private static void Faces()
    {
        var source=Collection();var c=SfntFontCollection.Load(source);Eq(2,c.Count);
        Eq((ushort)600,c.GetFont(0).GetGlyphMetrics(1).AdvanceWidth);Eq((ushort)701,c.GetFont(1).GetGlyphMetrics(1).AdvanceWidth);
        source.AsSpan().Fill(0);var a=c.ExtractFace(0);var b=c.ExtractFace(1);Eq(0xb1b0afbau,Checksum(a));Eq(0xb1b0afbau,Checksum(b));
        Eq(true,a.SequenceEqual(c.ExtractFace(0)));a.AsSpan().Fill(0);Eq((ushort)600,SfntFont.Load(c.ExtractFace(0)).GetGlyphMetrics(1).AdvanceWidth);
        using var stream=new MemoryStream(Collection());var loaded=SfntFontCollection.Load(stream);Eq(true,stream.CanRead);Eq(2,loaded.Count);
        Throws<NotSupportedException>(()=>SfntFont.Load(Collection()));
        var dir=Path.Combine(ThirdTests.AssetDirectory,"collection-independent");Directory.CreateDirectory(dir);File.WriteAllBytes(Path.Combine(dir,"synthetic.ttc"),Collection());File.WriteAllBytes(Path.Combine(dir,"face-0.ttf"),c.ExtractFace(0));File.WriteAllBytes(Path.Combine(dir,"face-1.ttf"),b);
        foreach(var font in new[]{c.ExtractFace(0),b})
        {
            string? previous=null;for(var i=0;i<U16(font,4);i++){var at=12+i*16;var tag=Encoding.ASCII.GetString(font,at,4);if(previous!=null)Eq(true,string.CompareOrdinal(previous,tag)<0);previous=tag;var table=font.AsSpan((int)U32(font,at+8),(int)U32(font,at+12)).ToArray();if(tag=="head")Put(table,8,0);Eq(U32(font,at+4),Checksum(table));}
        }
    }
    private static void Malformed()
    {
        Action<byte[]>[] edits=[b=>Put(b,8,0),b=>Put(b,8,65),b=>Put(b,12,uint.MaxValue),b=>Put(b,16,20),b=>SyntheticFont.Put16(b,20+4,257),b=>Put(b,20+20,uint.MaxValue),b=>Put(b,20+24,uint.MaxValue),b=>Put(b,20+20,20),b=>Put(b,20+36,U32(b,20+20)+4),b=>b.AsSpan(32,4).CopyTo(b.AsSpan(48,4)),b=>b[(int)U32(b,20+20)]^=1];
        foreach(var edit in edits){var b=Collection();edit(b);for(var i=0;i<3;i++)Throws<InvalidDataException>(()=>SfntFontCollection.Load(b));}
        var valid=Collection();foreach(var length in new[]{0,3,11,19,31,valid.Length-1})Throws<InvalidDataException>(()=>SfntFontCollection.Load(valid.AsSpan(0,length)));
    }
    private static void Unsupported()
    {
        var c=SfntFontCollection.Load(Collection());foreach(var index in new[]{-1,2,int.MaxValue}){Throws<ArgumentOutOfRangeException>(()=>c.GetFont(index));Throws<ArgumentOutOfRangeException>(()=>c.ExtractFace(index));}
        var v2=Version2();Eq(2,SfntFontCollection.Load(v2).Count);Put(v2,20,0x44534947);Put(v2,24,4);Put(v2,28,32);Throws<NotSupportedException>(()=>SfntFontCollection.Load(v2));
        var signed=Collection();Encoding.ASCII.GetBytes("DSIG").CopyTo(signed,32);Throws<NotSupportedException>(()=>SfntFontCollection.Load(signed));
        foreach(var tag in new[]{"fvar","CFF2","COLR","SVG "}){var special=Collection();Encoding.ASCII.GetBytes(tag).CopyTo(special,32);var collection=SfntFontCollection.Load(special);Throws<NotSupportedException>(()=>collection.ExtractFace(0));Throws<NotSupportedException>(()=>collection.GetFont(0));Eq((ushort)701,collection.GetFont(1).GetGlyphMetrics(1).AdvanceWidth);}
        var version=Collection();Put(version,4,0x00030000);Throws<NotSupportedException>(()=>SfntFontCollection.Load(version));
        var unknown=Collection();Put(unknown,20,0x74727565);Throws<NotSupportedException>(()=>SfntFontCollection.Load(unknown));
    }
    private static void Sharing()
    {
        var b=Collection();var second=(int)U32(b,16);for(var i=0;i<U16(b,24);i++){var first=20+12+i*16;var other=second+12+i*16;var tag=Encoding.ASCII.GetString(b,first,4);if(tag!="hmtx")Put(b,other+8,U32(b,first+8));}
        var c=SfntFontCollection.Load(b);Eq((ushort)600,c.GetFont(0).GetGlyphMetrics(1).AdvanceWidth);Eq((ushort)701,c.GetFont(1).GetGlyphMetrics(1).AdvanceWidth);
    }
    private static void Budgets()
    {
        var source=Collection();var size=SyntheticFont.Create().Length;
        foreach(var limits in new[]{new FontCollectionLimits(MaxBytes:source.Length-1),new FontCollectionLimits(MaxFaces:1),new FontCollectionLimits(MaxTablesPerFace:1),new FontCollectionLimits(MaxTableRecords:1),new FontCollectionLimits(MaxExpandedBytes:2L*size-1),new FontCollectionLimits(MaxWork:1)})Throws<InvalidDataException>(()=>SfntFontCollection.Load(source,limits));
        foreach(var limits in new[]{new FontCollectionLimits(MaxBytes:0),new FontCollectionLimits(MaxFaces:0),new FontCollectionLimits(MaxTablesPerFace:0),new FontCollectionLimits(MaxTableRecords:0),new FontCollectionLimits(MaxExpandedBytes:0),new FontCollectionLimits(MaxWork:0)})Throws<ArgumentOutOfRangeException>(()=>SfntFontCollection.Load(source,limits));
        var bounded=SfntFontCollection.Load(source,new(MaxExpandedBytes:2L*size));var font=bounded.GetFont(0);Eq(true,ReferenceEquals(font,bounded.GetFont(0)));for(var i=0;i<3;i++)Throws<InvalidDataException>(()=>bounded.ExtractFace(1));
        var copies=SfntFontCollection.Load(source,new(MaxExpandedBytes:2L*size));copies.ExtractFace(0);copies.ExtractFace(1);Throws<InvalidDataException>(()=>copies.ExtractFace(0));
        var writer=new FixedDocumentBuilder(new("independent collection"));Throws<ArgumentOutOfRangeException>(()=>writer.AddEmbeddedFontFace("Owned",source,-1));Throws<InvalidDataException>(()=>writer.AddEmbeddedFontFace("Owned",source.AsSpan(0,19),0));Eq("1",writer.AddEmbeddedFontFace("Owned",source,1).ToString());
    }
    internal static byte[] Collection()
    {
        var one=SyntheticFont.Create();var two=SyntheticFont.Create();var metrics=SyntheticFont.TableOffset(two,"hmtx");SyntheticFont.Put16(two,metrics+4,701);FixChecksums(two);
        var second=20+one.Length;var result=new byte[second+two.Length];Encoding.ASCII.GetBytes("ttcf").CopyTo(result,0);Put(result,4,0x00010000);Put(result,8,2);Put(result,12,20);Put(result,16,(uint)second);
        foreach(var (font,offset) in new[]{(one,20),(two,second)}){font.CopyTo(result,offset);for(var i=0;i<U16(font,4);i++)Put(result,offset+20+i*16,(uint)(offset+U32(font,20+i*16)));}return result;
    }
    private static byte[] Version2()
    {
        var original=Collection();var result=new byte[original.Length+12];original.AsSpan(0,20).CopyTo(result);original.AsSpan(20).CopyTo(result.AsSpan(32));Put(result,4,0x00020000);
        for(var face=0;face<2;face++){var at=(int)U32(original,12+face*4)+12;Put(result,12+face*4,(uint)at);for(var table=0;table<U16(result,at+4);table++){var record=at+20+table*16;Put(result,record,U32(result,record)+12);}}return result;
    }
    private static void FixChecksums(byte[] b){Put(b,SyntheticFont.TableOffset(b,"head")+8,0);for(var i=0;i<U16(b,4);i++){var at=12+i*16;Put(b,at+4,Checksum(b.AsSpan((int)U32(b,at+8),(int)U32(b,at+12)).ToArray()));}Put(b,SyntheticFont.TableOffset(b,"head")+8,unchecked(0xb1b0afbau-Checksum(b)));}
    private static uint Checksum(byte[] b){uint result=0;for(var i=0;i<b.Length;i+=4){uint n=0;for(var j=0;j<4;j++)n=(n<<8)|(i+j<b.Length?b[i+j]:0u);result=unchecked(result+n);}return result;}
    private static ushort U16(byte[] b,int at)=>BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));
    private static uint U32(byte[] b,int at)=>BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
    private static void Put(byte[] b,int at,uint n)=>BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(at),n);
    private static void Eq<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
