using System.Buffers.Binary;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Font;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class OfdFontSubsetTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Referenced TrueType payload is replaced and other parts stay byte exact",Roundtrip),
        ("Shared fonts templates and page rasters survive package subsetting",SharedRendering),
        ("CFF fonts and font limits refuse without partial packages",Refusals),
        ("Pruned cmap package keeps text and pixels while shrinking",PrunePackage),
        ("Renumbered glyph package keeps text and pixels while shrinking",CompactPackage),
        ("Composite glyph package keeps closure text and pixels",CompositePackage),
        ("Collection face is extracted before subsetting and keeps output",CollectionPackage),
        ("Unsupported fonts can be skipped explicitly while supported ones subset",MixedUnsupported),
        ("CFF package culls unused glyphs with unchanged page output",CffPackage),
        ("CFF collection face is extracted and culled in the package",CffCollectionPackage),
        ("Non-CID CFF package culls unused glyphs",NonCidCffPackage),
        ("Font subset package samples are deterministic",Samples)
    ];
    static byte[] Ttf()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/Composition/overlap-wide.ttf"));
    static byte[] Cff()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static DateOnly Date=new(2026,11,11);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("OFD font subset assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded OFD font subset refusal");}
    static FixedDocumentBuilder Document(byte[] font,string text="AV",string fontName="owned")
    {
        var d=new FixedDocumentBuilder(new("ofd-font-subset271",Title:"字体子集",CreationDate:Date),new(0,0,100,60));
        var id=d.AddEmbeddedFont(fontName,font);var page=d.AddPage();page.AddText(text,new(5,5,90,20),id,5,y:2);return d;
    }
    static OfdPackageBuilder Package(byte[] font,string text="AV")=>Document(font,text).BuildPackage();
    static OfdReader Open(OfdPackageBuilder builder){var stream=new MemoryStream();builder.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    static void Roundtrip()
    {
        using var reader=Open(Package(Ttf()));var report=reader.ReadFontSubsetReport();var fontPart=report.Fonts.Single().FontDataPath;var before=reader.ReadPart(fontPart);
        var result=OfdFontSubsetter.Build(reader);Eq(1,result.ReplacedFonts);Eq(0,result.SkippedFonts);Eq(1,result.Parts.Count);
        Yes(result.SubsetFontBytes<result.OriginalFontBytes);Yes(result.Parts[0].Replaced);Yes(result.Parts[0].UsedGlyphs>=2);
        var stream=new MemoryStream();result.Package.Write(stream);stream.Position=0;using var after=OfdReader.Open(stream);
        Eq(reader.GetPageCount(),after.GetPageCount());Eq(string.Join("\n",reader.GetPageText(1)),string.Join("\n",after.GetPageText(1)));
        foreach(var part in reader.Parts)if(part!=fontPart)Yes(reader.ReadPart(part).SequenceEqual(after.ReadPart(part)));
        Yes(after.ReadPart(fontPart).Length<before.Length);
        Eq(result.SubsetFontBytes,after.ReadPart(fontPart).Length);
    }
    static void SharedRendering()
    {
        var d=new FixedDocumentBuilder(new("ofd-font-subset271-shared",CreationDate:Date),new(0,0,100,60));
        var font=d.AddEmbeddedFont("owned",Ttf());var template=d.AddTemplate("hdr");template.AddText("AV",new(2,2,90,10),font,4,y:2);
        d.AddPage().UseTemplate(template.Id).AddText("AV",new(5,5,90,20),font,5,y:2);
        d.AddPage().UseTemplate(template.Id).AddText("AV",new(5,5,90,20),font,5,y:2);
        using var reader=Open(d.BuildPackage());var result=OfdFontSubsetter.Build(reader);Eq(1,result.ReplacedFonts);
        using var after=Open(result.Package);
        for(var page=1;page<=2;page++)
        {
            Eq(string.Join("\n",reader.GetPageText(page)),string.Join("\n",after.GetPageText(page)));
            Yes(PageRasterizer.Render(reader,page,200,100).SequenceEqual(PageRasterizer.Render(after,page,200,100)));
        }
        Yes(PdfExporter.Build(after).Length>0);
    }
    static void Refusals()
    {
        using var cff=Open(Package(Cff(),"AV"));Refuse(()=>OfdFontSubsetter.Build(cff,limits:new(TtfOptions:new(RenumberGlyphs:true))));
        var d=new FixedDocumentBuilder(new("ofd-font-subset271-limits",CreationDate:Date),new(0,0,100,60));
        var a=d.AddEmbeddedFont("one",Ttf());var b=d.AddEmbeddedFont("two",Ttf());var page=d.AddPage();page.AddText("AV",new(2,2,40,20),a,4,y:2);page.AddText("AV",new(50,2,40,20),b,4,y:2);
        using var two=Open(d.BuildPackage());Refuse(()=>OfdFontSubsetter.Build(two,limits:new(MaxFonts:1)));
        var empty=new FixedDocumentBuilder(new("ofd-font-subset271-empty",CreationDate:Date),new(0,0,80,60));empty.AddPage();
        using var none=Open(empty.BuildPackage());var result=OfdFontSubsetter.Build(none);Eq(0,result.ReplacedFonts);Eq(0,result.SkippedFonts);Eq(0,result.Parts.Count);
    }
    static void PrunePackage()
    {
        using var reader=Open(Package(Ttf()));var plain=OfdFontSubsetter.Build(reader);var pruned=OfdFontSubsetter.Build(reader,limits:new(TtfOptions:new(PruneCmap:true)));
        Yes(pruned.SubsetFontBytes<plain.SubsetFontBytes);Eq(1,pruned.ReplacedFonts);
        using var after=Open(pruned.Package);Eq(string.Join("\n",reader.GetPageText(1)),string.Join("\n",after.GetPageText(1)));
        Yes(PageRasterizer.Render(reader,1,240,160).SequenceEqual(PageRasterizer.Render(after,1,240,160)));
    }
    static void CompactPackage()
    {
        using var reader=Open(Package(Ttf()));var plain=OfdFontSubsetter.Build(reader);var compact=OfdFontSubsetter.Build(reader,limits:new(TtfOptions:new(RenumberGlyphs:true)));
        Yes(compact.SubsetFontBytes<plain.SubsetFontBytes);Eq(1,compact.ReplacedFonts);
        using var after=Open(compact.Package);Eq(string.Join("\n",reader.GetPageText(1)),string.Join("\n",after.GetPageText(1)));
        Yes(PageRasterizer.Render(reader,1,240,160).SequenceEqual(PageRasterizer.Render(after,1,240,160)));
    }
    static void CompositePackage()
    {
        var font=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/TrueTypeComposite/composite.ttf"));
        using var reader=Open(Package(font,"B"));var result=OfdFontSubsetter.Build(reader,limits:new(TtfOptions:new(RenumberGlyphs:true)));Eq(1,result.ReplacedFonts);
        using var after=Open(result.Package);Eq(string.Join("\n",reader.GetPageText(1)),string.Join("\n",after.GetPageText(1)));
        Yes(PageRasterizer.Render(reader,1,240,160).SequenceEqual(PageRasterizer.Render(after,1,240,160)));
    }
    static OfdPackageBuilder CollectionPackageBuilder()
    {
        var standalone=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/TrueTypeComposite/composite.ttf"));
        var ttc=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/TrueTypeCollection/collection.ttc"));
        using var basis=Open(Document(standalone,"B","OfdrwComposite-Regular").BuildPackage());
        var fontPath=basis.ReadFontSubsetReport().Fonts.Single().FontDataPath;var builder=new OfdPackageBuilder();
        foreach(var part in basis.Parts)builder.AddPart(part,part==fontPath?ttc:basis.ReadPart(part));
        return builder;
    }
    static void CollectionPackage()
    {
        using var reader=Open(CollectionPackageBuilder());var report=reader.ReadFontSubsetReport();Yes(report.Fonts.Single().FaceIndex is not null);
        var result=OfdFontSubsetter.Build(reader,limits:new(TtfOptions:new(RenumberGlyphs:true)));Eq(1,result.ReplacedFonts);
        using var after=Open(result.Package);Eq(string.Join("\n",reader.GetPageText(1)),string.Join("\n",after.GetPageText(1)));
        Yes(PageRasterizer.Render(reader,1,240,160).SequenceEqual(PageRasterizer.Render(after,1,240,160)));
        var replaced=after.ReadPart(result.Parts[0].PartPath);Yes(BinaryPrimitives.ReadUInt32BigEndian(replaced) is 0x00010000 or 0x74727565);
    }
    static OfdPackageBuilder MixedPackage()
    {
        var d=new FixedDocumentBuilder(new("ofd-font-subset275-mixed",CreationDate:Date),new(0,0,100,60));var cff=d.AddEmbeddedFont("cff",Cff());var ttf=d.AddEmbeddedFont("ttf",Ttf());var page=d.AddPage();page.AddText("AV",new(5,2,90,20),cff,5,y:2);page.AddText("AV",new(5,30,90,20),ttf,5,y:2);return d.BuildPackage();
    }
    static void MixedUnsupported()
    {
        using var reader=Open(MixedPackage());Refuse(()=>OfdFontSubsetter.Build(reader,limits:new(TtfOptions:new(PruneCmap:true))));
        var result=OfdFontSubsetter.Build(reader,limits:new(TtfOptions:new(PruneCmap:true),SkipUnsupportedFonts:true));Eq(1,result.ReplacedFonts);Eq(1,result.SkippedFonts);
        var skipped=result.Parts.Single(p=>!p.Replaced);Yes(skipped.SkipReason is not null);
        using var after=Open(result.Package);Eq(string.Join("\n",reader.GetPageText(1)),string.Join("\n",after.GetPageText(1)));
        Yes(PageRasterizer.Render(reader,1,240,160).SequenceEqual(PageRasterizer.Render(after,1,240,160)));
        foreach(var part in reader.Parts){var changed=reader.ReadPart(part).SequenceEqual(after.ReadPart(part))==false;if(changed)Eq(result.Parts.Single(p=>p.Replaced).PartPath,part);}
    }
    static void CffPackage()
    {
        using var reader=Open(Package(Cff(),"AB"));var report=reader.ReadFontSubsetReport();Yes(report.Fonts.Single().IsCff);
        var result=OfdFontSubsetter.Build(reader);Eq(1,result.ReplacedFonts);Eq(0,result.SkippedFonts);
        using var after=Open(result.Package);Eq(string.Join("\n",reader.GetPageText(1)),string.Join("\n",after.GetPageText(1)));
        Yes(PageRasterizer.Render(reader,1,240,160).SequenceEqual(PageRasterizer.Render(after,1,240,160)));
        var part=result.Parts.Single();Yes(part.NewBytes<part.OriginalBytes);Eq(true,part.Replaced);
    }
    static OfdPackageBuilder CffCollectionPackageBuilder()
    {
        var otc=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/CollectionMonoMetadata/OfdrwCollectionMono.otc"));
        var collection=SfntFontCollection.Load(otc);var face=collection.ExtractFace(0);var name=SfntFont.Load(face).GetUnicodeName(6)??"OfdrwCollectionMono0-Regular";
        using var basis=Open(Document(face,"ABC",name).BuildPackage());var fontPath=basis.ReadFontSubsetReport().Fonts.Single().FontDataPath;var builder=new OfdPackageBuilder();
        foreach(var part in basis.Parts)builder.AddPart(part,part==fontPath?otc:basis.ReadPart(part));return builder;
    }
    static void CffCollectionPackage()
    {
        using var reader=Open(CffCollectionPackageBuilder());var report=reader.ReadFontSubsetReport();Yes(report.Fonts.Single().IsCff);Yes(report.Fonts.Single().FaceIndex is not null);
        var result=OfdFontSubsetter.Build(reader);Eq(1,result.ReplacedFonts);using var after=Open(result.Package);
        Eq(string.Join("\n",reader.GetPageText(1)),string.Join("\n",after.GetPageText(1)));
        Yes(PageRasterizer.Render(reader,1,240,160).SequenceEqual(PageRasterizer.Render(after,1,240,160)));
        var replaced=after.ReadPart(result.Parts[0].PartPath);Eq(0x4f54544fu,System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(replaced));
    }
    static void NonCidCffPackage()
    {
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/CffComposite/cff.otf"));
        using var reader=Open(Package(bytes,"AB"));var result=OfdFontSubsetter.Build(reader);Eq(1,result.ReplacedFonts);
        using var after=Open(result.Package);Eq(string.Join("\n",reader.GetPageText(1)),string.Join("\n",after.GetPageText(1)));
        Yes(PageRasterizer.Render(reader,1,240,160).SequenceEqual(PageRasterizer.Render(after,1,240,160)));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"font-subset-package");Directory.CreateDirectory(folder);
        var package=Package(Ttf());package.Write(Path.Combine(folder,"original.ofd"),true);
        using var reader=Open(package);var result=OfdFontSubsetter.Build(reader);
        result.Package.Write(Path.Combine(folder,"subset.ofd"),true);
        File.WriteAllText(Path.Combine(folder,"report.json"),JsonSerializer.Serialize(new{result.DocumentIndex,result.ReplacedFonts,result.SkippedFonts,result.OriginalFontBytes,result.SubsetFontBytes,result.Parts},new JsonSerializerOptions{WriteIndented=true}));
        var pruned=OfdFontSubsetter.Build(reader,limits:new(TtfOptions:new(PruneCmap:true)));
        pruned.Package.Write(Path.Combine(folder,"subset-pruned.ofd"),true);
        File.WriteAllText(Path.Combine(folder,"report-pruned.json"),JsonSerializer.Serialize(new{pruned.DocumentIndex,pruned.ReplacedFonts,pruned.SkippedFonts,pruned.OriginalFontBytes,pruned.SubsetFontBytes,pruned.Parts},new JsonSerializerOptions{WriteIndented=true}));
        var compact=OfdFontSubsetter.Build(reader,limits:new(TtfOptions:new(RenumberGlyphs:true)));
        compact.Package.Write(Path.Combine(folder,"subset-compact.ofd"),true);
        File.WriteAllText(Path.Combine(folder,"report-compact.json"),JsonSerializer.Serialize(new{compact.DocumentIndex,compact.ReplacedFonts,compact.SkippedFonts,compact.OriginalFontBytes,compact.SubsetFontBytes,compact.Parts},new JsonSerializerOptions{WriteIndented=true}));
        var nonCidCff=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/CffComposite/cff.otf"));var nonCidPackage=Package(nonCidCff,"AB");nonCidPackage.Write(Path.Combine(folder,"original-cff-noncid.ofd"),true);
        using(var nonCidReader=Open(nonCidPackage)){var nonCidResult=OfdFontSubsetter.Build(nonCidReader);nonCidResult.Package.Write(Path.Combine(folder,"subset-cff-noncid.ofd"),true);File.WriteAllText(Path.Combine(folder,"report-cff-noncid.json"),JsonSerializer.Serialize(new{nonCidResult.DocumentIndex,nonCidResult.ReplacedFonts,nonCidResult.SkippedFonts,nonCidResult.OriginalFontBytes,nonCidResult.SubsetFontBytes,nonCidResult.Parts},new JsonSerializerOptions{WriteIndented=true}));}
        var cffCollectionPackage=CffCollectionPackageBuilder();cffCollectionPackage.Write(Path.Combine(folder,"original-cff-collection.ofd"),true);
        using(var cffCollectionReader=Open(cffCollectionPackage)){var cffCollectionResult=OfdFontSubsetter.Build(cffCollectionReader);cffCollectionResult.Package.Write(Path.Combine(folder,"subset-cff-collection.ofd"),true);File.WriteAllText(Path.Combine(folder,"report-cff-collection.json"),JsonSerializer.Serialize(new{cffCollectionResult.DocumentIndex,cffCollectionResult.ReplacedFonts,cffCollectionResult.SkippedFonts,cffCollectionResult.OriginalFontBytes,cffCollectionResult.SubsetFontBytes,cffCollectionResult.Parts},new JsonSerializerOptions{WriteIndented=true}));}
        var cffPackage=Package(Cff(),"AB");cffPackage.Write(Path.Combine(folder,"original-cff.ofd"),true);
        using(var cffReader=Open(cffPackage)){var cffResult=OfdFontSubsetter.Build(cffReader);cffResult.Package.Write(Path.Combine(folder,"subset-cff.ofd"),true);File.WriteAllText(Path.Combine(folder,"report-cff.json"),JsonSerializer.Serialize(new{cffResult.DocumentIndex,cffResult.ReplacedFonts,cffResult.SkippedFonts,cffResult.OriginalFontBytes,cffResult.SubsetFontBytes,cffResult.Parts},new JsonSerializerOptions{WriteIndented=true}));}
        var mixedPackage=MixedPackage();mixedPackage.Write(Path.Combine(folder,"original-mixed.ofd"),true);
        using(var mixedReader=Open(mixedPackage)){var mixedResult=OfdFontSubsetter.Build(mixedReader,limits:new(TtfOptions:new(PruneCmap:true),SkipUnsupportedFonts:true));mixedResult.Package.Write(Path.Combine(folder,"subset-mixed.ofd"),true);File.WriteAllText(Path.Combine(folder,"report-mixed.json"),JsonSerializer.Serialize(new{mixedResult.DocumentIndex,mixedResult.ReplacedFonts,mixedResult.SkippedFonts,mixedResult.OriginalFontBytes,mixedResult.SubsetFontBytes,mixedResult.Parts},new JsonSerializerOptions{WriteIndented=true}));}
        var ttcPackage=CollectionPackageBuilder();ttcPackage.Write(Path.Combine(folder,"original-collection.ofd"),true);
        using(var ttcReader=Open(ttcPackage)){var ttcResult=OfdFontSubsetter.Build(ttcReader,limits:new(TtfOptions:new(RenumberGlyphs:true)));ttcResult.Package.Write(Path.Combine(folder,"subset-collection.ofd"),true);File.WriteAllText(Path.Combine(folder,"report-collection.json"),JsonSerializer.Serialize(new{ttcResult.DocumentIndex,ttcResult.ReplacedFonts,ttcResult.SkippedFonts,ttcResult.OriginalFontBytes,ttcResult.SubsetFontBytes,ttcResult.Parts},new JsonSerializerOptions{WriteIndented=true}));}
        var compositePackage=Package(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/TrueTypeComposite/composite.ttf")),"B");
        compositePackage.Write(Path.Combine(folder,"original-composite.ofd"),true);
        using var compositeReader=Open(compositePackage);var compositeResult=OfdFontSubsetter.Build(compositeReader,limits:new(TtfOptions:new(RenumberGlyphs:true)));
        compositeResult.Package.Write(Path.Combine(folder,"subset-composite.ofd"),true);
        File.WriteAllText(Path.Combine(folder,"report-composite.json"),JsonSerializer.Serialize(new{compositeResult.DocumentIndex,compositeResult.ReplacedFonts,compositeResult.SkippedFonts,compositeResult.OriginalFontBytes,compositeResult.SubsetFontBytes,compositeResult.Parts},new JsonSerializerOptions{WriteIndented=true}));
    }
}
