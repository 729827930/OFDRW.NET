using System.Xml.Linq;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class NinetySeventhTests
{
    internal static readonly (string,Action)[] Cases =
    [
        ("Archive eight-rule subset is explicit and never full conformance", Clean),
        ("Archive exact type and multiple document declarations remain distinct", RootRules),
        ("Archive permission extension warnings do not open their targets", Warnings),
        ("Archive default document actions never execute and retain limited scope", Actions),
        ("Archive common resource font paths and media declarations are checked", Resources),
        ("Archive attachment formats do not imply payload or content validation", Attachments),
        ("Archive malformed resources fail rather than pass through empty caches", Malformed),
        ("Archive all aggregate work budgets refuse without partial success", Budgets),
        ("Archive selected rules are exact unique and skipped scope is visible", Selection),
        ("Archive foreign namespaces DTD unsafe paths and signed input refuse", Boundaries)
    ];
    private static XElement E(string name,params object[] values)=>OfdXml.Element(name,values);
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or IOException or ArgumentException or NotSupportedException or System.Xml.XmlException){return;}throw new Exception("Expected bounded refusal");}
    private static OfdPackageBuilder Package(XElement? document=null,string type="OFD-A",bool multi=false,bool signed=false)
    {
        var body=E("DocBody",E("DocInfo",E("DocID","archive97")),E("DocRoot","Doc/Document.xml"));if(signed)body.Add(E("Signatures","DO-NOT-READ.pfx"));var root=E("OFD",new XAttribute("Version","1.0"),new XAttribute("DocType",type),body);if(multi)root.Add(new XElement(body));
        return new OfdPackageBuilder().AddXml("OFD.xml",OfdXml.Document(root)).AddXml("Doc/Document.xml",OfdXml.Document(document??E("Document",E("CommonData"))));
    }
    private static OfdReader Open(OfdPackageBuilder p){var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s,leaveOpen:false);}
    private static readonly string[] LegacyEight=["DOC_TYPE","SINGLE_DOC","PERMISSION","EXTENSION","NON_GOTO_ACTION","AUDIO_VIDEO","FONT_SUBSET","ATTACHMENT"];
    private static ArchivePreflightReport Check(OfdPackageBuilder p,string[]? rules=null,ArchiveCheckLimits? limits=null){using var r=Open(p);return OfdArchivePreflight.Check(r,rules??LegacyEight,limits);}
    private static ArchiveRuleResult Rule(ArchivePreflightReport r,string name)=>r.Rules.Single(v=>v.Rule==name);
    private static void Clean(){var report=Check(Package());Eq(true,report.SelectedRulesPassed);Eq(false,report.FullConformanceChecked);Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);Eq(17,report.Rules.Count);Eq(6,report.NotImplementedRules.Count);Eq(2,report.Usage.XmlParts);Eq(8,report.Rules.Count(v=>v.Status==ArchiveRuleStatus.Passed));}
    private static void RootRules(){Eq(ArchiveRuleStatus.Violated,Rule(Check(Package(type:"OFD")),"DOC_TYPE").Status);Eq(ArchiveRuleStatus.Violated,Rule(Check(Package(type:"ofd-a")),"DOC_TYPE").Status);Eq(ArchiveRuleStatus.Violated,Rule(Check(Package(multi:true)),"SINGLE_DOC").Status);}
    private static void Warnings(){var r=Check(Package(E("Document",E("Permissions"),E("Extensions","https://invalid.example/DO-NOT-OPEN"))));Eq(true,r.SelectedRulesPassed);Eq(ArchiveRuleStatus.Warning,Rule(r,"PERMISSION").Status);Eq(ArchiveRuleStatus.Warning,Rule(r,"EXTENSION").Status);Eq(2,r.Usage.Issues);Eq(2,r.Usage.XmlParts);}
    private static void Actions(){foreach(var op in new[]{"URI","Launch","Sound","Mystery"}){var r=Check(Package(E("Document",E("Actions",E("Action",E(op,"DO-NOT-EXECUTE"))))));Eq(ArchiveRuleStatus.Violated,Rule(r,"NON_GOTO_ACTION").Status);}Eq(ArchiveRuleStatus.Passed,Rule(Check(Package(E("Document",E("Actions",E("Action",E("Goto")))))),"NON_GOTO_ACTION").Status);Eq(ArchiveRuleStatus.Failed,Rule(Check(Package(E("Document",E("Actions",E("Action"))))),"NON_GOTO_ACTION").Status);}
    private static OfdPackageBuilder Resource(XElement res)=>Package(E("Document",E("CommonData",E("PublicRes","Res/Res.xml")))).AddXml("Doc/Res/Res.xml",OfdXml.Document(res));
    private static void Resources(){var res=E("Res",new XAttribute("BaseLoc","../Assets"),E("Fonts",E("Font",new XAttribute("ID","3"),E("FontFile","font.bin"))),E("MultiMedias",E("MultiMedia",new XAttribute("ID","4"),new XAttribute("Type","Audio"))));var p=Resource(res).AddPart("Doc/Assets/font.bin",[]);var r=Check(p);Eq(ArchiveRuleStatus.Passed,Rule(r,"FONT_SUBSET").Status);Eq(ArchiveRuleStatus.Violated,Rule(r,"AUDIO_VIDEO").Status);Eq(3,r.Usage.XmlParts);var missing=Check(Resource(res));Eq(ArchiveRuleStatus.Violated,Rule(missing,"FONT_SUBSET").Status);Eq(ArchiveRuleStatus.Violated,Rule(Check(Resource(E("Res",E("Fonts",E("Font"))))),"FONT_SUBSET").Status);}
    private static OfdPackageBuilder Attached(string? format)=>Package(E("Document",E("Attachments","A/Index.xml"))).AddXml("Doc/A/Index.xml",OfdXml.Document(E("Attachments",E("Attachment",format is null?null!:new XAttribute("Format",format),E("FileLoc","NOT-OPENED.bin")))));
    private static void Attachments(){foreach(var f in new[]{"TXT","txt","Xml"}){var r=Check(Attached(f));Eq(ArchiveRuleStatus.Passed,Rule(r,"ATTACHMENT").Status);Eq(3,r.Usage.XmlParts);}foreach(var f in new string?[]{null,"PDF"," TXT"})Eq(ArchiveRuleStatus.Violated,Rule(Check(Attached(f)),"ATTACHMENT").Status);}
    private static void Malformed(){var p=Package(E("Document",E("CommonData",E("PublicRes","missing.xml"))));var r=Check(p);Eq(false,r.EvaluationCompleted);Eq(ArchiveRuleStatus.Failed,Rule(r,"AUDIO_VIDEO").Status);Eq(ArchiveRuleStatus.Failed,Rule(r,"FONT_SUBSET").Status);Eq(3,r.Usage.XmlParts);Eq(ArchiveRuleStatus.Failed,Rule(Check(Resource(E("Res",E("Fonts",E("Mystery"))))),"FONT_SUBSET").Status);}
    private static void Budgets(){var clean=Check(Package());Check(Package(),limits:new(MaxXmlBytes:clean.Usage.XmlBytes,MaxXmlNodes:clean.Usage.XmlNodes,MaxReferences:clean.Usage.References));Refuse(()=>Check(Package(),limits:new(MaxXmlParts:1)));Refuse(()=>Check(Package(),limits:new(MaxXmlBytes:clean.Usage.XmlBytes-1)));Refuse(()=>Check(Package(),limits:new(MaxXmlNodes:clean.Usage.XmlNodes-1)));Refuse(()=>Check(Package(),limits:new(MaxXmlPartBytes:10)));Refuse(()=>Check(Package(),limits:new(MaxXmlDepth:1)));Refuse(()=>Check(Resource(E("Res")),limits:new(MaxReferences:1)));var p=Package(E("Document",E("Permissions"),E("Extensions","x")));Refuse(()=>Check(p,limits:new(MaxIssues:1)));}
    private static void Selection(){var r=Check(Package(type:"OFD"),["SINGLE_DOC"]);Eq(true,r.SelectedRulesPassed);Eq(16,r.Rules.Count(v=>v.Status==ArchiveRuleStatus.Skipped));Eq(1,r.Usage.XmlParts);foreach(var ids in new[]{Array.Empty<string>(),new[]{"DOC_TYPE","DOC_TYPE"},new[]{"doc_type"},new[]{"EXTERNAL_RESOURCE"}})Refuse(()=>Check(Package(),ids));}
    private static void Boundaries(){Refuse(()=>Check(Package(signed:true)));var bad=Resource(E("Res",new XAttribute("BaseLoc","../../../../"),E("Fonts",E("Font",E("FontFile","x")))));Eq(ArchiveRuleStatus.Failed,Rule(Check(bad),"FONT_SUBSET").Status);var foreign=Package().AddPart("other.xml",Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///DO-NOT-READ'>]><x>&e;</x>"));Eq(true,Check(foreign).SelectedRulesPassed);var dtd=Package(E("Document",E("CommonData",E("PublicRes","other.xml")))).AddPart("Doc/other.xml",Encoding.UTF8.GetBytes("<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///DO-NOT-READ'>]><x>&e;</x>"));Eq(ArchiveRuleStatus.Failed,Rule(Check(dtd),"FONT_SUBSET").Status);Eq(ArchiveRuleStatus.Failed,Rule(Check(Resource(new XElement("Res"))),"FONT_SUBSET").Status);}
}
