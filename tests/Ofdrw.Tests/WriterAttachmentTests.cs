using System.Text;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class WriterAttachmentTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Writer attachments retain opaque Unicode metadata bytes empty files and global IDs",Metadata),
        ("Writer default replaces only first same-name entry then appends matching pinned Java",Names),
        ("Writer attachment payloads and generated package snapshots are detached and deterministic",Snapshots),
        ("Writer attachment normal refusals retain IDs and live state while charging attempts",Atomic),
        ("Writer attachment exact count input payload operation and metadata budgets refuse overflow",Budgets),
        ("Writer full128 attachment catalog admits first-name replacement but refuses extra append",Full),
        ("Writer empty attachments permit zero-byte limits and old constructor remains present",Empty),
        ("Writer generated attachments survive reader native explicit PDF page editing and merge",Pipeline),
        ("Writer global ID exhaustion refuses attachment registration without live mutation",IdOverflow)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static FixedDocumentBuilder New(AttachmentWriteLimits? l=null){var d=l==null?new FixedDocumentBuilder(new("owned156")):new(new("owned156"),null,l);d.AddPage();return d;}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Read(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static byte[] Payload="中文 data\0"u8.ToArray();
    static void Metadata()
    {
        var d=New();var id=d.AddAttachment(new("../中文.csv","text/csv","2026-11-04T05:00:01","2026-11-03",false,"invoice"),Payload);var zero=d.AddAttachment(new("empty.txt"),[]);
        using var r=Read(d.BuildPackage());var rows=r.GetAttachments();Eq(2,rows.Count);Eq(id,rows[0].Metadata.Id);Eq("../中文.csv",rows[0].Metadata.Name);Eq(false,rows[0].Metadata.Visible);Eq("invoice",rows[0].Metadata.Usage);Eq("2026-11-03",rows[0].Metadata.ModificationDate);Eq("2026-11-04T05:00:01",rows[0].Metadata.CreationDate);Eq("text/csv",rows[0].Metadata.Format);Eq(Payload.Length/1024d,rows[0].Metadata.SizeKiB);Eq(0L,rows[1].ByteLength);Eq(true,r.ReadAttachment(id).SequenceEqual(Payload));Eq(0,r.ReadAttachment(zero).Length);
        var graphicIds=r.GetDocument().Pages.Select(p=>p.Id.Value).ToHashSet();Eq(false,graphicIds.Contains(uint.Parse(id)));Eq(true,r.GetDocument().MaxUnitId>=uint.Parse(zero));Eq(true,rows.All(a=>a.PartPath!.StartsWith("Doc_0/Attachments/Payload-",StringComparison.Ordinal)));Eq(false,r.Parts.Any(p=>p.Contains("中文",StringComparison.Ordinal)));
    }
    static void Names()
    {
        var d=New();var a=d.AddAttachment(new("same"),[1]);var b=d.AddAttachment(new("same"),[2],true);var c=d.AddAttachment(new("Same"),[3]);var replacement=d.AddAttachment(new("same"),[4]);
        using var r=Read(d.BuildPackage());Eq(true,r.GetAttachments().Select(a=>a.Metadata.Id).SequenceEqual(new[]{b,c,replacement}));Eq(false,r.Parts.Contains("Doc_0/Attachments/Payload-"+a+".bin"));Eq((byte)2,r.ReadAttachment(b).Single());Eq((byte)4,r.ReadAttachment(replacement).Single());Eq(3,d.AttachmentUsage.Attachments);Eq(3L,d.AttachmentUsage.PayloadBytes);
    }
    static void Snapshots()
    {
        var d=New();var raw=Payload.ToArray();var id=d.AddAttachment(new("original"),raw);raw.AsSpan().Clear();var first=d.BuildPackage();var bytes=Bytes(first);d.AddAttachment(new("original"),[9]);Eq(true,Bytes(first).SequenceEqual(bytes));using var r=Read(first);Eq(true,r.ReadAttachment(id).SequenceEqual(Payload));Eq(true,Bytes(d.BuildPackage()).SequenceEqual(Bytes(d.BuildPackage())));
    }
    static void Atomic()
    {
        var d=New();var good=d.AddAttachment(new("original"),[1]);var before=Bytes(d.BuildPackage());var usage=d.AttachmentUsage;
        Refuse<InvalidDataException>(()=>d.AddAttachment(new("bad\u0001"),[2]));Refuse<NotSupportedException>(()=>d.AddAttachment(new("original",CreationDate:"2026-11-04Z"),[3]));Refuse<ArgumentNullException>(()=>d.AddAttachment(null!,[4]));
        Eq(true,Bytes(d.BuildPackage()).SequenceEqual(before));Eq(usage.PayloadBytes,d.AttachmentUsage.PayloadBytes);Eq(usage.MetadataCharacters,d.AttachmentUsage.MetadataCharacters);Eq(4,d.AttachmentUsage.Operations);Eq(4L,d.AttachmentUsage.InputBytes);
        var next=d.AddAttachment(new("next"),[5]);Eq(uint.Parse(good)+1,uint.Parse(next));
    }
    static void Budgets()
    {
        var d=New(new(MaxAttachments:1,MaxPayloadBytes:2,MaxTotalPayloadBytes:2,MaxInputBytes:5,MaxOperations:4));d.AddAttachment(new("x"),[1,2]);Refuse<InvalidDataException>(()=>d.AddAttachment(new("y"),[3]));d.AddAttachment(new("x"),[4]);Refuse<InvalidDataException>(()=>d.AddAttachment(new("x"),[5,6]));Eq(1L,d.AttachmentUsage.PayloadBytes);Refuse<InvalidDataException>(()=>d.AddAttachment(new("x"),[]));
        var measured=New();measured.AddAttachment(new("escaped & 中文"),[1]);var n=measured.AttachmentUsage.MetadataCharacters;Eq(true,n>"escaped & 中文".Length);
        New(new(MaxMetadataCharacters:n)).AddAttachment(new("escaped & 中文"),[1]);Refuse<InvalidDataException>(()=>New(new(MaxMetadataCharacters:n-1)).AddAttachment(new("escaped & 中文"),[1]));
        var copies=New(new(MaxTotalPayloadBytes:2));copies.AddAttachment(new("same"),[1]);copies.AddAttachment(new("same"),[2],true);copies.AddAttachment(new("same"),[3]);Eq(2L,copies.AttachmentUsage.PayloadBytes);Refuse<InvalidDataException>(()=>copies.AddAttachment(new("same"),[4,5]));
        foreach(var l in new[]{new AttachmentWriteLimits(MaxAttachments:129),new(MaxPayloadBytes:16*1024*1024+1),new(MaxTotalPayloadBytes:32*1024*1024+1),new(MaxInputBytes:128*1024*1024+1),new(MaxOperations:1025),new(MaxMetadataCharacters:32769)})Refuse<ArgumentOutOfRangeException>(()=>New(l));
    }
    static void Full()
    {
        var d=New();for(var i=0;i<128;i++)d.AddAttachment(new("name"+i),[]);d.AddAttachment(new("name0"),[]);Eq(128,d.AttachmentUsage.Attachments);Refuse<InvalidDataException>(()=>d.AddAttachment(new("name0"),[],true));using var r=Read(d.BuildPackage());Eq(128,r.GetAttachments().Count);Eq("name1",r.GetAttachments()[0].Metadata.Name);Eq("name0",r.GetAttachments()[^1].Metadata.Name);
    }
    static void Empty()
    {
        var old=typeof(FixedDocumentBuilder).GetConstructor([typeof(DocumentInfo),typeof(Box?)]);Eq(true,old!=null);var d=New(new(MaxPayloadBytes:0,MaxTotalPayloadBytes:0,MaxInputBytes:0));d.AddAttachment(new("empty"),[]);using var r=Read(d.BuildPackage());Eq(0,r.ReadAttachment(r.GetAttachments().Single().Metadata.Id).Length);
        var body=New();using var plain=Read(body.BuildPackage());Eq(null,plain.GetDocument().Attachments);Eq(0,plain.GetAttachments().Count);Eq(false,plain.Parts.Contains("Doc_0/Attachments.xml"));
    }
    static void Pipeline()
    {
        var d=New();var body=d.BuildPackage();var id=d.AddAttachment(new("中文.csv"),Payload);var p=d.BuildPackage();using var plain=Read(body);using var source=Read(p);Eq(true,PageRasterizer.Render(plain,1,100,120).SequenceEqual(PageRasterizer.Render(source,1,100,120)));Refuse<NotSupportedException>(()=>PdfExporter.Build(source));Eq(true,PdfExporter.Build(source,embedAttachments:true).Length>500);
        using var edit=Read(new OfdEditor(source,modificationDate:new(2026,11,4)).DuplicatePage(1,2).Build());Eq(2,edit.GetPageCount());Eq(1,edit.GetAttachments().Count);Eq(true,edit.ReadAttachment(id).SequenceEqual(Payload));
        using var merged=Read(OfdMerger.Build([new(plain),new(source)]));Eq(2,merged.GetPageCount());Eq(true,merged.ReadAttachment(id).SequenceEqual(Payload));
        using var repeated=Read(OfdMerger.Build([new(source),new(source)]));Eq(2,repeated.GetPageCount());Eq(1,repeated.GetAttachments().Count);
        using var independent=Read(p);Refuse<NotSupportedException>(()=>OfdMerger.Build([new(source),new(independent)]));
    }
    static void IdOverflow()
    {
        var d=New();typeof(FixedDocumentBuilder).GetField("lastId",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.SetValue(d,uint.MaxValue);
        Refuse<OverflowException>(()=>d.AddAttachment(new("x"),[]));Eq(0,d.AttachmentUsage.Attachments);Eq(0L,d.AttachmentUsage.PayloadBytes);
    }
}
