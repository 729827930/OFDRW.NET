using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using System.IO.Compression;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;
internal static class EightiethTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Signature References immutable basic Base64 and required XML fields",CoreReferences),
        ("Signature index types IDs namespace duplicates and budgets are bounded",Index),
        ("Signature descriptions preserve uninterpreted appearance without authenticating it",Descriptions),
        ("Signature metadata resolves declaration scope but never reads opaque payload CRC",Metadata),
        ("Raw SHA256 reference comparison detects byte changes and is never a signature verdict",Digests),
        ("Reference comparison refuses absent unsupported duplicate noncanonical and sensitive paths",Refusals),
        ("Reference input reservations and shared payload accounting enforce budgets",Budgets),
        ("Declared signature digest matches cannot bypass edit render or PDF signed refusals",SignedBoundaries)
    ];
    static XElement E(string n,params object[]v)=>OfdXml.Element(n,v);
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is IOException or InvalidDataException or NotSupportedException or ArgumentException or FormatException or System.Xml.XmlException){return;}throw new Exception("Expected refusal");}
    static OfdReader Open(OfdPackageBuilder b){var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m,leaveOpen:false);}
    static OfdSignatureReferences Refs(string? method="SHA-256",string path="/payload.bin",byte[]? expected=null)
    {return OfdSignatureReferences.Parse(E("References",method==null?null!:new XAttribute("CheckMethod",method),E("Reference",new XAttribute("FileRef",path),E("CheckValue",Convert.ToBase64String(expected??SHA256.HashData("abc"u8))))));}
    static OfdPackageBuilder Base()
    {var f=new FixedDocumentBuilder(new("digest80"),new(0,0,30,40));f.AddPage();var b=f.BuildPackage();b.AddPart("payload.bin","abc"u8.ToArray());b.AddPart("literal.xml","<a x=\"1\">中文</a>"u8.ToArray());return b;}
    static XElement Description(OfdSignatureReferences refs)=>E("Signature",E("SignedInfo",E("Provider",new XAttribute("ProviderName","TEST ONLY")),E("SignatureMethod","not implemented"),refs.ToXml()),E("SignedValue","NOT-A-SIGNATURE.txt"));
    static OfdPackageBuilder Declared(string method="SHA-256",string? relative=null,string location="Sign_0/Signature.xml",string? refPath=null)
    {
        using var source=Open(Base());var result=new OfdPackageBuilder();foreach(var part in source.Parts)
        {
            var data=source.ReadPart(part);if(part=="OFD.xml"){var root=source.Root.ToXml();root.Root!.Elements().Single().Add(E("Signatures","Doc_0/Signs/Signatures.xml"));data=OfdXml.Serialize(root);}result.AddPart(part,data);
        }
        result.AddXml("Doc_0/Signs/Signatures.xml",OfdXml.Document(E("Signatures",E("MaxSignId","s1"),E("Signature",new XAttribute("ID","s1"),new XAttribute("Type","Sign"),new XAttribute("BaseLoc",location),relative==null?null!:new XAttribute("Relative",relative)))));
        result.AddXml("Doc_0/Signs/Sign_0/Signature.xml",OfdXml.Document(Description(Refs(method,refPath??"/payload.bin"))));result.AddPart("Doc_0/Signs/Sign_0/NOT-A-SIGNATURE.txt","NOT A CRYPTOGRAPHIC SIGNATURE; TEST ONLY"u8.ToArray());return result;
    }
    static void CoreReferences()
    {
        var raw=Refs().ToXml();var v=OfdSignatureReferences.Parse(raw);raw.RemoveNodes();v.ToXml().RemoveNodes();Eq(1,v.References.Count);Eq("/payload.bin",v.References[0].FileRef);Eq(true,v.CheckMethod=="SHA-256");
        Eq("YWJj",OfdSignatureReferences.Parse(E("References",E("Reference",new XAttribute("FileRef","/x"),E("CheckValue"," YWJj \n")))).References[0].CheckValueBase64);
        Eq("YQ==",OfdSignatureReferences.Parse(E("References",E("Reference",new XAttribute("FileRef","/x"),E("CheckValue","YQ")))).References[0].CheckValueBase64);
        foreach(var text in new[]{"","Y","YW Jj","YQ=","YQ===","YQ==\u00a0","_A=="})Refuse(()=>OfdSignatureReferences.Parse(E("References",E("Reference",new XAttribute("FileRef","/x"),E("CheckValue",text)))));
        Refuse(()=>OfdSignatureReferences.Parse(E("References")));Refuse(()=>Refs(path:"relative"));Refuse(()=>OfdSignatureReferences.Parse(E("References",E("Reference",new XAttribute("FileRef","/x"),E("CheckValue","YQ=="),E("CheckValue","YQ==")))));
    }
    static void Index()
    {
        XElement Entry(string id,string? type=null)=>E("Signature",new XAttribute("ID",id),new XAttribute("BaseLoc","Sign_0/Signature.xml"),type==null?null!:new XAttribute("Type",type));
        var index=OfdSignatureIndex.Parse(E("Signatures",Entry("s1")));Eq(OfdSignatureType.Seal,index.Entries[0].Type);
        foreach(var type in new[]{" Sign ","ſİgn"})Eq(OfdSignatureType.Sign,OfdSignatureIndex.Parse(E("Signatures",Entry("s1",type))).Entries[0].Type);
        Refuse(()=>OfdSignatureIndex.Parse(E("Signatures",Entry("s 1"))));Refuse(()=>OfdSignatureIndex.Parse(new XElement("Signatures")));
        Refuse(()=>OfdSignatureIndex.Parse(E("Signatures",Entry("s1"),Entry("s1"))));Refuse(()=>OfdSignatureIndex.Parse(E("Signatures",Entry("s1"),Entry("s2")),1));
    }
    static void Descriptions()
    {
        var raw=Description(Refs());raw.Element(OfdXml.Namespace+"SignedInfo")!.Add(E("StampAnnot",new XAttribute("Uninterpreted","yes")),E("Seal",E("BaseLoc","not-opened.data")));var d=OfdSignatureDescription.Parse(raw);Eq(2,d.UninterpretedSignedInfoFields.Count);Eq("TEST ONLY",d.ProviderName);Eq("NOT-A-SIGNATURE.txt",d.SignedValue);raw.RemoveNodes();Eq(2,d.ToXml().Elements().Count());
        Refuse(()=>OfdSignatureDescription.Parse(E("Signature",E("SignedInfo"))));var duplicate=Description(Refs());duplicate.Add(E("SignedValue","again"));Refuse(()=>OfdSignatureDescription.Parse(duplicate));
    }
    static void Metadata()
    {
        using var a=Open(Declared());var m=a.ReadSignatureMetadata();Eq(1,m.Count);Eq("Doc_0/Signs/Sign_0/Signature.xml",m[0].DescriptionPart);Eq("Doc_0/Signs/Sign_0/NOT-A-SIGNATURE.txt",m[0].SignedValuePart);Eq(1,m[0].Description.References.References.Count);
        // Deliberately corrupt ONLY the opaque test payload while preserving its
        // declared CRC. Metadata and body digests succeed; reading payload fails.
        using var zipBytes=new MemoryStream();using(var zip=new ZipArchive(zipBytes,ZipArchiveMode.Create,true))foreach(var part in a.Parts){var entry=zip.CreateEntry(part,CompressionLevel.NoCompression);using var output=entry.Open();output.Write(a.ReadPart(part));}
        var corrupted=zipBytes.ToArray();var marker="NOT A CRYPTOGRAPHIC SIGNATURE; TEST ONLY"u8;var offset=corrupted.AsSpan().IndexOf(marker);if(offset<0)throw new Exception("Stored opaque marker missing");corrupted[offset]^=1;
        using var stream=new MemoryStream(corrupted,false);using var badOpaque=OfdReader.Open(stream);Eq(1,badOpaque.ReadSignatureMetadata().Count);Eq(true,ReferenceDigestComparer.CompareDeclaredSignatureReferences(badOpaque).AllListedDigestsMatch);Refuse(()=>badOpaque.ReadPart(m[0].SignedValuePart));
        using var alias=Open(Declared(location:"Sign_0/../Sign_0/Signature.xml"));Eq(m[0].DescriptionPart,alias.ReadSignatureMetadata()[0].DescriptionPart);Refuse(()=>a.ReadSignatureMetadata(limits:new(MaxXmlBytes:1)));using var escaped=Open(Declared(location:"../../../../outside.xml"));Refuse(()=>escaped.ReadSignatureMetadata());
    }
    static void Digests()
    {
        using var r=Open(Base());var report=ReferenceDigestComparer.CompareManifest(r,Refs());Eq(true,report.AllListedDigestsMatch);Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);Eq("ungWv48Bz+pBQUDeXa4iI7ADYaOWF3qctBD/YfIAFa0=",report.Results[0].ActualBase64);Eq(3L,report.UniqueBytes);
        Eq(false,ReferenceDigestComparer.CompareManifest(r,Refs(expected:SHA256.HashData("abd"u8))).AllListedDigestsMatch);
        var expected=SHA256.HashData("<a x='1'>中文</a>"u8);Eq(false,ReferenceDigestComparer.CompareManifest(r,Refs(path:"/literal.xml",expected:expected)).AllListedDigestsMatch);Eq(true,ReferenceDigestComparer.CompareManifest(r,Refs(path:"/literal.xml",expected:SHA256.HashData(r.ReadPart("literal.xml")))).AllListedDigestsMatch);
    }
    static void Refusals()
    {
        using var r=Open(Base());foreach(var method in new string?[]{null,"1.2.156.10197.1.401","MD5","SHA1","sha256"," SHA256 "})Refuse(()=>ReferenceDigestComparer.CompareManifest(r,Refs(method)));
        Refuse(()=>ReferenceDigestComparer.CompareManifest(r,Refs(path:"/x/../payload.bin")));Refuse(()=>ReferenceDigestComparer.CompareManifest(r,Refs(path:"/missing")));Refuse(()=>ReferenceDigestComparer.CompareManifest(r,Refs(path:"/key.pem")));Refuse(()=>ReferenceDigestComparer.CompareManifest(r,Refs(expected:[1])));
        var dup=Refs().ToXml();dup.Add(new XElement(dup.Elements().Single()));Refuse(()=>ReferenceDigestComparer.CompareManifest(r,OfdSignatureReferences.Parse(dup)));using var signed=Open(Declared());Refuse(()=>ReferenceDigestComparer.CompareManifest(signed,Refs()));using var rel=Open(Declared(relative:"s0"));Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(rel));using var opaque=Open(Declared(refPath:"/Doc_0/Signs/Sign_0/NOT-A-SIGNATURE.txt"));Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(opaque));Refuse(()=>ReferenceDigestComparer.CompareDeclaredSignatureReferences(r));
    }
    static void Budgets()
    {
        using var r=Open(Base());Refuse(()=>ReferenceDigestComparer.CompareManifest(r,Refs(),new(MaxPartBytes:2)));Refuse(()=>ReferenceDigestComparer.CompareManifest(r,Refs(),new(MaxUniqueBytes:2)));Refuse(()=>ReferenceDigestComparer.CompareManifest(r,Refs(),new(MaxWorkBytes:2)));
        var xml=Refs().ToXml();xml.Add(E("Reference",new XAttribute("FileRef","/literal.xml"),E("CheckValue",Convert.ToBase64String(SHA256.HashData(r.ReadPart("literal.xml"))))));var refs=OfdSignatureReferences.Parse(xml);Refuse(()=>ReferenceDigestComparer.CompareManifest(r,refs,new(MaxReferences:1)));
    }
    static void SignedBoundaries()
    {
        using var r=Open(Declared());var report=ReferenceDigestComparer.CompareDeclaredSignatureReferences(r);Eq(true,report.AllListedDigestsMatch);Eq("NOT_VERIFIED",report.CryptographicSignatureStatus);Refuse(()=>new OfdEditor(r));Refuse(()=>PageRasterizer.Render(r,1,30,40));Refuse(()=>PdfExporter.Build(r));Refuse(()=>new OfdPermissionsEditor(r));Refuse(()=>new OfdViewPreferencesEditor(r));
    }
}
