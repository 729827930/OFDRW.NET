using System.Buffers.Binary;
using System.Text;
using Ofdrw.Font;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class FiftySixthTests
{
    private sealed record Entry(int P,int E,int L,int Id,string Text);
    public static readonly (string Name,Action Run)[] Cases=
    [
        ("Unicode name formats zero and one retain localized metadata and real string storage",Records),
        ("Unicode names validate strings language references duplicate keys and metadata bounds",Malformed),
        ("localized collection aliases resolve unique faces and retain immutable scoped identity",Selection),
        ("localized names refuse cross face ambiguity fuzzy aliases and invalid PostScript names",Unsupported),
        ("localized font metadata and cached lookups enforce independent aggregate budgets",Budgets),
        ("localized collection faces survive native PDF fixed text edits annotations and merge",Workflow)
    ];
    private static List<Entry> Entries(int face,bool format1)=>[
        new(3,1,0x409,1,"FamilyLatin"+face),new(3,1,0x804,1,"中文族"+face),new(3,1,0x404,1,"繁體族"+face),
        new(3,10,0x804,1,"𠀀族"+face),new(3,1,0xc0a,1,"shared-family"),new(3,1,0x409,6,"OwnedFace"+face),
        ..(format1?new[]{new Entry(0,4,0x8000,1,"标签族"+face),new Entry(0,4,0x8001,1,"標籤族"+face)}:Array.Empty<Entry>())];
    private static byte[] NameTable(List<Entry> records,bool format1)
    {
        var strings=records.Select(e=>Encoding.BigEndianUnicode.GetBytes(e.Text)).ToArray();var tags=format1?new[]{"zh-Hans","zh-Hant"}.Select(Encoding.BigEndianUnicode.GetBytes).ToArray():Array.Empty<byte[]>();
        var storage=6+12*records.Count+(format1?2+tags.Length*4+8:0);var b=new byte[storage+strings.Sum(s=>s.Length)+tags.Sum(t=>t.Length)];SyntheticFont.Put16(b,0,format1?1:0);SyntheticFont.Put16(b,2,records.Count);SyntheticFont.Put16(b,4,storage);var offset=0;
        for(var i=0;i<records.Count;i++){var e=records[i];var at=6+i*12;var values=new[]{e.P,e.E,e.L,e.Id,strings[i].Length,offset};for(var n=0;n<6;n++)SyntheticFont.Put16(b,at+n*2,values[n]);strings[i].CopyTo(b,storage+offset);offset+=strings[i].Length;}
        if(format1){var at=6+records.Count*12;SyntheticFont.Put16(b,at,tags.Length);for(var i=0;i<tags.Length;i++){SyntheticFont.Put16(b,at+2+i*4,tags[i].Length);SyntheticFont.Put16(b,at+4+i*4,offset);tags[i].CopyTo(b,storage+offset);offset+=tags[i].Length;}}
        return b;
    }
    private static SfntFont Font(byte[] table)=>SfntFont.Load(FourthTests.WithTable(SyntheticFont.Create(),"name",table));
    private static void Records()
    {
        foreach(var format1 in new[]{false,true})
        {
            var font=Font(NameTable(Entries(0,format1),format1));var names=font.GetUnicodeNames(1);Eq(format1?7:5,names.Count);Eq("FamilyLatin0",font.GetUnicodeName(1));Eq("中文族0",names[1].Text);Eq((ushort)0x804,names[1].LanguageId);Eq("𠀀族0",names[3].Text);
            if(format1){Eq("zh-Hans",names[5].LanguageTag);Eq("zh-Hant",names[6].LanguageTag);}Throws<NotSupportedException>(()=>((IList<FontNameRecord>)names)[0]=names[1]);Eq(1,font.GetUnicodeNames(6).Count);
        }
    }
    private static void Malformed()
    {
        foreach(var action in new Action<byte[]>[]{b=>SyntheticFont.Put16(b,4,0),b=>SyntheticFont.Put16(b,2,4097),b=>SyntheticFont.Put16(b,14,3),b=>SyntheticFont.Put16(b,16,65535),b=>SyntheticFont.Put16(b,10,0x8002),b=>SyntheticFont.Put16(b,6+U16(b,2)*12,257)})
        {var b=NameTable(Entries(0,true),true);action(b);Throws<InvalidDataException>(()=>Font(b).GetUnicodeNames(1));}
        var unicode=NameTable(Entries(0,false),false);SyntheticFont.Put16(unicode,U16(unicode,4),0xd800);Throws<InvalidDataException>(()=>Font(unicode).GetUnicodeNames(1));
        var conflict=Entries(0,false);conflict.Add(new(3,1,0x804,1,"conflicting"));Throws<InvalidDataException>(()=>Font(NameTable(conflict,false)).GetUnicodeNames(1));
        var identical=Entries(0,false);identical.Add(identical[1]);Eq(6,Font(NameTable(identical,false)).GetUnicodeNames(1).Count);
        var wrong=NameTable(Entries(0,false),false);SyntheticFont.Put16(wrong,0,2);Throws<NotSupportedException>(()=>Font(wrong).GetUnicodeNames(1));
        foreach(var limits in new[]{new FontNameReadLimits(MaxRecords:1),new FontNameReadLimits(MaxCharacters:1),new FontNameReadLimits(MaxLanguageTags:1),new FontNameReadLimits(MaxStringCharacters:1),new FontNameReadLimits(MaxTagCharacters:1)})Throws<InvalidDataException>(()=>Font(NameTable(Entries(0,true),true)).GetUnicodeNames(1,limits));
    }
    private static byte[] Collection(bool format1=true,bool badPs=false)
    {
        var original=SfntFontCollection.Load(FiftyFifthTests.Collection());var fonts=new byte[2][];
        for(var i=0;i<2;i++){var entries=Entries(i,format1);if(badPs)entries.Add(new(0,4,0,6,"中文非法PS"));fonts[i]=FourthTests.WithTable(original.ExtractFace(i),"name",NameTable(entries,format1));Fix(fonts[i]);}
        var second=20+fonts[0].Length;var b=new byte[second+fonts[1].Length];"ttcf"u8.CopyTo(b);SyntheticFont.Put32(b,4,0x10000);SyntheticFont.Put32(b,8,2);SyntheticFont.Put32(b,12,20);SyntheticFont.Put32(b,16,(uint)second);
        foreach(var (f,offset) in new[]{(fonts[0],20),(fonts[1],second)}){f.CopyTo(b,offset);for(var i=0;i<U16(f,4);i++)SyntheticFont.Put32(b,offset+20+i*16,U32(f,20+i*16)+(uint)offset);}return b;
    }
    private static void Selection()
    {
        using var r=FiftyFifthTests.Open(FiftyFifthTests.Package(Collection(),"中文族0","繁體族1"));var a=r.GetResources().ResolveEmbeddedFont(new(1));var b=r.GetResources().ResolveEmbeddedFont(new(2));Eq(0,a.FaceIndex);Eq(1,b.FaceIndex);Eq(901,(int)b.Font.GetGlyphMetrics(1).AdvanceWidth);Eq(1,r.EmbeddedFontUsage.Sources);Eq(true,r.EmbeddedFontNameUsage.Records>0);Eq(true,a.NameAliases.Any(n=>n.LanguageTag=="zh-Hans"));Throws<NotSupportedException>(()=>((IList<FontNameRecord>)a.NameAliases)[0]=a.NameAliases[1]);
        using var same=FiftyFifthTests.Open(FiftyFifthTests.Package(Collection(),"中文族0","标签族0"));Eq(true,ReferenceEquals(same.GetFontMetrics(new(1)),same.GetFontMetrics(new(2))));
        using var supplementary=FiftyFifthTests.Open(FiftyFifthTests.Package(Collection(),"𠀀族1","標籤族1"));Eq(true,ReferenceEquals(supplementary.GetFontMetrics(new(1)),supplementary.GetFontMetrics(new(2))));
        using var family=FiftyFifthTests.Open(FiftyFifthTests.Package(Collection(),"unknown","unknown","中文族1"));Eq(901,(int)family.GetFontMetrics(new(1)).GetGlyphMetrics(1).AdvanceWidth);
    }
    private static void Unsupported()
    {
        foreach(var name in new[]{"shared-family","中文族","中文族0 ","unknown"}){using var r=FiftyFifthTests.Open(FiftyFifthTests.Package(Collection(),name));Throws<NotSupportedException>(()=>r.GetFontMetrics(new(1)));}
        using var bad=FiftyFifthTests.Open(FiftyFifthTests.Package(Collection(badPs:true),"中文族0"));Throws<NotSupportedException>(()=>bad.GetFontMetrics(new(1)));Eq(1,bad.EmbeddedFontUsage.FailedSources);
    }
    private static void Budgets()
    {
        foreach(var limits in new[]{new EmbeddedFontLimits{MaxNameRecords=1},new EmbeddedFontLimits{MaxNameCharacters=1},new EmbeddedFontLimits{MaxNameWork=1}})
        {
            using var r=FiftyFifthTests.Open(FiftyFifthTests.Package(Collection(),"中文族0"),new(){Fonts=limits});Throws<InvalidDataException>(()=>r.GetFontMetrics(new(1)));var usage=r.EmbeddedFontNameUsage;for(var i=0;i<5;i++)Throws<InvalidDataException>(()=>r.GetFontMetrics(new(1)));Eq(usage,r.EmbeddedFontNameUsage);Eq(true,usage.Work<=limits.MaxNameWork&&usage.Characters<=limits.MaxNameCharacters&&usage.Records<=limits.MaxNameRecords);
        }
        using var source=FiftyFifthTests.Open(FiftyFifthTests.Package(Collection(),"中文族0"),new(){Fonts=new(){MaxNameWork=20000}});_=source.GetFontMetrics(new(1));var decoded=source.EmbeddedFontNameUsage;var hit=0;while(true){try{_=source.GetFontMetrics(new(1));hit++;if(hit>1000)throw new Exception("Expected cached name work limit.");}catch(InvalidDataException){break;}}Eq(true,hit>0);Eq(decoded.Records,source.EmbeddedFontNameUsage.Records);Eq(decoded.Characters,source.EmbeddedFontNameUsage.Characters);
    }
    private static void Workflow()
    {
        using var r=FiftyFifthTests.Open(FiftyFifthTests.Package(Collection(),"中文族0","标签族1"));var e=new OfdEditor(r,modificationDate:new(2026,10,29));var ids=r.GetPage(1).TextObjects.Select(t=>t.Id).ToArray();e.ReplaceText(1,ids[0],"A中A").ReplaceText(1,ids[1],"A中A");using var edited=FiftyFifthTests.Open(e.Build());Eq("6 10",edited.GetPage(1).TextObjects[0].Codes[0].DeltaX);Eq("9.01 13.01",edited.GetPage(1).TextObjects[1].Codes[0].DeltaX);
        var note=new OfdAnnotationEditor(edited,new(2026,10,29));note.AddText(1,new(new(5,52,80,20),new(2),"A中",8,1,10,new(0,0,0),"owned",new(2026,10,29),ReadOnly:false));using var annotated=FiftyFifthTests.Open(note.Build());Eq(7.208,annotated.GetPageAnnotationAppearances(1).OfType<Ofdrw.Core.TextAnnotation>().Single().Advances[0]);
        note.Build().Write(Path.Combine(ThirdTests.AssetDirectory,"localized-font-source.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"localized-font-source.pdf"),PdfExporter.Build(annotated,flattenAnnotations:true));Eq(true,PageRasterizer.Render(annotated,1,400,320).Any(v=>v<100));using var rotated=FiftyFifthTests.Open(new OfdEditor(annotated,modificationDate:new(2026,10,29)).RotatePage(1,90).Build());Eq(true,PdfExporter.Build(rotated,flattenAnnotations:true).Length>1000);using var merged=FiftyFifthTests.Open(OfdMerger.Build([new(annotated),new(rotated)]));Eq(4,merged.GetPageCount());Eq(true,PdfExporter.Build(merged,flattenAnnotations:true).Length>1000);
    }
    private static ushort U16(byte[] b,int i)=>BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(i));
    private static uint U32(byte[] b,int i)=>BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(i));
    private static uint Sum(byte[] b){uint n=0;for(var i=0;i<b.Length;i+=4){uint w=0;for(var j=0;j<4;j++)w=(w<<8)|(i+j<b.Length?b[i+j]:0u);n=unchecked(n+w);}return n;}
    private static void Fix(byte[] f){SyntheticFont.Put32(f,SyntheticFont.TableOffset(f,"head")+8,0);for(var i=0;i<U16(f,4);i++){var a=12+i*16;SyntheticFont.Put32(f,a+4,Sum(f.AsSpan((int)U32(f,a+8),(int)U32(f,a+12)).ToArray()));}SyntheticFont.Put32(f,SyntheticFont.TableOffset(f,"head")+8,unchecked(0xb1b0afbau-Sum(f)));}
    private static void Eq<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
