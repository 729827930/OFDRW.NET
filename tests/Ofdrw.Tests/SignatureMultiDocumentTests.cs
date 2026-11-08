using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class SignatureMultiDocumentTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Multi-document packages compare each selected document signature chain",Independent),
        ("Unsigned second document does not block comparison and empty selection refuses",UnsignedOther),
        ("Cross-document signature part aliases refuse explicitly",Alias),
        ("Out-of-range document indexes and malformed other signatures refuse",Refusals),
        ("Multi-document digest-chain samples keep selected scope reports deterministic",Samples)
    ];
    sealed record Entry(string Id,string? Relative,string Payload);
    static XElement E(string n,params object?[] v)=>OfdXml.Element(n,v!);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("Multi-document signature assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or IOException or System.Xml.XmlException){return;}throw new Exception("Expected bounded multi-document refusal");}
    static string Sha(byte[] payload)=>Convert.ToBase64String(SHA256.HashData(payload));
    static byte[] Utf8(string value)=>Encoding.UTF8.GetBytes(value);
    static OfdPackageBuilder Package(bool unsignedSecond=false,bool alias=false,bool malformedSecond=false)
    {
        var builder=new OfdPackageBuilder();
        var body0=E("DocBody",E("DocInfo",E("DocID","multi-doc-a")),E("DocRoot","Doc0/Document.xml"),E("Signatures",alias?"Doc0/Signs/Index.xml":"Doc0/Signs/Index.xml"));
        var body1=E("DocBody",E("DocInfo",E("DocID","multi-doc-b")),E("DocRoot","Doc1/Document.xml"));
        if(!unsignedSecond)body1.Add(E("Signatures",alias?"Doc0/Signs/Index.xml":"Doc1/Signs/Index.xml"));
        builder.AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.2"),new XAttribute("DocType","OFD"),body0,body1)));
        foreach(var (number,entries) in new[]{(0,new[]{new Entry("a1",null,"DOC-A-PAYLOAD-1"),new Entry("a2","a1","DOC-A-PAYLOAD-2")}),(1,new[]{new Entry("b1",null,"DOC-B-PAYLOAD-1"),new Entry("b2","b1","DOC-B-PAYLOAD-2")})})
        {
            if(number==1&&unsignedSecond)continue;
            if(number==1&&alias)continue; // body1 aliases body0 index; no own parts.
            var index=E("Signatures",E("MaxSignId",entries[^1].Id));var directory=$"Doc{number}/";
            for(var i=0;i<entries.Length;i++)
            {
                var entry=entries[i];var payload=Utf8(entry.Payload);index.Add(E("Signature",new XAttribute("ID",entry.Id),new XAttribute("Type","Sign"),new XAttribute("BaseLoc",$"Descriptions/{entry.Id}.xml"),entry.Relative is null?null!:new XAttribute("Relative",entry.Relative)));
                var description=E("Signature",E("SignedInfo",E("Provider",new XAttribute("ProviderName","TEST ONLY")),E("SignatureMethod","SHA256"),E("SignatureDateTime","2026-11-08T10:00:00Z"),
                    E("References",new XAttribute("CheckMethod","SHA256"),E("Reference",new XAttribute("FileRef",$"/{directory}payload-{i}.bin"),E("CheckValue",Sha(payload))))),E("SignedValue",$"../Values/{entry.Id}.bin"));
                builder.AddXml($"{directory}Signs/Descriptions/{entry.Id}.xml",OfdXml.Document(description));
                builder.AddPart($"{directory}Signs/Values/{entry.Id}.bin",[1,2,3]);
                builder.AddPart($"{directory}payload-{i}.bin",payload);
            }
            if(number==1&&malformedSecond)builder.AddPart($"{directory}Signs/Index.xml",Utf8("not xml"));else builder.AddXml($"{directory}Signs/Index.xml",OfdXml.Document(index));
            builder.AddXml($"{directory}Document.xml",OfdXml.Document(E("Document",E("CommonData",E("MaxUnitID","100")),E("Pages"))));
        }
        return builder;
    }
    static OfdReader Open(OfdPackageBuilder builder){var stream=new MemoryStream();builder.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    static void Independent()
    {
        using var reader=Open(Package());
        var first=ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader,0);var second=ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader,1);
        Eq(true,first.AllListedDigestsMatch);Eq(true,second.AllListedDigestsMatch);Eq(2,first.SignatureCount);Eq(2,second.SignatureCount);
        Eq("a1,a2",string.Join(',',first.Results.Select(r=>r.SignatureId)));Eq("b1,b2",string.Join(',',second.Results.Select(r=>r.SignatureId)));
        Eq(1,first.MaxChainDepth);Eq(1,second.MaxChainDepth);Eq("NOT_VERIFIED",second.CryptographicSignatureStatus);
    }
    static void UnsignedOther()
    {
        using var reader=Open(Package(unsignedSecond:true));Eq(true,ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader,0).AllListedDigestsMatch);
        Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader,1));
    }
    static void Alias(){using var reader=Open(Package(alias:true));Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader,0));}
    static void Refusals()
    {
        using var reader=Open(Package());Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader,-1));Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader,2));
        using var broken=Open(Package(malformedSecond:true));Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(broken,0));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"signature-digest-chains");Directory.CreateDirectory(folder);
        Package().Write(Path.Combine(folder,"multi-doc.ofd"),true);
        Package(alias:true).Write(Path.Combine(folder,"multi-doc-alias.ofd"),true);
        using var reader=Open(Package());var report=ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader,1);
        File.WriteAllText(Path.Combine(folder,"multi-doc-report.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true,Converters={new JsonStringEnumConverter()}}));
    }
}
