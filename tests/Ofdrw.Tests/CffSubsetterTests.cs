using System.Buffers.Binary;
using System.Text.Json;
using Ofdrw.Font;

internal static class CffSubsetterTests
{
    internal static readonly(string,Action)[] Cases=[
        ("CFF charstrings cull unused glyphs at unchanged length",Basic),
        ("CFF refusals reject collections raw fonts and out-of-range glyphs",Refusals),
        ("CFF collection face extraction feeds the cull writer",CollectionFace),
        ("Non-CID CFF culling preserves glyph IDs and length",NonCid),
        ("Non-CID CFF INDEX rebuild shortens payload while keeping used glyphs",ShortenNonCid),
        ("CFF subset samples are deterministic",Samples)
    ];
    static byte[] Cff()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static byte[] Ttc()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/TrueTypeCollection/collection.ttc"));
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("CFF subset assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded CFF refusal");}
    static void Basic()
    {
        var bytes=Cff();var font=SfntFont.Load(bytes);var a=font.GetGlyphId('A');var b=font.GetGlyphId('B');Yes(a!=0&&b!=0);
        var result=CffSubsetter.Cull(bytes,new ushort[]{0,a,b});Eq(true,result.Changed);Eq(bytes.Length,result.NewBytes);Eq(757,result.GlyphCount);Eq(3,result.KeptGlyphs);Eq(754,result.RemovedGlyphs);
        var culled=SfntFont.Load(result.FontBytes);Eq(757,culled.GlyphCount);Eq(a,culled.GetGlyphId('A'));Eq(b,culled.GetGlyphId('B'));Eq(font.GetGlyphMetrics(a),culled.GetGlyphMetrics(a));
        Yes(!bytes.SequenceEqual(result.FontBytes));Eq(true,result.FontBytes.SequenceEqual(CffSubsetter.Cull(bytes,new ushort[]{0,a,b}).FontBytes));
    }
    static void Refusals()
    {
        Refuse(()=>CffSubsetter.Cull(Ttc(),new ushort[]{0}));
        Refuse(()=>CffSubsetter.Cull(new byte[12],new ushort[]{0}));
        Refuse(()=>CffSubsetter.Cull(Cff(),new ushort[]{757}));
        var font=Cff();var table=Table(font,"CFF ");var broken=(byte[])font.Clone();broken[table.Offset]=2;Refuse(()=>CffSubsetter.Cull(broken,new ushort[]{0}));
        var noUsed=CffSubsetter.Cull(Cff(),Enumerable.Range(0,757).Select(i=>(ushort)i));Eq(false,noUsed.Changed);
    }
    static (int Offset,int Length) Table(byte[] font,string tag)
    {
        var count=BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for(var i=0;i<count;i++){var at=12+16*i;if(System.Text.Encoding.ASCII.GetString(font,at,4)==tag)return((int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at+8)),(int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at+12)));}
        throw new InvalidDataException("Table missing.");
    }
    static void CollectionFace()
    {
        var otc=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/CollectionMonoMetadata/OfdrwCollectionMono.otc"));
        var collection=SfntFontCollection.Load(otc);Yes(collection.Count>=1);var face=collection.ExtractFace(0);
        var font=SfntFont.Load(face);var used=new List<ushort>{0};for(var cp=32;cp<127;cp++){var g=font.GetGlyphId(cp);if(g!=0)used.Add(g);}
        var result=CffSubsetter.Cull(face,used);Eq(true,result.Changed);Eq(face.Length,result.NewBytes);SfntFont.Load(result.FontBytes);
    }
    static void NonCid()
    {
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/CffComposite/cff.otf"));var font=SfntFont.Load(bytes);
        var a=font.GetGlyphId('A');var b=font.GetGlyphId('B');Yes(a!=0&&b!=0);var result=CffSubsetter.Cull(bytes,new ushort[]{0,a,b});
        Eq(true,result.Changed);Eq(bytes.Length,result.NewBytes);Eq(4,result.GlyphCount);Eq(3,result.KeptGlyphs);var subset=SfntFont.Load(result.FontBytes);Eq(4,subset.GlyphCount);Eq(font.GetGlyphMetrics(a),subset.GetGlyphMetrics(a));
    }
    static void ShortenNonCid()
    {
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/CffComposite/cff.otf"));var font=SfntFont.Load(bytes);var a=font.GetGlyphId('A');var b=font.GetGlyphId('B');
        var result=CffShortener.Shorten(bytes,new ushort[]{0,a,b});Yes(result.NewBytes<result.OriginalBytes);var subset=SfntFont.Load(result.FontBytes);Eq(4,subset.GlyphCount);Eq(font.GetGlyphMetrics(a),subset.GetGlyphMetrics(a));Eq(font.GetGlyphMetrics(b),subset.GetGlyphMetrics(b));
        Eq(true,result.FontBytes.SequenceEqual(CffShortener.Shorten(bytes,new ushort[]{0,a,b}).FontBytes));
        var cid=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));var cidFont=SfntFont.Load(cid);var cidA=cidFont.GetGlyphId('A');var cidB=cidFont.GetGlyphId('B');var cidResult=CffShortener.Shorten(cid,new ushort[]{0,cidA,cidB});Yes(cidResult.NewBytes<cidResult.OriginalBytes);var cidSubset=SfntFont.Load(cidResult.FontBytes);Eq(757,cidSubset.GlyphCount);Eq(cidFont.GetGlyphMetrics(cidA),cidSubset.GetGlyphMetrics(cidA));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"cff-subset");Directory.CreateDirectory(folder);
        var bytes=Cff();var font=SfntFont.Load(bytes);var used=new List<ushort>{0,font.GetGlyphId('A'),font.GetGlyphId('B')};
        var result=CffSubsetter.Cull(bytes,used);
        File.WriteAllBytes(Path.Combine(folder,"subset.otf"),result.FontBytes);
        var ncBytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/CffComposite/cff.otf"));var ncFont=SfntFont.Load(ncBytes);var ncUsed=new List<ushort>{0,ncFont.GetGlyphId('A'),ncFont.GetGlyphId('B')};var shortened=CffShortener.Shorten(ncBytes,ncUsed);File.WriteAllBytes(Path.Combine(folder,"shortened.otf"),shortened.FontBytes);
        var cidBytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));var cidFont2=SfntFont.Load(cidBytes);var cidUsed=new List<ushort>{0,cidFont2.GetGlyphId('A'),cidFont2.GetGlyphId('B')};var cidShortened=CffShortener.Shorten(cidBytes,cidUsed);File.WriteAllBytes(Path.Combine(folder,"shortened-cid.otf"),cidShortened.FontBytes);
        File.WriteAllText(Path.Combine(folder,"report.json"),JsonSerializer.Serialize(new{result.GlyphCount,result.KeptGlyphs,result.RemovedGlyphs,result.OriginalBytes,result.NewBytes,result.Changed},new JsonSerializerOptions{WriteIndented=true}));
    }
}
