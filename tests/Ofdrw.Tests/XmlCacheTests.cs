using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class XmlCacheTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Live XML cache identity selective dirty flush and original lexical bytes",Identity),
        ("Live XML cache stages all changes before malformed XML or stale source failures",Atomic),
        ("Live XML cache disposal discard independent sessions and snapshot APIs stay explicit",Lifetime),
        ("Live XML cache enforces path count serialization input and draft aggregate budgets",Budgets),
        ("Live XML cache rejects reentrant mutations during stream import",Reentrancy),
        ("Chinese cached package editing preserves untouched bytes and supports PDF native editing merge",Workflow)
    ];
    static void Yes(bool b){if(!b)throw new Exception("XML cache assertion failed");}
    static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
    static void Reject(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or IOException or ArgumentException or InvalidOperationException or XmlException or KeyNotFoundException){return;}throw new Exception("Expected XML cache refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Flush(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static OfdPackageBuilder Pair()=>new OfdPackageBuilder().AddPart("a.xml",Encoding.UTF8.GetBytes("<?xml version='1.0'?><r a='1'>中文&#13;测试</r>\r\n")).AddPart("b.xml","<r>other</r>"u8);
    static void Identity()
    {
        var b=Pair();var root=b.GetMutableDirectory();var before=Bytes(b);using var cache=b.OpenXmlCache();var a=cache.GetXml("a.xml");Yes(ReferenceEquals(a,cache.GetXml("a.xml")));var charged=cache.InputBytesRead;_=cache.GetXml("a.xml");Yes(cache.InputBytesRead==charged&&cache.CachedPartCount==1);Yes(cache.Flush().ChangedParts.Count==0);Same(before,Bytes(b));
        a.Root!.SetAttributeValue("a","2");a.Root.SetAttributeValue("a","1");Yes(cache.Flush().ChangedParts.Count==0);Same(before,Bytes(b));
        var other=cache.GetXml("b.xml");a.Root.Value="新内容\r中文";other.Root!.Value="pending";var originalB=root.ReadPart("b.xml");var one=cache.FlushPart("a.xml");Yes(one.ChangedParts.SequenceEqual(new[]{"a.xml"})&&one.BytesCommitted==root.ReadPart("a.xml").Length);Same(originalB,root.ReadPart("b.xml"));Yes(ReferenceEquals(a,cache.GetXml("a.xml")));Yes(root.ReadXml("a.xml").Root!.Value=="新内容\r中文");
        var all=cache.Flush();Yes(all.ChangedParts.SequenceEqual(new[]{"b.xml"})&&all.ChangedParts is System.Collections.ObjectModel.ReadOnlyCollection<string>);Yes(cache.Flush().BytesCommitted==0);Yes(root.ReadXml("b.xml").Root!.Value=="pending");Reject(()=>cache.FlushPart("not-cached.xml"));
    }
    static void Atomic()
    {
        var b=Pair();var root=b.GetMutableDirectory();using var cache=b.OpenXmlCache();var a=cache.GetXml("a.xml");var z=cache.GetXml("b.xml");a.Root!.Value="first change";z.AddFirst(new XDocumentType("r",null,null,"<!ENTITY x 'bad'>"));var before=Bytes(b);Reject(()=>cache.Flush());Same(before,Bytes(b));z.DocumentType!.Remove();z.Root!.Value="second change";Yes(cache.Flush().ChangedParts.Count==2);
        a.Root.Value="next";z.Root.Value="stale pending";root.PutPart("b.xml","<r>replacement</r>"u8);before=Bytes(b);Reject(()=>cache.Flush());Same(before,Bytes(b));Reject(()=>cache.GetXml("b.xml"));Yes(cache.FlushPart("a.xml").ChangedParts.Count==1);Yes(root.ReadXml("b.xml").Root!.Value=="replacement");Yes(cache.Discard("b.xml"));Yes(cache.GetXml("b.xml").Root!.Value=="replacement");
        root.RemovePart("a.xml");Reject(()=>cache.FlushPart("a.xml"));Yes(cache.Discard("a.xml"));Reject(()=>cache.GetXml("a.xml"));
    }
    static void Lifetime()
    {
        var b=Pair();var root=b.GetMutableDirectory();using var one=b.OpenXmlCache();using var two=b.OpenXmlCache();var a=one.GetXml("a.xml");_=two.GetXml("a.xml");a.Root!.Value="committed";one.Flush();Reject(()=>two.Flush());Yes(two.Discard("a.xml"));Yes(two.GetXml("a.xml").Root!.Value=="committed");
        var detached=root.ReadXml("a.xml");detached.Root!.Value="snapshot";Yes(one.Flush().ChangedParts.Count==0);root.PutXml("a.xml",detached);Reject(()=>one.Flush());Yes(one.Discard("a.xml"));var pending=one.GetXml("a.xml");pending.Root!.Value="discard";Yes(one.Discard("a.xml"));pending.Root.Value="still discarded";Yes(one.Flush().ChangedParts.Count==0&&root.ReadXml("a.xml").Root!.Value=="snapshot");
        var closing=b.OpenXmlCache();var x=closing.GetXml("a.xml");x.Root!.Value="never persisted";closing.Dispose();closing.Dispose();Yes(root.ReadXml("a.xml").Root!.Value=="snapshot");Reject(()=>closing.GetXml("a.xml"));Reject(()=>closing.Flush());Yes(!one.Discard("unknown.xml"));
    }
    static void Budgets()
    {
        var b=Pair();using var c=b.OpenXmlCache();foreach(var path in new[]{"../a.xml","/a.xml","a/../a.xml","a\\b","x:y","\uD800",new string('a',4097)})Reject(()=>c.GetXml(path));Yes(c.InputBytesRead==0);
        var many=new OfdPackageBuilder();for(var i=0;i<129;i++)many.AddPart(i+".xml","<r/>"u8);using var mc=many.OpenXmlCache();for(var i=0;i<128;i++)_=mc.GetXml(i+".xml");Reject(()=>mc.GetXml("128.xml"));Yes(mc.CachedPartCount==128);
        var stage=new OfdPackageBuilder();for(var i=0;i<6;i++)stage.AddPart(i+".xml","<r/>"u8);using var sc=stage.OpenXmlCache();for(var i=0;i<6;i++)sc.GetXml(i+".xml").Root!.Value=new string('x',3*1024*1024);var before=Bytes(stage);Reject(()=>sc.Flush());Same(before,Bytes(stage));for(var i=0;i<6;i++)sc.GetXml(i+".xml").Root!.Value="bounded";Yes(sc.Flush().ChangedParts.Count==6);
        var malformed=new OfdPackageBuilder().AddPart("big.xml",new byte[16*1024*1024]);using var bad=malformed.OpenXmlCache();for(var i=0;i<4;i++)Reject(()=>bad.GetXml("big.xml"));Yes(bad.InputBytesRead==64L*1024*1024);Reject(()=>bad.GetXml("big.xml"));Yes(bad.CachedPartCount==0&&bad.InputBytesRead==64L*1024*1024);
        var full=Pair();var zero=new byte[16*1024*1024];for(var i=0;i<3;i++)full.AddPart(i+".bin",zero);full.AddPart("tail.bin",zero.AsSpan(0,zero.Length-1024));using var fc=full.OpenXmlCache();fc.GetXml("a.xml").Root!.Value=new string('x',2048);var original=full.GetMutableDirectory().ReadPart("a.xml");Reject(()=>fc.Flush());Same(original,full.GetMutableDirectory().ReadPart("a.xml"));
        var limited=Pair();using var lc=limited.OpenXmlCache();var xml=lc.GetXml("a.xml");xml.Root!.Value=new string('x',4*1024*1024);Reject(()=>lc.Flush());xml.Root.ReplaceNodes(Enumerable.Range(0,100001).Select(_=>new XElement("n")));Reject(()=>lc.Flush());xml.Root.RemoveNodes();var n=xml.Root;for(var i=0;i<260;i++){var child=new XElement("n");n.Add(child);n=child;}Reject(()=>lc.Flush());
    }
    sealed class CallbackStream(Action callback):MemoryStream(new byte[]{1})
    {public override int Read(byte[] buffer,int offset,int count){callback();return base.Read(buffer,offset,count);}}
    static void Reentrancy()
    {
        var b=Pair();using var cache=b.OpenXmlCache();cache.GetXml("a.xml").Root!.Value="pending";var attempts=0;
        using var input=new CallbackStream(()=>{Reject(()=>cache.Flush());Reject(()=>cache.GetXml("b.xml"));Reject(()=>b.OpenXmlCache());attempts++;});b.GetMutableDirectory().PutPartFromStream("input.bin",input);Yes(attempts>0&&cache.Flush().ChangedParts.Count==1);
    }
    static void Workflow()
    {
        var path=Path.Combine(ThirdTests.AssetDirectory,"xml-cache");Directory.CreateDirectory(path);var d=new FixedDocumentBuilder(new("cache222",Title:"中文表单"));var f=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        d.AddPage(new(0,0,60,40)).AddText("中文测试",new(5,5,50,15),f,4,y:7);d.AddPage(new(0,0,60,40)).AddText("中文",new(5,5,50,15),f,4,y:7);var original=d.BuildPackage();original.Write(Path.Combine(path,"source.ofd"),true);
        OfdPackageBuilder draft;using(var r=Open(original))draft=r.CreatePackageDraft();using(var cache=draft.OpenXmlCache())
        {cache.GetXml("OFD.xml").Descendants(OfdXml.Namespace+"Title").Single().Value="中文容器测试";var page=cache.GetXml("Doc_0/Pages/Page_0/Content.xml");page.Descendants(OfdXml.Namespace+"TextCode").Single().Value="中文表单";page.Descendants(OfdXml.Namespace+"TextObject").Single().SetAttributeValue("Size","6");page.Descendants(OfdXml.Namespace+"TextCode").Single().SetAttributeValue("DeltaX","6 6 6");_=cache.GetXml("Doc_0/Pages/Page_1/Content.xml");Yes(cache.Flush().ChangedParts.Count==2);}
        draft.Flush(Path.Combine(path,"updated.ofd"),true);using var fresh=Open(draft);Yes(fresh.Root.Documents[0].Info.Title=="中文容器测试"&&fresh.ExtractText()[0]=="中文表单");File.WriteAllBytes(Path.Combine(path,"updated.pdf"),PdfExporter.Build(fresh));var pixels=PageRasterizer.Render(fresh,1,120,80);var png=PngEncoder.EncodeRgb(120,80,pixels);var decoded=Ofdrw.Imaging.PngImage.Decode(png);Yes(decoded.Width==120&&decoded.Height==80);for(var i=0;i<pixels.Length/3;i++){Yes(decoded.Rgba[i*4+3]==255);for(var c=0;c<3;c++)Yes(decoded.Rgba[i*4+c]==pixels[i*3+c]);}File.WriteAllBytes(Path.Combine(path,"preview.png"),png);
        using var src=Open(original);foreach(var part in src.Parts.Where(p=>p!="OFD.xml"&&p!="Doc_0/Pages/Page_0/Content.xml"))Same(src.ReadPart(part),fresh.ReadPart(part));
        var edited=new OfdEditor(fresh,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(path,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er),new(fresh)]);merged.Write(Path.Combine(path,"merged.ofd"),true);using var mr=Open(merged);Yes(mr.GetPageCount()==4);File.WriteAllBytes(Path.Combine(path,"merged.pdf"),PdfExporter.Build(mr));
    }
}
