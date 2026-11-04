using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using System.Text.Json;

internal static class EntryManifestTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Entry manifest detached DocEntries models preserve ordered fields dates and duplicates",Models),
        ("Entry manifest matches canonical declared files yet always remains NOT_VERIFIED",Matches),
        ("Entry manifest diagnostics distinguish missing extra signature and absent manifest",Differences),
        ("Entry manifest diagnostics retain duplicate IDs and canonical path aliases separately",Duplicates),
        ("Entry manifest refuses noncanonical external and self-signature locations",Locations),
        ("Entry manifest exact work names output part and XML limits reject short budgets",Budgets),
        ("Entry manifest reads only its own CRC-checked payload despite corrupt unrelated files",PayloadCanaries),
        ("Entry manifest strict namespace structure XML and immutable owner lifetimes are bounded",Malformed),
        ("Entry manifest JSON repeated escaped signature path fits exact output reservation",SerializedBudget),
        ("Entry manifest presence refuses semantic edits without reading malformed protection payloads",Editing)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is ArgumentException or IOException or InvalidDataException or NotSupportedException or System.Xml.XmlException or ObjectDisposedException){return;}throw new Exception("Expected bounded entry manifest refusal");}
    static byte[] Zip(IEnumerable<(string Name,byte[] Bytes)> rows)
    {using var s=new MemoryStream();using(var z=new ZipArchive(s,ZipArchiveMode.Create,true))foreach(var(name,bytes)in rows){var e=z.CreateEntry(name,CompressionLevel.NoCompression);using var output=e.Open();output.Write(bytes);}return s.ToArray();}
    static OfdEntryManifest Model(params OfdEntryFile[] files)=>new("manifest155","/signedvalue.dat",files,creatorName:"中文 Producer",version:"1.0",creationDate:"2026-11-04");
    static byte[] Package(OfdEntryManifest? model=null,bool signature=true,params(string Name,byte[] Bytes)[] additions)
    {
        var rows=new List<(string,byte[])>{("OFD.xml","not parsed as OFD"u8.ToArray()),("Data/中文.txt","中文 data"u8.ToArray()),("empty/",[])};
        if(model!=null)rows.Add((OfdEntryManifest.PartName,OfdXml.Serialize(model.ToXml())));if(signature)rows.Add(("signedvalue.dat","NOT A SIGNATURE"u8.ToArray()));rows.AddRange(additions);return Zip(rows);
    }
    static OfdEntryManifest Good()=>Model(new OfdEntryFile("1","/OFD.xml"),new("2","Data/中文.txt"));
    static OfdPackage Open(byte[] bytes)=>OfdPackage.Open(new MemoryStream(bytes,false));
    static EntryManifestInspection Inspect(byte[] bytes,EntryManifestInspectionLimits? limits=null){using var p=Open(bytes);return p.InspectEntryManifest(limits);}
    static void Models()
    {
        var files=new[]{new OfdEntryFile("同名","a"),new OfdEntryFile("同名","/a")};var model=Model(files);files[0]=new("changed","x");var xml=model.ToXml();var parsed=OfdEntryManifest.Parse(xml);Eq("DocEntries",xml.Root!.Name.LocalName);Eq("同名",parsed.Files[0].Id);Eq("/a",parsed.Files[1].FileLocation);Eq("2026-11-04",parsed.CreationDate);Eq(model.CreatorName,parsed.CreatorName);xml.Root.SetAttributeValue("ID","mutated");Eq("manifest155",parsed.Id);
        Reject(()=>((IList<OfdEntryFile>)parsed.Files)[0]=new("x","y"));var timestamp=new OfdEntryManifest("id","s",[],creationDate:"2026-11-04T12:34:56");Eq(timestamp.CreationDate,OfdEntryManifest.Parse(timestamp.ToXml()).CreationDate);
    }
    static void Matches()
    {
        var r=Inspect(Package(Good()));Eq(true,r.ManifestPresent);Eq(true,r.DeclaredFileSetMatches);Eq(true,r.SignaturePartPresent);Eq("signedvalue.dat",r.SignaturePartLocation);Eq(4,r.ActualFileCount);Eq("NOT_VERIFIED",r.CryptographicSignatureStatus);Eq(false,r.OtherPayloadsRead);Eq(false,r.OFDConformanceChecked);Eq(true,r.ManifestPayloadCrcChecked);
        Eq(0,r.MissingDeclaredParts.Count);Eq(0,r.UnexpectedParts.Count);Eq("中文 Producer",r.Manifest!.CreatorName);
    }
    static void Differences()
    {
        var r=Inspect(Package(Model(new OfdEntryFile("1","OFD.xml"),new("2","missing.bin")),false,("extra.bin",new byte[]{1})));Eq(false,r.DeclaredFileSetMatches);Eq(false,r.SignaturePartPresent);Eq("missing.bin",r.MissingDeclaredParts.Single());Eq(true,r.UnexpectedParts.SequenceEqual(new[]{"Data/中文.txt","extra.bin"}));
        var absent=Inspect(Package());Eq(false,absent.ManifestPresent);Eq(false,absent.DeclaredFileSetMatches);Eq(null,absent.Manifest);Eq(null,absent.SignaturePartPresent);Eq(false,absent.ManifestPayloadCrcChecked);
        r=Inspect(Package(Model(new OfdEntryFile("1","OFD.xml"),new("2","Data/中文.txt"),new("3","signedvalue.dat")),false));Eq("signedvalue.dat",r.MissingDeclaredParts.Single());
    }
    static void Duplicates()
    {
        var r=Inspect(Package(Model(new OfdEntryFile("same","OFD.xml"),new("same","/OFD.xml"),new("3","Data/中文.txt"))));Eq(false,r.DeclaredFileSetMatches);Eq("same",r.DuplicateIds.Single().Value);Eq(1,r.DuplicateIds[0].FirstEntry);Eq(2,r.DuplicateIds[0].RepeatedEntry);Eq("OFD.xml",r.DuplicateFileLocations.Single().Value);Eq(0,r.MissingDeclaredParts.Count);Eq(0,r.UnexpectedParts.Count);
    }
    static void Locations()
    {
        foreach(var location in new[]{"./OFD.xml","a/../OFD.xml","//OFD.xml","a//b","https://invalid.example/NEVER-OPEN","C:/x","a\\b","Data/","/"})Reject(()=>Inspect(Package(Model(new OfdEntryFile("1",location)))));
        Reject(()=>Inspect(Package(new("id","OFDEntries.xml",[]))));Reject(()=>Inspect(Package(new("id","https://invalid.example/NEVER-OPEN",[]))));
        var caseSensitive=Inspect(Package(Model(new OfdEntryFile("1","ofd.xml"),new("2","Data/中文.txt"))));Eq("ofd.xml",caseSensitive.MissingDeclaredParts.Single());Eq("OFD.xml",caseSensitive.UnexpectedParts.Single());
    }
    static void Budgets()
    {
        var bytes=Package(Good());var r=Inspect(bytes);var raw=OfdXml.Serialize(Good().ToXml());var names=new[]{"OFD.xml","Data/中文.txt","empty/","OFDEntries.xml","signedvalue.dat"}.Sum(x=>x.Length);var exact=new EntryManifestInspectionLimits(5,raw.Length,names,1,r.Usage.Work,r.Usage.ReservedOutputBytes);Eq(true,Inspect(bytes,exact).DeclaredFileSetMatches);
        foreach(var l in new[]{exact with{MaxParts=4},exact with{MaxManifestBytes=raw.Length-1},exact with{MaxNameCharacters=names-1},exact with{MaxWork=r.Usage.Work-1},exact with{MaxOutputReservationBytes=r.Usage.ReservedOutputBytes-1}})Reject(()=>Inspect(bytes,l));
        Reject(()=>Inspect(Package(Model(new OfdEntryFile("1","missing1"),new("2","missing2"))),new(MaxIssues:1)));Reject(()=>Inspect(bytes,new(MaxParts:10001)));Reject(()=>new OfdEntryManifest("x","s",Enumerable.Range(0,4097).Select(i=>new OfdEntryFile(i.ToString(),"a"))));
    }
    static byte[] BadCrc(byte[] data,string name)
    {
        data=data.ToArray();for(var at=0;at+46<=data.Length;at++)if(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(at))==0x02014b50)
        {var n=BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at+28));if(at+46+n<=data.Length&&Encoding.UTF8.GetString(data,at+46,n)==name){data[at+16]^=1;return data;}}throw new Exception("No central entry");
    }
    static void PayloadCanaries()
    {
        foreach(var name in new[]{"signedvalue.dat","Data/中文.txt"}){var bytes=BadCrc(Package(Good()),name);Eq(true,Inspect(bytes).DeclaredFileSetMatches);using var p=Open(bytes);Reject(()=>p.ReadPart(name));}
        Reject(()=>Inspect(BadCrc(Package(Good()),OfdEntryManifest.PartName)));
    }
    static void Malformed()
    {
        var xml=Good().ToXml();xml.Root!.Name=OfdXml.Namespace+"OFDEntries";Reject(()=>OfdEntryManifest.Parse(xml));xml=Good().ToXml();xml.Root!.Add(OfdXml.Element("SignedValueLoc","x"));Reject(()=>OfdEntryManifest.Parse(xml));xml=Good().ToXml();xml.Root!.SetAttributeValue("Unknown","x");Reject(()=>OfdEntryManifest.Parse(xml));
        xml=Good().ToXml();xml.Root!.Element(OfdXml.Namespace+"FileList")!.Elements().First().Add(OfdXml.Element("Unknown"));Reject(()=>OfdEntryManifest.Parse(xml));
        Reject(()=>OfdEntryManifest.Parse(new XDocument(new XDocumentType("DocEntries",null,null,"<!ENTITY x 'secret'>"),new XElement(Good().ToXml().Root!))));
        using var package=Open(Package(Good()));var r=package.InspectEntryManifest();package.Dispose();Eq("1",r.Manifest!.Files[0].Id);Reject(()=>package.InspectEntryManifest());
    }
    static void SerializedBudget()
    {
        foreach(var c in new[]{'+','\''})
        {
            var name=new string(c,1024);var model=new OfdEntryManifest("id",name,[]);
            var bytes=Zip([(OfdEntryManifest.PartName,OfdXml.Serialize(model.ToXml())),(name,[])]);var r=Inspect(bytes);
            Eq(true,r.DeclaredFileSetMatches);var json=JsonSerializer.SerializeToUtf8Bytes(new{scope="UNAUTHENTICATED_DECLARED_FILE_SET_ONLY",report=r});
            if(json.Length>r.Usage.ReservedOutputBytes)throw new Exception("JSON exceeded declared output reservation");
            Eq(true,Inspect(bytes,new(MaxOutputReservationBytes:r.Usage.ReservedOutputBytes)).DeclaredFileSetMatches);
            Reject(()=>Inspect(bytes,new(MaxOutputReservationBytes:r.Usage.ReservedOutputBytes-1)));
        }
    }
    static void Editing()
    {
        var doc=new FixedDocumentBuilder();doc.AddPage();var builder=doc.BuildPackage();builder.AddPart(OfdEntryManifest.PartName,"not XML"u8);builder.AddPart("signedvalue.dat","never read"u8);
        using var original=new MemoryStream();builder.Write(original);var bytes=BadCrc(original.ToArray(),OfdEntryManifest.PartName);
        using var reader=OfdReader.Open(new MemoryStream(bytes,false));Eq(1,reader.GetPageCount());
        var actions=new Action[]{()=>reader.CreatePackageDraft(),()=>new OfdEditor(reader),()=>OfdMerger.Build([new(reader)]),()=>new OfdNavigationEditor(reader),()=>new OfdLinkEditor(reader),()=>new OfdObjectOrderEditor(reader),()=>new OfdFontEmbeddingEditor(reader),()=>new OfdDocumentInfoEditor(reader),()=>new OfdAttachmentEditor(reader),()=>new OfdAnnotationEditor(reader,new DateOnly(2026,11,4)),()=>new OfdCustomTagsEditor(reader),()=>new OfdPermissionsEditor(reader),()=>new OfdViewPreferencesEditor(reader)};
        foreach(var action in actions)
        {try{action();}catch(NotSupportedException e)when(e.Message.Contains("OFDEntries.xml",StringComparison.Ordinal)){continue;}throw new Exception("Protection declaration must refuse before payload read");}
        using var p=Open(bytes);Reject(()=>p.ReadPart(OfdEntryManifest.PartName));
    }
}
