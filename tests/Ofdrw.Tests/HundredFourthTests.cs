using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class HundredFourthTests
{
    internal static readonly (string,Action)[] Cases =
    [
        ("Archive physical Content Layer and PageBlock traverse all four local predicates", Standard),
        ("Archive HScale retains epsilon and empty attribute semantics with strict finite CTM", HScale),
        ("Archive Size and Interpolate remain declaration predicates rather than validity", Declarations),
        ("Archive depth counts only physical PageBlock containers and first offending branch", Depth),
        ("Archive page traversal rejects unknown wrappers identities and unsafe XML paths", BadPages),
        ("Archive selected legacy root and signature scopes never read physical page targets", Opaque),
        ("Archive physical page projection reuses XML but retains logical page order", Aliases),
        ("Archive page structural reference XML and issue budgets retain exact boundaries", Budgets)
    ];
    static XElement E(string n,params object[] v)=>OfdXml.Element(n,v);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; got {actual}");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is IOException or ArgumentException or NotSupportedException or System.Xml.XmlException){return;}throw new Exception("Expected bounded refusal");}
    static readonly string[] Rules=["TEXT_SIZE","TEXT_HSCALE","IMAGE_INTERPOLATE","PAGEBLOCK_DEPTH"];
    static XElement Text(string? size="3",string? ctm=null,string? hscale=null)=>E("TextObject",new XAttribute("ID","10"),size is null?null!:new XAttribute("Size",size),ctm is null?null!:new XAttribute("CTM",ctm),hscale is null?null!:new XAttribute("HScale",hscale));
    static XElement Content(params object[] children)=>E("Page",E("Content",E("Layer",new XAttribute("ID","2"),children)));
    static OfdPackageBuilder Package(XElement page,bool alias=false,string loc="Pages/P.xml")
    {
        var pages=E("Pages",E("Page",new XAttribute("ID","1"),new XAttribute("BaseLoc",loc)));if(alias)pages.Add(E("Page",new XAttribute("ID","3"),new XAttribute("BaseLoc",loc)));
        return new OfdPackageBuilder().AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.0"),new XAttribute("DocType","OFD-A"),E("DocBody",E("DocInfo",E("DocID","104-test")),E("DocRoot","D/Document.xml"))))).AddXml("D/Document.xml",OfdXml.Document(E("Document",E("CommonData"),pages))).AddXml("D/Pages/P.xml",OfdXml.Document(page));
    }
    static ArchivePreflightReport Check(OfdPackageBuilder b,string[]? rules=null,ArchiveCheckLimits? limits=null)
    {using var s=new MemoryStream();b.Write(s);s.Position=0;using var r=OfdReader.Open(s,leaveOpen:true);return OfdArchivePreflight.Check(r,rules??Rules,limits);}
    static ArchiveRuleResult Rule(ArchivePreflightReport r,string id)=>r.Rules.Single(x=>x.Rule==id);
    static void Standard()
    {
        var page=Content(E("PageBlock",Text(null,"2 0 0 1 20 -3"),E("ImageObject",new XAttribute("Interpolate","TRUE"))));var r=Check(Package(page));foreach(var id in Rules.Take(3))Eq(ArchiveRuleStatus.Warning,Rule(r,id).Status);Eq(ArchiveRuleStatus.Passed,Rule(r,Rules[3]).Status);Eq("NOT_VERIFIED",r.CryptographicSignatureStatus);Eq(false,r.FullConformanceChecked);Eq(24,r.Rules.Count);Eq(0,r.NotImplementedRules.Count);
        r=Check(Package(E("Page",Text(null,"2 0 0 1 20 -3"),E("ImageObject",new XAttribute("Interpolate","true")))));foreach(var id in Rules.Take(3))Eq(1,Rule(r,id).Issues.Count);
    }
    static void HScale()
    {
        foreach(var ctm in new[]{"2 0 0 1 0 0","2\t0 0 1 10 -20","-2 0 0 1 0 0"})Eq(ArchiveRuleStatus.Warning,Rule(Check(Package(Content(Text(ctm:ctm))),["TEXT_HSCALE"]),"TEXT_HSCALE").Status);
        foreach(var ctm in new[]{"1 0 0 1 5 7","2 0.000001 0 1 0 0","2 0 0 2 0 0","2 0 1 1 0 0",""})Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(Content(Text(ctm:ctm))),["TEXT_HSCALE"]),"TEXT_HSCALE").Status);
        foreach(var h in new[]{" ","2","NaN"})Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(Content(Text(ctm:"2 0 0 1 0 0",hscale:h))),["TEXT_HSCALE"]),"TEXT_HSCALE").Status);
        foreach(var ctm in new[]{"2 0 0 1 0","2 0 0 1 0 0 7","NaN 0 0 1 0 0","Infinity 0 0 1 0 0","1e999 0 0 1 0 0","2\u00a00 0 1 0 0","0x1p0 0 0 1 0 0"})Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(Content(Text(ctm:ctm))),["TEXT_HSCALE"]),"TEXT_HSCALE").Status);
    }
    static void Declarations()
    {
        foreach(var size in new string?[]{null,""})Eq(1,Rule(Check(Package(Content(Text(size))),["TEXT_SIZE"]),"TEXT_SIZE").Issues.Count);
        foreach(var size in new[]{" ","0","NaN"})Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(Content(Text(size))),["TEXT_SIZE"]),"TEXT_SIZE").Status);
        foreach(var raw in new[]{"true","TRUE","TrUe","false"," true ","1",""})Eq(raw.Equals("true",StringComparison.OrdinalIgnoreCase)?1:0,Rule(Check(Package(Content(E("ImageObject",new XAttribute("Interpolate",raw)))),["IMAGE_INTERPOLATE"]),"IMAGE_INTERPOLATE").Issues.Count);
    }
    static XElement Blocks(int depth){var x=E("PageBlock",Text());for(var i=1;i<depth;i++)x=E("PageBlock",x);return x;}
    static void Depth()
    {
        foreach(var d in new[]{1,2,3,4,5,12})Eq(d>3?1:0,Rule(Check(Package(Content(Blocks(d))),["PAGEBLOCK_DEPTH"]),"PAGEBLOCK_DEPTH").Issues.Count);
        Eq(2,Rule(Check(Package(Content(Blocks(4),Blocks(5))),["PAGEBLOCK_DEPTH"]),"PAGEBLOCK_DEPTH").Issues.Count);
        var r=Check(Package(Content(E("CompositeObject",new XAttribute("ResourceID","999")),E("PathObject",E("Clips",Blocks(5))))),["PAGEBLOCK_DEPTH"]);Eq(ArchiveRuleStatus.Passed,Rule(r,"PAGEBLOCK_DEPTH").Status); // Leaf internals and referenced resources are outside this rule.
    }
    static void BadPages()
    {
        foreach(var p in new[]{Content(E("Wrapper",Text())),E("Page",E("Content",E("Wrapper",Text()))),E("Page",E("Content"),E("Content")),E("Page",E("Mystery",Text()))})foreach(var id in Rules)Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(p),[id]),id).Status);
        foreach(var loc in new[]{"MISSING.xml","../../outside.xml","https://invalid.example/no-access","DO-NOT-READ.pfx"})Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(Content(Text()),loc:loc),["TEXT_SIZE"]),"TEXT_SIZE").Status);
        var foreign=Package(new XElement("Page"));Eq(ArchiveRuleStatus.Failed,Rule(Check(foreign,["TEXT_SIZE"]),"TEXT_SIZE").Status);
    }
    static void Opaque()
    {
        Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(Content(Text()),loc:"DO-NOT-READ.pfx"),["SINGLE_DOC"]),"SINGLE_DOC").Status);
        var p=Content(Text());p.Add(E("Template",new XAttribute("TemplateID","999")),E("PageRes","https://invalid.example/no-access"));var r=Check(Package(p));Eq(true,r.SelectedRulesPassed);Eq(0,r.Usage.ImageParts);
        var signed=new OfdPackageBuilder().AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.0"),new XAttribute("DocType","OFD-A"),E("DocBody",E("DocInfo",E("DocID","signed104")),E("DocRoot","NO-READ.xml"),E("Signatures","NO-READ.pfx")))));Refuse(()=>Check(signed,["TEXT_SIZE"]));
    }
    static void Aliases()
    {var r=Check(Package(Content(Text(null)),alias:true),["TEXT_SIZE"]);Eq(2,Rule(r,"TEXT_SIZE").Issues.Count);Eq(3,r.Usage.XmlParts);}
    static void Budgets()
    {
        var p=Package(Content(Text(null)));var r=Check(p,["TEXT_SIZE"]);var l=new ArchiveCheckLimits(MaxXmlParts:3,MaxXmlBytes:r.Usage.XmlBytes,MaxXmlNodes:r.Usage.XmlNodes,MaxReferences:r.Usage.References,MaxIssues:1);Eq(1,Rule(Check(p,["TEXT_SIZE"],l),"TEXT_SIZE").Issues.Count);
        Refuse(()=>Check(p,["TEXT_SIZE"],l with{MaxXmlParts=2}));Refuse(()=>Check(p,["TEXT_SIZE"],l with{MaxXmlBytes=l.MaxXmlBytes-1}));Refuse(()=>Check(p,["TEXT_SIZE"],l with{MaxXmlNodes=l.MaxXmlNodes-1}));Refuse(()=>Check(p,["TEXT_SIZE"],l with{MaxReferences=l.MaxReferences-1}));Refuse(()=>Check(Package(Content(Text(null),Text(null))),["TEXT_SIZE"],new(MaxIssues:1)));
    }
}
