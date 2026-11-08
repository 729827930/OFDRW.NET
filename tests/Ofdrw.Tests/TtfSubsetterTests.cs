using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Ofdrw.Font;

internal static class TtfSubsetterTests
{
    internal static readonly(string,Action)[] Cases=[
        ("TrueType subset preserves glyph IDs and reduces unused outlines",Basic),
        ("Cmap metrics and determinism survive outline subsetting",CmapMetricsDeterminism),
        ("CFF collections malformed bytes and composite retention refuse",Refusals),
        ("Keeping only glyph zero leaves a loadable bounded font",KeepGlyphZero),
        ("Cmap pruning removes unused mappings while preserving used glyph IDs",CmapPruning),
        ("Glyph renumbering compacts retained IDs and remaps cmap metrics",Renumbering),
        ("Composite glyph closure retains components and rewrites compact IDs",CompositeClosure),
        ("Subset samples are written for independent font verification",Samples)
    ];
    static byte[] Ttf()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/Composition/overlap-wide.ttf"));
    static byte[] Cff()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static byte[] Otc()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/CollectionMonoMetadata/OfdrwCollectionMono.otc"));
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("TrueType subset assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded TrueType subset refusal");}
    static (int Offset,int Length) Table(byte[] font,string tag)
    {
        var count=BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for(var i=0;i<count;i++){var at=12+16*i;if(Encoding.ASCII.GetString(font,at,4)==tag)return((int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at+8)),(int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at+12)));}
        throw new InvalidDataException("Table missing.");
    }
    static byte[] CompositeGlyphZero()
    {
        var font=(byte[])Ttf().Clone();var(glyfOffset,_)=Table(font,"glyf");var(locaOffset,_)=Table(font,"loca");var(headOffset,_)=Table(font,"head");
        var format=BinaryPrimitives.ReadInt16BigEndian(font.AsSpan(headOffset+50));var first=format==0?BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(locaOffset))*2:(int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(locaOffset));
        BinaryPrimitives.WriteInt16BigEndian(font.AsSpan(glyfOffset+first),-1);return font;
    }
    static void Basic()
    {
        var bytes=Ttf();var font=SfntFont.Load(bytes);var a=font.GetGlyphId('A');var v=font.GetGlyphId('V');Yes(a!=0&&v!=0);
        var result=TtfSubsetter.Subset(bytes,new ushort[]{0,a,v});Eq(12,result.GlyphCount);Eq(3,result.KeptGlyphs);Eq(9,result.RemovedGlyphs);
        Eq(bytes.Length,result.OriginalBytes);Eq(result.FontBytes.Length,result.NewBytes);Yes(result.NewBytes<result.OriginalBytes);
        var subset=SfntFont.Load(result.FontBytes);Eq(12,subset.GlyphCount);Eq(a,subset.GetGlyphId('A'));Eq(v,subset.GetGlyphId('V'));
        Eq(font.GetGlyphMetrics(a),subset.GetGlyphMetrics(a));Eq(font.GetGlyphMetrics(v),subset.GetGlyphMetrics(v));
        Yes(result.FontBytes.Length>100);
    }
    static void CmapMetricsDeterminism()
    {
        var bytes=Ttf();var font=SfntFont.Load(bytes);var used=new List<ushort>{0};for(var cp=32;cp<127;cp++){var g=font.GetGlyphId(cp);if(g!=0)used.Add(g);}
        var first=TtfSubsetter.Subset(bytes,used);var second=TtfSubsetter.Subset(bytes,used);Eq(true,first.FontBytes.SequenceEqual(second.FontBytes));
        var subset=SfntFont.Load(first.FontBytes);Eq(12,first.GlyphCount);Eq(12,subset.GlyphCount);
        for(var cp=32;cp<127;cp++){var expected=font.GetGlyphId(cp);if(expected!=0){Eq(expected,subset.GetGlyphId(cp));Eq(font.GetGlyphMetrics(expected),subset.GetGlyphMetrics(expected));}}
    }
    static void Refusals()
    {
        Refuse(()=>TtfSubsetter.Subset(Cff(),new ushort[]{0}));
        Refuse(()=>TtfSubsetter.Subset(Otc(),new ushort[]{0}));
        Refuse(()=>TtfSubsetter.Subset(new byte[12],new ushort[]{0}));
        Refuse(()=>TtfSubsetter.Subset(Ttf(),new ushort[]{12}));
        Refuse(()=>TtfSubsetter.Subset(Ttf(),new ushort[]{0},new(MaxInputBytes:1)));
        Refuse(()=>TtfSubsetter.Subset(CompositeGlyphZero(),new ushort[]{0}));
    }
    static void KeepGlyphZero()
    {
        var bytes=Ttf();var result=TtfSubsetter.Subset(bytes,new ushort[]{0});Eq(1,result.KeptGlyphs);Eq(11,result.RemovedGlyphs);
        var subset=SfntFont.Load(result.FontBytes);Eq(12,subset.GlyphCount);var original=SfntFont.Load(bytes);Eq(original.GetGlyphId('A'),subset.GetGlyphId('A'));Yes(result.NewBytes<bytes.Length);
    }
    static void CmapPruning()
    {
        var bytes=Ttf();var font=SfntFont.Load(bytes);var a=font.GetGlyphId('A');var v=font.GetGlyphId('V');var used=new ushort[]{0,a,v};
        var pruned=TtfSubsetter.Subset(bytes,used,options:new(PruneCmap:true));var plain=TtfSubsetter.Subset(bytes,used);
        var subset=SfntFont.Load(pruned.FontBytes);Eq(a,subset.GetGlyphId('A'));Eq(v,subset.GetGlyphId('V'));Eq(0,subset.GetGlyphId('B'));Eq(12,subset.GlyphCount);
        Yes(pruned.NewBytes<plain.NewBytes);Eq(true,pruned.FontBytes.SequenceEqual(TtfSubsetter.Subset(bytes,used,options:new(PruneCmap:true)).FontBytes));
        var variation=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/VariationCmap/variation.ttf"));
        Refuse(()=>TtfSubsetter.Subset(variation,new ushort[]{0},options:new(PruneCmap:true)));
        Refuse(()=>TtfSubsetter.Subset(bytes,new ushort[]{0},options:new(PruneCmap:true)));
    }
    static void Renumbering()
    {
        var bytes=Ttf();var font=SfntFont.Load(bytes);var a=font.GetGlyphId('A');var v=font.GetGlyphId('V');var used=new ushort[]{0,a,v};
        var result=TtfSubsetter.Subset(bytes,used,options:new(RenumberGlyphs:true));Eq(true,result.Renumbered);Eq(12,result.GlyphCount);Eq(3,result.SubsetGlyphCount);
        var subset=SfntFont.Load(result.FontBytes);Eq(3,subset.GlyphCount);Eq(1,subset.GetGlyphId('A'));Eq(2,subset.GetGlyphId('V'));Eq(0,subset.GetGlyphId('B'));
        Eq(font.GetGlyphMetrics(a).AdvanceWidth,subset.GetGlyphMetrics(1).AdvanceWidth);Eq(font.GetGlyphMetrics(a).LeftSideBearing,subset.GetGlyphMetrics(1).LeftSideBearing);Eq(font.GetGlyphMetrics(v).AdvanceWidth,subset.GetGlyphMetrics(2).AdvanceWidth);Eq(font.GetGlyphMetrics(v).LeftSideBearing,subset.GetGlyphMetrics(2).LeftSideBearing);
        Yes(result.NewBytes<TtfSubsetter.Subset(bytes,used).NewBytes);Eq(true,result.FontBytes.SequenceEqual(TtfSubsetter.Subset(bytes,used,options:new(RenumberGlyphs:true)).FontBytes));
        Refuse(()=>TtfSubsetter.Subset(CompositeGlyphZero(),new ushort[]{0},options:new(RenumberGlyphs:true)));
    }
    static byte[] CompositeFont()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/TrueTypeComposite/composite.ttf"));
    static byte[] BrokenComponent()
    {
        var bytes=(byte[])CompositeFont().Clone();var(glyfOffset,_)=Table(bytes,"glyf");var(headOffset,_)=Table(bytes,"head");var(locaOffset,_)=Table(bytes,"loca");
        var format=BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(headOffset+50));var glyph4=format==0?BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(locaOffset+4*2))*2:(int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(locaOffset+4*4));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(glyfOffset+glyph4+12),9999);return bytes;
    }
    static void CompositeClosure()
    {
        var bytes=CompositeFont();var font=SfntFont.Load(bytes);var baseGlyph=font.GetGlyphId('A');var composite=font.GetGlyphId('B');Eq(2,baseGlyph);Eq(4,composite);
        var plain=TtfSubsetter.Subset(bytes,new ushort[]{0,composite});Eq(3,plain.KeptGlyphs);Eq(5,plain.GlyphCount);var plainFont=SfntFont.Load(plain.FontBytes);Eq(5,plainFont.GlyphCount);
        var compact=TtfSubsetter.Subset(bytes,new ushort[]{0,composite},options:new(RenumberGlyphs:true));Eq(3,compact.SubsetGlyphCount);var subset=SfntFont.Load(compact.FontBytes);Eq(3,subset.GlyphCount);Eq(2,subset.GetGlyphId('B'));Eq(1,subset.GetGlyphId('A'));
        Refuse(()=>TtfSubsetter.Subset(BrokenComponent(),new ushort[]{0,4}));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"ttf-subset");Directory.CreateDirectory(folder);
        var bytes=Ttf();var font=SfntFont.Load(bytes);var a=font.GetGlyphId('A');var v=font.GetGlyphId('V');Yes(a!=0&&v!=0);var used=new List<ushort>{0,a,v};
        var result=TtfSubsetter.Subset(bytes,used);
        File.WriteAllBytes(Path.Combine(folder,"subset.ttf"),result.FontBytes);
        File.WriteAllText(Path.Combine(folder,"report.json"),JsonSerializer.Serialize(new{result.GlyphCount,result.KeptGlyphs,result.RemovedGlyphs,result.OriginalBytes,result.NewBytes,UsedGlyphs=used.Distinct().Order().ToArray()},new JsonSerializerOptions{WriteIndented=true}));
    }
}
