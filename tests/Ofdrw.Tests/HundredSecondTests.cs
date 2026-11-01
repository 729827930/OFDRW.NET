using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class HundredSecondTests
{
    internal static readonly(string,Action)[] Cases =
    [
        ("Archive signature-only diagnostics require explicit isolated selection", Selection),
        ("Archive signature index distinguishes Sign default Seal and Java type folding", Types),
        ("Archive signature declarations never follow description or opaque value targets", Opaque),
        ("Archive signature index missing malformed alias protected and unsafe paths fail", BadParts),
        ("Archive signature index identity shape type and count limits reject ambiguity", Identity),
        ("Archive signature XML and reference issue budgets retain exact refusal boundaries", Budgets)
    ];
    static XElement E(string n,params object[] v)=>OfdXml.Element(n,v);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; got {actual}");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is IOException or ArgumentException or NotSupportedException or System.Xml.XmlException){return;}throw new Exception("Expected bounded refusal");}
    static XElement Entry(string id="s1",string? type="Sign",string target="DO-NOT-READ.pfx")=>E("Signature",new XAttribute("ID",id),new XAttribute("BaseLoc",target),type is null?null!:new XAttribute("Type",type));
    static OfdPackageBuilder Package(XElement? index=null,string? location="Signs/Index.xml",bool secondSigned=false)
    {
        var body=E("DocBody",E("DocInfo",E("DocID","TEST ONLY")),E("DocRoot","MISSING-DOCUMENT.xml"));if(location is not null)body.Add(E("Signatures",location));var root=E("OFD",new XAttribute("Version","1.0"),new XAttribute("DocType","OFD-A"),body);if(secondSigned)root.Add(E("DocBody",E("DocInfo",E("DocID","second")),E("DocRoot","other.xml"),E("Signatures","NEVER-OPEN.pfx")));
        var b=new OfdPackageBuilder().AddXml("OFD.xml",OfdXml.Document(root));if(index is not null)b.AddXml("Signs/Index.xml",OfdXml.Document(index));return b;
    }
    static ArchivePreflightReport Check(OfdPackageBuilder b,IReadOnlyList<string>? rules=null,ArchiveCheckLimits? limits=null,bool useDefault=false)
    {var m=new MemoryStream();b.Write(m);m.Position=0;using var r=OfdReader.Open(m,leaveOpen:false);return OfdArchivePreflight.Check(r,useDefault?null:rules??["SIGNATURE"],limits);}
    static ArchiveRuleResult Rule(ArchivePreflightReport r)=>r.Rules.Single(x=>x.Rule=="SIGNATURE");
    static void Selection()
    {
        var b=Package(E("Signatures",Entry()));Refuse(()=>Check(b,useDefault:true));Refuse(()=>Check(b,["SIGNATURE","DOC_TYPE"]));Refuse(()=>Check(b,["DOC_TYPE"]));Refuse(()=>Check(b,OfdArchivePreflight.SupportedRules));var r=Check(b);Eq(21,r.Rules.Count);Eq(2,r.NotImplementedRules.Count);Eq(20,r.Rules.Count(x=>x.Status==ArchiveRuleStatus.Skipped));Eq(ArchiveRuleStatus.Violated,Rule(r).Status);Eq(true,r.EvaluationCompleted);Eq(false,r.SelectedRulesPassed);Eq(false,r.FullConformanceChecked);Eq("NOT_VERIFIED",r.CryptographicSignatureStatus);
        r=Check(Package(location:null));Eq(ArchiveRuleStatus.Passed,Rule(r).Status);Eq(1,r.Usage.XmlParts);r=Check(Package(E("Signatures")));Eq(ArchiveRuleStatus.Passed,Rule(r).Status);Eq(true,r.SelectedRulesPassed);Eq("NOT_VERIFIED",r.CryptographicSignatureStatus);
        r=Check(Package(location:null,secondSigned:true));Eq(ArchiveRuleStatus.Passed,Rule(r).Status);Eq(1,r.Usage.XmlParts);Eq("NOT_VERIFIED",r.CryptographicSignatureStatus);
        r=Check(Package(E("Signatures",Entry()),secondSigned:true));Eq(1,Rule(r).Issues.Count);Eq(2,r.Usage.XmlParts); // default body only; other signature targets opaque
    }
    static void Types()
    {
        var index=E("Signatures",Entry("s1","Sign"),Entry("s2",null),Entry("s3"," Seal "),Entry("s4","ſİgn"),Entry("s5",""));var r=Check(Package(index));Eq("Sign,Seal,Seal,Sign,Seal",string.Join(',',Rule(r).Issues.Select(i=>i.Actual)));Eq(true,Rule(r).Issues.All(i=>i.Severity==ArchiveIssueSeverity.Error&&i.Location=="Signs/Index.xml"));Eq("NOT_VERIFIED",r.CryptographicSignatureStatus);
    }
    static void Opaque()
    {
        foreach(var path in new[]{"MISSING.xml","NEVER-OPEN.pfx","https://invalid.example/NO-ACCESS","../../outside.xml"}){var r=Check(Package(E("Signatures",Entry(target:path))));Eq(ArchiveRuleStatus.Violated,Rule(r).Status);Eq(2,r.Usage.XmlParts);Eq(0,r.Usage.ImageParts);}
    }
    static void BadParts()
    {
        foreach(var path in new[]{"MISSING.xml","NEVER-OPEN.DER","https://invalid.example/NO-ACCESS","../outside.xml","OFD.xml"})Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(location:path))).Status);
        var dtd=Package().AddPart("Signs/Index.xml",Encoding.UTF8.GetBytes("<!DOCTYPE Signatures [<!ENTITY x SYSTEM 'file:///DO-NOT-READ'>]><Signatures xmlns='http://www.ofdspec.org/2016'>&x;</Signatures>"));Eq(ArchiveRuleStatus.Failed,Rule(Check(dtd)).Status);Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(new XElement("Signatures")))).Status);
    }
    static void Identity()
    {
        foreach(var index in new[]{E("Signatures",Entry(),Entry()),E("Signatures",Entry(type:"Unknown")),E("Signatures",Entry(id:"not an ID")),E("Signatures",E("Signature",new XAttribute("ID","s1"))),E("Signatures",Entry(),E("Unsupported")),E("Signatures",Enumerable.Range(1,129).Select(i=>Entry("s"+i)))})Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(index))).Status);
        Eq(128,Rule(Check(Package(E("Signatures",Enumerable.Range(1,128).Select(i=>Entry("s"+i)))))).Issues.Count);
    }
    static void Budgets()
    {
        var b=Package(E("Signatures",Entry()));var r=Check(b);Eq(2,r.Usage.XmlParts);var exact=new ArchiveCheckLimits(MaxXmlParts:2,MaxXmlBytes:r.Usage.XmlBytes,MaxXmlNodes:r.Usage.XmlNodes,MaxReferences:r.Usage.References,MaxIssues:1);Eq(ArchiveRuleStatus.Violated,Rule(Check(b,limits:exact)).Status);Refuse(()=>Check(b,limits:exact with{MaxXmlParts=1}));Refuse(()=>Check(b,limits:exact with{MaxXmlBytes=exact.MaxXmlBytes-1}));Refuse(()=>Check(b,limits:exact with{MaxXmlNodes=exact.MaxXmlNodes-1}));Refuse(()=>Check(b,limits:exact with{MaxReferences=exact.MaxReferences-1}));Refuse(()=>Check(Package(E("Signatures",Entry(),Entry("s2"))),limits:new(MaxIssues:1)));
    }
}
