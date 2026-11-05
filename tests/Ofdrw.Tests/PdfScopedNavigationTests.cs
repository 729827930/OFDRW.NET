using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class PdfScopedNavigationTests
{
    internal static readonly(string,Action)[] Cases=[
        ("PDF document scoped names retain default collision refusal and legacy bytes",Defaults),
        ("PDF namespacing supports long Unicode names and source identity rather than export position",Names),
        ("PDF scoped selection retains first repeated destination and refuses missing targets",Selection),
        ("PDF scoped navigation preserves global count text and outline budgets",Budgets),
        ("PDF scoped export preserves signature malformed and atomic output refusals",Refusals),
        ("Chinese multidocument PDF scoped navigation supports actual conversion editing and merge",Workflow)
    ];
    static void Yes(bool b){if(!b)throw new Exception("PDF scoped navigation assertion failed");}
    static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
    static void Reject(Action f){try{f();}catch(Exception e)when(e is NotSupportedException or InvalidDataException or ArgumentException or IOException){return;}throw new Exception("Expected scoped PDF refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static readonly PdfExportOptions Scoped=new(){NamespaceBookmarks=true};
    static string PdfName(string text)=>"<FEFF"+Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text))+">";
    static OfdPackageBuilder Source(string label="1",string first="首页",int count=5,int outlineCount=3)
    {
        var d=new FixedDocumentBuilder(new("pdf-scope223-"+label,Title:"中文表单"));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var a=d.AddPage(new(0,0,60,40));a.AddText("中文表单"+label+"A",new(5,5,50,12),font,4,y:6).SetLastObjectLink(new(Bookmark:"明细"));
        var b=d.AddPage(new(0,0,60,40));b.AddText("中文表单"+label+"B",new(5,5,50,12),font,4,y:6).SetLastObjectLink(new(Bookmark:first));
        var books=new List<OfdBookmark>{new(first,new(a.Id)),new("明细",new(b.Id,DestinationKind.XYZ,5,6,1.25)),new("横向",new(a.Id,DestinationKind.FitH,Top:10)),new("纵向",new(b.Id,DestinationKind.FitV,Left:12)),new("范围",new(b.Id,DestinationKind.FitR,5,6){Right=30,Bottom=20})};
        for(var i=books.Count;i<count;i++)books.Add(new("其他"+i,new(a.Id)));
        OfdOutline[] outline=outlineCount==3?[new("中文目录"+label,new(Bookmark:first),[new("明细",new(Bookmark:"明细")),new("直接",new(new(b.Id)))],expanded:false)]:Enumerable.Range(0,outlineCount).Select(i=>new OfdOutline("目录"+i,new(Bookmark:first))).ToArray();
        d.Navigation=new(books,outline);return d.BuildPackage();
    }
    static OfdPackageBuilder Combine(params OfdPackageBuilder[] sources)
    {
        var b=new OfdPackageBuilder();var docs=new List<DocumentBody>();
        for(var i=0;i<sources.Length;i++)
        {
            using var r=Open(sources[i]);var prefix="Source"+(i+1)+"/";
            foreach(var p in r.Parts.Where(p=>p!="OFD.xml"))
            {
                if(p.EndsWith(".xml",StringComparison.Ordinal))
                {var x=r.ReadXmlPart(p);foreach(var e in x.Root!.DescendantsAndSelf()){foreach(var a in e.Attributes().Where(a=>!a.IsNamespaceDeclaration&&a.Value.StartsWith("/Doc_0/",StringComparison.Ordinal)))a.Value="/"+prefix+a.Value[1..];if(!e.HasElements&&e.Value.StartsWith("/Doc_0/",StringComparison.Ordinal))e.Value="/"+prefix+e.Value[1..];}b.AddXml(prefix+p,x);}
                else b.AddPart(prefix+p,r.ReadPart(p));
            }
            docs.Add(r.Root.Documents[0]with{DocumentRoot=prefix+r.Root.Documents[0].DocumentRoot});
        }
        b.AddXml("OFD.xml",new OfdRoot(docs).ToXml());return b;
    }
    static void Defaults()
    {
        var b=Combine(Source(),Source("2"));var before=Bytes(b);using var r=Open(b);Reject(()=>PdfExporter.Build(r));Reject(()=>PdfExporter.BuildWithOptions(r,new()));var pdf=PdfExporter.BuildWithOptions(r,Scoped);var text=Encoding.ASCII.GetString(pdf);Yes(text.Contains(PdfName("doc1/首页"))&&text.Contains(PdfName("doc2/首页")));Same(before,Bytes(b));
        using var single=Open(Source());Same(PdfExporter.Build(single),PdfExporter.BuildWithOptions(single,new(){NamespaceBookmarks=false}));Yes(Encoding.ASCII.GetString(PdfExporter.BuildWithOptions(single,Scoped)).Contains(PdfName("doc1/首页")));
    }
    static void Names()
    {
        var name=new string('界',254)+"𠀀";using var r=Open(Combine(Source(first:"doc2/首页"),Source("2",first:name)));var data=PdfExporter.BuildWithOptions(r,Scoped,1);Yes(Encoding.ASCII.GetString(data).Contains(PdfName("doc2/"+name)));Same(data,PdfExporter.BuildWithOptions(r,Scoped,1));
        var all=Encoding.ASCII.GetString(PdfExporter.BuildWithOptions(r,Scoped));Yes(all.Contains(PdfName("doc1/doc2/首页"))&&all.Contains(PdfName("doc2/"+name)));Yes(r.GetNavigation(1).Bookmarks[0].Name==name);
    }
    static void Selection()
    {
        using var r=Open(Combine(Source(),Source("2")));Yes(PdfExporter.BuildWithOptions(r,Scoped with{PageIndexes=[1,0,1]},1).Length>1000);Reject(()=>PdfExporter.BuildWithOptions(r,Scoped with{PageIndexes=[0]},1));Reject(()=>PdfExporter.BuildWithOptions(r,Scoped with{PageIndexes=[1,0]}));Reject(()=>PdfExporter.BuildWithOptions(r,Scoped with{PageIndexes=[2]},1));
    }
    static void Budgets()
    {
        using var allowed=Open(Combine(Source(count:128),Source("2",count:128)));Yes(PdfExporter.BuildWithOptions(allowed,Scoped).Length>1000);
        using var excessive=Open(Combine(Source(count:128),Source("2",count:129)));Reject(()=>PdfExporter.BuildWithOptions(excessive,Scoped));
        using var outlines=Open(Combine(Source(outlineCount:256),Source("2",outlineCount:256)));Yes(PdfExporter.BuildWithOptions(outlines,Scoped).Length>1000);
        using var over=Open(Combine(Source(outlineCount:256),Source("2",outlineCount:257)));Reject(()=>PdfExporter.BuildWithOptions(over,Scoped));
        var longNames=Source(count:128,outlineCount:32);var root=longNames.GetMutableDirectory().GetDirectory("Doc_0");var doc=root.ReadXml("Document.xml");var names=doc.Descendants(OfdXml.Namespace+"Bookmarks").Single().Elements().Skip(5).ToArray();for(var i=0;i<names.Length;i++)names[i].SetAttributeValue("Name",new string('界',250)+i.ToString("D3"));foreach(var o in doc.Descendants(OfdXml.Namespace+"OutlineElem"))o.SetAttributeValue("Title",new string('界',256));root.PutXml("Document.xml",doc);
        using var chars=Open(Combine(longNames,longNames));Reject(()=>PdfExporter.BuildWithOptions(chars,Scoped));
    }
    static void Refusals()
    {
        var b=Combine(Source(),Source("2"));using(var r=Open(b)){using var output=new MemoryStream();output.WriteByte(42);Reject(()=>PdfExporter.WriteWithOptions(r,output,new()));Same(output.ToArray(),[42]);}
        var root=b.GetMutableDirectory();var xml=root.ReadXml("OFD.xml");xml.Root!.Elements().Last().Add(OfdXml.Element("Signatures","NEVER-READ.xml"));root.PutXml("OFD.xml",xml);using(var signed=Open(b)){using var output=new MemoryStream();Reject(()=>PdfExporter.WriteWithOptions(signed,output,Scoped));Yes(output.Length==0);}
        var bad=Source();var d=bad.GetMutableDirectory().GetDirectory("Doc_0");var doc=d.ReadXml("Document.xml");doc.Descendants(OfdXml.Namespace+"Bookmarks").Single().Add(new XElement(doc.Descendants(OfdXml.Namespace+"Bookmarks").Single().Elements().First()));d.PutXml("Document.xml",doc);using var invalid=Open(bad);Reject(()=>PdfExporter.BuildWithOptions(invalid,Scoped));
    }
    static void Workflow()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"pdf-scoped-navigation");Directory.CreateDirectory(dir);var a=Source();var b=Source("2");var multi=Combine(a,b);a.Write(Path.Combine(dir,"a.ofd"),true);b.Write(Path.Combine(dir,"b.ofd"),true);multi.Write(Path.Combine(dir,"multi.ofd"),true);Combine(Source(first:"doc2/首页"),Source("2",first:new string('界',254)+"𠀀")).Write(Path.Combine(dir,"unicode.ofd"),true);using var r=Open(multi);
        File.WriteAllBytes(Path.Combine(dir,"multi.pdf"),PdfExporter.BuildWithOptions(r,Scoped));File.WriteAllBytes(Path.Combine(dir,"selected.pdf"),PdfExporter.BuildWithOptions(r,Scoped with{PageIndexes=[1,0,1]},1));
        var merged=OfdMerger.BuildWithIdentityNamespaces([new(r,1),new(r,0)]).Package;merged.Write(Path.Combine(dir,"merged.ofd"),true);using var m=Open(merged);var edited=new OfdEditor(m,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(dir,"edited.ofd"),true);using var e=Open(edited);File.WriteAllBytes(Path.Combine(dir,"edited.pdf"),PdfExporter.BuildWithOptions(e,Scoped));
    }
}
