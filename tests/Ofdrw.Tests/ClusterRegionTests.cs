using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;

internal static class ClusterRegionTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Unequal-count multi-source clusters return one whole conservative region hit",Hits),
        ("Cluster region selection is origin-baseline half-open and never uses glyph spacing",Conservative),
        ("Cluster regions distinguish template scope with the explicit include flag",TemplateScope),
        ("Equal-count ambiguous, vertical, missing-origin and oversized clusters refuse",Refusals),
        ("Cluster region limits fail atomically while usage stays bounded",Budgets),
        ("Chinese cluster region samples keep page text PDF and native output unchanged",Samples)
    ];
    static byte[] B()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/Composition/overlap-wide.ttf"));
    static void Yes(bool value){if(!value)throw new Exception("Cluster region assertion failed");}
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected bounded cluster region refusal");}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static FixedDocumentBuilder Doc()=>new(new("cluster-region259",CreationDate:new(2026,11,13)),new(0,0,80,40));
    static OfdPackageBuilder Source(string text="AV"){var d=Doc();var font=d.AddEmbeddedFont("owned",B());d.AddPage().AddShapedText(text,new(5,5,65,25),font,4,y:8);return d.BuildPackage();}
    static OfdPackageBuilder Mutate(OfdReader reader,Action<XDocument> change)
    {
        var page=reader.GetPagePath(1);var result=new OfdPackageBuilder();
        foreach(var name in reader.Parts)
        {
            if(name!=page){result.AddPart(name,reader.ReadPart(name));continue;}
            var xml=reader.ReadXmlPart(name);change(xml);result.AddXml(name,xml);
        }
        return result;
    }
    static OfdPackageBuilder Recode(string text)
    {
        using var source=Open(Source());var page=source.GetPagePath(1);var result=new OfdPackageBuilder();
        foreach(var name in source.Parts)
        {
            if(name!=page){result.AddPart(name,source.ReadPart(name));continue;}
            var xml=source.ReadXmlPart(name);var textObject=xml.Descendants(OfdXml.Namespace+"TextObject").Single();
            textObject.Element(OfdXml.Namespace+"TextCode")!.Value=text;
            textObject.Element(OfdXml.Namespace+"CGTransform")!.SetAttributeValue("CodeCount",text.Length);
            result.AddXml(name,xml);
        }
        return result;
    }
    static (string Text,int CodeCount,int GlyphCount,Point Origin,OfdId ObjectId) Find(OfdReader reader)
    {
        var xml=reader.ReadXmlPart(reader.GetPagePath(1));var textObject=xml.Descendants(OfdXml.Namespace+"TextObject").Single();
        var box=Box.Parse(textObject.RequireAttribute("Boundary"));if(textObject.Attribute("CTM")!=null)throw new NotSupportedException("Test fixture expects identity CTM.");
        var code=textObject.Element(OfdXml.Namespace+"TextCode")!;var sx=OfdXml.ParseNumber(code.RequireAttribute("X"));var sy=OfdXml.ParseNumber(code.RequireAttribute("Y"));
        var transform=textObject.Element(OfdXml.Namespace+"CGTransform")!;
        return(code.Value,int.Parse(transform.RequireAttribute("CodeCount"),System.Globalization.CultureInfo.InvariantCulture),int.Parse(transform.RequireAttribute("GlyphCount"),System.Globalization.CultureInfo.InvariantCulture),
            new(box.X+sx,box.Y+sy),OfdId.Parse(textObject.RequireAttribute("ID")));
    }
    static void Hits()
    {
        foreach(var text in new[]{"AV","\U00020000V"})
        {
            using var reader=Open(Source(text));var expected=Find(reader);Yes(expected.CodeCount!=expected.GlyphCount&&expected.CodeCount>=2);
            var hit=reader.GetPageTextClustersInRegion(1,new(expected.Origin.X-1,expected.Origin.Y-1,2,2)).Single();
            Eq(expected.Text,hit.Text);Eq(expected.Text.Length,hit.Utf16Length);Eq(expected.CodeCount,hit.Utf16Length);Eq(expected.Text.EnumerateRunes().Count(),hit.SourceScalarCount);Eq(expected.GlyphCount,hit.GlyphCount);
            Eq(expected.Origin,hit.Baseline);Eq(expected.ObjectId,hit.ObjectId);Eq(0,hit.CodeIndex);Eq(false,hit.IsTemplate);
            Eq(1,reader.GetPageTextClustersInRegion(1,new(0,0,80,40)).Count);
            Eq(0,reader.GetPageTextClustersInRegion(1,new(expected.Origin.X+30,expected.Origin.Y-5,10,10)).Count);
        }
    }
    static void Conservative()
    {
        using var reader=Open(Source());var expected=Find(reader);var px=expected.Origin.X;var py=expected.Origin.Y;
        Eq(1,reader.GetPageTextClustersInRegion(1,new(px,py,1,1)).Count);
        Eq(0,reader.GetPageTextClustersInRegion(1,new(px-1,py-1,1,1)).Count);
        Eq(0,reader.GetPageTextClustersInRegion(1,new(px,py-1,1,1)).Count);
        Eq(1,reader.GetPageTextClustersInRegion(1,new(px-1,py-1,2,2)).Count);
        Eq(0,reader.GetPageTextClustersInRegion(1,new(px+20,py-2,10,10)).Count);
        Eq(0,reader.GetPageTextClustersInRegion(1,new(px-20,py+20,10,10)).Count);
    }
    static void TemplateScope()
    {
        var d=Doc();var font=d.AddEmbeddedFont("owned",B());var template=d.AddTemplate("cluster-template");template.AddShapedText("AV",new(5,5,65,25),font,4,y:8);
        d.AddPage().UseTemplate(template.Id);using var reader=Open(d.BuildPackage());
        Eq(1,reader.GetPageTextClustersInRegion(1,new(0,0,80,40),includeTemplatesAndComposites:true).Count);
        Eq(0,reader.GetPageTextClustersInRegion(1,new(0,0,80,40)).Count);
        var hit=reader.GetPageTextClustersInRegion(1,new(0,0,80,40),includeTemplatesAndComposites:true).Single();Eq(true,hit.IsTemplate);Eq("AV",hit.Text);
    }
    static void Refusals()
    {
        using var source=Open(Source());
        using var equalCount=Open(Mutate(source,x=>{var transform=x.Descendants(OfdXml.Namespace+"CGTransform").Single();var glyphs=transform.Element(OfdXml.Namespace+"Glyphs")!.Value.Split(' ').Take(2).ToArray();transform.SetAttributeValue("CodeCount",2);transform.SetAttributeValue("GlyphCount",2);transform.Element(OfdXml.Namespace+"Glyphs")!.Value=string.Join(' ',glyphs);}));
        Refuse(()=>_=equalCount.GetPageTextClustersInRegion(1,new(0,0,80,40)));
        using var vertical=Open(Mutate(source,x=>x.Descendants(OfdXml.Namespace+"TextObject").Single().SetAttributeValue("ReadDirection",90)));
        Refuse(()=>_=vertical.GetPageTextClustersInRegion(1,new(0,0,80,40)));
        using var noOrigin=Open(Mutate(source,x=>x.Descendants(OfdXml.Namespace+"TextCode").Single().Attribute("X")!.Remove()));
        Refuse(()=>_=noOrigin.GetPageTextClustersInRegion(1,new(0,0,80,40)));
        using var bounded=Open(Recode(new string('i',256)));Eq(1,bounded.GetPageTextClustersInRegion(1,new(0,0,80,40)).Count);
        using var tooLong=Open(Recode(new string('i',257)));Refuse(()=>_=tooLong.GetPageTextClustersInRegion(1,new(0,0,80,40)));
    }
    static void Budgets()
    {
        using var reader=Open(Source());var before=reader.TextRegionUsage;
        Refuse(()=>_=reader.GetPageTextClustersInRegion(1,new(0,0,80,40),limits:new(MaxSelectedScalars:1)));
        var middle=reader.TextRegionUsage;Yes(middle.Queries==before.Queries+1&&middle.Work>before.Work);
        Eq(1,reader.GetPageTextClustersInRegion(1,new(0,0,80,40),limits:new(MaxHits:1)).Count);
        var after=reader.TextRegionUsage;Eq(middle.Queries+1,after.Queries);Yes(after.SelectedScalars>=2);
        Refuse(()=>_=reader.GetPageTextClustersInRegion(1,new(0,0,80,40),limits:new(MaxHits:0)));
    }
    static void Samples()
    {
        using var reader=Open(Source("\U00020000V"));var expected=Find(reader);
        var hits=reader.GetPageTextClustersInRegion(1,new(0,0,80,40));
        Yes(string.Concat(reader.GetPageText(1))=="\U00020000V");
        var pdf=PdfExporter.Build(reader);Yes(pdf.Length>1000);
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"cluster-regions");Directory.CreateDirectory(folder);
        Source("\U00020000V").Write(Path.Combine(folder,"source.ofd"),true);
        File.WriteAllBytes(Path.Combine(folder,"source.pdf"),pdf);
        File.WriteAllBytes(Path.Combine(folder,"page-1.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(reader,1,200,160)));
        File.WriteAllText(Path.Combine(folder,"regions.json"),JsonSerializer.Serialize(new{Origin=expected.Origin,CodeCount=expected.CodeCount,GlyphCount=expected.GlyphCount,Hits=hits}));
    }
}
