using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class DraftDirectoryRemovalTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Draft subtree removal distinguishes ordinal siblings and reports files explicit directories and bytes",Tree),
        ("Draft subtree removal supports inferred empty and nested directories without deleting its parent",Inferred),
        ("Draft subtree removal rejects invalid missing file and vanished addresses without mutation",Failures),
        ("Draft subtree removal preserves live cache conflicts and never resurrects removed XML",Cache),
        ("Draft subtree removal honors draft budgets and active stream callback guard",Guards),
        ("Chinese draft subtree removal preserves document bytes PDF native editing and merge",Workflow)
    ];
    static void Yes(bool b){if(!b)throw new Exception("Draft removal assertion failed");}
    static void Reject<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Flush(m);return m.ToArray();}
    static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static void Tree()
    {
        var b=new OfdPackageBuilder();var r=b.GetMutableDirectory();var x=r.CreateDirectory("资源");x.CreateDirectory("空");x.CreateDirectory("层").PutPart("a",[1,2,3]);x.PutPart("z",[]);
        r.CreateDirectory("资源2").PutPart("same",[9]);r.CreateDirectory("A").PutPart("case",[4]);r.CreateDirectory("a").PutPart("case",[5]);r.PutPart("keep",[6]);
        var report=r.RemoveDirectory("资源");Yes(report.Location=="资源"&&report.BytesRemoved==3);Yes(report.RemovedParts.SequenceEqual(new[]{"资源/z","资源/层/a"}));Yes(report.RemovedExplicitDirectories.SequenceEqual(new[]{"资源","资源/层","资源/空"}));
        Reject<NotSupportedException>(()=>((IList<string>)report.RemovedParts).Add("x"));Reject<NotSupportedException>(()=>((IList<string>)report.RemovedExplicitDirectories).Clear());
        Same([9],r.GetDirectory("资源2").ReadPart("same"));Same([6],r.ReadPart("keep"));r.RemoveDirectory("A");Same([5],r.GetDirectory("a").ReadPart("case"));Reject<DirectoryNotFoundException>(()=>x.ReadPart("z"));
        r.CreateDirectory("资源").PutPart("new",[7]);Same([7],x.ReadPart("new")); // Borrowed handles are addresses, not generation identities.
        Yes(report.RemovedParts.Count==2&&report.BytesRemoved==3);
    }
    static void Inferred()
    {
        var b=new OfdPackageBuilder().AddPart("top/child/data",[1]).AddPart("top/childish/data",[2]);var r=b.GetMutableDirectory();var top=r.GetDirectory("top");var report=top.RemoveDirectory("child");Yes(report.RemovedExplicitDirectories.Count==0&&report.BytesRemoved==1);Same([2],top.GetDirectory("childish").ReadPart("data"));top.RemoveDirectory("childish");Reject<DirectoryNotFoundException>(()=>top.CreateDirectory("new"));
        var explicitTop=r.CreateDirectory("top");explicitTop.CreateDirectory("empty").CreateDirectory("nested");var empty=explicitTop.RemoveDirectory("empty");Yes(empty.RemovedParts.Count==0&&empty.RemovedExplicitDirectories.Count==2&&empty.BytesRemoved==0);Yes(explicitTop.Directories.Count==0&&r.Directories.Contains("top"));
        r.RemoveDirectory("top");using var p=OfdPackage.Open(new MemoryStream(Bytes(b)));Yes(p.Parts.Count==0);
    }
    static void Failures()
    {
        var b=new OfdPackageBuilder().AddPart("child/file",[1]).AddPart("file",[2]);var r=b.GetMutableDirectory();var before=Bytes(b);
        foreach(var name in new[]{""," ",".","..","child/","child/file","/child","child\\file","x:y","\uD800",new string('x',4097),"missing","file"})
        {try{r.RemoveDirectory(name);throw new Exception("Expected refusal: "+name);}catch(Exception e)when(e is ArgumentException or InvalidDataException or DirectoryNotFoundException){}Same(before,Bytes(b));}
        Reject<ArgumentException>(()=>r.RemoveDirectory(null!));Same(before,Bytes(b));
        var child=r.GetDirectory("child");r.RemoveDirectory("child");before=Bytes(b);Reject<DirectoryNotFoundException>(()=>child.RemoveDirectory("anything"));Same(before,Bytes(b));Reject<DirectoryNotFoundException>(()=>r.RemoveDirectory("child"));Same(before,Bytes(b));
    }
    static void Cache()
    {
        var b=new OfdPackageBuilder().AddPart("removed/a.xml","<r>old</r>"u8).AddPart("keep/b.xml","<r>keep</r>"u8);var r=b.GetMutableDirectory();using var c=b.OpenXmlCache();using var second=b.OpenXmlCache();
        c.GetXml("removed/a.xml").Root!.Value="pending";second.GetXml("removed/a.xml").Root!.Value="second";c.GetXml("keep/b.xml").Root!.Value="retained edit";r.RemoveDirectory("removed");var before=Bytes(b);
        Reject<InvalidOperationException>(()=>c.Flush());Reject<InvalidOperationException>(()=>second.Flush());Same(before,Bytes(b));Yes(c.FlushDirectory("keep").ChangedParts.SequenceEqual(new[]{"keep/b.xml"}));
        r.CreateDirectory("removed").PutPart("a.xml","<r>old</r>"u8);before=Bytes(b);Reject<InvalidOperationException>(()=>c.FlushDirectory("removed"));Reject<InvalidOperationException>(()=>second.GetXml("removed/a.xml"));Same(before,Bytes(b));
        Yes(c.Discard("removed/a.xml"));Yes(c.GetXml("removed/a.xml").Root!.Value=="old");Yes(c.Flush().ChangedParts.Count==0);second.Dispose();Yes(r.GetDirectory("keep").ReadXml("b.xml").Root!.Value=="retained edit");
    }
    sealed class Callback(Action action):MemoryStream(new byte[]{1}){public override int Read(byte[] b,int o,int n){action();return base.Read(b,o,n);}}
    static void Guards()
    {
        var b=new OfdPackageBuilder().AddPart("dir/part",[1]);var r=b.GetMutableDirectory();var before=Bytes(b);using var input=new Callback(()=>r.RemoveDirectory("dir"));Reject<InvalidOperationException>(()=>r.PutPartFromStream("input",input));Same(before,Bytes(b));Yes(r.RemoveDirectory("dir").BytesRemoved==1);
        var many=new OfdPackageBuilder().AddPart("dir/part",[1]);var root=many.GetMutableDirectory();for(var i=0;i<10000;i++)many.AddPart("p"+i,[]);Reject<InvalidDataException>(()=>root.RemoveDirectory("dir"));using var raw=new MemoryStream();many.Write(raw);using var zip=new System.IO.Compression.ZipArchive(new MemoryStream(raw.ToArray()));Yes(zip.Entries.Count==10001&&zip.GetEntry("dir/part")!=null);
        var deep=new OfdPackageBuilder().AddPart("dir/part",[1]);var dr=deep.GetMutableDirectory();deep.AddPart(string.Join('/',Enumerable.Repeat("a",34)),[]);Reject<InvalidDataException>(()=>dr.RemoveDirectory("dir"));
    }
    static void Workflow()
    {
        var path=Path.Combine(ThirdTests.AssetDirectory,"directory-removal");Directory.CreateDirectory(path);var d=new FixedDocumentBuilder(new("removal240",Title:"中文表单"));var f=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        d.AddPage(new(0,0,60,40)).AddText("中文测试",new(5,5,50,15),f,4,y:7);d.AddPage(new(0,0,60,40)).AddText("中文表单",new(5,5,50,15),f,4,y:7);var baseline=d.BuildPackage();baseline.Flush(Path.Combine(path,"baseline.ofd"),true);
        var root=baseline.GetMutableDirectory();var extra=root.CreateDirectory("废弃资源");extra.CreateDirectory("空目录");extra.CreateDirectory("层").PutXml("说明.xml",new(new XElement("note","中文草稿")));extra.PutPart("旧图.png",PngEncoder.EncodeRgb(2,1,[255,0,0,0,255,0]));root.CreateDirectory("废弃资源2").PutPart("keep.bin",[0,255]);baseline.Flush(Path.Combine(path,"source.ofd"),true);
        OfdPackageBuilder draft;using(var source=Open(baseline))draft=source.CreatePackageDraft();using(var cache=draft.OpenXmlCache()){cache.GetXml("废弃资源/层/说明.xml").Root!.Value="不能复活";draft.GetMutableDirectory().RemoveDirectory("废弃资源");Reject<InvalidOperationException>(()=>cache.Flush());}
        draft.Flush(Path.Combine(path,"updated.ofd"),true);using var fresh=Open(draft);Yes(fresh.ExtractText().SequenceEqual(new[]{"中文测试","中文表单"}));File.WriteAllBytes(Path.Combine(path,"updated.pdf"),PdfExporter.Build(fresh));var rgb=PageRasterizer.Render(fresh,1,120,80);File.WriteAllBytes(Path.Combine(path,"preview.png"),PngEncoder.EncodeRgb(120,80,rgb));
        using var src=Open(baseline);foreach(var part in fresh.Parts)Same(src.ReadPart(part),fresh.ReadPart(part));
        var edited=new OfdEditor(fresh,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(path,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er),new(fresh)]);merged.Write(Path.Combine(path,"merged.ofd"),true);using var mr=Open(merged);Yes(mr.GetPageCount()==4);File.WriteAllBytes(Path.Combine(path,"merged.pdf"),PdfExporter.Build(mr));
    }
}
