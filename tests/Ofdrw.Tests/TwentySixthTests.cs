using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;

internal static class TwentySixthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("navigation wire uses inline containers coordinate child elements and immutable hierarchy",Model),
        ("navigation reader resolves document page IDs and physical application coordinates",Reader),
        ("navigation replacement and clear preserve body fonts attachments and document identity bytes",Edit),
        ("navigation targets rebind by reader document scope to first selected page occurrence",Merge),
        ("missing selected destination and crop outside point refuse without writing a stream prefix",Removed),
        ("page rotation maps XYZ world coordinates and preserves zoom and named references",Rotate),
        ("body object transforms leave document navigation coordinates fixed",Objects),
        ("base document navigation cannot silently vanish after all base pages are deleted",Registry),
        ("navigation overlay preserves host and refuses donor navigation atomically",Overlay),
        ("navigation malformed duplicate foreign undefined and automatic action XML rejects",Malformed),
        ("navigation tree occurrence depth text and combined merge budgets are bounded",Budgets),
        ("PDF named destinations outline tree and attachment name tree coexist with safe internal targets",Pdf),
        ("annotation context persists while navigation signatures multiple bodies permissions and active document aliases refuse",Boundaries),
        ("no navigation output remains exact and explicit clear handles basic and composed edits",NoChange),
        ("aliased document bodies share one immutable navigation model and one validation charge",AliasBudget),
        ("distinct navigation definitions are bounded in aggregate before model retention",DistinctBudget)
    ];
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdReader Source(bool nav=true,string prefix="",bool attachment=false)
    {
        var b=new FixedDocumentBuilder(new("owned-nav",Title:"中文 navigation"),new(0,0,100,80));b.AddPage().AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 L 0 10 C"),new(10,10,10,10),stroke:false,fill:true,fillColor:new(40,90,150));b.AddPage(new(20,30,100,80));b.AddPage();using var plain=Open(b.BuildPackage());
        using var input=attachment?Open(new OfdAttachmentEditor(plain).Add(new("a","../中文.txt"),Encoding.UTF8.GetBytes("中文 payload")).Build()):Open(b.BuildPackage());return nav?Open(new OfdNavigationEditor(input).Set(Definition(input,prefix)).Build()):Open(attachment?new OfdAttachmentEditor(input).Build():b.BuildPackage());
    }
    private static OfdNavigation Definition(OfdReader r,string prefix="")
    {
        var ids=r.GetDocument().Pages;return new([new(prefix+"Start",new(ids[0].Id,DestinationKind.XYZ,15,20,1.25)),new(prefix+"结束",new(ids[1].Id))],
            [new("目录",children:[new("Start point",new(Bookmark:prefix+"Start")),new("Closed",children:[new("中间",new(new(ids[1].Id))),new("Nested",children:[new("Leaf",new(new(ids[1].Id,DestinationKind.XYZ,40,60,0)))])],expanded:false,advisoryCount:77)],advisoryCount:999)]);
    }
    private static OfdReader Mutate(OfdReader r,Action<string,XDocument> action,Dictionary<string,byte[]>? extra=null)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p=="OFD.xml"||p==r.GetDocumentPath()){var x=r.ReadXmlPart(p);action(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}if(extra!=null)foreach(var p in extra)b.AddPart(p.Key,p.Value);return Open(b);}
    private static void Model()
    {using var r=Source();var nav=r.GetNavigation();var xml=r.GetDocument().ToXml();var d=xml.Root!.Element(OfdXml.Namespace+"Bookmarks")!.Elements().First().Element(OfdXml.Namespace+"Dest")!;Equal(null,d.Attribute("Left"));Equal("15",d.Element(OfdXml.Namespace+"Left")!.Value);Equal(999,nav.Outlines[0].AdvisoryCount);Equal(false,nav.Outlines[0].Children[1].Expanded);Throws<NotSupportedException>(()=>((IList<OfdBookmark>)nav.Bookmarks)[0]=nav.Bookmarks[1]);Equal(2,OfdNavigation.ParseDocument(xml).Bookmarks.Count);}
    private static void Reader()
    {using var r=Source();Equal(15d,r.GetNavigation().Bookmarks[0].Destination.Left);Throws<InvalidDataException>(()=>r.ValidateNavigation(new([new("bad",new(new(9999)))])));Throws<NotSupportedException>(()=>r.ValidateNavigation(new([new("bad",new(r.GetDocument().Pages[1].Id,DestinationKind.XYZ,1,2))])));new OfdDestination(new(1),DestinationKind.XYZ,1).Validate();Equal(null,new OfdDestination(new(1),DestinationKind.XYZ,1).Top);Throws<InvalidDataException>(()=>new OfdDestination(new(1),DestinationKind.XYZ,1,2,.01).Validate());}
    private static void Edit()
    {using var r=Source(attachment:true);var e=new OfdNavigationEditor(r);using var next=Open(e.Set(new([new("修改",new(r.GetDocument().Pages[2].Id))],[new("English",new(Bookmark:"修改"))])).Build());Equal("修改",next.GetNavigation().Bookmarks[0].Name);foreach(var p in r.Parts.Where(p=>p!=r.GetDocumentPath()))Exact(r.ReadPart(p),next.ReadPart(p));Exact(r.ReadAttachment("a"),next.ReadAttachment("a"));using var cleared=Open(e.Clear().Build());Equal(false,cleared.GetNavigation().HasContent);Equal(r.GetDocument().MaxUnitId,cleared.GetDocument().MaxUnitId);}
    private static void Merge()
    {using var a=Source();using var b=Source(prefix:"B");using var result=Open(OfdMerger.Build([new(a,Pages:[2,1,1,3]),new(b,Pages:[1,2])]));var nav=result.GetNavigation();Equal(4,nav.Bookmarks.Count);Equal(result.GetDocument().Pages[1].Id,nav.Bookmarks[0].Destination.PageId);Equal(result.GetDocument().Pages[0].Id,nav.Bookmarks[1].Destination.PageId);Equal(result.GetDocument().Pages[4].Id,nav.Bookmarks[2].Destination.PageId);using var c=Source();Throws<NotSupportedException>(()=>OfdMerger.Build([new(a),new(c)]));}
    private static void Removed()
    {using var a=Source();using var output=new MemoryStream();output.WriteByte(7);Throws<NotSupportedException>(()=>OfdMerger.Write([new(a,Pages:[1,3])],output));Exact([7],output.ToArray());Throws<NotSupportedException>(()=>new OfdEditor(a).RemovePages([2]).Build());Throws<NotSupportedException>(()=>new OfdEditor(a).CropPage(1,new(20,20,50,50)).Build());using var valid=Open(new OfdEditor(a).CropPage(1,new(0,0,50,50)).Build());Equal(15d,valid.GetNavigation().Bookmarks[0].Destination.Left);}
    private static void Rotate()
    {using var a=Source();using var r=Open(new OfdEditor(a).RotatePage(1,90).RotatePage(2,270).Build());var nav=r.GetNavigation();Equal(60d,nav.Bookmarks[0].Destination.Left);Equal(15d,nav.Bookmarks[0].Destination.Top);Equal(1.25,nav.Bookmarks[0].Destination.Zoom);var d=nav.Outlines[0].Children[1].Children[1].Children[0].Target!.Destination!;Equal(50d,d.Left);Equal(110d,d.Top);Equal(0d,d.Zoom);Equal("Start",nav.Outlines[0].Children[0].Target!.Bookmark);}
    private static void Objects()
    {using var a=Source();var id=a.GetPage(1).Objects.Single().Id!.Value;using var r=Open(new OfdEditor(a).TransformObject(1,id,new(1,0,0,1,8,4)).Build());Equal(a.GetNavigation().Bookmarks[0],r.GetNavigation().Bookmarks[0]with{Destination=r.GetNavigation().Bookmarks[0].Destination with{PageId=a.GetNavigation().Bookmarks[0].Destination.PageId}});}
    private static void Registry()
    {using var a=Source();using var b=Source(nav:false);var e=new OfdEditor(a).InsertPages(4,b,numbers:[1]).RemovePages([1,2,3]);Throws<NotSupportedException>(()=>e.Build());using var r=Open(e.ClearNavigation().Build());Equal(1,r.GetPageCount());Equal(false,r.GetNavigation().HasContent);}
    private static void Overlay()
    {using var a=Source();using var b=Source(nav:false);var e=new OfdEditor(a);Throws<NotSupportedException>(()=>e.OverlayPage(1,a,1));using var unchanged=Open(e.Build());Equal(2,unchanged.GetNavigation().Bookmarks.Count);using var retained=Open(e.OverlayPage(1,b,1).Build());Equal(2,retained.GetNavigation().Bookmarks.Count);using var cleared=Open(e.ClearNavigation().OverlayPage(1,b,1).Build());Equal(false,cleared.GetNavigation().HasContent);}
    private static void Malformed()
    {
        using var a=Source();foreach(var edit in new Action<XElement>[] {r=>r.Add(new XElement(r.Element(OfdXml.Namespace+"Bookmarks")!)),r=>r.Descendants(OfdXml.Namespace+"Dest").First().SetAttributeValue("PageID",99999),r=>r.Descendants(OfdXml.Namespace+"Action").First().SetAttributeValue("Event","DO"),r=>r.Descendants(OfdXml.Namespace+"Goto").First().Add(OfdXml.Element("URI","not-opened")),r=>r.Descendants(OfdXml.Namespace+"Dest").First().SetAttributeValue("Type","FitR"),r=>r.Descendants(OfdXml.Namespace+"Dest").First().SetAttributeValue("Left",15),r=>r.Descendants(OfdXml.Namespace+"Action").First().Add(OfdXml.Element("Region")),r=>r.Descendants(OfdXml.Namespace+"Bookmark").First(b=>b.Attribute("Name")!=null).SetAttributeValue("Name","missing")})
        {ThrowsAny(()=>{using var bad=Mutate(a,(p,x)=>{if(p==a.GetDocumentPath())edit(x.Root!);});_=bad.GetNavigation();});}
    }
    private static void Budgets()
    {using var a=Source();var dest=a.GetNavigation().Bookmarks[0].Destination;Throws<InvalidDataException>(()=>new OfdNavigation(Enumerable.Range(0,257).Select(i=>new OfdBookmark("b"+i,dest))));var leaf=new OfdOutline("leaf");var deep=leaf;for(var i=0;i<16;i++)deep=new("parent",children:[deep]);Throws<InvalidDataException>(()=>new OfdNavigation(outlines:[deep]));Throws<InvalidDataException>(()=>new OfdNavigation(outlines:Enumerable.Repeat(leaf,513)));Throws<InvalidDataException>(()=>new OfdNavigation(outlines:Enumerable.Range(0,65).Select(_=>new OfdOutline(new string('A',1024)))));Throws<InvalidDataException>(()=>OfdMerger.Build([new(a)],limits:new(MaxNodes:40)));}
    private static void Pdf()
    {using var a=Source(attachment:true);var data=PdfExporter.Build(a,embedAttachments:true);var text=Encoding.ASCII.GetString(data);Equal(1,text.Split(" /Names <<").Length-1);Equal(true,text.Contains("/EmbeddedFiles"));Equal(true,text.Contains("/Dests"));Equal(true,text.Contains("/Type /Outlines"));Equal(true,text.Contains("/Count -3"));Equal(false,text.Contains("/Count 999"));Equal(false,text.Contains("/OpenAction"));Equal(true,text.Contains("/XYZ"));}
    private static void Boundaries()
    {using var a=Source();var notes=new OfdAnnotationEditor(a,new(2026,10,28));notes.AddRectangle(1,new(new(20,30,2,2),new(10,20,30),"owned",new(2026,10,28)));using var annotated=Open(notes.Build());Equal(string.Join("",a.GetNavigation().ToElements()),string.Join("",annotated.GetNavigation().ToElements()));using(var attached=Open(new OfdAttachmentEditor(a).Add(new("nav-supported","note"),[]).Build()))Equal(a.GetNavigation().Bookmarks[0],attached.GetNavigation().Bookmarks[0]);using var signed=Mutate(a,(p,x)=>{if(p=="OFD.xml")x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","not-opened"));});Throws<NotSupportedException>(()=>new OfdNavigationEditor(signed));using var permissions=Mutate(a,(p,x)=>{if(p==a.GetDocumentPath())x.Root!.Add(OfdXml.Element("Permissions",OfdXml.Element("Edit","false")));});Throws<NotSupportedException>(()=>new OfdNavigationEditor(permissions));using var multi=Mutate(a,(p,x)=>{if(p=="OFD.xml")x.Root!.Add(new XElement(x.Root.Elements().Single()));});Throws<NotSupportedException>(()=>new OfdNavigationEditor(multi));using var alias=Mutate(a,(p,x)=>{if(p==a.GetDocumentPath())x.Root!.Add(OfdXml.Element("Attachments","/alias.xml"));},new(){["alias.xml"]=OfdXml.Serialize(AttachmentList.ToXml([new("doc","shared","/"+a.GetDocumentPath())]))});Throws<NotSupportedException>(()=>new OfdNavigationEditor(alias));}
    private static void NoChange()
    {using var plain=Source(nav:false);using var added=Open(new OfdNavigationEditor(plain).Set(Definition(plain)).Build());using var cleared=Open(new OfdNavigationEditor(added).Clear().Build());Exact(PdfExporter.Build(plain),PdfExporter.Build(cleared));using var edited=Open(new OfdEditor(added).ClearNavigation().RemovePages([2]).RotatePage(1,90).Build());Equal(false,edited.GetNavigation().HasContent);}
    private static OfdReader Dense()
    {using var source=Source(nav:false);return Open(new OfdNavigationEditor(source).Set(new(outlines:Enumerable.Range(0,512).Select(_=>new OfdOutline(new string('A',128))))).Build());}
    private static void AliasBudget()
    {using var dense=Dense();using var aliases=Mutate(dense,(p,x)=>{if(p=="OFD.xml")for(var i=1;i<64;i++)x.Root!.Add(new XElement(x.Root.Elements().First()));});var first=aliases.GetNavigation();for(var i=1;i<64;i++)Equal(true,ReferenceEquals(first,aliases.GetNavigation(i)));Equal(1,aliases.NavigationUsage.Definitions);Equal(512,aliases.NavigationUsage.OutlineOccurrences);Equal(65536L,aliases.NavigationUsage.TextCharacters);Equal(aliases.GetPartLength(aliases.GetDocumentPath()),aliases.NavigationUsage.DocumentModelInputBytes);}
    private static void DistinctBudget()
    {
        using var dense=Dense();var output=new OfdPackageBuilder();foreach(var p in dense.Parts)if(p!="OFD.xml")output.AddPart(p,dense.ReadPart(p));var roots=new List<DocumentBody>();
        for(var i=0;i<9;i++){var doc=dense.GetDocument().ToXml();for(var n=0;n<dense.GetPageCount();n++)doc.Root!.Element(OfdXml.Namespace+"Pages")!.Elements().ElementAt(n).SetAttributeValue("BaseLoc","/"+dense.GetPagePath(n+1));var path="definitions/Document-"+i+".xml";output.AddXml(path,doc);roots.Add(new(new("doc-"+i),path));}
        output.AddXml("OFD.xml",new OfdRoot(roots).ToXml());using var reader=Open(output);for(var i=0;i<8;i++)_=reader.GetNavigation(i);Equal(4096,reader.NavigationUsage.OutlineOccurrences);Throws<InvalidDataException>(()=>reader.GetNavigation(8));Equal(4096,reader.NavigationUsage.OutlineOccurrences);Equal(8,reader.NavigationUsage.Definitions);
    }
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte difference.");}
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    private static void ThrowsAny(Action action){try{action();}catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or NotSupportedException or FormatException or System.Xml.XmlException){return;}throw new Exception("Expected explicit rejection.");}
}
