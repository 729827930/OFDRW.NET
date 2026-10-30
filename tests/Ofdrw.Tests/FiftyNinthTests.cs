using System.Buffers.Binary;
using System.Text;
using Ofdrw.Font;

internal static class FiftyNinthTests
{
    internal static readonly (string Name, Action Run)[] Cases =
    [
        ("Unicode cmap6 retains non-linear ids zero holes and exact BMP boundaries", Trimmed),
        ("Unicode cmap13 maps wide groups to one glyph without expanding scalar ranges", Constant),
        ("Compatibility cmaps preserve format12 and format4 selection and Unicode encoding scope", Selection),
        ("Compatibility cmaps reject malformed selected headers arrays glyphs and groups", Malformed),
        ("Compatibility cmap entry group byte budgets and immutable source stay bounded", Budgets)
    ];
    private static void Trimmed()
    {
        var f = SfntFont.Load(Font((0,3,Six(65,3,0,1,3)))); Eq(6,f.CmapFormat);
        foreach(var(cp,gid)in new[]{(64,0),(65,3),(66,0),(67,1),(68,3),(69,0),(0x10000,0)}) Eq((ushort)gid,f.GetGlyphId(cp));
        Eq((ushort)1000,f.GetGlyphMetrics(f.GetGlyphId(65)).AdvanceWidth);
        Eq((ushort)2,SfntFont.Load(Font((0,3,Six(65535,2)))).GetGlyphId(65535));
        Eq((ushort)0,SfntFont.Load(Font((0,3,Six(65535)))).GetGlyphId(65535));
        Eq((ushort)1,SfntFont.Load(Font((3,1,Six(65,1)))).GetGlyphId(65));
    }
    private static void Constant()
    {
        var f=SfntFont.Load(Font((0,6,Thirteen((0u,0x10ffffu,1u))))); Eq(13,f.CmapFormat);
        foreach(var cp in new[]{0,65,0xd7ff,0xe000,0xffff,0x10000,0x20000,0x10ffff})Eq((ushort)1,f.GetGlyphId(cp));
        foreach(var cp in new[]{-1,0xd800,0xdfff,0x110000})Throws<ArgumentOutOfRangeException>(()=>f.GetGlyphId(cp));
        var holes=SfntFont.Load(Font((0,6,Thirteen((65u,67u,3u),(70u,72u,0u),(0x20000u,0x20001u,2u)))));
        Eq((ushort)3,holes.GetGlyphId(67));Eq((ushort)0,holes.GetGlyphId(69));Eq((ushort)0,holes.GetGlyphId(71));Eq((ushort)2,holes.GetGlyphId(0x20001));
    }
    private static void Selection()
    {
        var original=SyntheticFont.Create();var at=SyntheticFont.TableOffset(original,"cmap");
        byte[] Sub(int record){var start=at+(int)U32(original,at+8+record*8);var size=U16(original,start)==12?(int)U32(original,start+4):U16(original,start+2);return original.AsSpan(start,size).ToArray();}
        var four=Sub(0);var twelve=Sub(1);var six=Six(65,3);var thirteen=Thirteen((65u,65u,4u));
        Eq(12,SfntFont.Load(Font((0,3,six),(0,6,thirteen),(3,1,four),(3,10,twelve))).CmapFormat);
        Eq((ushort)1,SfntFont.Load(Font((0,6,thirteen),(0,3,six),(3,1,four))).GetGlyphId(65));
        Eq(6,SfntFont.Load(Font((0,6,thirteen),(0,3,six))).CmapFormat);
        var brokenSix=new byte[]{0,6};var broken13=new byte[]{0,13};
        Eq(4,SfntFont.Load(Font((0,3,brokenSix),(0,6,broken13),(3,1,four))).CmapFormat);
        Eq(6,SfntFont.Load(Font((0,6,broken13),(0,3,six))).CmapFormat);
        foreach(var p in new[]{(0,5),(0,6),(0,7),(3,10),(1,0)})Throws<NotSupportedException>(()=>SfntFont.Load(Font((p.Item1,p.Item2,six))));
        foreach(var p in new[]{(0,3),(0,5),(3,10)})Throws<NotSupportedException>(()=>SfntFont.Load(Font((p.Item1,p.Item2,thirteen))));
    }
    private static void Malformed()
    {
        Action<byte[]>[] edits6=[s=>Put16(s,2,9),s=>Put16(s,2,s.Length-2),s=>Put16(s,4,1),s=>Put16(s,6,65535),s=>Put16(s,8,65535),s=>Put16(s,10,5)];
        foreach(var edit in edits6){var s=Six(65,1,2);edit(s);Throws<InvalidDataException>(()=>SfntFont.Load(Font((0,3,s))));}
        Action<byte[]>[] edits13=[s=>Put16(s,2,1),s=>Put32(s,4,uint.MaxValue),s=>Put32(s,8,1),s=>Put32(s,12,3),s=>Put32(s,16,69),s=>Put32(s,20,0x110000),s=>Put32(s,24,5),s=>Put32(s,28,66)];
        foreach(var edit in edits13){var s=Thirteen((65u,67u,1u),(70u,71u,2u));edit(s);Throws<InvalidDataException>(()=>SfntFont.Load(Font((0,6,s))));}
    }
    private static void Budgets()
    {
        var six=Font((0,3,Six(65,1,2)));Throws<InvalidDataException>(()=>SfntFont.Load(six,new(MaxCmapGroups:1)));
        var thirteen=Font((0,6,Thirteen((65u,66u,1u),(70u,71u,2u))));Throws<InvalidDataException>(()=>SfntFont.Load(thirteen,new(MaxCmapGroups:1)));
        var wide=Font((0,6,Thirteen((0u,0x10ffffu,1u))));var f=SfntFont.Load(wide,new(MaxCmapGroups:1));wide.AsSpan().Fill(0);Eq((ushort)1,f.GetGlyphId(0x10ffff));
        Throws<InvalidDataException>(()=>SfntFont.Load(thirteen,new(MaxBytes:thirteen.Length-1)));
    }
    private static byte[] Six(int first,params int[] ids)
    {var s=new byte[10+ids.Length*2];Put16(s,0,6);Put16(s,2,s.Length);Put16(s,6,first);Put16(s,8,ids.Length);for(var i=0;i<ids.Length;i++)Put16(s,10+i*2,ids[i]);return s;}
    private static byte[] Thirteen(params(uint First,uint Last,uint Glyph)[] groups)
    {var s=new byte[16+12*groups.Length];Put16(s,0,13);Put32(s,4,(uint)s.Length);Put32(s,12,(uint)groups.Length);for(var i=0;i<groups.Length;i++){Put32(s,16+i*12,groups[i].First);Put32(s,20+i*12,groups[i].Last);Put32(s,24+i*12,groups[i].Glyph);}return s;}
    private static byte[] Font(params(int Platform,int Encoding,byte[] Data)[] entries)
    {
        var cmap=new byte[4+8*entries.Length+entries.Sum(e=>e.Data.Length)];Put16(cmap,2,entries.Length);var at=4+8*entries.Length;
        for(var i=0;i<entries.Length;i++){Put16(cmap,4+i*8,entries[i].Platform);Put16(cmap,6+i*8,entries[i].Encoding);Put32(cmap,8+i*8,(uint)at);entries[i].Data.CopyTo(cmap,at);at+=entries[i].Data.Length;}
        var original=SyntheticFont.Create();var offset=(original.Length+3)&~3;var font=new byte[offset+((cmap.Length+3)&~3)];original.CopyTo(font,0);cmap.CopyTo(font,offset);
        for(var i=0;i<U16(font,4);i++){var r=12+i*16;if(Encoding.ASCII.GetString(font,r,4)!="cmap")continue;Put32(font,r+4,Checksum(cmap));Put32(font,r+8,(uint)offset);Put32(font,r+12,(uint)cmap.Length);}
        var head=SyntheticFont.TableOffset(font,"head");Put32(font,head+8,0);Put32(font,head+8,unchecked(0xb1b0afbau-Checksum(font)));return font;
    }
    private static uint Checksum(byte[] b){uint n=0;for(var i=0;i<b.Length;i+=4){uint word=0;for(var j=0;j<4;j++)word=(word<<8)|(i+j<b.Length?b[i+j]:0u);n=unchecked(n+word);}return n;}
    private static ushort U16(byte[] b,int at)=>BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));
    private static uint U32(byte[] b,int at)=>BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
    private static void Put16(byte[] b,int at,int n)=>SyntheticFont.Put16(b,at,n);
    private static void Put32(byte[] b,int at,uint n)=>SyntheticFont.Put32(b,at,n);
    private static void Eq<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action run)where T:Exception{try{run();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
}
