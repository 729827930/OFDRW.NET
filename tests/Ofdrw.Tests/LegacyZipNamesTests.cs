using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class LegacyZipNamesTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Explicit legacy GBK ZIP names decode Chinese paths DBCS trail slashlike byte and directories",Names),
        ("Explicit legacy GBK ZIP names preserve EFS UTF8 precedence and default contracts",Mixed),
        ("Explicit legacy GBK ZIP names reject invalid bytes escapes duplicate decoded paths and extras",Malformed),
        ("Explicit legacy GBK ZIP names preserve local central CRC and copy failure guards",Integrity),
        ("Explicit legacy GBK ZIP names retain byte entry XML bounds and stream ownership",Bounds),
        ("Explicit legacy GBK OFD import normalizes Chinese resources template attachment and page editing",Pipeline)
    ];
    internal sealed record Wire(byte[] Name,ushort Flags,byte[] Data,ushort Method=0,byte[]? LocalExtra=null,byte[]? CentralExtra=null);
    static readonly Encoding Gbk=CodePagesEncodingProvider.Instance.GetEncoding(936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback)!;
    static readonly PackageLimits Legacy=new(){EntryNameEncoding=PackageEntryNameEncoding.Gbk};
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static void Same(byte[] a,byte[] b)=>Eq(true,a.AsSpan().SequenceEqual(b));
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FileNotFoundException or System.Xml.XmlException){return;}throw new Exception("Expected bounded refusal");}
    static uint Crc(byte[] data){var v=uint.MaxValue;foreach(var b in data){v^=b;for(var i=0;i<8;i++)v=(v&1)!=0?0xedb88320^(v>>1):v>>1;}return~v;}
    internal static byte[] Archive(params Wire[] entries)
    {
        using var output=new MemoryStream();using var w=new BinaryWriter(output,Encoding.UTF8,true);var central=new List<(Wire E,uint Offset,byte[] Packed)>();
        foreach(var e in entries)
        {
            var data=e.Data;if(e.Method==8){using var packed=new MemoryStream();using(var z=new DeflateStream(packed,CompressionLevel.Optimal,true))z.Write(e.Data);data=packed.ToArray();}var offset=(uint)output.Length;var extra=e.LocalExtra??[];central.Add((e,offset,data));w.Write(0x04034b50u);w.Write((ushort)20);w.Write(e.Flags);w.Write(e.Method);w.Write(0u);w.Write(Crc(e.Data));w.Write((uint)data.Length);w.Write((uint)e.Data.Length);w.Write((ushort)e.Name.Length);w.Write((ushort)extra.Length);w.Write(e.Name);w.Write(extra);w.Write(data);
        }
        var start=(uint)output.Length;
        foreach(var(e,offset,data)in central){var extra=e.CentralExtra??[];w.Write(0x02014b50u);w.Write((ushort)20);w.Write((ushort)20);w.Write(e.Flags);w.Write(e.Method);w.Write(0u);w.Write(Crc(e.Data));w.Write((uint)data.Length);w.Write((uint)e.Data.Length);w.Write((ushort)e.Name.Length);w.Write((ushort)extra.Length);w.Write((ushort)0);w.Write((ushort)0);w.Write((ushort)0);w.Write(0u);w.Write(offset);w.Write(e.Name);w.Write(extra);}
        var size=(uint)output.Length-start;w.Write(0x06054b50u);w.Write((ushort)0);w.Write((ushort)0);w.Write((ushort)entries.Length);w.Write((ushort)entries.Length);w.Write(size);w.Write(start);w.Write((ushort)0);return output.ToArray();
    }
    static OfdPackage Open(byte[] b,PackageLimits? l=null)=>OfdPackage.Open(new MemoryStream(b,false),l??Legacy);
    static void Names()
    {
        var name="中文/乗/文档.txt";var raw=Gbk.GetBytes(name);Eq(true,raw.Contains((byte)0x5c));var bytes=Archive(new Wire(raw,0,"中文内容"u8.ToArray(),8),new(Gbk.GetBytes("空目录/"),0,[]));var snapshot=bytes.ToArray();using var p=Open(bytes);Eq(name,p.Parts.Single());Same("中文内容"u8.ToArray(),p.ReadPart(name));using var copy=new MemoryStream();var proof=p.CopyPartTo(name,copy);Same("中文内容"u8.ToArray(),copy.ToArray());Eq(name,proof.Location);Eq(2,p.VerifyAllParts().Parts.Count);Eq(true,p.GetDirectory().ContainsDirectory("空目录"));Same(snapshot,bytes);
    }
    static void Mixed()
    {
        var raw=Archive(new Wire(Gbk.GetBytes("中文.txt"),0,[1]),new(Encoding.UTF8.GetBytes("表格.txt"),0x800,[2]),new("ascii.txt"u8.ToArray(),0,[3]));using var p=Open(raw);Eq(3,p.Parts.Count);Same([1],p.ReadPart("中文.txt"));Same([2],p.ReadPart("表格.txt"));Same([3],p.ReadPart("ascii.txt"));using var old=OfdPackage.Open(new MemoryStream(raw,false));Eq(false,old.Contains("中文.txt"));Eq(false,JsonSerializer.Serialize(new PackageLimits()).Contains("EntryNameEncoding"));
        var ascii=Archive(new Wire("same.txt"u8.ToArray(),0,[1,2,3],8));using var a=Open(ascii);using var b=OfdPackage.Open(new MemoryStream(ascii,false));Same(a.ReadPart("same.txt"),b.ReadPart("same.txt"));
    }
    static void Malformed()
    {
        foreach(var raw in new byte[][]{[0x81],[0x80],[0xff],[0x81,0x30,0x81,0x30],[0x81,0x7f]})Refuse(()=>Open(Archive(new Wire(raw,0,[1]))));
        Refuse(()=>Open(Archive(new Wire([0xc0,0xaf],0x800,[1]))));
        foreach(var name in new[]{"../x","/中文.txt","中\\文.txt","C:中文.txt"})Refuse(()=>Open(Archive(new Wire(Gbk.GetBytes(name),0,[1]))));
        Refuse(()=>Open(Archive(new Wire(Gbk.GetBytes("中文.txt"),0,[1]),new(Encoding.UTF8.GetBytes("中文.txt"),0x800,[2]))));
        foreach(var extra in new byte[][]{[0x75,0x70,0,0],[1],[1,2,4,0,1]})Refuse(()=>Open(Archive(new Wire(Gbk.GetBytes("中文.txt"),0,[1],CentralExtra:extra))));
    }
    static void Integrity()
    {
        var raw=Archive(new Wire(Gbk.GetBytes("中文.txt"),0,[1,2,3],LocalExtra:[0x75,0x70,0,0]));using(var p=Open(raw)){Refuse(()=>p.ReadPart("中文.txt"));Refuse(()=>p.VerifyAllParts());using var target=new MemoryStream();Refuse(()=>p.CopyPartTo("中文.txt",target));Eq(0L,target.Length);}
        var crc=Archive(new Wire(Gbk.GetBytes("中文.txt"),0,[1,2,3]));crc[30+Gbk.GetByteCount("中文.txt")]=8;using(var p=Open(crc)){Refuse(()=>p.VerifyAllParts());using var target=new MemoryStream();Refuse(()=>p.CopyPartTo("中文.txt",target));Eq(0L,target.Length);}
        var mismatch=Archive(new Wire(Gbk.GetBytes("中文.txt"),0,[1,2,3]));mismatch[30]=0x81;using(var p=Open(mismatch))Refuse(()=>p.ReadPart("中文.txt"));
        var flags=Archive(new Wire(Gbk.GetBytes("中文.txt"),0,[1,2,3]));flags[6]=8;using(var p=Open(flags))Refuse(()=>p.ReadPart("中文.txt"));
    }
    static void Bounds()
    {
        var bytes=Archive(new Wire(Gbk.GetBytes("中文.xml"),0,"<root>中文</root>"u8.ToArray()));
        foreach(var l in new[]{Legacy with{MaxArchiveBytes=bytes.Length-1},Legacy with{MaxEntryBytes=1},Legacy with{MaxTotalUncompressedBytes=1},Legacy with{EntryNameEncoding=(PackageEntryNameEncoding)999}})Refuse(()=>Open(bytes,l));using(var p=Open(bytes,Legacy with{MaxXmlCharacters=2}))Refuse(()=>p.ReadXml("中文.xml"));
        var stream=new MemoryStream(bytes,false);using(var p=OfdPackage.Open(stream,Legacy))_=p.ReadPart("中文.xml");Eq(true,stream.CanRead);stream.Dispose();var closed=new MemoryStream(bytes,false);using(var p=OfdPackage.Open(closed,Legacy,leaveOpen:false))_=p.ReadPart("中文.xml");Eq(false,closed.CanRead);
    }
    internal static (byte[] Legacy,byte[] Utf8) Document()
    {
        var d=new FixedDocumentBuilder(new("legacy-names194",Title:"中文旧包测试",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var template=d.AddTemplate("表头");template.AddText("中文表单",new(5,5,60,10),font,5,y:7);var image=d.AddEncodedImage(PngEncoder.EncodeRgba(2,2,[255,0,0,255,0,255,0,255,0,0,255,255,240,160,20,255]),"PNG");d.AddPage().UseTemplate(template.Id).AddImage(image,new(10,20,40,25));d.AddAttachment(new("附件资料.txt","txt"),"项目附件中文内容"u8);using var s=new MemoryStream();d.BuildPackage().Write(s);s.Position=0;using var original=OfdReader.Open(s);var parts=original.Parts.Select(p=>(Name:p.Replace("Doc_0","中文资料",StringComparison.Ordinal),Data:p.EndsWith(".xml",StringComparison.Ordinal)?Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(original.ReadPart(p)).Replace("Doc_0","中文资料",StringComparison.Ordinal)):original.ReadPart(p))).ToList();var extraName="中文资料/乗/备注.txt";parts.Add((extraName,"不丢弃的附加资料"u8.ToArray()));
        var old=Archive(parts.Select(p=>new Wire(Gbk.GetBytes(p.Name),0,p.Data,8)).Append(new(Gbk.GetBytes("空目录/"),0,[])).ToArray());var modern=Archive(parts.Select(p=>new Wire(Encoding.UTF8.GetBytes(p.Name),0x800,p.Data,8)).Append(new(Encoding.UTF8.GetBytes("空目录/"),0x800,[])).ToArray());return(old,modern);
    }
    static void Pipeline()
    {
        var(a,b)=Document();using var old=OfdReader.Open(new MemoryStream(a,false),Legacy);using var modern=OfdReader.Open(new MemoryStream(b,false));Eq(1,old.GetPageCount());Eq(0,old.ExtractText().Count);Same(PageRasterizer.Render(modern,1,160,120),PageRasterizer.Render(old,1,160,120));Same("项目附件中文内容"u8.ToArray(),old.ReadAttachment(old.GetAttachments().Single().Metadata.Id));var draft=old.CreatePackageDraft();using var s=new MemoryStream();draft.Write(s);s.Position=0;using var normalized=OfdReader.Open(s);foreach(var part in old.Parts)Same(old.ReadPart(part),normalized.ReadPart(part));using var edit=OpenReader(new OfdEditor(normalized,modificationDate:new(2026,11,5)).RotatePage(1,90).DuplicatePage(1,2).Build());Refuse(()=>OfdMerger.Build([new(normalized),new(edit)]));using var merged=OpenReader(OfdMerger.Build([new(edit,Pages:[1,2,1])]));Eq(3,merged.GetPageCount());_=PdfExporter.Build(merged,embedAttachments:true);Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"legacy-gbk.ofd"),a);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"legacy-utf8-control.ofd"),b);
    }
    static OfdReader OpenReader(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
}
