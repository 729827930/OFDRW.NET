using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

internal static class SignatureDiagnosticsTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Resolved Relative signature chains report depths roots and no signature verdict",Chain),
        ("Branching Relative bases produce multiple children without cycles",Branch),
        ("Undeclared optional metadata and empty declared SignedValue warn",Warnings),
        ("Missing self cyclic and too-deep Relative chains refuse explicitly",Refusals),
        ("Opaque SignedValue payloads are represented by declared length only",Opaque),
        ("Chinese signature declaration samples keep chain diagnostics and refusals deterministic",Samples)
    ];
    sealed record Entry(string Id,string? Relative=null,string? Type="Sign",string? Method="SM3",string? Date="2026-11-08T10:00:00Z",string? CheckMethod="SM3",bool Opaque=false,byte[]? Value=null);
    static XElement E(string n,params object?[] v)=>OfdXml.Element(n,v!);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("Signature diagnostics assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded signature-diagnostic refusal");}
    static OfdPackageBuilder Package(params Entry[] entries)
    {
        var index=E("Signatures",E("MaxSignId",entries.Length==0?"":entries[^1].Id));
        var builder=new OfdPackageBuilder();
        foreach(var entry in entries)
        {
            index.Add(E("Signature",new XAttribute("ID",entry.Id),entry.Type is null?null!:new XAttribute("Type",entry.Type),
                new XAttribute("BaseLoc",$"Descriptions/{entry.Id}.xml"),entry.Relative is null?null!:new XAttribute("Relative",entry.Relative)));
            var description=E("Signature",
                E("SignedInfo",E("Provider",new XAttribute("ProviderName","TEST ONLY")),
                    entry.Method is null?null!:E("SignatureMethod",entry.Method),entry.Date is null?null!:E("SignatureDateTime",entry.Date),
                    E("References",entry.CheckMethod is null?null!:new XAttribute("CheckMethod",entry.CheckMethod),
                        E("Reference",new XAttribute("FileRef","/Doc/Document.xml"),E("CheckValue",Convert.ToBase64String(new byte[32])))),
                    entry.Opaque?E("Seal",new XAttribute("BaseLoc","not-opened.data")):null),
                E("SignedValue",$"../Values/{entry.Id}.bin"));
            builder.AddXml($"Signs/Descriptions/{entry.Id}.xml",OfdXml.Document(description));
            builder.AddPart($"Signs/Values/{entry.Id}.bin",entry.Value??[1,2,3]);
        }
        builder.AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.2"),new XAttribute("DocType","OFD"),
            E("DocBody",E("DocInfo",E("DocID","signature-diagnostics262")),E("DocRoot","Doc/Document.xml"),E("Signatures","Signs/Index.xml")))));
        builder.AddXml("Doc/Document.xml",OfdXml.Document(E("Document",E("CommonData",E("MaxUnitID","100")),E("Pages"))));
        builder.AddXml("Signs/Index.xml",OfdXml.Document(index));
        return builder;
    }
    static OfdReader Open(OfdPackageBuilder builder){var stream=new MemoryStream();builder.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    static void Chain()
    {
        var marker=Encoding.ASCII.GetBytes("OPAQUE-SIGNED-VALUE-262");
        using var reader=Open(Package(new Entry("s1",Value:marker),new Entry("s2",Relative:"s1",Value:marker),new Entry("s3",Relative:"s2",Type:"Seal",Value:marker)));
        var report=reader.ReadSignatureDiagnostics();
        Eq(3,report.Signatures);Eq(1,report.Roots);Eq(2,report.MaxChainDepth);Eq(true,report.StructuralChecksCompleted);Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);
        Yes(report.Scope.Contains("no SignedValue",StringComparison.Ordinal));Eq(1,report.DocumentNumber);
        Eq("s1,s2,s3",string.Join(',',report.Nodes.Select(n=>n.Id)));Eq("0,1,2",string.Join(',',report.Nodes.Select(n=>n.ChainDepth)));
        Eq(",s1,s2",string.Join(',',report.Nodes.Select(n=>n.BaseId??"")));Eq("Sign,Sign,Seal",string.Join(',',report.Nodes.Select(n=>n.Type)));
        Eq(0,report.Issues.Count);Eq(3,reader.ReadSignatureMetadata().Count);
    }
    static void Branch(){using var reader=Open(Package(new Entry("s1"),new Entry("s2",Relative:"s1"),new Entry("s3",Relative:"s1")));var report=reader.ReadSignatureDiagnostics();Eq(1,report.Roots);Eq(1,report.MaxChainDepth);Eq("0,1,1",string.Join(',',report.Nodes.Select(n=>n.ChainDepth)));Eq(3,report.Signatures);}
    static void Warnings()
    {
        using var reader=Open(Package(new Entry("s1",Method:null,Date:null,CheckMethod:null,Opaque:true,Value:[]),new Entry("s2",Date:"not-a-date")));
        var report=reader.ReadSignatureDiagnostics();var codes=report.Issues.Select(i=>i.Code).ToHashSet(StringComparer.Ordinal);
        foreach(var code in new[]{"SIGNATURE_METHOD_UNDECLARED","SIGNATURE_DATE_UNDECLARED","DIGEST_METHOD_UNDECLARED","SIGNED_VALUE_EMPTY","SIGNED_INFO_OPAQUE_FIELDS","SIGNATURE_DATE_UNPARSEABLE"})Yes(codes.Contains(code));
        Eq(2,report.Signatures);Eq(true,report.StructuralChecksCompleted);Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);
        Yes(report.Issues.All(i=>i.Severity is SignatureDiagnosticSeverity.Warning or SignatureDiagnosticSeverity.Information));
    }
    static void Refusals()
    {
        using var reader=Open(Package(new Entry("s1"),new Entry("s2")));
        Refuse(()=>reader.ReadSignatureDiagnostics(limits:new(MaxChainDepth:0)));
        using(var missing=Open(Package(new Entry("s1"),new Entry("s2",Relative:"missing"))))Refuse(()=>missing.ReadSignatureDiagnostics());
        using(var self=Open(Package(new Entry("s1",Relative:"s1"))))Refuse(()=>self.ReadSignatureDiagnostics());
        using(var cycle=Open(Package(new Entry("s1",Relative:"s2"),new Entry("s2",Relative:"s1"))))Refuse(()=>cycle.ReadSignatureDiagnostics());
        using(var deep=Open(Package(new Entry("s1"),new Entry("s2",Relative:"s1"),new Entry("s3",Relative:"s2"))))Refuse(()=>deep.ReadSignatureDiagnostics(limits:new(MaxChainDepth:1)));
        using(var alias=Open(Package(new Entry("s1"),new Entry("s2",Relative:"s1")))){Eq(2,alias.ReadSignatureMetadata().Count);}
        var unsigned=new OfdPackageBuilder().AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.2"),new XAttribute("DocType","OFD"),
            E("DocBody",E("DocInfo",E("DocID","unsigned262")),E("DocRoot","Doc/Document.xml"))))).AddXml("Doc/Document.xml",OfdXml.Document(E("Document",E("CommonData",E("MaxUnitID","1")),E("Pages"))));
        using var plain=Open(unsigned);var report=plain.ReadSignatureDiagnostics();Eq(0,report.Signatures);Eq(true,report.StructuralChecksCompleted);Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);
    }
    static void Opaque()
    {
        var payload=new byte[]{0x30,0x82,0x01,0x0a,0x06,0x09,0x2a,0x86,0x48,0x86,0xf7,0x0d,0x01,0x07,0x02}; // DER-like prefix, not interpreted
        using var reader=Open(Package(new Entry("s1",Value:payload)));var report=reader.ReadSignatureDiagnostics();
        Eq(1,report.Signatures);Eq(payload.Length,report.Nodes[0].SignedValueDeclaredBytes);Eq("SM3",report.Nodes[0].SignatureMethod);
        Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);Yes(report.Issues.All(i=>i.Code!="SIGNED_VALUE_EMPTY"));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"signature-diagnostics");Directory.CreateDirectory(folder);
        var marker=Encoding.ASCII.GetBytes("OPAQUE-SIGNED-VALUE-262");
        Package(new Entry("s1",Value:marker),new Entry("s2",Relative:"s1",Value:marker),new Entry("s3",Relative:"s2",Type:"Seal",Value:marker)).Write(Path.Combine(folder,"source.ofd"),true);
        Package(new Entry("s1"),new Entry("s2",Relative:"missing")).Write(Path.Combine(folder,"broken-relative.ofd"),true);
        using var reader=Open(Package(new Entry("s1",Value:marker),new Entry("s2",Relative:"s1",Value:marker),new Entry("s3",Relative:"s2",Type:"Seal",Value:marker)));
        var report=reader.ReadSignatureDiagnostics();
        File.WriteAllText(Path.Combine(folder,"report.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true,Converters={new JsonStringEnumConverter()}}));
    }
}
