using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

internal static class SignatureExtraSummaryTests
{
    internal static readonly(string,Action)[] Cases=[
        ("SignedInfo uninterpreted fields expose bounded names namespaces and counts",Summary),
        ("Uninterpreted subtree node depth attribute text and serialized limits refuse",Limits),
        ("Uninterpreted comments processing instructions and aggregate overflow refuse",Malformed),
        ("Diagnostics report carries extra summaries without external targets or values",Integration),
        ("Chinese signature extra-field samples keep bounded report deterministic",Samples)
    ];
    static XElement E(string n,params object?[] v)=>OfdXml.Element(n,v!);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("Signature extra-summary assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded signature extra-field refusal");}
    static XNamespace SealNs=>XNamespace.Get("urn:ofdrw:seal:263");
    static XNamespace ExtendNs=>XNamespace.Get("urn:ofdrw:provider:263");
    static XElement Description(IEnumerable<XElement>? extras=null,XElement? extend=null)
    {
        var info=E("SignedInfo",E("Provider",new XAttribute("ProviderName","TEST ONLY"),extend),
            E("SignatureMethod","SM3"),E("SignatureDateTime","2026-11-08T10:00:00Z"),
            E("References",new XAttribute("CheckMethod","SM3"),
                E("Reference",new XAttribute("FileRef","/Doc/Document.xml"),E("CheckValue",Convert.ToBase64String(new byte[32])))));
        if(extras is not null)foreach(var extra in extras)info.Add(extra);
        return E("Signature",info,E("SignedValue","../Values/s1.bin"));
    }
    static OfdPackageBuilder Package(IEnumerable<XElement>? extras=null,XElement? extend=null)
    {
        var index=E("Signatures",E("MaxSignId","s1"),E("Signature",new XAttribute("ID","s1"),new XAttribute("Type","Sign"),new XAttribute("BaseLoc","Descriptions/s1.xml")));
        return new OfdPackageBuilder()
            .AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.2"),new XAttribute("DocType","OFD"),
                E("DocBody",E("DocInfo",E("DocID","signature-extras263")),E("DocRoot","Doc/Document.xml"),E("Signatures","Signs/Index.xml")))))
            .AddXml("Doc/Document.xml",OfdXml.Document(E("Document",E("CommonData",E("MaxUnitID","100")),E("Pages"))))
            .AddXml("Signs/Index.xml",OfdXml.Document(index))
            .AddXml("Signs/Descriptions/s1.xml",OfdXml.Document(Description(extras,extend)))
            .AddPart("Signs/Values/s1.bin",[1,2,3]);
    }
    static OfdReader Open(OfdPackageBuilder builder){var stream=new MemoryStream();builder.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    static XElement Seal(params XElement[] children)=>OfdXml.Element("Seal",children.Cast<object>().ToArray());
    static void Summary()
    {
        var seal=Seal(new XElement(SealNs+"Info",new XAttribute("Code","A1"),new XElement(SealNs+"Name","印章")),
            new XElement(SealNs+"Image",new XAttribute("Page","1"),new XAttribute("Boundary","0 0 10 10")));
        var stamp=E("StampAnnot",new XAttribute("ID","7"),E("PageRef",new XAttribute("PageID","1"),new XAttribute("Boundary","1 2 3 4")));
        var parameters=E("Parameters",new XElement(SealNs+"Param",new XAttribute("Name","x"),"value"));
        var extend=E("ExtendData",new XAttribute("Version","2"),new XElement(ExtendNs+"Note","opaque"));
        using var reader=Open(Package([seal,stamp,parameters],extend));var report=reader.ReadSignatureDiagnostics();var node=report.Nodes.Single();
        Eq("Seal,StampAnnot,Parameters,Provider.ExtendData",string.Join(',',report.Nodes[0].ExtraSummaries.Select(s=>s.Field).Distinct()));
        Yes(node.ExtraSummaries.Count>=10);
        var sealRoot=node.ExtraSummaries.First(s=>s.Field=="Seal"&&s.Name=="Seal");Eq(OfdXml.Namespace.NamespaceName,sealRoot.Namespace);Eq(1,sealRoot.Depth);
        var info=node.ExtraSummaries.First(s=>s.Name=="Info");Eq(2,info.Depth);Eq(1,info.Attributes);Eq(2,node.ExtraSummaries.First(s=>s.Name=="Name").TextCharacters);
        Eq("TEST ONLY",node.ProviderName);Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);
        Yes(report.Issues.Any(i=>i.Code=="SIGNED_INFO_OPAQUE_FIELDS"));
        Eq("Seal,StampAnnot,Parameters,Provider.ExtendData",string.Join(',',node.ExtraSummaries.Select(s=>s.Field).Distinct()));
        Eq(true,reader.ReadSignatureMetadata()[0].Description.UninterpretedSignedInfoFields.Contains("Seal"));
    }
    static void Limits()
    {
        var deep=Seal();var current=deep;for(var i=0;i<8;i++){var next=new XElement(SealNs+("N"+i));current.Add(next);current=next;}Refuse(()=>{using var r=Open(Package([deep]));_=r.ReadSignatureDiagnostics();});
        var wide=Seal(Enumerable.Range(0,257).Select(i=>new XElement(SealNs+("E"+i))).ToArray());Refuse(()=>{using var r=Open(Package([wide]));_=r.ReadSignatureDiagnostics();});
        var manyAttributes=Seal(Enumerable.Range(0,65).Select(i=>new XAttribute("A"+i,i)).Aggregate(new XElement(SealNs+"Node"),(e,a)=>{e.Add(a);return e;}));Refuse(()=>{using var r=Open(Package([manyAttributes]));_=r.ReadSignatureDiagnostics();});
        Refuse(()=>{using var r=Open(Package([Seal(new XElement(SealNs+"Text",new string('字',4097)))]));_=r.ReadSignatureDiagnostics();});
        Refuse(()=>{using var r=Open(Package([Seal(new XElement(SealNs+"Long",new XAttribute("V",new string('x',20000))))]));_=r.ReadSignatureDiagnostics();});
    }
    static void Malformed()
    {
        var comment=OfdXml.Element("Seal");comment.Add(new XComment("comment"));Refuse(()=>{using var r=Open(Package([comment]));_=r.ReadSignatureDiagnostics();});
        var pi=OfdXml.Element("Seal");pi.Add(new XProcessingInstruction("pi","data"));Refuse(()=>{using var r=Open(Package([pi]));_=r.ReadSignatureDiagnostics();});
        var three=Enumerable.Range(0,3).Select(field=>new XElement(SealNs+("F"+field),Enumerable.Range(0,200).Select(i=>new XElement(SealNs+("N"+i))))).ToArray();
        Refuse(()=>{using var r=Open(Package(three));_=r.ReadSignatureDiagnostics();});
    }
    static void Integration()
    {
        var ext=E("ExtendData",new XAttribute("URL","https://invalid.example/NEVER-OPEN"),
            new XElement(ExtendNs+"Payload",new XAttribute("Ref","file:///DO-NOT-READ"),"secret-url-content"));
        using var reader=Open(Package([Seal(new XElement(SealNs+"Info","印章"))],ext));
        var report=reader.ReadSignatureDiagnostics();var node=report.Nodes.Single();
        var json=JsonSerializer.Serialize(node,new JsonSerializerOptions{Converters={new JsonStringEnumConverter()}});
        Yes(json.Contains("ExtraSummaries",StringComparison.Ordinal));
        Yes(!json.Contains("NEVER-OPEN",StringComparison.Ordinal)&&!json.Contains("DO-NOT-READ",StringComparison.Ordinal)&&!json.Contains("secret-url-content",StringComparison.Ordinal));
        Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);Eq(true,report.StructuralChecksCompleted);
        Yes(node.ExtraSummaries.Any(s=>s.Field=="Provider.ExtendData"));
        Eq(2,node.ExtraSummaries.Sum(s=>s.Attributes));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"signature-diagnostics");Directory.CreateDirectory(folder);
        var seal=Seal(new XElement(SealNs+"Info",new XAttribute("Code","SEAL-263"),new XElement(SealNs+"Label","中文签章")),
            new XElement(SealNs+"Image",new XAttribute("Page","1"),new XAttribute("Boundary","2 2 20 20")));
        var stamp=E("StampAnnot",new XAttribute("ID","9"),E("PageRef",new XAttribute("PageID","1"),new XAttribute("Boundary","5 5 10 10")));
        var parameters=E("Parameters",new XElement(SealNs+"Param",new XAttribute("Name","mode"),"opaque"));
        var extend=E("ExtendData",new XAttribute("Version","2"),new XElement(ExtendNs+"Note","URL-NOT-OPENED https://invalid.example/NEVER-OPEN"));
        Package([seal,stamp,parameters],extend).Write(Path.Combine(folder,"source-extra.ofd"),true);
        using var reader=Open(Package([seal,stamp,parameters],extend));var report=reader.ReadSignatureDiagnostics();
        File.WriteAllText(Path.Combine(folder,"extra-report.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true,Converters={new JsonStringEnumConverter()}}));
    }
}
