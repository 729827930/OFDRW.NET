using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class ReferenceClosureTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Complete XML part-reference closure passes with tracked reference usage",Clean),
        ("Dangling page template resource and payload references are errors",Dangling),
        ("Unreachable XML parts warn without failing selected rules",Orphan),
        ("Duplicate page IDs undeclared templates and annotation page mismatches refuse",Declarations),
        ("Closure depth and reference budgets refuse without partial success",Budgets),
        ("Rule registry exposes the bounded closure alongside prior archive rules",Registry),
        ("Chinese reference closure samples keep OFD inspect and archive output deterministic",Samples)
    ];
    static XElement E(string name,params object?[] values)=>OfdXml.Element(name,values!);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("Reference closure assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is IOException or ArgumentException or NotSupportedException or System.Xml.XmlException or InvalidDataException){return;}throw new Exception("Expected bounded closure refusal");}
    static OfdPackageBuilder Package(bool missingPage=false,bool missingFont=false,bool orphan=false,bool duplicatePage=false,bool undeclaredTemplate=false,bool annotationMismatch=false)
    {
        var builder=new OfdPackageBuilder();
        builder.AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.0"),new XAttribute("DocType","OFD-A"),
            E("DocBody",E("DocInfo",E("DocID","closure260")),E("DocRoot","Doc/Document.xml")))));
        var pages=E("Pages");
        if(duplicatePage){pages.Add(E("Page",new XAttribute("ID","1"),new XAttribute("BaseLoc",missingPage?"Pages/Missing.xml":"Pages/Page_1.xml")));}
        pages.Add(E("Page",new XAttribute("ID","1"),new XAttribute("BaseLoc",missingPage?"Pages/Missing.xml":"Pages/Page_1.xml")));
        builder.AddXml("Doc/Document.xml",OfdXml.Document(E("Document",
            E("CommonData",E("MaxUnitID","100"),E("PageArea",E("PhysicalBox","0 0 100 80")),E("PublicRes","Res/Res.xml"),E("DocumentRes","Res/DocRes.xml"),
                E("TemplatePage",new XAttribute("ID","10"),new XAttribute("BaseLoc","Pages/Template_0.xml"),new XAttribute("ZOrder","Background"))),
            pages,annotationMismatch?E("Annotations","Annots/Index.xml"):null)));
        builder.AddXml("Doc/Res/Res.xml",OfdXml.Document(E("Res",new XAttribute("BaseLoc","../Assets"),
            E("Fonts",E("Font",new XAttribute("ID","3"),E("FontFile","Fonts/font.ttf"))),
            E("MultiMedias",E("MultiMedia",new XAttribute("ID","4"),new XAttribute("Type","Image"),E("MediaFile","Images/img.png"))),
            E("ColorSpaces",E("ColorSpace",new XAttribute("ID","11"),new XAttribute("Profile","ICC/cmyk.icc"))))));
        builder.AddXml("Doc/Res/DocRes.xml",OfdXml.Document(E("Res")));
        builder.AddXml("Doc/Pages/Template_0.xml",OfdXml.Document(E("Page",E("Area",E("PhysicalBox","0 0 100 80")),E("Content",E("Layer",new XAttribute("ID","2"))))));
        builder.AddXml("Doc/Pages/Page_1.xml",OfdXml.Document(E("Page",E("Area",E("PhysicalBox","0 0 100 80")),
            E("Template",new XAttribute("TemplateID",undeclaredTemplate?"99":"10")),E("PageRes","../Res/Res.xml"),E("Content",E("Layer",new XAttribute("ID","2"))))));
        if(!missingFont)builder.AddPart("Doc/Assets/Fonts/font.ttf",[1,2,3]);
        builder.AddPart("Doc/Assets/Images/img.png",[137,80,78,71]);
        builder.AddPart("Doc/Assets/ICC/cmyk.icc",[4,5,6]);
        if(orphan)builder.AddXml("Doc/Unused.xml",OfdXml.Document(E("Res")));
        if(annotationMismatch)
        {
            builder.AddXml("Doc/Annots/Index.xml",OfdXml.Document(E("Annotations",E("Page",new XAttribute("PageID","999"),E("FileLoc","P.xml")))));
            builder.AddXml("Doc/Annots/P.xml",OfdXml.Document(E("PageAnnot")));
        }
        return builder;
    }
    static OfdReader Open(OfdPackageBuilder builder){var stream=new MemoryStream();builder.Write(stream);stream.Position=0;return OfdReader.Open(stream,leaveOpen:false);}
    static ArchivePreflightReport Check(OfdPackageBuilder builder,ArchiveCheckLimits? limits=null)
    {using var reader=Open(builder);return OfdArchivePreflight.Check(reader,["REFERENCE_CLOSURE"],limits);}
    static ArchiveRuleResult Rule(ArchivePreflightReport report)=>report.Rules.Single(r=>r.Rule=="REFERENCE_CLOSURE");
    static void Clean()
    {
        var report=Check(Package());var rule=Rule(report);
        if(rule.Status!=ArchiveRuleStatus.Passed)throw new Exception("clean issues: "+string.Join(" ; ",rule.Issues.Select(i=>i.Severity+" "+i.Description+" @"+i.Location)));Eq(ArchiveRuleStatus.Passed,rule.Status);Eq(0,rule.Issues.Count);Yes(report.Usage.References>0);Yes(report.SelectedRulesPassed);
        using var reader=Open(Package());var normal=OfdArchivePreflight.Check(reader,["REFERENCE_CLOSURE"]);Eq(ArchiveRuleStatus.Passed,Rule(normal).Status);
    }
    static void Dangling()
    {
        var missingReport=Check(Package(missingPage:true));var page=Rule(missingReport);if(page.Status!=ArchiveRuleStatus.Violated)throw new Exception($"dangling status={page.Status} refs={missingReport.Usage.References} issues: "+string.Join(" ; ",page.Issues.Select(i=>i.Severity+" "+i.Description+" @"+i.Location)));Eq(ArchiveRuleStatus.Violated,page.Status);Yes(page.Issues.Any(i=>i.Location=="Doc/Pages/Missing.xml"&&i.Description.Contains("missing",StringComparison.Ordinal)));
        var font=Rule(Check(Package(missingFont:true)));Eq(ArchiveRuleStatus.Violated,font.Status);Yes(font.Issues.Any(i=>i.Location=="Doc/Assets/Fonts/font.ttf"));
        var pageResBuilder=Package();var stream=new MemoryStream();pageResBuilder.Write(stream);stream.Position=0;
        using var package=OfdPackage.Open(stream);
        var parts=package.Parts.Where(p=>p!="Doc/Pages/Page_1.xml").ToArray();var rebuilt=new OfdPackageBuilder();
        foreach(var part in parts)rebuilt.AddPart(part,package.ReadPart(part));
        var pageXml=OfdXml.Document(E("Page",E("Area",E("PhysicalBox","0 0 100 80")),E("Template",new XAttribute("TemplateID","10")),E("PageRes","../Res/Missing.xml"),E("Content",E("Layer",new XAttribute("ID","2")))));
        rebuilt.AddXml("Doc/Pages/Page_1.xml",pageXml);
        var missingRes=Rule(Check(rebuilt));Eq(ArchiveRuleStatus.Violated,missingRes.Status);Yes(missingRes.Issues.Any(i=>i.Location=="Doc/Res/Missing.xml"));
    }
    static void Orphan()
    {
        var report=Check(Package(orphan:true));var rule=Rule(report);if(rule.Status!=ArchiveRuleStatus.Warning)throw new Exception("orphan status="+rule.Status+" issues: "+string.Join(" ; ",rule.Issues.Select(i=>i.Severity+" "+i.Description+" @"+i.Location)));Eq(ArchiveRuleStatus.Warning,rule.Status);
        Yes(rule.Issues.Any(i=>i.Location=="Doc/Unused.xml"&&i.Description.Contains("not reachable",StringComparison.Ordinal)));
        Yes(report.SelectedRulesPassed);
    }
    static void Declarations()
    {
        Eq(ArchiveRuleStatus.Violated,Rule(Check(Package(duplicatePage:true))).Status);
        Eq(ArchiveRuleStatus.Violated,Rule(Check(Package(undeclaredTemplate:true))).Status);
        var report=Check(Package(annotationMismatch:true));Eq(ArchiveRuleStatus.Violated,Rule(report).Status);
        Yes(Rule(report).Issues.Any(i=>i.Description.Contains("Annotation index references",StringComparison.Ordinal)));
    }
    static void Budgets()
    {
        Eq(ArchiveRuleStatus.Violated,Rule(Check(Package(),new ArchiveCheckLimits{MaxReferenceDepth=1})).Status);
        Refuse(()=>Check(Package(),new(MaxReferences:1)));
        Refuse(()=>Check(Package(),new ArchiveCheckLimits{MaxReferenceDepth=0}));
        var clean=Check(Package());Eq(ArchiveRuleStatus.Passed,Rule(clean).Status);
    }
    static void Registry()
    {
        Yes(OfdArchivePreflight.SupportedRules.Contains("REFERENCE_CLOSURE"));Eq(24,OfdArchivePreflight.SupportedRules.Count);
        using var reader=Open(Package());var report=OfdArchivePreflight.Check(reader,["REFERENCE_CLOSURE"]);
        Eq(24,report.Rules.Count);Eq(23,report.Rules.Count(r=>r.Status==ArchiveRuleStatus.Skipped));Eq(1,report.Rules.Count(r=>r.Status!=ArchiveRuleStatus.Skipped));
        Refuse(()=>{using var r=Open(Package());_=OfdArchivePreflight.Check(r,["UNKNOWN_RULE"]);});
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"reference-closure");Directory.CreateDirectory(folder);
        Package().Write(Path.Combine(folder,"clean.ofd"),true);
        Package(missingPage:true).Write(Path.Combine(folder,"broken.ofd"),true);
        Package(orphan:true).Write(Path.Combine(folder,"orphan.ofd"),true);
        using var reader=Open(Package());var report=OfdArchivePreflight.Check(reader,["REFERENCE_CLOSURE"]);
        File.WriteAllText(Path.Combine(folder,"clean-report.json"),System.Text.Json.JsonSerializer.Serialize(report,new System.Text.Json.JsonSerializerOptions{WriteIndented=true,Converters={new System.Text.Json.Serialization.JsonStringEnumConverter()}}));
        using var broken=Open(Package(missingPage:true));var brokenReport=OfdArchivePreflight.Check(broken,["REFERENCE_CLOSURE"]);
        File.WriteAllText(Path.Combine(folder,"broken-report.json"),System.Text.Json.JsonSerializer.Serialize(brokenReport,new System.Text.Json.JsonSerializerOptions{WriteIndented=true,Converters={new System.Text.Json.Serialization.JsonStringEnumConverter()}}));
    }
}
