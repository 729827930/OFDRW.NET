using System.Text;
using System.Xml.Linq;
using System.IO.Compression;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class TwentyFifthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("merge copies whole ordered attachment lists once per reader document despite page repeats",Merge),
        ("cross-document opaque attachment ID collisions reject while duplicate names and payloads survive",Collisions),
        ("page insertion deletion move duplication crop and quarter rotation retain document attachments",Pages),
        ("editor keeps registered base and inserted documents even after their last page is removed",Registry),
        ("failed insertion overlay and registry limits leave no attachment source registration",Atomic),
        ("overlay and object edits preserve both registered documents without staging attachment duplication",Composition),
        ("attachment payloads aliasing pages document XML indexes and resources are copied as exact opaque bytes",Aliases),
        ("merge aggregate count bytes nodes parts and binary budgets reject before external output",Budgets),
        ("explicit PDF embedding shares duplicate payload streams and retains separate source metadata",Pdf),
        ("PDF requires explicit embedding consent and refuses metadata-only or invalid CRC without writing",Refusals),
        ("PDF document selection and merge keep distinct body attachment ordering and opaque identities",Documents),
        ("no-attachment export flags preserve historic PDF and page edit bytes",NoChange)
    ];
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdReader Source(string id="a",string name="../中文 report.txt",byte[]? payload=null,bool attach=true)
    {var b=new FixedDocumentBuilder(new("same-doc-id",Title:"Owned25"),new(0,0,100,80));b.AddPage().AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 L 0 10 C"),new(10,10,10,10),stroke:false,fill:true,fillColor:new(40,90,150));b.AddPage();using var r=Open(b.BuildPackage());if(!attach)return Open(b.BuildPackage());return Open(new OfdAttachmentEditor(r).Add(new(id,name,Format:"arbitrary-label",CreationDate:"2020-2-3 4:5:6",ModificationDate:"2026-10-28T09:04:00",Visible:false,Usage:"report"),payload??Encoding.UTF8.GetBytes("中文 payload\n")).Build());}
    private static void ExactMetadata(OfdAttachment a,OfdAttachment b)=>Equal(a with{FileLocation=null},b with{FileLocation=null});
    private static void Check(OfdReader a,OfdReader b){Equal(a.GetAttachments().Count,b.GetAttachments().Count);foreach(var entry in a.GetAttachments()){var next=b.GetAttachments().Single(e=>e.Metadata.Id==entry.Metadata.Id);ExactMetadata(entry.Metadata,next.Metadata);if(entry.PartPath!=null)Exact(a.ReadAttachment(entry.Metadata.Id),b.ReadAttachment(entry.Metadata.Id));}}
    private static void Merge()
    {using var a=Source("a");using var b=Source("b");using var r=Open(OfdMerger.Build([new(b,Pages:[2,1]),new(a,Pages:[1,1]),new(b,Pages:[1])]));Equal("b,a",string.Join(',',r.GetAttachments().Select(e=>e.Metadata.Id)));Equal(5,r.GetPageCount());ExactMetadata(a.GetAttachments()[0].Metadata,r.GetAttachments()[1].Metadata);Exact(a.ReadAttachment("a"),r.ReadAttachment("a"));Equal(1,r.GetAttachments().Select(e=>e.PartPath).Distinct().Count());}
    private static void Collisions()
    {using var a=Source();using var b=Source();Throws<NotSupportedException>(()=>OfdMerger.Build([new(a),new(b)]));using var r=Open(OfdMerger.Build([new(a,Pages:[1]),new(a,Pages:[1])]));Equal(1,r.GetAttachments().Count);using var omitted=Open(OfdMerger.Build([new(a,Pages:[]),new(b,Pages:[1])]));Equal(1,omitted.GetAttachments().Count);}
    private static void Pages()
    {using var a=Source();var e=new OfdEditor(a,modificationDate:new(2026,10,28));e.DuplicatePage(1,2).MovePage(3,1).RemovePages([2]).CropPage(2,new(0,0,90,70));using var plain=Open(e.Build());Check(a,plain);using var rotated=Open(e.RotatePage(2,90).Build());Check(a,rotated);Equal(2,rotated.GetPageCount());}
    private static void Registry()
    {using var a=Source("base");using var b=Source("insert");var e=new OfdEditor(a);e.InsertPages(3,b,numbers:[1]).RemovePages([1,2]);using var onlyB=Open(e.Build());Equal(1,onlyB.GetPageCount());Equal("base,insert",string.Join(',',onlyB.GetAttachments().Select(x=>x.Metadata.Id)));using var rotated=Open(e.RotatePage(1,90).Build());Equal("base,insert",string.Join(',',rotated.GetAttachments().Select(x=>x.Metadata.Id)));var f=new OfdEditor(a).InsertPages(3,b,numbers:[1]).RemovePages([3]);using var onlyA=Open(f.Build());Equal("base,insert",string.Join(',',onlyA.GetAttachments().Select(x=>x.Metadata.Id)));}
    private static void Atomic()
    {using var a=Source("base");using var b=Source("other");var e=new OfdEditor(a);Throws<ArgumentOutOfRangeException>(()=>e.InsertPages(1,b,numbers:[99]));Throws<ArgumentOutOfRangeException>(()=>e.OverlayPage(1,b,1,dx:double.NaN));using var r=Open(e.Build());Check(a,r);var limited=new OfdEditor(a,limits:new(Merge:new(MaxSources:1)));Throws<InvalidDataException>(()=>limited.InsertPages(1,b,numbers:[1]));Equal(2,limited.PageCount);using var retained=Open(limited.Build());Check(a,retained);}
    private static void Composition()
    {using var a=Source("base");using var b=Source("overlay");var e=new OfdEditor(a).OverlayPage(1,b,1,dx:2,dy:3).DuplicatePage(1,2).RotatePage(2,90);using var r=Open(e.Build());Equal("base,overlay",string.Join(',',r.GetAttachments().Select(x=>x.Metadata.Id)));Exact(a.ReadAttachment("base"),r.ReadAttachment("base"));Exact(b.ReadAttachment("overlay"),r.ReadAttachment("overlay"));var objectId=a.GetPage(1).Objects.Single().Id!.Value;using var edited=Open(new OfdEditor(a).TransformObject(1,objectId,new(1,0,0,1,2,3)).Build());Check(a,edited);}
    private static OfdReader Index(OfdReader source,IEnumerable<OfdAttachment> items,Dictionary<string,byte[]>? extra=null)
    {var b=new OfdPackageBuilder();foreach(var p in source.Parts){if(p==source.GetDocumentPath()){var x=source.ReadXmlPart(p);x.Root!.Elements(OfdXml.Namespace+"Attachments").Remove();x.Root.Add(OfdXml.Element("Attachments","/index.xml"));b.AddXml(p,x);}else b.AddPart(p,source.ReadPart(p));}b.AddXml("index.xml",AttachmentList.ToXml(items));if(extra!=null)foreach(var p in extra)b.AddPart(p.Key,p.Value);return Open(b);}
    private static void Aliases()
    {using var a=Source(attach:false);using var source=Index(a,[new("page","p","/"+a.GetPagePath(1)),new("doc","d","/"+a.GetDocumentPath()),new("index","i","/index.xml"),new("root","r","/OFD.xml")]);using var r=Open(OfdMerger.Build([new(source,Pages:[2])]));Check(source,r);using var turned=Open(new OfdEditor(source).RotatePage(2,90).Build());Check(source,turned);}
    private static void Budgets()
    {using var s=Source(attach:false);using var a=Index(s,Enumerable.Range(0,64).Select(i=>new OfdAttachment("a"+i,"n")));using var b=Index(s,Enumerable.Range(0,65).Select(i=>new OfdAttachment("b"+i,"n")));Throws<InvalidDataException>(()=>OfdMerger.Build([new(a),new(b)]));using var d=Source(payload:new byte[1024]);Throws<InvalidDataException>(()=>OfdMerger.Build([new(d)],limits:new(MaxBinaryBytes:1023)));Throws<InvalidDataException>(()=>OfdMerger.Build([new(d)],limits:new(MaxParts:2)));Throws<InvalidDataException>(()=>OfdMerger.Build([new(d)],limits:new(MaxNodes:8)));
        var zero=new byte[16*1024*1024];var ones=Enumerable.Repeat((byte)1,zero.Length).ToArray();using var x=Source("x",payload:zero);using var y=Source("y",payload:ones);using var z=Source("z",payload:[2]);Throws<InvalidDataException>(()=>OfdMerger.Build([new(x),new(y),new(z)]));}
    private static void Pdf()
    {using var a=Source();var e=new OfdAttachmentEditor(a);e.Add(new("b","../中文 report.txt",Visible:true,CreationDate:"2026-10-28"),a.ReadAttachment("a")).Add(new("empty","empty"),[]);using var r=Open(e.Build());var bytes=PdfExporter.Build(r,embedAttachments:true);var text=Encoding.ASCII.GetString(bytes);Equal(2,text.Split("/Type /EmbeddedFile ").Length-1);Equal(3,text.Split("/Type /Filespec ").Length-1);Equal(true,text.Contains("/Size 0 >> /Length 0"));Equal(true,text.Contains("/EmbeddedFiles"));Equal(true,text.Contains("/OfdAttachment"));Equal(false,text.Contains("/Launch"));Equal(false,text.Contains("/Subtype /arbitrary-label"));}
    private static void Refusals()
    {
        using var a=Source();Throws<NotSupportedException>(()=>PdfExporter.Build(a));using var meta=Index(a,[new("meta","none")]);using var output=new MemoryStream();Throws<NotSupportedException>(()=>PdfExporter.Write(meta,output,embedAttachments:true));Equal(0L,output.Length);var notes=new OfdAnnotationEditor(a,new(2026,10,28));notes.AddRectangle(1,new(new(10,10,2,2),new(10,20,30),"owned",new(2026,10,28)));using var annotated=Open(notes.Build());Equal(a.GetAttachments()[0].Metadata,annotated.GetAttachments()[0].Metadata);Exact(a.ReadAttachment("a"),annotated.ReadAttachment("a"));
        using var raw=new MemoryStream();using(var zip=new ZipArchive(raw,ZipArchiveMode.Create,true))foreach(var p in a.Parts){using var target=zip.CreateEntry(p,CompressionLevel.NoCompression).Open();target.Write(a.ReadPart(p));}
        var data=raw.ToArray();var path=Encoding.UTF8.GetBytes(a.GetAttachments()[0].PartPath!);
        for(var i=0;i<data.Length-46;i++)if(data.AsSpan(i,4).SequenceEqual(new byte[]{0x50,0x4b,0x01,0x02})&&data.AsSpan(i+46,path.Length).SequenceEqual(path)){data[i+16]^=0x80;break;}
        using var corrupt=OfdReader.Open(new MemoryStream(data));Throws<InvalidDataException>(()=>PdfExporter.Write(corrupt,output,embedAttachments:true));Equal(0L,output.Length);Throws<InvalidDataException>(()=>OfdMerger.Write([new(corrupt)],output));Equal(0L,output.Length);
    }
    private static void Documents()
    {using var a=Source("a");var b=new OfdPackageBuilder();foreach(var part in a.Parts)b.AddPart(part,a.ReadPart(part));var d=a.GetDocument().ToXml();for(var n=0;n<a.GetPageCount();n++)d.Root!.Element(OfdXml.Namespace+"Pages")!.Elements().ElementAt(n).SetAttributeValue("BaseLoc","/"+a.GetPagePath(n+1));d.Root!.Elements(OfdXml.Namespace+"Attachments").Remove();d.Root.Add(OfdXml.Element("Attachments","/second-index.xml"));b.AddXml("other/Document.xml",d);b.AddXml("second-index.xml",AttachmentList.ToXml([new("second","第二份","/OFD.xml")]));
        // Root replacement is needed because builder intentionally refuses duplicate part names.
        using var staged=Open(b);var full=new OfdPackageBuilder();foreach(var part in staged.Parts)if(part!="OFD.xml")full.AddPart(part,staged.ReadPart(part));full.AddXml("OFD.xml",new OfdRoot([a.Root.Documents[0],new(new("same-doc-id"),"other/Document.xml")]).ToXml());using var multi=Open(full);using var merged=Open(OfdMerger.Build([new(multi,1,Pages:[2]),new(multi,0,Pages:[1])]));Equal("second,a",string.Join(',',merged.GetAttachments().Select(x=>x.Metadata.Id)));Exact(multi.ReadAttachment("second",1),merged.ReadAttachment("second"));var selected=PdfExporter.Build(multi,documentIndex:1,embedAttachments:true);Equal(1,Encoding.ASCII.GetString(selected).Split("/Type /Filespec ").Length-1);}
    private static void NoChange()
    {using var a=Source(attach:false);Exact(PdfExporter.Build(a),PdfExporter.Build(a,embedAttachments:true));using var r=Open(new OfdEditor(a,modificationDate:new(2026,10,28)).Build());Equal(0,r.GetAttachments().Count);}
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte difference.");}
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
}
