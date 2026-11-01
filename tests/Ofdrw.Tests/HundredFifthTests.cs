using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class HundredFifthTests
{
    internal static readonly (string,Action)[] Cases =
    [
        ("Archive external references resolve common and page metadata without binary reads", Local),
        ("Archive URI drive UNC and escaping declarations are diagnosed before access", External),
        ("Archive external scope ignores human text actions and opaque extension targets", Opaque),
        ("Archive external metadata fails for missing foreign and key-named XML", Missing),
        ("Archive external references share metadata and preserve aggregate limits", Budgets),
        ("Archive local rectangle clips accept translation winding direction and closure", Rectangles),
        ("Archive degenerate Area warns without inferring union intersection or visibility", Degenerate),
        ("Archive unsupported curved styled transformed and malformed clipping fails", Unsupported),
        ("Archive rectangle diagnostics preserve issues references and XML budgets", ClipBudgets),
        ("Archive new selections retain signed input refusal and NOT_VERIFIED", Signed)
    ];
    static XElement E(string n,params object[] v)=>OfdXml.Element(n,v);
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is IOException or ArgumentException or NotSupportedException or System.Xml.XmlException){return;}throw new Exception("Expected bounded refusal");}
    static OfdPackageBuilder Package(XElement? res=null,XElement? page=null,string doc="D/Document.xml",string resLoc="R/Res.xml",XElement? document=null,bool signed=false)
    {
        return new OfdPackageBuilder().AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.0"),new XAttribute("DocType","OFD-A"),E("DocBody",E("DocInfo",E("DocID","105-test")),E("DocRoot",doc),signed?E("Signatures","NO-OPEN.pfx"):null!))))
            .AddXml("D/Document.xml",OfdXml.Document(document??E("Document",E("CommonData",res is null?null!:E("DocumentRes",resLoc)),page is null?null!:E("Pages",E("Page",new XAttribute("ID","1"),new XAttribute("BaseLoc","P/P.xml"))))))
            .AddXml("D/R/Res.xml",OfdXml.Document(res??E("Res"))).AddXml("D/P/P.xml",OfdXml.Document(page??E("Page")));
    }
    static ArchivePreflightReport Check(OfdPackageBuilder p,string id="EXTERNAL_RESOURCE",ArchiveCheckLimits? limits=null)
    {using var m=new MemoryStream();p.Write(m);m.Position=0;using var r=OfdReader.Open(m,leaveOpen:true);return OfdArchivePreflight.Check(r,[id],limits);}
    static ArchiveRuleResult Result(ArchivePreflightReport r,string id="EXTERNAL_RESOURCE")=>r.Rules.Single(v=>v.Rule==id);
    static XElement Font(string file)=>E("Res",new XAttribute("BaseLoc","/"),E("Fonts",E("Font",new XAttribute("ID","10"),E("FontFile",file))));
    static XElement Page(params XElement[] items)=>E("Page",E("Content",E("Layer",new XAttribute("ID","2"),items)));
    static XElement Path(string raw="M 0 0 L 4 0 L 4 3 L 0 3 C")=>E("Path",new XAttribute("Stroke","false"),new XAttribute("Fill","true"),E("AbbreviatedData",raw));
    static XElement Area(string raw="M 0 0 L 4 0 L 4 3 L 0 3 C")=>E("Area",Path(raw));
    static XElement Object(params XElement[] areas)=>E("PathObject",new XAttribute("ID","3"),E("Clips",E("Clip",areas)));
    static ArchivePreflightReport Clip(XElement obj,ArchiveCheckLimits? limits=null)=>Check(Package(page:Page(obj)),"CLIP_AREA",limits);
    static ArchiveRuleStatus ClipStatus(XElement obj)=>Result(Clip(obj),"CLIP_AREA").Status;
    static void Local()
    {
        var res=Font("/assets/not-read.pfx");res.Add(E("ColorSpaces",E("ColorSpace",new XAttribute("ID","11"),new XAttribute("Profile","../icc.bin"))));
        var p=Package(res,E("Page",E("PageRes","/D/R/Res.xml"))).AddPart("assets/not-read.pfx",[255,0,13]);var r=Check(p);
        Eq(ArchiveRuleStatus.Violated,Result(r).Status); // ../ escapes the package-root BaseLoc.
        res.Element(OfdXml.Namespace+"ColorSpaces")!.Elements().First().SetAttributeValue("Profile","icc.bin");r=Check(Package(res,E("Page",E("PageRes","/D/R/Res.xml"))).AddPart("assets/not-read.pfx",[255]));
        Eq(ArchiveRuleStatus.Passed,Result(r).Status);Eq(4,r.Usage.XmlParts);Eq(0,r.Usage.ImageParts);Eq(23,r.Rules.Count);Eq(0,r.NotImplementedRules.Count);
        Eq(ArchiveRuleStatus.Passed,Result(Check(Package(Font("literal%2e%2e.bin")))).Status);
    }
    static void External()
    {
        foreach(var loc in new[]{"https://invalid.example/no-fetch","HTTP://invalid.example/x","file:///no-read.pfx","data:image/png,AA","C:/no-read","\\\\server\\secret","//server/share","../../outside","a?query","x#fragment"})
        {var r=Check(Package(Font(loc)));Eq(ArchiveRuleStatus.Violated,Result(r).Status);Eq(3,r.Usage.XmlParts);Eq(0,r.Usage.ImageParts);}
        foreach(var loc in new[]{"https://invalid.example/doc","//host/doc","C:/doc"})Eq(1,Check(Package(doc:loc)).Usage.XmlParts);
        var res=Font("../no-read");res.SetAttributeValue("BaseLoc","https://invalid.example/base");Eq(1,Result(Check(Package(res))).Issues.Count);
        Eq(ArchiveRuleStatus.Passed,Result(Check(Package(doc:"/D/Document.xml"))).Status);
    }
    static void Opaque()
    {
        var p=Package(document:E("Document",E("CommonData",E("TemplatePage",new XAttribute("BaseLoc","NO-OPEN.pfx"))),E("Attachments","NO-OPEN.pfx"),E("Actions",E("Action",E("URI",E("URI","https://invalid.example/ignored")))),E("Outlines",E("OutlineElem",new XAttribute("Title","file:///human-text")))));
        Eq(ArchiveRuleStatus.Passed,Result(Check(p)).Status);Eq(2,Check(p).Usage.XmlParts);
        Eq(ArchiveRuleStatus.Passed,Result(Check(Package(page:Page(E("TextObject",E("TextCode","https://human-text")))))).Status);
        var foreign=E("Res",E("MultiMedias",E("MultiMedia",new XAttribute("ID","8"),new XElement(XName.Get("Extension","urn:custom"),"https://opaque"))));Eq(ArchiveRuleStatus.Passed,Result(Check(Package(foreign))).Status);
    }
    static void Missing()
    {
        foreach(var loc in new[]{"missing.xml","NO-OPEN.pfx"})Eq(ArchiveRuleStatus.Failed,Result(Check(Package(E("Res"),resLoc:loc))).Status);
        Eq(ArchiveRuleStatus.Failed,Result(Check(Package(new XElement("Res")))).Status);
        Eq(ArchiveRuleStatus.Violated,Result(Check(Package(page:E("Page",E("PageRes","https://invalid.example/res"))))).Status);
    }
    static void Budgets()
    {
        var p=Package(Font("file.bin"),E("Page",E("PageRes","../R/Res.xml")));var r=Check(p);var l=new ArchiveCheckLimits(MaxXmlParts:r.Usage.XmlParts,MaxXmlBytes:r.Usage.XmlBytes,MaxXmlNodes:r.Usage.XmlNodes,MaxReferences:r.Usage.References);
        Eq(true,Check(p,limits:l).SelectedRulesPassed);Refuse(()=>Check(p,limits:l with{MaxXmlParts=l.MaxXmlParts-1}));Refuse(()=>Check(p,limits:l with{MaxReferences=l.MaxReferences-1}));Refuse(()=>Check(p,limits:l with{MaxXmlBytes=l.MaxXmlBytes-1}));
        var res=Font("https://invalid.example/a");res.Add(E("MultiMedias",E("MultiMedia",E("MediaFile","file:///no-open"))));Refuse(()=>Check(Package(res),limits:new(MaxIssues:1)));
    }
    static void Rectangles()
    {
        foreach(var raw in new[]{"M 0 0 L 4 0 L 4 3 L 0 3 C","S 0 0 L 0 3 L -4 3 L -4 0 C","M 0 0 L 4 0 L 4 3 L 0 3 L 0 0 C"})Eq(ArchiveRuleStatus.Passed,ClipStatus(Object(Area(raw))));
        var a=Area();a.SetAttributeValue("CTM","1 0 0 1 20 -5");a.Elements().First().SetAttributeValue("CTM","1 0 0 1 -9 4");Eq(ArchiveRuleStatus.Passed,ClipStatus(Object(a)));
    }
    static void Degenerate()
    {
        var r=Clip(Object(Area("M 0 0 L 0 0 L 0 3 L 0 3 C"),Area()));Eq(ArchiveRuleStatus.Warning,Result(r,"CLIP_AREA").Status);Eq(1,Result(r,"CLIP_AREA").Issues.Count);Eq(true,r.SelectedRulesPassed);Eq(false,r.FullConformanceChecked);
        Eq(ArchiveRuleStatus.Warning,ClipStatus(Object(Area("M 2 2 L 2 2 L 2 2 L 2 2 C"))));
    }
    static void Unsupported()
    {
        foreach(var raw in new[]{"M 0 0 L 4 0 L 2 3 L 0 3 C","M 0 0 L 4 0 L 4 3 L 0 3","M 0 0 L 4 3 L 4 0 L 0 3 C","M 0 0 Q 1 1 2 2 C","M NaN 0 L 4 0 L 4 3 L 0 3 C","M 0 0 L 4 0 L 4 3 L 0 3 C M 2 2 C"})Eq(ArchiveRuleStatus.Failed,ClipStatus(Object(Area(raw))));
        foreach(var field in new[]{"DrawParam","Boundary"}){var a=Area();a.SetAttributeValue(field,"1");Eq(ArchiveRuleStatus.Failed,ClipStatus(Object(a)));}
        var transformed=Area();transformed.SetAttributeValue("CTM","0 1 -1 0 0 0");Eq(ArchiveRuleStatus.Failed,ClipStatus(Object(transformed)));
        var text=E("Area",E("Text"));Eq(ArchiveRuleStatus.Failed,ClipStatus(Object(text)));
        var obj=Object(Area());obj.Elements().Single().SetAttributeValue("TransFlag","nonsense");Eq(ArchiveRuleStatus.Failed,ClipStatus(obj));
    }
    static void ClipBudgets()
    {
        var obj=Object(Area("M 0 0 L 0 0 L 0 3 L 0 3 C"));var r=Clip(obj);var l=new ArchiveCheckLimits(MaxReferences:r.Usage.References,MaxIssues:1);Eq(1,Result(Clip(obj,l),"CLIP_AREA").Issues.Count);Refuse(()=>Clip(obj,l with{MaxReferences=l.MaxReferences-1}));Refuse(()=>Clip(Object(Area("M 0 0 L 0 0 L 0 3 L 0 3 C"),Area("M 0 0 L 0 0 L 0 3 L 0 3 C")),l with{MaxReferences=4096}));
    }
    static void Signed()
    {
        var p=Package(doc:"NO-OPEN.xml",signed:true);
        foreach(var id in new[]{"EXTERNAL_RESOURCE","CLIP_AREA"})Refuse(()=>Check(p,id));Eq("NOT_VERIFIED",Check(Package()).CryptographicSignatureStatus);
    }
}
