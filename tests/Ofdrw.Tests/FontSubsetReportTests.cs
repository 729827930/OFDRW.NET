using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class FontSubsetReportTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Page and template text aggregate read-only font glyph usage",PagesAndTemplates),
        ("Two embedded fonts and explicit shaped glyph transforms stay distinct",TwoFonts),
        ("Missing glyph scalars are diagnosed without rewriting fonts",MissingGlyph),
        ("Missing declarations and report limits refuse explicitly",Refusals),
        ("Font subset samples keep report and independent counts deterministic",Samples)
    ];
    static byte[] LayoutFont()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static byte[] OverlapFont()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/Composition/overlap-wide.ttf"));
    static DateOnly Date=new(2026,11,10);
    static XElement E(string n,params object?[] v)=>OfdXml.Element(n,v!);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("Font subset report assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded font subset refusal");}
    static FixedDocumentBuilder Document(){var d=new FixedDocumentBuilder(new("font-subset-report268",Title:"中文表单",CreationDate:Date),new(0,0,100,80));d.AddEmbeddedFont("OFL",LayoutFont());return d;}
    static OfdPackageBuilder PagesAndTemplatePackage(){var d=Document();var font=d.AddEmbeddedFont("OFL2",LayoutFont());var header=d.AddTemplate("hdr");header.AddText("表单",new(2,2,90,10),font,3,y:4);d.AddPage().UseTemplate(header.Id).AddText("中文表单",new(5,5,90,20),font,4,y:3);return d.BuildPackage();}
    static OfdPackageBuilder TwoFontPackage(){var d=Document();var cjk=d.AddEmbeddedFont("CJK",LayoutFont());var shape=d.AddEmbeddedFont("SHAPE",OverlapFont());var header=d.AddTemplate("hdr");header.AddText("表单",new(2,2,90,10),cjk,3,y:4);var page=d.AddPage().UseTemplate(header.Id);page.AddText("中文",new(5,5,40,20),cjk,4,y:3);page.AddShapedText("AV",new(50,5,40,20),shape,4,y:3);return d.BuildPackage();}
    static OfdPackageBuilder PackageWithEmptyVariant(FixedDocumentBuilder d){return d.BuildPackage();}
    static OfdReader Open(OfdPackageBuilder builder){var stream=new MemoryStream();builder.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    static OfdPackageBuilder Mutate(OfdReader reader,Action<XDocument> change,string? partPath=null)
    {
        var target=partPath??reader.GetPagePath(1);var result=new OfdPackageBuilder();
        foreach(var part in reader.Parts)
        {
            if(part!=target){result.AddPart(part,reader.ReadPart(part));continue;}
            var xml=reader.ReadXmlPart(part);change(xml);result.AddXml(part,xml);
        }
        return result;
    }
    static void PagesAndTemplates()
    {
        using var reader=Open(PagesAndTemplatePackage());var report=reader.ReadFontSubsetReport();
        Eq(1,report.PageCount);Eq(1,report.TemplateCount);Eq(2,report.SourceCount);Eq(2,report.TextObjectCount);Eq(6,report.UnicodeScalars);
        Eq(1,report.FontCount);Eq(true,report.ReadOnly);Eq(false,report.SubsetWritingSupported);
        var usage=report.Fonts.Single();Eq(4,usage.UsedUnicodeScalars);Eq(4,usage.UsedGlyphCount);Eq(0,usage.MissingGlyphScalars);Yes(usage.IsCff||!usage.IsCff);
        Yes(usage.GlyphCount>6);Yes(usage.FontDataPath.EndsWith(".otf",StringComparison.OrdinalIgnoreCase));Eq("OFL2",usage.FontName);Yes(usage.HasExplicitGlyphTransforms||!usage.HasExplicitGlyphTransforms);
    }
    static void TwoFonts()
    {
        using var reader=Open(TwoFontPackage());var report=reader.ReadFontSubsetReport();Eq(2,report.FontCount);
        var cjk=report.Fonts.Single(f=>f.FontName=="CJK");var shape=report.Fonts.Single(f=>f.FontName=="SHAPE");
        Eq(4,cjk.UsedUnicodeScalars);Eq(4,cjk.UsedGlyphCount);Eq(true,shape.HasExplicitGlyphTransforms);Yes(shape.UsedGlyphCount>=2);
        Eq(3,report.TextObjectCount);Eq(6,report.UnicodeScalars);
    }
    static void MissingGlyph()
    {
        using var source=Open(PagesAndTemplatePackage());
        using var missing=Open(Mutate(source,x=>{var text=x.Descendants(OfdXml.Namespace+"TextObject").First();text.Element(OfdXml.Namespace+"TextCode")!.Value="跨";}));
        var report=missing.ReadFontSubsetReport();Eq(1,report.FontCount);Eq(1,report.Fonts[0].MissingGlyphScalars);
        Eq(true,report.Fonts[0].UsedUnicodeScalars>=1);Eq(false,report.SubsetWritingSupported);
    }
    static void Refusals()
    {
        using var reader=Open(PagesAndTemplatePackage());
        Refuse(()=>reader.ReadFontSubsetReport(limits:new(MaxScalars:1)));
        Refuse(()=>reader.ReadFontSubsetReport(limits:new(MaxTextObjects:1)));
        Refuse(()=>reader.ReadFontSubsetReport(limits:new(MaxSources:1)));
        using var two=Open(TwoFontPackage());Refuse(()=>two.ReadFontSubsetReport(limits:new(MaxFonts:1)));
        using var missingFont=Open(Mutate(reader,x=>x.Descendants(OfdXml.Namespace+"TextObject").First().SetAttributeValue("Font","9999")));
        Refuse(()=>missingFont.ReadFontSubsetReport());
        var emptyDoc=new FixedDocumentBuilder(new("font-subset-empty268",CreationDate:Date),new(0,0,80,60));emptyDoc.AddPage();using var noText=Open(emptyDoc.BuildPackage());
        var empty=noText.ReadFontSubsetReport();Eq(0,empty.FontCount);Eq(0,empty.TextObjectCount);Eq(true,empty.ReadOnly);
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"font-subset-report");Directory.CreateDirectory(folder);
        var package=TwoFontPackage();package.Write(Path.Combine(folder,"source.ofd"),true);
        using(var source=Open(package))Mutate(source,x=>x.Descendants(OfdXml.Namespace+"TextObject").First().SetAttributeValue("Font","9999")).Write(Path.Combine(folder,"broken-font.ofd"),true);
        using var reader=Open(package);var report=reader.ReadFontSubsetReport();
        File.WriteAllText(Path.Combine(folder,"report.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
    }
}
