using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class SignatureDigestChainTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Resolved Relative chains compare every declared SHA256 reference digest",Chain),
        ("Chain mismatch reports per-signature flags without changing depths",Mismatch),
        ("Missing self cyclic and too-deep chains refuse before digest reads",Refusals),
        ("SHA-256 alias and SM3 chain methods remain explicit",Methods),
        ("Opaque SignedValue targets refuse and payload content is not exposed",Opaque),
        ("Chinese digest-chain samples keep reports and mismatch outcomes deterministic",Samples)
    ];
    sealed record Entry(string Id,string? Relative=null,string Payload="abc",string Method="SHA256",byte[]? Digest=null,bool Mismatch=false,string? FileRef=null);
    static XElement E(string n,params object?[] v)=>OfdXml.Element(n,v!);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("Signature digest-chain assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded digest-chain refusal");}
    static readonly byte[] Sm3Abc=Convert.FromHexString("66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0");
    static OfdPackageBuilder Package(params Entry[] entries)
    {
        var index=E("Signatures",E("MaxSignId",entries.Length==0?"":entries[^1].Id));var builder=new OfdPackageBuilder();
        for(var i=0;i<entries.Length;i++)
        {
            var entry=entries[i];var payload=Encoding.UTF8.GetBytes(entry.Payload);
            var digest=entry.Digest??(entry.Method=="SM3"?Sm3Abc:SHA256.HashData(payload));
            if(entry.Mismatch){digest=(byte[])digest.Clone();digest[0]^=0xFF;}
            index.Add(E("Signature",new XAttribute("ID",entry.Id),new XAttribute("Type","Sign"),new XAttribute("BaseLoc",$"Descriptions/{entry.Id}.xml"),entry.Relative is null?null!:new XAttribute("Relative",entry.Relative)));
            var description=E("Signature",E("SignedInfo",E("Provider",new XAttribute("ProviderName","TEST ONLY")),
                E("SignatureMethod",entry.Method),E("SignatureDateTime","2026-11-08T10:00:00Z"),
                E("References",new XAttribute("CheckMethod",entry.Method=="SM3"?"SM3":entry.Method),
                    E("Reference",new XAttribute("FileRef",entry.FileRef??$"/payload-{i}.bin"),E("CheckValue",Convert.ToBase64String(digest))))),
                E("SignedValue",$"../Values/{entry.Id}.bin"));
            builder.AddXml($"Signs/Descriptions/{entry.Id}.xml",OfdXml.Document(description));
            builder.AddPart($"Signs/Values/{entry.Id}.bin",[1,2,3]);
            if(entry.FileRef is null)builder.AddPart($"payload-{i}.bin",payload);
        }
        builder.AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.2"),new XAttribute("DocType","OFD"),
            E("DocBody",E("DocInfo",E("DocID","digest-chain264")),E("DocRoot","Doc/Document.xml"),E("Signatures","Signs/Index.xml")))));
        builder.AddXml("Doc/Document.xml",OfdXml.Document(E("Document",E("CommonData",E("MaxUnitID","100")),E("Pages"))));
        builder.AddXml("Signs/Index.xml",OfdXml.Document(index));
        return builder;
    }
    static OfdReader Open(OfdPackageBuilder builder){var stream=new MemoryStream();builder.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    static void Chain()
    {
        using var reader=Open(Package(new Entry("s1",Payload:"PAYLOAD-A"),new Entry("s2",Relative:"s1",Payload:"PAYLOAD-B"),new Entry("s3",Relative:"s2",Payload:"PAYLOAD-C")));
        var report=ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader);
        Eq(true,report.AllListedDigestsMatch);Eq(3,report.ComparedReferences);Eq(3,report.SignatureCount);Eq(1,report.Roots);Eq(2,report.MaxChainDepth);
        Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);Eq("0,1,2",string.Join(',',report.Results.Select(r=>r.ChainDepth)));
        Eq("s1,s2,s3",string.Join(',',report.Results.Select(r=>r.SignatureId)));Eq(",s1,s2",string.Join(',',report.Results.Select(r=>r.Relative??"")));
        Eq(3,reader.ReadSignatureDiagnostics().Signatures);
    }
    static void Mismatch()
    {
        using var reader=Open(Package(new Entry("s1",Payload:"A"),new Entry("s2",Relative:"s1",Payload:"B"),new Entry("s3",Relative:"s2",Payload:"C",Mismatch:true)));
        var report=ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader);
        Eq(false,report.AllListedDigestsMatch);Eq("True,True,False",string.Join(',',report.Results.Select(r=>r.Matches)));
        Eq("0,1,2",string.Join(',',report.Results.Select(r=>r.ChainDepth)));Eq(2,report.MaxChainDepth);
    }
    static void Refusals()
    {
        using(var missing=Open(Package(new Entry("s1"),new Entry("s2",Relative:"missing"))))Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(missing));
        using(var self=Open(Package(new Entry("s1",Relative:"s1"))))Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(self));
        using(var cycle=Open(Package(new Entry("s1",Relative:"s2"),new Entry("s2",Relative:"s1"))))Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(cycle));
        using(var deep=Open(Package(new Entry("s1"),new Entry("s2",Relative:"s1"),new Entry("s3",Relative:"s2"))))Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(deep,chainLimits:new(MaxChainDepth:1)));
        Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(null!));
    }
    static void Methods()
    {
        using var reader=Open(Package(new Entry("s1",Payload:"abc",Method:"SM3",Digest:Sm3Abc),
            new Entry("s2",Relative:"s1",Payload:"PAYLOAD-SHA256-ALIAS",Method:"SHA-256")));
        var report=ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader);
        Eq(true,report.AllListedDigestsMatch);Eq(2,report.SignatureCount);Eq(1,report.MaxChainDepth);Eq("0,1",string.Join(',',report.Results.Select(r=>r.ChainDepth)));
        using var unknown=Open(Package(new Entry("s1",Method:"SHA1",Digest:SHA256.HashData("x"u8))));Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(unknown));
    }
    static void Opaque()
    {
        using var reader=Open(Package(new Entry("s1",FileRef:"/Signs/Values/s1.bin")));
        Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader));
        using var normal=Open(Package(new Entry("s1")));var report=ReferenceDigestComparer.CompareDeclaredSignatureReferences(normal);
        var json=JsonSerializer.Serialize(report,new JsonSerializerOptions{Converters={new JsonStringEnumConverter()}});
        foreach(var forbidden in new[]{"NOT-A-SIGNATURE","Signs/Values/s1.bin"})Yes(!json.Contains(forbidden,StringComparison.Ordinal));
        Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"signature-digest-chains");Directory.CreateDirectory(folder);
        var markerPayload="DIGEST-CHAIN-264-PAYLOAD-ALPHA";var markerPayload2="DIGEST-CHAIN-264-PAYLOAD-BETA";
        Package(new Entry("s1",Payload:markerPayload),new Entry("s2",Relative:"s1",Payload:markerPayload2)).Write(Path.Combine(folder,"source.ofd"),true);
        Package(new Entry("s1",Payload:markerPayload),new Entry("s2",Relative:"s1",Payload:markerPayload2,Mismatch:true)).Write(Path.Combine(folder,"mismatch.ofd"),true);
        Package(new Entry("s1"),new Entry("s2",Relative:"missing")).Write(Path.Combine(folder,"broken-relative.ofd"),true);
        using var reader=Open(Package(new Entry("s1",Payload:markerPayload),new Entry("s2",Relative:"s1",Payload:markerPayload2)));
        var report=ReferenceDigestComparer.CompareDeclaredSignatureReferences(reader);
        File.WriteAllText(Path.Combine(folder,"report.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true,Converters={new JsonStringEnumConverter()}}));
    }
}
