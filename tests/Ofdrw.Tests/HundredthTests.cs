using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class HundredthTests
{
    internal static readonly (string,Action)[] Cases =
    [
        ("Archive image extensions warn for direct foreign and empty namespaces only", Direct),
        ("Archive image extension descendants are bounded opaque metadata", Opaque),
        ("Archive extension namespace exception cannot escape the Image subtree", Namespaces),
        ("Archive image extension rules never read target payloads or namespace URLs", Targets),
        ("Archive extension XML reference node and issue budgets are shared and exact", Budgets),
        ("Archive extension protected metadata paths DTD and duplicate resources fail", BadInputs)
    ];
    private static XElement E(string n,params object[] x)=>OfdXml.Element(n,x);
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is IOException or ArgumentException or NotSupportedException){return;}throw new Exception("Expected bounded refusal");}
    private static XElement Media(params object[] content)=>E("MultiMedia",new XAttribute("ID","1"),E("MediaFile","NEVER-READ.pfx"),content);
    private static OfdPackageBuilder Package(XElement resource,string path="Meta/Res.data",byte[]? raw=null)=>new OfdPackageBuilder()
        .AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.0"),new XAttribute("DocType","OFD-A"),E("DocBody",E("DocInfo",E("DocID","archive100")),E("DocRoot","Doc/Document.xml")))))
        .AddXml("Doc/Document.xml",OfdXml.Document(E("Document",E("CommonData",E("PublicRes",path)))))
        .AddPart("Doc/"+path,raw??OfdXml.Serialize(OfdXml.Document(resource)));
    private static ArchivePreflightReport Check(OfdPackageBuilder b,ArchiveCheckLimits? limits=null)
    {var m=new MemoryStream();b.Write(m);m.Position=0;using var r=OfdReader.Open(m,leaveOpen:false);return OfdArchivePreflight.Check(r,["IMAGE_EXTENSION"],limits);}
    private static ArchiveRuleResult Rule(ArchivePreflightReport r)=>r.Rules.Single(x=>x.Rule=="IMAGE_EXTENSION");
    private static void Direct()
    {
        var resource=E("Res",E("MultiMedias",Media(new XElement(XName.Get("Data","urn:vendor:test"),"中文"),new XElement("NoNamespace"),E("Known"))));
        var r=Check(Package(resource));Eq(ArchiveRuleStatus.Warning,Rule(r).Status);Eq(2,Rule(r).Issues.Count);Eq(true,r.SelectedRulesPassed);Eq(false,r.FullConformanceChecked);Eq("NOT_VERIFIED",r.CryptographicSignatureStatus);Eq(23,r.Rules.Count);Eq(0,r.NotImplementedRules.Count);
        foreach(var type in new[]{"Image","image","IMAGE"}){var media=Media(new XElement("Custom"));media.SetAttributeValue("Type",type);Eq(ArchiveRuleStatus.Warning,Rule(Check(Package(E("Res",E("MultiMedias",media))))).Status);}
        Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(E("Res",E("MultiMedias",Media(E("Known",E("AnotherKnown")))))))).Status);
    }
    private static void Opaque()
    {
        var custom=new XElement(XName.Get("Extension","urn:test"),new XAttribute("URL","https://invalid.example/NEVER-OPEN"),new XElement("Child",E("Path","file:///DO-NOT-READ")));
        var r=Check(Package(E("Res",E("MultiMedias",Media(custom)))));Eq(1,Rule(r).Issues.Count);Eq(0,r.Usage.ImageParts);Eq(3,r.Usage.XmlParts);
        var onlyAttribute=Media();onlyAttribute.SetAttributeValue(XName.Get("custom","urn:test"),"opaque");Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(E("Res",E("MultiMedias",onlyAttribute))))).Status);
    }
    private static void Namespaces()
    {
        foreach(var resource in new[]{new XElement("Res"),E("Res",new XElement("Foreign")),E("Res",E("MultiMedias",Media(E("Wrapper",new XElement("Foreign"))))),E("Res",E("Fonts",E("Font",new XElement("Foreign")))),E("Res",E("MultiMedias",Media(new XAttribute("Type","Audio"),new XElement("Foreign"))))})
            Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(resource))).Status);
        var media=Media(new XAttribute("Type","Unknown"));Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(E("Res",E("MultiMedias",media))))).Status);
    }
    private static void Targets()
    {
        var media=Media(new XElement(XName.Get("Data","https://invalid.example/NEVER-ACCESS"),"file:///DO-NOT-READ"));
        var r=Check(Package(E("Res",E("MultiMedias",media))));Eq(1,Rule(r).Issues.Count);Eq(0,r.Usage.ImageParts);Eq(0L,r.Usage.ImageBytesReserved);
    }
    private static void Budgets()
    {
        var b=Package(E("Res",E("MultiMedias",Media(new XElement("Custom",new XElement("Nested"))))));var r=Check(b);var exact=new ArchiveCheckLimits(MaxXmlParts:r.Usage.XmlParts,MaxXmlBytes:r.Usage.XmlBytes,MaxXmlNodes:r.Usage.XmlNodes,MaxReferences:r.Usage.References,MaxIssues:1);
        Eq(true,Check(b,exact).EvaluationCompleted);Refuse(()=>Check(b,exact with{MaxXmlParts=exact.MaxXmlParts-1}));Refuse(()=>Check(b,exact with{MaxXmlBytes=exact.MaxXmlBytes-1}));Refuse(()=>Check(b,exact with{MaxXmlNodes=exact.MaxXmlNodes-1}));Refuse(()=>Check(b,exact with{MaxReferences=exact.MaxReferences-1}));
        Refuse(()=>Check(Package(E("Res",E("MultiMedias",Media(new XElement("One"),new XElement("Two"))))),new(MaxIssues:1)));
    }
    private static void BadInputs()
    {
        Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(E("Res"),"Never.DER"))).Status);
        Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(E("Res",E("MultiMedias",Media(),Media()))))).Status);
        var b=Package(E("Res"),"Metadata.xml",Encoding.UTF8.GetBytes("<!DOCTYPE Res [<!ENTITY e SYSTEM 'file:///DO-NOT-READ'>]><Res xmlns='http://www.ofdspec.org/2016'>&e;</Res>"));
        Eq(ArchiveRuleStatus.Failed,Rule(Check(b)).Status);
    }
}
