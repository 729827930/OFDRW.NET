using System.Text;
using System.Xml.Linq;
using System.IO.Compression;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

internal static class NinetyEighthTests
{
    internal static readonly (string,Action)[] Cases =
    [
        ("Archive image magic matches pinned prefixes and four-byte minimum", Magic),
        ("Archive magic is distinct from real image validity and missing image errors", Scope),
        ("Archive image cache charges unique parts not aliases or shared payload hashes", Cache),
        ("Archive image budgets are exact and one byte or part short refuses", Budgets),
        ("Archive image CRC errors fail instead of unrecognized warnings", Crc),
        ("Archive color types match ASCII-trimmed Gray RGB CMYK and refuse missing", Colors),
        ("Archive Profile attribute INFO is distinct from warnings and never opened", Profiles),
        ("Archive new rules retain ABI enums shared XML limits and sensitive path refusal", Boundaries)
    ];
    private static XElement E(string n,params object[] x)=>OfdXml.Element(n,x);
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or IOException or ArgumentException or NotSupportedException){return;}throw new Exception("Expected refusal");}
    private static OfdPackageBuilder Package(XElement resource)=>new OfdPackageBuilder().AddXml("OFD.xml",OfdXml.Document(E("OFD",new XAttribute("Version","1.0"),new XAttribute("DocType","OFD-A"),E("DocBody",E("DocInfo",E("DocID","archive98")),E("DocRoot","Doc/Document.xml"))))).AddXml("Doc/Document.xml",OfdXml.Document(E("Document",E("CommonData",E("PublicRes","Meta/Res.xml"))))).AddXml("Doc/Meta/Res.xml",OfdXml.Document(resource));
    private static OfdReader Open(OfdPackageBuilder b){var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m,leaveOpen:false);}
    private static ArchivePreflightReport Check(OfdPackageBuilder b,string[]? selected=null,ArchiveCheckLimits? limits=null){using var r=Open(b);return OfdArchivePreflight.Check(r,selected??OfdArchivePreflight.SupportedRules.Where(id=>id is not "EXTERNAL_RESOURCE" and not "CLIP_AREA" and not "RESOURCE_PLACEMENT" and not "IMAGE_RESOURCE_REG" and not "TEXT_SIZE" and not "TEXT_HSCALE" and not "IMAGE_INTERPOLATE" and not "PAGEBLOCK_DEPTH" and not "REFERENCE_CLOSURE").ToArray(),limits);}
    private static XElement Media(string id,string path)=>E("MultiMedia",new XAttribute("ID",id),new XAttribute("Type","Image"),new XAttribute("Format","UNTRUSTED"),E("MediaFile",path));
    private static OfdPackageBuilder Images(params(string Path,byte[] Data)[] images){var res=E("Res",new XAttribute("BaseLoc","../Assets"),E("MultiMedias",images.Select((v,i)=>Media((i+1).ToString(),v.Path))));var b=Package(res);foreach(var row in images)b.AddPart("Doc/Assets/"+row.Path,row.Data);return b;}
    private static ArchiveRuleResult Rule(ArchivePreflightReport r,string id)=>r.Rules.Single(x=>x.Rule==id);
    private static void Magic()
    {
        foreach(var row in new(string? Format,byte[] Data)[]{("PNG",[137,80,78,71]),("JPEG",[255,216,255,0]),("BMP",[66,77,0,0]),("JBIG2",[151,74,66,50]),("TIFF",[73,73,42,0]),("TIFF",[77,77,0,42]),(null,[]),(null,[66,77]),(null,[255,216,255]),(null,[0,0,0,12,106,80,32,32,13,10,135,10]),(null,"GIF89a"u8.ToArray())})
        {var r=Check(Images(("misleading.bin",row.Data)));Eq(row.Format,r.ImageObservations.Single().DetectedFormat);Eq(row.Format is null?ArchiveRuleStatus.Warning:ArchiveRuleStatus.Passed,Rule(r,"IMAGE_FORMAT").Status);Eq(1,r.Usage.ImageParts);Eq((long)row.Data.Length,r.Usage.ImageBytesReserved);Eq(Math.Min(12,row.Data.Length),r.Usage.HeaderBytesInspected);Eq(true,r.SelectedRulesPassed);Eq(false,r.FullConformanceChecked);Eq("NOT_VERIFIED",r.CryptographicSignatureStatus);}
    }
    private static void Scope(){var r=Check(Images(("not-a-valid-png.bin",new byte[]{137,80,78,71})));Eq(ArchiveRuleStatus.Passed,Rule(r,"IMAGE_FORMAT").Status);var missing=Package(E("Res",E("MultiMedias",Media("1","missing.png"))));Eq(ArchiveRuleStatus.Violated,Rule(Check(missing),"IMAGE_FORMAT").Status);Eq(0,Check(missing).Usage.ImageParts);var noFile=Package(E("Res",E("MultiMedias",E("MultiMedia",new XAttribute("ID","2")))));Eq(true,Check(noFile).SelectedRulesPassed);}
    private static void Cache(){var b=Package(E("Res",new XAttribute("BaseLoc","../Assets"),E("MultiMedias",Media("1","x.bin"),Media("2","./x.bin"),Media("3","y.bin")))).AddPart("Doc/Assets/x.bin",new byte[]{137,80,78,71}).AddPart("Doc/Assets/y.bin",new byte[]{137,80,78,71});var r=Check(b);Eq(2,r.Usage.ImageParts);Eq(8L,r.Usage.ImageBytesReserved);Eq(8,r.Usage.HeaderBytesInspected);Eq(2,r.ImageObservations.Count);}
    private static void Budgets(){var b=Images(("a.bin",new byte[]{137,80,78,71}),("b.bin",new byte[]{66,77,0,0}));var exact=new ArchiveCheckLimits{MaxImageParts=2,MaxImagePartBytes=4,MaxImageBytes=8};Eq(true,Check(b,limits:exact).SelectedRulesPassed);Refuse(()=>Check(b,limits:exact with{MaxImageParts=1}));Refuse(()=>Check(b,limits:exact with{MaxImagePartBytes=3}));Refuse(()=>Check(b,limits:exact with{MaxImageBytes=7}));Refuse(()=>Check(b,limits:exact with{MaxImageParts=0}));}
    private static void Crc()
    {
        var b=Images(("p.bin",Encoding.ASCII.GetBytes("PNG98-CRC-DAMAGE")));using var source=Open(b);using var m=new MemoryStream();using(var z=new ZipArchive(m,ZipArchiveMode.Create,true))foreach(var p in source.Parts){using var f=z.CreateEntry(p,CompressionLevel.NoCompression).Open();f.Write(source.ReadPart(p));}var bytes=m.ToArray();var at=bytes.AsSpan().IndexOf("PNG98-CRC-DAMAGE"u8);Eq(true,at>=0);bytes[at]^=1;using var corrupt=OfdReader.Open(new MemoryStream(bytes,false),leaveOpen:false);var r=OfdArchivePreflight.Check(corrupt);Eq(false,r.SelectedRulesPassed);Eq(ArchiveRuleStatus.Failed,Rule(r,"IMAGE_FORMAT").Status);Eq(0,r.ImageObservations.Count);Eq(1,r.Usage.ImageParts);Eq(0,r.Usage.HeaderBytesInspected);
    }
    private static OfdPackageBuilder Color(string? type,string? profile=null)=>Package(E("Res",E("ColorSpaces",E("ColorSpace",new XAttribute("ID","1"),type is null?null!:new XAttribute("Type",type),profile is null?null!:new XAttribute("Profile",profile)))));
    private static void Colors(){foreach(var t in new[]{"Gray"," gray\t","RGB","cMyK"})Eq(ArchiveRuleStatus.Passed,Rule(Check(Color(t)),"COLOR_SPACE").Status);foreach(var t in new string?[]{null,"","Lab"," RGB\u00a0","CMY\u212a"}){var r=Check(Color(t));Eq(false,r.SelectedRulesPassed);Eq(ArchiveRuleStatus.Failed,Rule(r,"COLOR_SPACE").Status);}}
    private static void Profiles(){foreach(var p in new string?[]{null,""," \t\r\n"}){var r=Check(Color("RGB",p));Eq(ArchiveRuleStatus.Information,Rule(r,"COLOR_PROFILE").Status);Eq(ArchiveIssueSeverity.Info,Rule(r,"COLOR_PROFILE").Issues.Single().Severity);Eq(true,r.SelectedRulesPassed);Eq(3,r.Usage.XmlParts);}foreach(var p in new[]{"\u00a0","https://invalid.example/DO-NOT-OPEN","../../PRIVATE.pfx"}){var r=Check(Color("RGB",p));Eq(ArchiveRuleStatus.Passed,Rule(r,"COLOR_PROFILE").Status);Eq(0,r.Usage.ImageParts);}}
    private static void Boundaries(){Eq(0,(int)ArchiveRuleStatus.Passed);Eq(4,(int)ArchiveRuleStatus.Skipped);Eq(5,(int)ArchiveRuleStatus.Information);var (_,_,_,_,_,_,_)=new ArchiveCheckLimits();var (_,_,_,_,_)=new ArchiveCheckUsage(0,0,0,0,0);foreach(var sensitive in new[]{"key.pfx","key.DER"}){var blocked=Check(Images((sensitive,new byte[]{137,80,78,71})));Eq(ArchiveRuleStatus.Failed,Rule(blocked,"IMAGE_FORMAT").Status);Eq(0L,blocked.Usage.ImageBytesReserved);Eq(0,blocked.Usage.HeaderBytesInspected);}
        var b=Images(("key.pfx",new byte[]{137,80,78,71}));var r=Check(b);Eq(ArchiveRuleStatus.Failed,Rule(r,"IMAGE_FORMAT").Status);Eq(0L,r.Usage.ImageBytesReserved);Eq(0,r.Usage.HeaderBytesInspected);r=Check(b,["COLOR_PROFILE"]);Eq(true,r.SelectedRulesPassed);Eq(0,r.Usage.ImageParts);Eq(23,r.Rules.Count(x=>x.Status==ArchiveRuleStatus.Skipped));Refuse(()=>Check(b,limits:new(MaxXmlParts:2)));}
}
