using System.Text;
using System.Xml.Linq;
using System.IO.Compression;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;

internal static class EightySecondTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Custom tags preserve ordered repeated type labels and immutable raw XML",Models),
        ("Custom tag index rejects foreign unknown duplicate and non XML whitespace",Malformed),
        ("Custom XML enforces preallocation size depth node and DTD limits",XmlLimits),
        ("Custom tag reader resolves index relative payload and schema paths",Read),
        ("Custom tag edits preserve source pages IDs payloads and old unreferenced parts",Edit),
        ("Custom tag editor refuses document aliases and never overwrites colliding prefixes",Aliases),
        ("Custom tag reads reject escaped external sensitive and missing paths",Paths),
        ("Custom tags require explicit PDF preservation and refuse unsafe general editing",Export),
        ("Custom XML actual CRC failures differ from metadata only lengths",Crc),
        ("Custom tag catalog count read work signed and restricted boundaries hold",Budgets)
    ];
    private static readonly byte[] Data=Encoding.UTF8.GetBytes("<?xml version='1.0' encoding='utf-8'?><f:Form xmlns:f='urn:owned'>中文\r\n<Code>001</Code></f:Form>");
    private static readonly byte[] Schema=Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("<?xml version='1.0' encoding='utf-16'?><xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'><xs:element name='Form'/></xs:schema>")).ToArray();
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdReader Source(OfdPermissions? permissions=null)
    {var b=new FixedDocumentBuilder(new("owned-tags82"),new(0,0,100,80)){Permissions=permissions};var f=b.AddEmbeddedFont("Owned OFL CJK",Font);for(var i=0;i<2;i++)b.AddPage().AddText("中文 OFD",new(5,5,90,40),f,5,x:2,y:8);return Open(b.BuildPackage());}
    private static OfdReader Tagged(OfdReader r,OfdCustomTags? index=null,string? file="Data/form.xml",string? schema="/Doc_0/Schema/form.xml")
    {
        var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p==r.GetDocumentPath()){var d=r.ReadXmlPart(p);d.Root!.Add(OfdXml.Element("CustomTags","Tags/Catalog.xml"));b.AddXml(p,d);}else b.AddPart(p,r.ReadPart(p));}
        b.AddXml("Doc_0/Tags/Catalog.xml",index?.ToXml()??new OfdCustomTags([new("类型","Data/form.xml","urn:owned",schema)]).ToXml());if(file!=null)b.AddPart("Doc_0/Tags/"+file,Data);b.AddPart("Doc_0/Schema/form.xml",Schema);return Open(b);
    }
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    private static void Same(byte[]a,byte[]b){if(!a.SequenceEqual(b))throw new Exception("Bytes differ");}
    private static void Refuse(Action a){try{a();}catch(Exception e)when(e is IOException or InvalidDataException or NotSupportedException or ArgumentException or InvalidOperationException or System.Xml.XmlException){return;}throw new Exception("Expected refusal");}
    private static void Models()
    {
        var raw=Data.ToArray();var c=new CustomTagContent("类型",raw,"urn:owned",Schema);raw[0]^=1;Same(Data,c.GetData());var copy=c.GetData();copy[1]^=1;Same(Data,c.GetData());
        var index=new OfdCustomTags([new("重复","a.xml"),new("重复","b.xml","urn:b")]);var parsed=OfdCustomTags.Parse(index.ToXml());Eq(2,parsed.Entries.Count);Eq("重复",parsed.Entries[1].TypeId);Eq("urn:b",parsed.Entries[1].NameSpace);_=new OfdCustomTag("　","data.xml");var nbsp=OfdCustomTags.Parse(OfdXml.Document(OfdXml.Element("CustomTags",new OfdCustomTag("t","\u00a0file.xml\u00a0").ToXml())));Eq("\u00a0file.xml\u00a0",nbsp.Entries.Single().FileLocation);
    }
    private static void Malformed()
    {
        var tag=new OfdCustomTag("t","data.xml").ToXml();foreach(var bad in new[]{new XElement("CustomTags"),OfdXml.Element("CustomTags",new XAttribute("unknown","x"),tag),OfdXml.Element("CustomTags","\u00a0",tag),OfdXml.Element("CustomTags",new XElement(tag.Name,tag.Attributes(),"\u00a0",tag.Elements()))})Refuse(()=>OfdCustomTags.Parse(new(bad)));
        var dup=new XElement(tag);dup.Add(OfdXml.Element("FileLoc","x.xml"));Refuse(()=>OfdCustomTags.Parse(OfdXml.Document(OfdXml.Element("CustomTags",dup))));
        using var r=Source();var d=r.ReadXmlPart(r.GetDocumentPath());d.Root!.Add(new XElement(XNamespace.Get("urn:foreign")+"CustomTags","x"));Refuse(()=>OfdDocument.Parse(d));
    }
    private static void XmlLimits()
    {
        Refuse(()=>new CustomTagContent("t",[]));Refuse(()=>new CustomTagContent("t",new byte[2*1024*1024+1]));Refuse(()=>new CustomTagContent("t",Data,schemaXml:new byte[256*1024+1]));Refuse(()=>CustomTagContent.ValidateXml("<!DOCTYPE x [<!ENTITY e SYSTEM 'file:///never-open'>]><x>&e;</x>"u8.ToArray()));
        Refuse(()=>CustomTagContent.ValidateXml(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("<x>",40))+string.Concat(Enumerable.Repeat("</x>",40)))));Refuse(()=>CustomTagContent.ValidateXml(Encoding.UTF8.GetBytes("<x>"+string.Concat(Enumerable.Repeat("<y/>",20001))+"</x>")));
    }
    private static void Read()
    {
        using var r=Source();using var t=Tagged(r);var v=t.GetCustomTags().Single();Eq("Doc_0/Tags/Data/form.xml",v.PartPath);Eq("Doc_0/Schema/form.xml",v.SchemaPartPath);Same(Data,t.ReadCustomTag(1));Same(Schema,t.ReadCustomTag(1,schema:true));Refuse(()=>t.ReadCustomTag(0));
    }
    private static void Edit()
    {
        using var r=Source();using var first=Open(new OfdCustomTagsEditor(r).Build([new("重复",Data,"urn:owned",Schema),new("重复",Data,"urn:owned")]));var entries=first.GetCustomTags();Eq(2,entries.Count);Eq(entries[0].PartPath,entries[1].PartPath);Same(Data,first.ReadCustomTag(2));Same(Schema,first.ReadCustomTag(1,schema:true));
        foreach(var p in r.Parts)if(p!=r.GetDocumentPath())Same(r.ReadPart(p),first.ReadPart(p));Eq(r.GetDocument().MaxUnitId,first.GetDocument().MaxUnitId);Eq(r.GetPage(1).Objects[0].Id,first.GetPage(1).Objects[0].Id);
        using var clear=Open(new OfdCustomTagsEditor(first).Build([]));Eq(0,clear.GetCustomTags().Count);foreach(var p in first.Parts)if(p!=first.GetDocumentPath())Same(first.ReadPart(p),clear.ReadPart(p));using var edited=Open(new OfdEditor(clear,modificationDate:new(2026,10,31)).RotatePage(1,90).Build());Eq(2,edited.GetPageCount());
    }
    private static void Aliases()
    {
        using var r=Source();using var bad=Tagged(r,new([new("t","/"+r.GetDocumentPath())]));Refuse(()=>new OfdCustomTagsEditor(bad));
        using var good=Open(new OfdCustomTagsEditor(r).Build([new("t",Data)]));using var next=Open(new OfdCustomTagsEditor(good).Build([new("t",Schema)]));Eq(true,next.GetDocument().CustomTags!.Contains("CustomTags_0001",StringComparison.Ordinal));Same(Data,next.ReadPart(good.GetCustomTags()[0].PartPath));
    }
    private static void Paths()
    {
        using var r=Source();foreach(var path in new[]{"../../../../outside.xml","https://example.invalid/a.xml","/key.pem","missing.xml"}){using var bad=Tagged(r,new([new("t",path)]));Refuse(()=>bad.GetCustomTags());}
    }
    private static void Export()
    {
        using var r=Source();using var t=Open(new OfdCustomTagsEditor(r).Build([new("t",Data,"urn:owned",Schema)]));Refuse(()=>PdfExporter.Build(t));var bytes=PdfExporter.BuildWithOptions(t,new(EmbedCustomTags:true));Eq(true,Encoding.ASCII.GetString(bytes).Contains("/OfdCustomTag"));Eq(true,Encoding.ASCII.GetString(bytes).Contains("/OFDIdsReboundToPDF false"));
        Refuse(()=>new OfdEditor(t).Build());Refuse(()=>OfdMerger.Build([new(t)]));_=PageRasterizer.Render(t,1,100,80);Eq(2,t.GetPageCount());
    }
    private static void Crc()
    {
        using var r=Source();using var t=Open(new OfdCustomTagsEditor(r).Build([new("t",Data)]));using var stream=new MemoryStream();using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true))foreach(var p in t.Parts){var e=zip.CreateEntry(p,CompressionLevel.NoCompression);using var output=e.Open();output.Write(t.ReadPart(p));}
        var bytes=stream.ToArray();var offset=bytes.AsSpan().IndexOf(Data);if(offset<0)throw new Exception("Owned XML marker absent");bytes[offset+10]^=1;using var corrupted=new MemoryStream(bytes,false);using var bad=OfdReader.Open(corrupted);Eq(1,bad.GetCustomTags().Count);Refuse(()=>bad.ReadCustomTag(1));Refuse(()=>PdfExporter.BuildWithOptions(bad,new(EmbedCustomTags:true)));
    }
    private static void Budgets()
    {
        Refuse(()=>new OfdCustomTags(Enumerable.Repeat(new OfdCustomTag("t","a.xml"),65)));using var r=Source();var changed=r.ReadXmlPart("OFD.xml");changed.Root!.Elements(OfdXml.Namespace+"DocBody").First().Add(OfdXml.Element("Signatures","never-opened.xml"));var b=new OfdPackageBuilder();foreach(var p in r.Parts)if(p=="OFD.xml")b.AddXml(p,changed);else b.AddPart(p,r.ReadPart(p));using var signed=Open(b);Refuse(()=>signed.GetCustomTags());Refuse(()=>new OfdCustomTagsEditor(signed));
        using var restricted=Source(new OfdPermissions(edit:false));Refuse(()=>new OfdCustomTagsEditor(restricted));
        var large=Encoding.UTF8.GetBytes("<x>"+new string('A',2*1024*1024-7)+"</x>");var payload=new OfdPackageBuilder();foreach(var part in r.Parts)if(part==r.GetDocumentPath()){var xml=r.ReadXmlPart(part);xml.Root!.Add(OfdXml.Element("CustomTags","/Doc_0/big-index.xml"));payload.AddXml(part,xml);}else payload.AddPart(part,r.ReadPart(part));payload.AddXml("Doc_0/big-index.xml",new OfdCustomTags([new("t","big.xml")]).ToXml());payload.AddPart("Doc_0/big.xml",large);using var big=Open(payload);for(var i=0;i<32;i++)Eq(large.Length,big.ReadCustomTag(1).Length);Refuse(()=>big.ReadCustomTag(1));
        var mass=new OfdPackageBuilder();foreach(var part in r.Parts)if(part==r.GetDocumentPath()){var xml=r.ReadXmlPart(part);xml.Root!.Add(OfdXml.Element("CustomTags","/Doc_0/mass-index.xml"));mass.AddXml(part,xml);}else mass.AddPart(part,r.ReadPart(part));mass.AddXml("Doc_0/mass-index.xml",new OfdCustomTags(Enumerable.Range(0,9).Select(i=>new OfdCustomTag("t","mass/"+i+".xml"))).ToXml());for(var i=0;i<9;i++)mass.AddPart("Doc_0/mass/"+i+".xml",large);using var overBytes=Open(mass);Refuse(()=>overBytes.GetCustomTags());
        using var many=Tagged(r,new OfdCustomTags(Enumerable.Repeat(new OfdCustomTag("same","Data/form.xml"),64)));var multi=new OfdPackageBuilder();foreach(var part in many.Parts)if(part=="OFD.xml"){var xml=many.ReadXmlPart(part);var body=new XElement(xml.Root!.Element(OfdXml.Namespace+"DocBody")!);body.Element(OfdXml.Namespace+"DocRoot")!.Value="Doc_1/Document.xml";body.Element(OfdXml.Namespace+"DocInfo")!.Element(OfdXml.Namespace+"DocID")!.Value="OWNED-TAGS82-SECOND";xml.Root.Add(body);multi.AddXml(part,xml);}else{var data=many.ReadPart(part);multi.AddPart(part,data);if(part.StartsWith("Doc_0/",StringComparison.Ordinal))multi.AddPart("Doc_1/"+part[6..],data);}using var two=Open(multi);Eq(64,two.GetCustomTags().Count);Refuse(()=>two.GetCustomTags(1));


    }
}
