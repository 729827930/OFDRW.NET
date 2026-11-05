using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;

internal static class XmlDirectoryFlushTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Directory XML flush selects recursive case-sensitive component scope and preserves lexical bytes",Scope),
        ("Directory XML flush isolates outside malformed stale and removed cache entries",Isolation),
        ("Directory XML flush validates whole selected subtree before commit and preserves retry baselines",Atomic),
        ("Directory XML flush retains global serialization budget across partial commits",Budget),
        ("Directory XML flush validates paths existence empty directories disposal and reentrancy",Guards),
        ("Chinese multidocument directory XML flush supports staged resources PDF native editing and merge",Workflow)
    ];
    static void Yes(bool b){if(!b)throw new Exception("Directory XML flush assertion failed");}
    static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
    static void Reject(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or IOException or ArgumentException or InvalidOperationException or XmlException){return;}throw new Exception("Expected directory XML refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Flush(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static OfdPackageBuilder Draft()
    {
        var b=new OfdPackageBuilder();foreach(var p in new[]{"root.xml","Doc/a.xml","Doc/sub/b.xml","Doc/unchanged.xml","Doc2/a.xml","doc/a.xml"})b.AddPart(p,Encoding.UTF8.GetBytes("<?xml version='1.0'?><r>中文&#13;原文</r>\r\n"));
        b.GetMutableDirectory().CreateDirectory("Empty");return b;
    }
    static void Scope()
    {
        var b=Draft();using var c=b.OpenXmlCache();using var before=OfdPackage.Open(new MemoryStream(Bytes(b),false));
        foreach(var p in before.Parts.Where(p=>p.EndsWith(".xml")))c.GetXml(p).Root!.Value="修改";
        var unchanged=c.GetXml("Doc/unchanged.xml");unchanged.Root!.Value="中文\r原文";var a=c.GetXml("Doc/a.xml");var count=c.CachedPartCount;var charged=c.InputBytesRead;
        var result=c.FlushDirectory("Doc");Yes(result.ChangedParts.SequenceEqual(new[]{"Doc/a.xml","Doc/sub/b.xml"}));using var after=OfdPackage.Open(new MemoryStream(Bytes(b),false));
        Yes(result.BytesCommitted==result.ChangedParts.Sum(p=>(long)after.ReadPart(p).Length));
        foreach(var p in before.Parts.Except(result.ChangedParts))Same(before.ReadPart(p),after.ReadPart(p));
        Yes(c.FlushDirectory("Doc").BytesCommitted==0&&ReferenceEquals(a,c.GetXml("Doc/a.xml"))&&c.CachedPartCount==count&&c.InputBytesRead==charged);
        Yes(c.FlushDirectory("").ChangedParts.SequenceEqual(new[]{"Doc2/a.xml","doc/a.xml","root.xml"}));Yes(c.Flush().BytesCommitted==0);
    }
    static void Isolation()
    {
        var b=Draft();using var c=b.OpenXmlCache();c.GetXml("Doc/a.xml").Root!.Value="提交";
        c.GetXml("Doc2/a.xml").AddFirst(new XDocumentType("r",null,null,"<!ENTITY x 'bad'>"));
        c.GetXml("doc/a.xml").Root!.Value="stale";b.GetMutableDirectory("doc").PutPart("a.xml","<r>replacement</r>"u8);
        c.GetXml("root.xml").Root!.Value="removed";b.GetMutableDirectory().RemovePart("root.xml");
        var outside=b.GetMutableDirectory("Doc2").ReadPart("a.xml");Yes(c.FlushDirectory("Doc").ChangedParts.Count==1);Same(outside,b.GetMutableDirectory("Doc2").ReadPart("a.xml"));Reject(()=>c.Flush());
        Yes(c.FlushDirectory("Empty").BytesCommitted==0);c.Discard("root.xml");c.Discard("doc/a.xml");c.GetXml("Doc2/a.xml").DocumentType!.Remove();Yes(c.FlushDirectory("Doc2").BytesCommitted==0);
    }
    static void Atomic()
    {
        var b=Draft();using var c=b.OpenXmlCache();var a=c.GetXml("Doc/a.xml");var z=c.GetXml("Doc/sub/b.xml");a.Root!.Value="先修改";z.AddFirst(new XDocumentType("r",null,null,null));var before=Bytes(b);Reject(()=>c.FlushDirectory("Doc"));Same(before,Bytes(b));
        z.DocumentType!.Remove();z.Root!.Value="后修改";Yes(c.FlushDirectory("Doc").ChangedParts.Count==2);
        a.Root.Value="next";z.Root.Value="conflict";b.GetMutableDirectory("Doc/sub").PutPart("b.xml","<r>replacement</r>"u8);before=Bytes(b);Reject(()=>c.FlushDirectory("Doc"));Same(before,Bytes(b));
        c.Discard("Doc/sub/b.xml");Yes(c.FlushDirectory("Doc").ChangedParts.SequenceEqual(new[]{"Doc/a.xml"}));
        _=c.GetXml("Doc/sub/b.xml");b.GetMutableDirectory("Doc/sub").RemovePart("b.xml");Reject(()=>c.FlushDirectory("Doc/sub"));before=Bytes(b);Reject(()=>c.FlushDirectory("Doc"));Same(before,Bytes(b));
    }
    static void Budget()
    {
        var b=new OfdPackageBuilder();for(var i=0;i<6;i++)b.AddPart($"D{i}/a.xml","<r/>"u8);using var c=b.OpenXmlCache();
        for(var i=0;i<6;i++)c.GetXml($"D{i}/a.xml").Root!.Value=new string('x',3*1024*1024);
        for(var i=0;i<5;i++)Yes(c.FlushDirectory($"D{i}").ChangedParts.Count==1);
        var before=Bytes(b);Reject(()=>c.FlushDirectory("D5"));Same(before,Bytes(b));
        c.GetXml("D0/a.xml").Root!.Value="small";Yes(c.FlushDirectory("D0").ChangedParts.Count==1);Yes(c.FlushDirectory("D5").ChangedParts.Count==1);Yes(c.Flush().ChangedParts.Count==0);
    }
    sealed class CallbackStream(Action callback):MemoryStream(new byte[]{1})
    {public override int Read(byte[] buffer,int offset,int count){callback();return base.Read(buffer,offset,count);}}
    static void Guards()
    {
        var b=Draft();using var c=b.OpenXmlCache();var before=Bytes(b);foreach(var p in new[]{"../Doc","/Doc","Doc/","Doc//sub","Doc/../Doc","Doc\\sub","x:y","\uD800",new string('a',4097),"missing","DOC","Doc/a.xml"})Reject(()=>c.FlushDirectory(p));Reject(()=>c.FlushDirectory(null!));Same(before,Bytes(b));Yes(c.CachedPartCount==0&&c.InputBytesRead==0);
        Yes(c.FlushDirectory("Doc").BytesCommitted==0);Yes(c.FlushDirectory("Empty").BytesCommitted==0);
        b.GetMutableDirectory("Doc").PutPart("uncached.xml","not XML"u8);Yes(c.FlushDirectory("Doc").BytesCommitted==0);
        c.GetXml("Doc/a.xml").Root!.Value="pending";var attempts=0;using(var input=new CallbackStream(()=>{Reject(()=>c.FlushDirectory("Doc"));attempts++;}))b.GetMutableDirectory().PutPartFromStream("binary",input);Yes(attempts>0&&c.FlushDirectory("Doc").ChangedParts.Count==1);
        c.Dispose();Reject(()=>c.FlushDirectory("Doc"));
    }
    static void Workflow()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"directory-flush");Directory.CreateDirectory(dir);
        var d=new FixedDocumentBuilder(new("directory229",Title:"中文表单"));var f=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        d.AddPage(new(0,0,60,40)).AddText("中文测试",new(5,5,50,15),f,4,y:7);
        d.AddPage(new(0,0,60,40)).AddText("中文表单",new(5,5,50,15),f,4,y:7);
        using var single=Open(d.BuildPackage());var combined=new OfdPackageBuilder();var bodies=new List<DocumentBody>();
        foreach(var prefix in new[]{"First/","Second/"})
        {
            foreach(var p in single.Parts.Where(p=>p!="OFD.xml"))combined.AddPart(prefix+p,single.ReadPart(p));
            bodies.Add(single.Root.Documents[0]with{Info=single.Root.Documents[0].Info with{DocId="directory229-"+prefix},DocumentRoot=prefix+single.Root.Documents[0].DocumentRoot});
        }
        combined.AddXml("OFD.xml",new OfdRoot(bodies).ToXml());combined.Flush(Path.Combine(dir,"source.ofd"),true);
        using var source=Open(combined);var draft=source.CreatePackageDraft();using var cache=draft.OpenXmlCache();
        cache.GetXml("OFD.xml").Descendants(OfdXml.Namespace+"Title").First().Value="待提交标题";
        var second=cache.GetXml("Second/Doc_0/Pages/Page_0/Content.xml");second.AddFirst(new XDocumentType("Page",null,null,null));
        foreach(var page in new[]{"Page_0","Page_1"})cache.GetXml($"First/Doc_0/Pages/{page}/Content.xml").Descendants(OfdXml.Namespace+"TextObject").Single().SetAttributeValue("Size","5");
        // Position advances are caller-owned when editing raw XML.
        foreach(var page in new[]{"Page_0","Page_1"})cache.GetXml($"First/Doc_0/Pages/{page}/Content.xml").Descendants(OfdXml.Namespace+"TextCode").Single().SetAttributeValue("DeltaX","5 5 5");
        var flushed=cache.FlushDirectory("First");Yes(flushed.ChangedParts.Count==2);Reject(()=>cache.Flush());draft.Flush(Path.Combine(dir,"updated.ofd"),true);
        using var updated=Open(draft);Same(source.ReadPart("OFD.xml"),updated.ReadPart("OFD.xml"));foreach(var p in source.Parts.Except(flushed.ChangedParts))Same(source.ReadPart(p),updated.ReadPart(p));
        Yes(updated.Root.Documents.Count==2&&updated.ExtractText().SequenceEqual(new[]{"中文测试","中文表单"})&&updated.ExtractText(1).SequenceEqual(new[]{"中文测试","中文表单"}));File.WriteAllBytes(Path.Combine(dir,"updated.pdf"),PdfExporter.Build(updated));
        var edited=new OfdEditor(updated,documentIndex:0,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er),new(updated,1)]);merged.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(merged);Yes(mr.GetPageCount()==4);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr));
    }
}
