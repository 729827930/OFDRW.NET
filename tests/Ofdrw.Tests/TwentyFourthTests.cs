using System.Text;
using System.Xml.Linq;
using System.IO.Compression;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class TwentyFourthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("attachment metadata opaque IDs defaults KiB and accepted local dates retain lexical values",Model),
        ("attachment index paths resolve from their own directory including parent and absolute locations",Paths),
        ("attachment editing adds replaces metadata removes without changing source page font annotation bytes",Lifecycle),
        ("attachment names may duplicate without ambiguous ID selection and empty payload is distinct from absent",Identity),
        ("attachment removal preserves shared body XML and original payload bytes and is not redaction",Aliases),
        ("attachment parsers reject duplicate IDs pointers unknown XML controls dates traversal and missing parts",Malformed),
        ("attachment source per part aggregate counts and decompression work are bounded",ReadBudgets),
        ("attachment editor budgets and failed mutations preserve coherent state",EditBudgets),
        ("attachments require PDF embedding consent while merge page and annotation edits preserve lists",Refusals),
        ("attachment editing refuses declared signatures multiple documents permissions and mutable document payload aliases",Unsupported),
        ("package reads reject stale ZIP CRC in both stored and deflated entries before returning bytes",Crc)
    ];
    private static OfdReader Source()
    {var b=new FixedDocumentBuilder(new("owned-attachments",Title:"附件 round trip"),new(0,0,100,80));var f=b.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));b.AddPage().AddText("中文测试 OFD",new(5,5,80,15),f,5,x:2,y:9);return Open(b.BuildPackage());}
    private static OfdReader Open(OfdPackageBuilder b){using var bytes=new MemoryStream();b.Write(bytes);bytes.Position=0;return OfdReader.Open(bytes);}
    private static OfdReader Indexed(OfdReader source,IEnumerable<OfdAttachment> entries,Dictionary<string,byte[]>? extra=null,string pointer="/Doc_0/Attachments/List.xml",Action<XDocument>? indexEdit=null)
    {var index=AttachmentList.ToXml(entries);indexEdit?.Invoke(index);return Mutate(source,(p,x)=>{if(p==source.GetDocumentPath())x.Root!.Add(OfdXml.Element("Attachments",pointer));},new(extra??[]){[PackagePath.Resolve(PackagePath.Directory(source.GetDocumentPath()),pointer)]=OfdXml.Serialize(index)});}
    private static OfdReader Mutate(OfdReader r,Action<string,XDocument> mutate,Dictionary<string,byte[]>? extra=null)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(extra?.TryGetValue(p,out var bytes)==true)b.AddPart(p,bytes);else if(p=="OFD.xml"||p==r.GetDocumentPath()){var x=r.ReadXmlPart(p);mutate(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}if(extra!=null)foreach(var p in extra.Where(p=>!r.Parts.Contains(p.Key)))b.AddPart(p.Key,p.Value);return Open(b);}
    private static OfdAttachment Note(string id="report/中文")=>new(id,"../报告.txt",Format:"text/plain",CreationDate:"2020-2-3 4:5:6",ModificationDate:"2026-10-28T09:04:00",Usage:"report");
    private static void Model()
    {var a=Note();Equal(a,OfdAttachment.Parse(a.ToXml()));var x=OfdXml.Element("Attachment",new XAttribute("ID","opaque-id"),new XAttribute("Name","Name"));var p=OfdAttachment.Parse(x);Equal(true,p.Visible);Equal("none",p.Usage);Equal(null,p.FileLocation);Throws<NotSupportedException>(()=>OfdAttachment.Parse(a.ToXml(),OfdParsingOptions.Strict));foreach(var d in new[]{"2026-02-30","2026-01-01T00:00:00Z","2026-01-01T00:00:00.12"})Throws<NotSupportedException>(()=>(a with{CreationDate=d}).Validate());Throws<InvalidDataException>(()=>(a with{SizeKiB=double.NaN}).Validate());}
    private static void Paths()
    {using var s=Source();using var r=Indexed(s,[Note()with{FileLocation="../data.bin",SizeKiB=999},new("root","root","/root.bin",Visible:false),new("meta","none")],new(){["Doc_0/data.bin"]=[1,2,3],["root.bin"]=[]});Equal("Doc_0/data.bin",r.GetAttachments()[0].PartPath);Equal(3L,r.GetAttachments()[0].ByteLength);Exact([1,2,3],r.ReadAttachment(Note().Id));Exact([],r.ReadAttachment("root"));Throws<NotSupportedException>(()=>r.ReadAttachment("meta"));Equal(true,r.GetDocument().ToXml().Root!.Element(OfdXml.Namespace+"Attachments")!=null);}
    private static void Lifecycle()
    {using var s=Source();var e=new OfdAttachmentEditor(s);e.Add(Note(),Encoding.UTF8.GetBytes("中文附件\nHello OFD\n"));using var a=Open(e.Build());foreach(var p in s.Parts.Where(p=>p!=s.GetDocumentPath()))Exact(s.ReadPart(p),a.ReadPart(p));Equal(s.GetDocument().MaxUnitId,a.GetDocument().MaxUnitId);Equal(Encoding.UTF8.GetByteCount("中文附件\nHello OFD\n")/1024d,a.GetAttachments()[0].Metadata.SizeKiB);var id=Note().Id;var replace=new OfdAttachmentEditor(a);replace.Replace(Note()with{Name="updated.txt",Visible=false},[0,255,4]);replace.UpdateMetadata(Note()with{Name="renamed.bin",Format="application/octet-stream",Visible=false});using var b=Open(replace.Build());Exact([0,255,4],b.ReadAttachment(id));Equal("renamed.bin",b.GetAttachments()[0].Metadata.Name);var remove=new OfdAttachmentEditor(b).Remove(id);using var c=Open(remove.Build());Equal(0,c.GetAttachments().Count);Equal(null,c.GetDocument().Attachments);foreach(var p in b.Parts.Where(p=>p!=b.GetDocumentPath()))Exact(b.ReadPart(p),c.ReadPart(p));Equal("中文测试 OFD",string.Concat(c.ExtractText()));}
    private static void Identity()
    {using var s=Source();var e=new OfdAttachmentEditor(s);e.Add(new("a","same"),[]).Add(new("b","same"),[7]);Throws<InvalidDataException>(()=>e.Add(new("a","other"),[8]));using var r=Open(e.Build());Equal(2,r.GetAttachments().Count);Exact([],r.ReadAttachment("a"));Exact([7],r.ReadAttachment("b"));Throws<KeyNotFoundException>(()=>r.ReadAttachment("same"));Throws<NotSupportedException>(()=>((IList<AttachmentEntry>)r.GetAttachments())[0]=r.GetAttachments()[0]);}
    private static void Aliases()
    {using var s=Source();var page=s.GetPagePath(1);using var a=Indexed(s,[new("page","shared","/"+page)]);var e=new OfdAttachmentEditor(a).Remove("page");using var r=Open(e.Build());Exact(a.ReadPart(page),r.ReadPart(page));Equal("中文测试 OFD",string.Concat(r.ExtractText()));var replacement=new OfdAttachmentEditor(a).Replace(new("page","new"),[99]);using var b=Open(replacement.Build());Exact(s.ReadPart(page),b.ReadPart(page));Exact([99],b.ReadAttachment("page"));}
    private static void Malformed()
    {
        using var s=Source();foreach(var a in new[]{new OfdAttachment("a","n","../../../escape"),new("a","n","https://invalid/payload"),new("a","n","/missing")}){using var r=Indexed(s,[a]);ThrowsAny(()=>r.GetAttachments());}
        foreach(var edit in new Action<XDocument>[] {x=>x.Root!.Add(new XElement(x.Root.Elements().Single())),x=>x.Root!.Elements().Single().Add(OfdXml.Element("Unknown")),x=>x.Root!.Elements().Single().Add(OfdXml.Element("FileLoc","/a"),OfdXml.Element("FileLoc","/a")),x=>x.Root!.Elements().Single().SetAttributeValue("Visible","TRUE"),x=>x.Root!.Elements().Single().SetAttributeValue("foreign","x"),x=>x.Root!.Elements().Single().Name=XNamespace.Get("urn:foreign")+"Attachment"})
        {using var r=Indexed(s,[new("a","n")],indexEdit:edit);ThrowsAny(()=>r.GetAttachments());}
        using var duplicate=Mutate(s,(p,x)=>{if(p==s.GetDocumentPath())x.Root!.Add(OfdXml.Element("Attachments","a"),OfdXml.Element("Attachments","b"));});Throws<InvalidDataException>(()=>duplicate.GetAttachments());
        Throws<InvalidDataException>(()=>(Note()with{Name="bad\nname"}).Validate());
    }
    private static void ReadBudgets()
    {using var s=Source();using var count=Indexed(s,Enumerable.Range(0,129).Select(i=>new OfdAttachment(i.ToString(),"n")));Throws<InvalidDataException>(()=>count.GetAttachments());
        var data=new byte[16*1024*1024];using var a=Indexed(s,[new("a","a","/a.bin"),new("b","b","/a.bin")],new(){["a.bin"]=data});Equal(2,a.GetAttachments().Count);for(var i=0;i<8;i++)Equal(data.Length,a.ReadAttachment("a").Length);Throws<InvalidDataException>(()=>a.ReadAttachment("b"));
        using var total=Indexed(s,[new("a","a","/a.bin"),new("b","b","/b.bin"),new("c","c","/c.bin")],new(){["a.bin"]=data,["b.bin"]=data,["c.bin"]=[1]});Throws<InvalidDataException>(()=>total.GetAttachments());using var large=Indexed(s,[new("a","a","/a.bin")],new(){["a.bin"]=new byte[data.Length+1]});Throws<InvalidDataException>(()=>large.GetAttachments());
    }
    private static void EditBudgets()
    {using var s=Source();var e=new OfdAttachmentEditor(s);e.Add(new("a","n"),[1]);Throws<InvalidDataException>(()=>e.Add(new("bad","n"),new byte[16*1024*1024+1]));using var r=Open(e.Build());Equal(1,r.GetAttachments().Count);Exact([1],r.ReadAttachment("a"));var parts=new OfdAttachmentEditor(s,new(MaxParts:s.Parts.Count+1));Throws<InvalidDataException>(()=>parts.Add(new("b","n"),[1]));using var empty=Open(parts.Build());Equal(0,empty.GetAttachments().Count);var work=new OfdAttachmentEditor(s,new(MaxOperations:1));work.Add(new("a","n"),[]);Throws<InvalidDataException>(()=>work.Remove("a"));Throws<InvalidDataException>(()=>work.Build());}
    private static void Refusals()
    {using var s=Source();foreach(var entries in new[]{Array.Empty<OfdAttachment>(),new[]{new OfdAttachment("a","metadata")}}){using var r=Indexed(s,entries);Throws<NotSupportedException>(()=>PdfExporter.Build(r));Throws<NotSupportedException>(()=>PdfExporter.Build(r,flattenAnnotations:true));using var merged=Open(OfdMerger.Build([new(r)]));Equal(entries.Length,merged.GetAttachments().Count);using var edited=Open(new OfdEditor(r).Build());Equal(entries.Length,edited.GetAttachments().Count);var notes=new OfdAnnotationEditor(r,new(2026,10,28));notes.AddRectangle(1,new(new(10,10,2,2),new(10,20,30),"owned",new(2026,10,28)));using var annotated=Open(notes.Build());Equal(entries.Length,annotated.GetAttachments().Count);for(var i=0;i<entries.Length;i++)Equal(r.GetAttachments()[i].Metadata,annotated.GetAttachments()[i].Metadata);Exact(r.ReadPart(r.GetPagePath(1)),annotated.ReadPart(annotated.GetPagePath(1)));}}
    private static void Unsupported()
    {using var s=Source();using var alias=Indexed(s,[new("doc","shared","/"+s.GetDocumentPath())]);Throws<NotSupportedException>(()=>new OfdAttachmentEditor(alias));using var signed=Mutate(s,(p,x)=>{if(p=="OFD.xml")x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","missing.xml"));});Throws<NotSupportedException>(()=>new OfdAttachmentEditor(signed));using var multi=Mutate(s,(p,x)=>{if(p=="OFD.xml")x.Root!.Add(new XElement(x.Root.Elements().Single()));});Throws<NotSupportedException>(()=>new OfdAttachmentEditor(multi));using var permissions=Mutate(s,(p,x)=>{if(p==s.GetDocumentPath())x.Root!.Add(OfdXml.Element("Permissions",OfdXml.Element("Edit","false")));});Throws<NotSupportedException>(()=>new OfdAttachmentEditor(permissions));}
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte difference.");}
    private static void Crc()
    {
        foreach(var compression in new[]{CompressionLevel.NoCompression,CompressionLevel.SmallestSize})
        {
            using var stream=new MemoryStream();using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true)){using var target=zip.CreateEntry("data.bin",compression).Open();target.Write(Encoding.ASCII.GetBytes("123456789"));}
            var bytes=stream.ToArray();using(var valid=OfdPackage.Open(new MemoryStream(bytes))){Exact(Encoding.ASCII.GetBytes("123456789"),valid.ReadPart("data.bin"));}
            var offset=Enumerable.Range(0,bytes.Length-4).Single(i=>bytes.AsSpan(i,4).SequenceEqual(new byte[]{0x50,0x4b,0x01,0x02}));
            Equal(0xcbf43926u,System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset+16,4)));bytes[offset+16]^=0x80;
            using var corrupt=OfdPackage.Open(new MemoryStream(bytes));Throws<InvalidDataException>(()=>corrupt.ReadPart("data.bin"));
        }
    }
    private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    private static void ThrowsAny(Action a){try{a();}catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or NotSupportedException or System.Xml.XmlException or FormatException){return;}throw new Exception("Expected rejection.");}
}
