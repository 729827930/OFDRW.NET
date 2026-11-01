using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class HundredFirstTests
{
    internal static readonly (string,Action)[] Cases =
    [
        ("Archive fixed PublicRes container presence warns even for empty collections", Placement),
        ("Archive alternate public declarations and PageRes placement remain outside pinned rule", PlacementScope),
        ("Archive shared image diagnostics count logical pages not occurrences or physical parts", Counts),
        ("Archive shared image dictionary normalizes definitions but preserves lexical references", Lexical),
        ("Archive common resource last definition wins and DocumentRes images still warn", Override),
        ("Archive page metadata traversal does not expand template composite or PageRes targets", Traversal),
        ("Archive physical page alias caching preserves logical reference budget charging", Budgets),
        ("Archive malformed pages identities protected XML and DTDs fail without payload access", BadInputs)
    ];
    private static XElement E(string n,params object[] v)=>OfdXml.Element(n,v);
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is IOException or ArgumentException or NotSupportedException){return;}throw new Exception("Expected bounded refusal");}
    private static XElement Image(string? id)=>E("ImageObject",id is null?null!:new XAttribute("ResourceID",id));
    private static XElement Media(string id="1",string type="Image",string file="NEVER-READ.pfx")=>E("MultiMedia",new XAttribute("ID",id),new XAttribute("Type",type),E("MediaFile",file));
    private static XElement Res(params XElement[] media)=>E("Res",new XAttribute("BaseLoc","Assets"),E("MultiMedias",media));
    private static OfdPackageBuilder Package(XElement? resource=null,XElement? page=null,int pages=2,bool alias=false,string resourceName="Meta/Common.xml",XElement? documentResource=null,string? pageLocation=null)
    {
        var common=E("CommonData",E("PublicRes",resourceName));if(documentResource is not null)common.AddFirst(E("DocumentRes","Meta/Document.xml"));
        var rows=E("Pages",Enumerable.Range(1,pages).Select(i=>E("Page",new XAttribute("ID",i),new XAttribute("BaseLoc",pageLocation??$"Pages/{(alias?1:i)}.xml"))));
        var b=new OfdPackageBuilder().AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.0"),new XAttribute("DocType","OFD-A"),E("DocBody",E("DocInfo",E("DocID","archive101")),E("DocRoot","Doc/Document.xml"))))).AddXml("Doc/Document.xml",OfdXml.Document(E("Document",common,rows))).AddXml("Doc/"+resourceName,OfdXml.Document(resource??Res(Media())));
        if(documentResource is not null)b.AddXml("Doc/Meta/Document.xml",OfdXml.Document(documentResource));
        for(var i=1;i<=(alias&&pages>0?1:pages);i++)b.AddXml($"Doc/Pages/{i}.xml",OfdXml.Document(page??E("Page",E("Content",E("Layer",E("PageBlock",Image("1")))))));
        return b;
    }
    private static ArchivePreflightReport Check(OfdPackageBuilder b,string rule="IMAGE_RESOURCE_REG",ArchiveCheckLimits? limits=null)
    {var m=new MemoryStream();b.Write(m);m.Position=0;using var r=OfdReader.Open(m,leaveOpen:false);return OfdArchivePreflight.Check(r,[rule],limits);}
    private static ArchiveRuleResult Rule(ArchivePreflightReport r,string id="IMAGE_RESOURCE_REG")=>r.Rules.Single(x=>x.Rule==id);
    private static void Placement()
    {
        var fixedRes=E("Res",E("MultiMedias"),E("CompositeGraphicUnits"),E("DrawParams"));var r=Check(Package(fixedRes,resourceName:"PublicRes.xml"),"RESOURCE_PLACEMENT");Eq(3,Rule(r,"RESOURCE_PLACEMENT").Issues.Count);Eq(ArchiveRuleStatus.Warning,Rule(r,"RESOURCE_PLACEMENT").Status);Eq(true,r.SelectedRulesPassed);Eq(false,r.FullConformanceChecked);Eq("NOT_VERIFIED",r.CryptographicSignatureStatus);Eq(23,r.Rules.Count);Eq(0,r.NotImplementedRules.Count);
        Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(E("Res",E("Wrapper",E("DrawParams"))),resourceName:"PublicRes.xml"),"RESOURCE_PLACEMENT"),"RESOURCE_PLACEMENT").Status);
    }
    private static void PlacementScope()
    {
        Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(Res(Media())),"RESOURCE_PLACEMENT"),"RESOURCE_PLACEMENT").Status);
        var b=Package(E("Res"),resourceName:"PublicRes.xml",page:E("Page",E("PageRes","DO-NOT-READ.pfx")));var r=Check(b,"RESOURCE_PLACEMENT");Eq(ArchiveRuleStatus.Passed,Rule(r,"RESOURCE_PLACEMENT").Status);Eq(2,r.Usage.XmlParts);
        Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(new XElement("Res"),resourceName:"PublicRes.xml"),"RESOURCE_PLACEMENT"),"RESOURCE_PLACEMENT").Status);
    }
    private static void Counts()
    {
        var p=E("Page",E("Content",E("Layer",Image("1"),Image("1"),Image(null),Image(""))));Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(page:p,pages:1))).Status);
        foreach(var alias in new[]{false,true}){var r=Check(Package(page:p,alias:alias));Eq(1,Rule(r).Issues.Count);Eq("1:2",Rule(r).Issues.Single().Actual);Eq(0,r.Usage.ImageParts);Eq(0L,r.Usage.ImageBytesReserved);}
        Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(page:E("Page",Image("999"))))).Status);
    }
    private static void Lexical()
    {
        Eq(ArchiveRuleStatus.Warning,Rule(Check(Package(Res(Media("01")),E("Page",Image("1"))))).Status);
        Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(Res(Media("01")),E("Page",Image("01"))))).Status);
        Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(page:E("Page",Image(new string('1',65)))))).Status);
    }
    private static void Override()
    {
        Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(documentResource:Res(Media(type:"Audio"))))).Status);
        Eq(ArchiveRuleStatus.Warning,Rule(Check(Package(Res(Media(type:"Audio")),documentResource:Res(Media())))).Status);
        var r=Check(Package(documentResource:Res(Media(file:"second.png"))));Eq("Doc/Meta/Assets/second.png",Rule(r).Issues.Single().Location);
        Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(Res(Media(),Media())))).Status);
    }
    private static void Traversal()
    {
        var p=E("Page",E("PageRes","DO-NOT-READ.pfx"),E("Template",new XAttribute("TemplateID","999")),E("Content",E("Layer",E("CompositeObject",new XAttribute("ResourceID","999")))));Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(page:p))).Status);
        p.Add(E("ArbitraryCanonicalMetadata",E("PageBlock",Image("1"))));Eq(ArchiveRuleStatus.Warning,Rule(Check(Package(page:p))).Status);
    }
    private static void Budgets()
    {
        var b=Package(alias:true);var r=Check(b);Eq(4,r.Usage.XmlParts);var exact=new ArchiveCheckLimits(MaxXmlParts:4,MaxXmlBytes:r.Usage.XmlBytes,MaxXmlNodes:r.Usage.XmlNodes,MaxReferences:r.Usage.References,MaxIssues:1);Eq(true,Check(b,limits:exact).EvaluationCompleted);Refuse(()=>Check(b,limits:exact with{MaxXmlParts=3}));Refuse(()=>Check(b,limits:exact with{MaxReferences=exact.MaxReferences-1}));Refuse(()=>Check(b,limits:exact with{MaxXmlNodes=exact.MaxXmlNodes-1}));Refuse(()=>Check(b,limits:exact with{MaxXmlBytes=exact.MaxXmlBytes-1}));
        Refuse(()=>Check(Package(alias:true,pages:100),limits:exact));
    }
    private static void BadInputs()
    {
        foreach(var loc in new[]{"Missing.xml","NEVER.DER","https://invalid.example/NO-ACCESS","../../escape.xml"})Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(pageLocation:loc))).Status);
        var dtd=Package(pageLocation:"Dtd.xml").AddPart("Doc/Dtd.xml",Encoding.UTF8.GetBytes("<!DOCTYPE Page [<!ENTITY e SYSTEM 'file:///DO-NOT-READ'>]><Page xmlns='http://www.ofdspec.org/2016'>&e;</Page>"));Eq(ArchiveRuleStatus.Failed,Rule(Check(dtd)).Status);
        Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(page:new XElement("Page")))).Status);
        Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(Res(Media(type:"Other"))))).Status);
        Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(Res(Media(id:"0"))))).Status);
    }
}
