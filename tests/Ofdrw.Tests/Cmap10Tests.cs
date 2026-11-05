using System.Buffers.Binary;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class Cmap10Tests
{
    internal static readonly (string,Action)[] Cases = [
        ("Unicode cmap10 maps bounded supplementary arrays nonlinear glyphs holes and scalar limits", Mapping),
        ("Unicode cmap10 fallback preserves format4 6 12 13 priorities and platform scope", Selection),
        ("Unicode cmap10 rejects selected malformed headers ranges glyphs and directory overlap", Malformed),
        ("Unicode cmap10 validates hidden entries immutable ownership and exact entry byte budgets", Budgets),
        ("Unicode cmap10 CFF and glyf metrics outlines and simple shaping match format12 controls", Outlines),
        ("Unicode cmap10 embedded Chinese pages native PDF SVG and edit merge match format12 controls", Pipeline)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Bytes differ");}
    static void Refuse<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static ushort U16(byte[] b,int at)=>BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));
    static uint U32(byte[] b,int at)=>BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
    static void P16(byte[] b,int at,int n)=>SyntheticFont.Put16(b,at,n);
    static void P32(byte[] b,int at,uint n)=>SyntheticFont.Put32(b,at,n);
    static byte[] Ten(uint first,params int[] ids)
    {var b=new byte[20+2*ids.Length];P16(b,0,10);P32(b,4,(uint)b.Length);P32(b,12,first);P32(b,16,(uint)ids.Length);for(var i=0;i<ids.Length;i++)P16(b,20+i*2,ids[i]);return b;}
    static byte[] Twelve(uint first,params int[] ids)
    {var b=new byte[16+12*ids.Length];P16(b,0,12);P32(b,4,(uint)b.Length);P32(b,12,(uint)ids.Length);for(var i=0;i<ids.Length;i++){P32(b,16+i*12,first+(uint)i);P32(b,20+i*12,first+(uint)i);P32(b,24+i*12,(uint)ids[i]);}return b;}
    static uint Sum(byte[] b){uint n=0;for(var i=0;i<b.Length;i+=4){uint v=0;for(var j=0;j<4;j++)v=(v<<8)|(i+j<b.Length?b[i+j]:0u);n=unchecked(n+v);}return n;}
    static byte[] Font(byte[] original,params(int Platform,int Encoding,byte[] Data)[] entries)
    {
        var cmap=new byte[4+8*entries.Length+entries.Sum(v=>v.Data.Length)];P16(cmap,2,entries.Length);var at=4+8*entries.Length;
        for(var i=0;i<entries.Length;i++){P16(cmap,4+i*8,entries[i].Platform);P16(cmap,6+i*8,entries[i].Encoding);P32(cmap,8+i*8,(uint)at);entries[i].Data.CopyTo(cmap,at);at+=entries[i].Data.Length;}
        var offset=(original.Length+3)&~3;var font=new byte[offset+((cmap.Length+3)&~3)];original.CopyTo(font,0);cmap.CopyTo(font,offset);
        for(var i=0;i<U16(font,4);i++){var row=12+i*16;if(Encoding.ASCII.GetString(font,row,4)!="cmap")continue;P32(font,row+4,Sum(cmap));P32(font,row+8,(uint)offset);P32(font,row+12,(uint)cmap.Length);}
        var head=SyntheticFont.TableOffset(font,"head");P32(font,head+8,0);P32(font,head+8,unchecked(0xb1b0afbau-Sum(font)));return font;
    }
    static byte[] Font(params(int Platform,int Encoding,byte[] Data)[] entries)=>Font(SyntheticFont.Create(),entries);
    static void Mapping()
    {
        var f=SfntFont.Load(Font((0,4,Ten(0x20000,4,1,0,3,2))));Eq(10,f.CmapFormat);
        foreach(var(cp,gid)in new[]{(0,0),(0xffff,0),(0x1ffff,0),(0x20000,4),(0x20001,1),(0x20002,0),(0x20003,3),(0x20004,2),(0x20005,0),(0x10ffff,0)})Eq((ushort)gid,f.GetGlyphId(cp));
        Eq((ushort)3,SfntFont.Load(Font((0,4,Ten(0x10ffff,3)))).GetGlyphId(0x10ffff));Eq((ushort)2,SfntFont.Load(Font((0,4,Ten(0,2)))).GetGlyphId(0));Eq((ushort)0,SfntFont.Load(Font((0,4,Ten(0x10ffff)))).GetGlyphId(0x10ffff));
        foreach(var cp in new[]{-1,0xd800,0xdfff,0x110000})Refuse<ArgumentOutOfRangeException>(()=>f.GetGlyphId(cp));
    }
    static byte[] Sub(int format)
    {var b=SyntheticFont.Create();var at=SyntheticFont.TableOffset(b,"cmap");for(var i=0;i<U16(b,at+2);i++){var off=at+(int)U32(b,at+8+8*i);if(U16(b,off)==format)return b.AsSpan(off,format==12?(int)U32(b,off+4):U16(b,off+2)).ToArray();}throw new Exception();}
    static void Selection()
    {
        var ten=Ten(65,3);var bad=new byte[]{0,10};var six=new byte[12];P16(six,0,6);P16(six,2,12);P16(six,6,65);P16(six,8,1);P16(six,10,2);
        var thirteen=Twelve(65,4);P16(thirteen,0,13);
        foreach(var preferred in new[]{(3,1,Sub(4)),(3,10,Sub(12)),(0,3,six),(0,6,thirteen)})
        {foreach(var fallback in new[]{ten,bad}){var f=SfntFont.Load(Font((0,4,fallback),preferred));Eq((int)U16(preferred.Item3,0),f.CmapFormat);}}
        foreach(var p in new[]{(0,0),(0,3),(0,5),(0,6),(3,1),(3,10),(1,0)})Refuse<NotSupportedException>(()=>SfntFont.Load(Font((p.Item1,p.Item2,ten))));
        var noMerge=SfntFont.Load(Font((0,4,Ten(0x20000,4)),(3,1,Sub(4))));Eq((ushort)0,noMerge.GetGlyphId(0x20000));
    }
    static void Malformed()
    {
        Action<byte[]>[] edits=[b=>P16(b,2,1),b=>P32(b,4,19),b=>P32(b,4,(uint)b.Length-2),b=>P32(b,4,(uint)b.Length+2),b=>P32(b,4,uint.MaxValue),b=>P32(b,8,1),b=>P32(b,12,0x110000),b=>P32(b,12,uint.MaxValue),b=>P32(b,12,0x10ffff),b=>P32(b,16,uint.MaxValue),b=>P16(b,22,5)];
        foreach(var edit in edits){var b=Ten(0x20000,1,2);edit(b);Refuse<InvalidDataException>(()=>SfntFont.Load(Font((0,4,b))));}
        Refuse<InvalidDataException>(()=>SfntFont.Load(Font((0,4,new byte[]{0,10}))));
        var dir=Font((0,4,Ten(1,2)));var at=SyntheticFont.TableOffset(dir,"cmap");P32(dir,at+8,10); // low word of this offset also spoofs format10 inside its own record
        Refuse<InvalidDataException>(()=>SfntFont.Load(dir));
    }
    static void Budgets()
    {
        var b=Font((0,4,Ten(0x20000,3,4)));Refuse<InvalidDataException>(()=>SfntFont.Load(b,new(MaxCmapGroups:1)));var f=SfntFont.Load(b,new(MaxBytes:b.Length,MaxCmapGroups:2));b.AsSpan().Fill(0);Eq((ushort)4,f.GetGlyphId(0x20001));
        Refuse<InvalidDataException>(()=>SfntFont.Load(Font((0,4,Ten(65,1))),new(MaxBytes:1)));
        var hidden=Ten(0xd800,5);Refuse<InvalidDataException>(()=>SfntFont.Load(Font((0,4,hidden))));
        var whole=new int[65536];whole[^1]=4;var edge=Font((0,4,Ten(0x10000,whole)));Eq((ushort)4,SfntFont.Load(edge).GetGlyphId(0x1ffff));Refuse<InvalidDataException>(()=>SfntFont.Load(edge,new(MaxCmapGroups:65535)));
    }
    static (byte[] Actual,byte[] Control) Pair(byte[] source,uint first,int[] ids)=>(Font(source,(0,4,Ten(first,ids))),Font(source,(0,4,Twelve(first,ids))));
    static readonly string Cjk=Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf");
    static void Outlines()
    {
        foreach(var original in new[]{SyntheticFont.Create(),File.ReadAllBytes(Cjk)})
        {var ids=new[]{1,2,0,3,4};var(a,b)=Pair(original,0x20000,ids);var x=SfntFont.Load(a);var y=SfntFont.Load(b);foreach(var cp in new[]{0x20000,0x20001,0x20003,0x20004}){var g=x.GetGlyphId(cp);Eq(y.GetGlyphId(cp),g);Eq(y.GetGlyphMetrics(g),x.GetGlyphMetrics(g));var left=y.GetOutline(g).Commands;var right=x.GetOutline(g).Commands;Eq(left.Count,right.Count);for(var i=0;i<left.Count;i++){Eq(left[i].Operator,right[i].Operator);Eq(true,left[i].Values.SequenceEqual(right[i].Values));}}var text=char.ConvertFromUtf32(0x20000)+char.ConvertFromUtf32(0x20001);Eq(y.Measure(text,4).Advance,x.Measure(text,4).Advance);var xs=x.ShapeSimpleHorizontal(text,4,"hani");var ys=y.ShapeSimpleHorizontal(text,4,"hani");Eq(xs.Advance,ys.Advance);Eq(true,xs.Glyphs.SequenceEqual(ys.Glyphs));Refuse<NotSupportedException>(()=>x.ShapeSimpleHorizontal(char.ConvertFromUtf32(0x20002),4));}
    }
    static byte[] Package(bool control)
    {
        var cjkBytes=File.ReadAllBytes(Cjk);var cjk=SfntFont.Load(cjkBytes);var chars="中文表单".Select(c=>(int)c).ToArray();var first=chars.Min();var last=chars.Max();var hp=Pair(cjkBytes,(uint)first,Enumerable.Range(first,last-first+1).Select(cp=>(int)cjk.GetGlyphId(cp)).ToArray());
        var d=new FixedDocumentBuilder(new("cmap10-200",Title:"中文字体映射",CreationDate:new(2026,11,5)),new(0,0,90,70));var header=d.AddEmbeddedFont("OFL CJK",control?hp.Control:hp.Actual);var bp=Pair(SyntheticFont.Create(),65,[1,2,0,3]);var sp=Pair(SyntheticFont.Create(),0x20000,[4,2,1]);var a=d.AddEmbeddedFont("Owned BMP",control?bp.Control:bp.Actual);var b=d.AddEmbeddedFont("Owned Han scalar blocks",control?sp.Control:sp.Actual);var t=d.AddTemplate("中文表头");t.AddText("中文表单",new(4,2,80,12),header,5,y:8);
        for(var i=0;i<2;i++){var p=d.AddPage().UseTemplate(t.Id);p.AddText("ABDA",new(7,20,75,12),a,6,y:8);p.AddText(char.ConvertFromUtf32(0x20000)+char.ConvertFromUtf32(0x20001)+char.ConvertFromUtf32(0x20002),new(7,38,75,12),b,6,y:8);}
        using var s=new MemoryStream();d.BuildPackage().Write(s);return s.ToArray();
    }
    static void Pipeline()
    {
        var a=Package(false);var b=Package(true);using var x=OfdReader.Open(new MemoryStream(a));using var y=OfdReader.Open(new MemoryStream(b));for(var page=1;page<=2;page++){Same(PageRasterizer.Render(y,page,180,140),PageRasterizer.Render(x,page,180,140));Eq(string.Concat(y.GetPageText(page)),string.Concat(x.GetPageText(page)));}Eq(true,PdfExporter.Build(x).Length>1000);
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"cmap10.ofd"),a);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"cmap12-control.ofd"),b);
        var pair=Pair(SyntheticFont.Create(),0x20000,[4,2,1]);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"owned-cmap10.ttf"),pair.Actual);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"owned-cmap12.ttf"),pair.Control);
    }
}
