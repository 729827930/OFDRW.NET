using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class IdentityMergeTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Scoped bookmark merge preserves colliding names nested outlines and internal links",Collision),
        ("Scoped bookmark identities respect empty selections repeated readers and document scopes",Scopes),
        ("Scoped bookmark merge keeps defaults and attachment namespace consent independent",Defaults),
        ("Scoped bookmark merge refuses removed targets invalid declarations and resource budgets",Refusals),
        ("Chinese scoped navigation dossier survives page order PDF rotation and merge",Workflow)
    ];
    static void Yes(bool b){if(!b)throw new Exception("Identity merge assertion failed");}
    static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
    static void Reject(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected identity merge refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static OfdPackageBuilder Source(string label="1",string firstName="首页",bool attached=false,int count=5)
    {
        var d=new FixedDocumentBuilder(new("bookmarks221-"+label,Title:"中文表单"));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var a=d.AddPage(new(0,0,60,40));a.AddText("中文表单"+label+"A",new(5,5,50,12),font,4,y:6).SetLastObjectLink(new(Bookmark:"明细"));
        var b=d.AddPage(new(0,0,60,40));b.AddText("中文表单"+label+"B",new(5,5,50,12),font,4,y:6).SetLastObjectLink(new(Bookmark:firstName));
        var books=new List<OfdBookmark>{new(firstName,new(a.Id)),new("明细",new(b.Id,DestinationKind.XYZ,5,6,1.25))};
        if(count>=5)books.AddRange([new("横向",new(a.Id,DestinationKind.FitH,Top:10)),new("纵向",new(b.Id,DestinationKind.FitV,Left:12)),new("范围",new(b.Id,DestinationKind.FitR,5,6){Right=30,Bottom=20})]);
        for(var i=books.Count;i<count;i++)books.Add(new("其他"+i,new(a.Id)));
        d.Navigation=new(books,[new("中文目录"+label,new(Bookmark:firstName),[new("明细",new(Bookmark:"明细")),new("直接",new(new(b.Id,DestinationKind.XYZ,3,4)))],expanded:false,advisoryCount:7)]);
        var body=d.BuildPackage();if(!attached)return body;using var r=Open(body);return new OfdAttachmentEditor(r).Add(new("1","资料.txt"),System.Text.Encoding.UTF8.GetBytes("原始附件"+label)).Build();
    }
    static OfdPackageBuilder Change(OfdReader r,Action<string,XDocument> edit)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);edit(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return b;}
    static void Collision()
    {
        var pa=Source();var pb=Source("2");var before=Bytes(pa);using var a=Open(pa);using var b=Open(pb);
        Reject(()=>OfdMerger.Build([new(a),new(b)]));var result=OfdMerger.BuildWithIdentityNamespaces([new(a),new(b)]);using var m=Open(result.Package);var nav=m.GetNavigation();var pages=m.GetDocument().Pages;
        Yes(result.Bookmarks.Count==10&&result.Attachments.Count==0&&nav.Bookmarks.Count==10);
        for(var i=0;i<2;i++)
        {
            Yes(result.Bookmarks[5*i]==new MergedBookmarkIdentity(i,0,"首页",$"bookmark-{i+1}-1"));var n=nav.Outlines[i];Yes(n.Title=="中文目录"+(i+1)&&!n.Expanded&&n.AdvisoryCount==7&&n.Target!.Bookmark==$"bookmark-{i+1}-1"&&n.Children[0].Target!.Bookmark==$"bookmark-{i+1}-2");
            Yes(nav.Resolve(n.Target!).PageId==pages[i*2].Id&&nav.Resolve(n.Children[0].Target!).PageId==pages[i*2+1].Id&&n.Children[1].Target!.Destination!.PageId==pages[i*2+1].Id);
            Yes(m.GetPageLinks(i*2+1).Single().Destination.PageId==pages[i*2+1].Id&&m.GetPageLinks(i*2+2).Single().Destination.PageId==pages[i*2].Id);
        }
        Yes(result.Bookmarks is System.Collections.ObjectModel.ReadOnlyCollection<MergedBookmarkIdentity>);Same(before,Bytes(pa));Same(Bytes(result.Package),Bytes(OfdMerger.BuildWithIdentityNamespaces([new(a),new(b)]).Package));
    }
    static void Scopes()
    {
        using var a=Open(Source(firstName:"bookmark-2-1"));using var b=Open(Source("2",firstName:new string('界',256)));
        var r=OfdMerger.BuildWithIdentityNamespaces([new(a,Pages:[]),new(b,Pages:[2,1]),new(a),new(b)]);using var m=Open(r.Package);Yes(m.GetPageCount()==6&&r.Bookmarks.Count==10&&r.Bookmarks[0].SourceIndex==1&&r.Bookmarks[5].SourceIndex==2);Yes(m.GetNavigation().Bookmarks[0].Destination.PageId==m.GetDocument().Pages[1].Id);Yes(m.GetPageLinks(5).Single().Destination.PageId==m.GetDocument().Pages[0].Id);
        var multi=Change(a,(p,x)=>{if(p=="OFD.xml"){var body=new XElement(x.Root!.Elements().Single());body.Element(OfdXml.Namespace+"DocInfo")!.Element(OfdXml.Namespace+"DocID")!.Value="second";x.Root.Add(body);}});using var both=Open(multi);var v=OfdMerger.BuildWithIdentityNamespaces([new(both,1),new(both,0),new(both,1)]);using var output=Open(v.Package);Yes(v.Bookmarks.Count==10&&v.Bookmarks[0].DocumentIndex==1&&v.Bookmarks[5].DocumentIndex==0);Yes(output.GetNavigation().Bookmarks[5].Destination.PageId==output.GetDocument().Pages[2].Id);
    }
    static void Defaults()
    {
        using var a=Open(Source(attached:true));using var b=Open(Source("2",attached:true));
        Reject(()=>OfdMerger.BuildWithAttachmentNamespaces([new(a),new(b)]));Reject(()=>OfdMerger.BuildWithIdentityNamespaces([new(a),new(b)]));Reject(()=>OfdMerger.BuildWithIdentityNamespaces([new(a),new(b)],false,true));
        var result=OfdMerger.BuildWithIdentityNamespaces([new(a),new(b)],true,true);using var m=Open(result.Package);Yes(result.Attachments.Count==2&&result.Bookmarks.Count==10);Same(a.ReadAttachment("1"),m.ReadAttachment("attachment-1-1"));Same(b.ReadAttachment("1"),m.ReadAttachment("attachment-2-1"));
        Same(Bytes(OfdMerger.Build([new(a)])),Bytes(OfdMerger.BuildWithIdentityNamespaces([new(a)],false,false).Package));Same(Bytes(OfdMerger.BuildWithAttachmentNamespaces([new(a)]).Package),Bytes(OfdMerger.BuildWithIdentityNamespaces([new(a)],false,true).Package));
        using var extended=Open(Change(a,(p,x)=>{if(p=="OFD.xml")x.Root!.Descendants(OfdXml.Namespace+"DocInfo").Single().Add(OfdXml.Element("Subject","明确来源"));}));Reject(()=>OfdMerger.BuildWithIdentityNamespaces([new(extended)]));using var e=Open(OfdMerger.BuildWithIdentityNamespaces([new(extended)],metadata:extended.Root.Documents[0].Info).Package);Yes(e.Root.Documents[0].Info.Subject=="明确来源"&&e.Root.Documents[0].Info.DocId!=extended.Root.Documents[0].Info.DocId);
    }
    static void Refusals()
    {
        using var a=Open(Source());Reject(()=>OfdMerger.BuildWithIdentityNamespaces([new(a,Pages:[1])]));
        foreach(var l in new[]{new MergeLimits(MaxSources:1),new(MaxPages:1),new(MaxNodes:1),new(MaxParts:1),new(MaxTotalBytes:100)})Reject(()=>OfdMerger.BuildWithIdentityNamespaces([new(a),new(a)],limits:l));
        using var big=Open(Source(count:128));using var other=Open(Source("2",count:128));Yes(OfdMerger.BuildWithIdentityNamespaces([new(big),new(other)]).Bookmarks.Count==256);Reject(()=>OfdMerger.BuildWithIdentityNamespaces([new(big),new(other),new(a)]));
        using var invalid=Open(Change(a,(p,x)=>{if(p==a.GetDocumentPath())x.Root!.Element(OfdXml.Namespace+"Bookmarks")!.Add(new XElement(x.Root.Element(OfdXml.Namespace+"Bookmarks")!.Elements().First()));}));Reject(()=>OfdMerger.BuildWithIdentityNamespaces([new(invalid)]));
        using var signed=Open(Change(a,(p,x)=>{if(p=="OFD.xml")x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","NEVER-OPEN.xml"));}));Reject(()=>OfdMerger.BuildWithIdentityNamespaces([new(signed)]));
        using var external=Open(Change(a,(p,x)=>{var go=x.Descendants(OfdXml.Namespace+"Goto").FirstOrDefault();go?.ReplaceWith(OfdXml.Element("URI",new XAttribute("URI","https://invalid.example/never")));}));Reject(()=>OfdMerger.BuildWithIdentityNamespaces([new(external)]));Yes(OfdMerger.BuildWithIdentityNamespaces([new(a)]).Bookmarks.Count==5);
    }
    static void Workflow()
    {
        var path=Path.Combine(ThirdTests.AssetDirectory,"bookmark-merge");Directory.CreateDirectory(path);var pa=Source(attached:true);var pb=Source("2",attached:true);pa.Write(Path.Combine(path,"a.ofd"),true);pb.Write(Path.Combine(path,"b.ofd"),true);using var a=Open(pa);using var b=Open(pb);
        var merged=OfdMerger.BuildWithIdentityNamespaces([new(b,Pages:[2,1]),new(a),new(b)],true,true);merged.Package.Write(Path.Combine(path,"merged.ofd"),true);using var m=Open(merged.Package);var sources=new[]{(b,2),(b,1),(a,1),(a,2),(b,1),(b,2)};
        for(var i=0;i<sources.Length;i++)Same(PageRasterizer.Render(sources[i].Item1,sources[i].Item2,120,80),PageRasterizer.Render(m,i+1,120,80));
        File.WriteAllBytes(Path.Combine(path,"merged.pdf"),PdfExporter.Build(m,embedAttachments:true));
        var edited=new OfdEditor(m,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(path,"edited.ofd"),true);using var e=Open(edited);e.ValidateAllLinks();Yes(e.GetNavigation().Bookmarks.Count==10);File.WriteAllBytes(Path.Combine(path,"edited.pdf"),PdfExporter.Build(e,embedAttachments:true));
        File.WriteAllText(Path.Combine(path,"merge.json"),"{\"namespaceBookmarks\":true,\"namespaceAttachments\":true,\"selections\":[{\"source\":2,\"pages\":[2,1]},{\"source\":1},{\"source\":2}]}\n");
    }
}
