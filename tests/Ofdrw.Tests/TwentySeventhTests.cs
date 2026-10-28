using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class TwentySeventhTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("object CLICK Goto uses default current-space Boundary and immutable source order",Model),
        ("link set update remove preserve identity and unrelated package bytes",Lifecycle),
        ("named object targets resolve exactly and navigation replacement cannot strand links",Named),
        ("merge rebinds overlapping source IDs and first surviving repeated target",Merge),
        ("quarter turns map link rectangles and target points independently",Rotate),
        ("axis preserving object transforms move hitbox while original graphic CTM does not",Transform),
        ("partial hitbox crop hidden host skew and linked overlay refuse atomically",Geometry),
        ("deleted link targets refuse before writing output and removing source links permits deletion",Removed),
        ("clear document navigation resolves named object links to direct destinations",Clear),
        ("external automatic region duplicate foreign and malformed actions reject",Malformed),
        ("template action read scope and signatures ambiguous objects attachment alias boundaries",Boundaries),
        ("per page and aggregate output link budgets include repeated page occurrences",Budgets),
        ("canonical document page aliases reuse link scope without retained amplification",Aliases),
        ("distinct logical link scopes stop before aggregate retention exceeds4096",DistinctScopes),
        ("full link validation cache refuses new scopes without caching budget failures",ValidationScopes),
        ("PDF link annotations contain internal destinations and invisible borders",Pdf),
        ("link metadata preserves native body pixels and no-link legacy PDF bytes",Pixels),
        ("polygon preview validates internal targets before producing unchanged body pixels",Polygon),
    ];
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdReader Plain(int count=1)
    {
        var b=new FixedDocumentBuilder(new("owned-links",Title:"中文 link"),new(0,0,100,80));var p=b.AddPage();
        for(var i=0;i<count;i++)p.AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 L 0 10 C"),new(10,15,20,10),stroke:false,fill:true,fillColor:new(40,90,150));
        b.AddPage(new(20,30,100,80));b.AddPage();return Open(b.BuildPackage());
    }
    private static OfdId Object(OfdReader r,int ordinal=0)=>r.GetPage(1).Objects[ordinal].Id!.Value;
    private static NavigationTarget Target(OfdReader r)=>new(new(r.GetDocument().Pages[1].Id,DestinationKind.XYZ,40,60,1.25));
    private static OfdReader Linked(int count=1)
    {using var p=Plain(count);var editor=new OfdLinkEditor(p);foreach(var o in p.GetPage(1).Objects)editor.Set(1,o.Id!.Value,Target(p));return Open(editor.Build());}
    private static OfdReader Mutate(OfdReader r,Action<string,XDocument> edit,Dictionary<string,byte[]>? extra=null)
    {var b=new OfdPackageBuilder();foreach(var name in r.Parts){if(name.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(name);edit(name,x);b.AddXml(name,x);}else b.AddPart(name,r.ReadPart(name));}if(extra!=null)foreach(var p in extra)b.AddPart(p.Key,p.Value);return Open(b);}
    private static void Model()
    {using var r=Linked();var page=r.GetPage(1);Equal(1,page.Links.Count);Equal(new Box(10,15,20,10),page.Links[0].Boundary);var e=page.ToXml().Descendants(OfdXml.Namespace+"Action").Single();Equal("CLICK",(string?)e.Attribute("Event"));Equal(false,e.Elements(OfdXml.Namespace+"Region").Any());Equal(40d,r.GetPageLinks(1)[0].Destination.Left);Throws<NotSupportedException>(()=>((IList<OfdObjectLink>)page.Links).Clear());}
    private static void Lifecycle()
    {
        using var plain=Plain();var id=Object(plain);using var added=Open(new OfdLinkEditor(plain).Set(1,id,Target(plain)).Build());
        foreach(var p in plain.Parts.Where(p=>p!=plain.GetPagePath(1)))Exact(plain.ReadPart(p),added.ReadPart(p));
        using var updated=Open(new OfdLinkEditor(added).Set(1,id,new(new(added.GetDocument().Pages[2].Id))).Build());Equal(updated.GetDocument().Pages[2].Id,updated.GetPageLinks(1)[0].Destination.PageId);
        var editor=new OfdLinkEditor(updated);using var removed=Open(editor.Remove(1,id).Build());Equal(0,removed.GetPageLinks(1).Count);Throws<KeyNotFoundException>(()=>editor.Remove(1,id));Equal(0,OpenCount(editor));
        using var same=Open(new OfdLinkEditor(added).Build());foreach(var p in added.Parts)Exact(added.ReadPart(p),same.ReadPart(p));
    }
    private static int OpenCount(OfdLinkEditor editor){using var r=Open(editor.Build());return r.GetPageLinks(1).Count;}
    private static void Named()
    {
        using var plain=Plain();var nav=new OfdNavigation([new("结束 End",Target(plain).Destination!)]);using var withNav=Open(new OfdNavigationEditor(plain).Set(nav).Build());
        using var linked=Open(new OfdLinkEditor(withNav).Set(1,Object(withNav),new(Bookmark:"结束 End")).Build());Equal(40d,linked.GetPageLinks(1)[0].Destination.Left);
        Throws<InvalidDataException>(()=>new OfdLinkEditor(linked).Set(1,Object(linked),new(Bookmark:"missing")));
        Throws<InvalidDataException>(()=>new OfdNavigationEditor(linked).Clear().Build());
        using var clearedLink=Open(new OfdLinkEditor(linked).Remove(1,Object(linked)).Build());using var clearedNav=Open(new OfdNavigationEditor(clearedLink).Clear().Build());Equal(false,clearedNav.GetNavigation().HasContent);
    }
    private static void Merge()
    {
        using var a=Linked();using var b=Linked();using var r=Open(OfdMerger.Build([new(a,Pages:[1,2,2,3]),new(b)]));
        Equal(r.GetDocument().Pages[1].Id,r.GetPageLinks(1)[0].Destination.PageId);Equal(r.GetDocument().Pages[5].Id,r.GetPageLinks(5)[0].Destination.PageId);Equal(false,r.GetPageLinks(1)[0].ObjectId==r.GetPageLinks(5)[0].ObjectId);
        using var moved=Open(new OfdEditor(a).DuplicatePage(2,1).MovePage(1,4).Build());Equal(moved.GetDocument().Pages[1].Id,moved.GetPageLinks(1)[0].Destination.PageId);
    }
    private static void Rotate()
    {
        using var a=Linked();using var r=Open(new OfdEditor(a).RotatePage(1,90).RotatePage(2,270).Build());var link=r.GetPageLinks(1).Single();Equal(new Box(55,10,10,20),link.Boundary);Equal(50d,link.Destination.Left);Equal(110d,link.Destination.Top);Equal(1.25,link.Destination.Zoom);
        using var twice=Open(new OfdEditor(r).RotatePage(1,270).RotatePage(2,90).Build());Equal(new Box(10,15,20,10),twice.GetPageLinks(1)[0].Boundary);Equal(40d,twice.GetPageLinks(1)[0].Destination.Left);Equal(60d,twice.GetPageLinks(1)[0].Destination.Top);
    }
    private static void Transform()
    {
        using var a=Linked();using var transformed=Open(new OfdEditor(a).TransformObject(1,Object(a),new(1,0,0,1,8,4)).Build());Equal(new Box(18,19,20,10),transformed.GetPageLinks(1)[0].Boundary);Equal(40d,transformed.GetPageLinks(1)[0].Destination.Left);
        using var ctm=Mutate(a,(p,x)=>{if(p==a.GetPagePath(1))x.Descendants(OfdXml.Namespace+"PathObject").First().SetAttributeValue("CTM","2 0 0 2 4 5");});Equal(a.GetPageLinks(1)[0].Boundary,ctm.GetPageLinks(1)[0].Boundary);
    }
    private static void Geometry()
    {
        using var a=Linked();var e=new OfdEditor(a);Throws<NotSupportedException>(()=>e.TransformObject(1,Object(a),new(1,.2,0,1,0,0)));Throws<NotSupportedException>(()=>e.SetObjectAppearance(1,Object(a),new(Visible:false)));Throws<NotSupportedException>(()=>e.OverlayPage(1,a,3));
        using var unchanged=Open(e.Build());Equal(new Box(10,15,20,10),unchanged.GetPageLinks(1)[0].Boundary);
        Throws<NotSupportedException>(()=>new OfdEditor(a).CropPage(1,new(15,0,50,60)).Build());using var good=Open(new OfdEditor(a).CropPage(1,new(5,5,50,50)).Build());Equal(new Box(10,15,20,10),good.GetPageLinks(1)[0].Boundary);
        Throws<NotSupportedException>(()=>new OfdEditor(a).RotatePage(1,90).CropPage(1,new(60,0,20,50)));
    }
    private static void Removed()
    {
        using var a=Linked();using var output=new MemoryStream();output.WriteByte(17);Throws<NotSupportedException>(()=>OfdMerger.Write([new(a,Pages:[1,3])],output));Exact([17],output.ToArray());
        Throws<NotSupportedException>(()=>new OfdEditor(a).RemovePages([2]).Build());using var removed=Open(new OfdLinkEditor(a).Remove(1,Object(a)).Build());using var edited=Open(new OfdEditor(removed).RemovePages([2]).Build());Equal(2,edited.GetPageCount());
        using var noHost=Open(new OfdEditor(a).RemovePages([1]).Build());Equal(2,noHost.GetPageCount());
    }
    private static void Clear()
    {
        using var plain=Plain();using var nav=Open(new OfdNavigationEditor(plain).Set(new([new("book",Target(plain).Destination!)])).Build());using var linked=Open(new OfdLinkEditor(nav).Set(1,Object(nav),new(Bookmark:"book")).Build());
        using var r=Open(new OfdEditor(linked).ClearNavigation().RotatePage(1,90).Build());Equal(false,r.GetNavigation().HasContent);Equal(40d,r.GetPageLinks(1)[0].Destination.Left);Equal(null,r.GetPage(1).Links[0].Target.Bookmark);
    }
    private static void Malformed()
    {
        using var a=Linked();foreach(var change in new Action<XElement>[] {x=>x.SetAttributeValue("Event","PO"),x=>x.Add(OfdXml.Element("Region")),x=>x.RequireElement("Goto").ReplaceWith(OfdXml.Element("URI",new XAttribute("URI","https://invalid.example/never-accessed"))),x=>x.Add(new XElement(x.RequireElement("Goto"))),x=>x.RequireElement("Goto").RequireElement("Dest").SetAttributeValue("PageID",99999),x=>x.Name=XName.Get("Action","urn:foreign")})
        {using var bad=Mutate(a,(p,x)=>{if(p==a.GetPagePath(1))change(x.Descendants(OfdXml.Namespace+"Action").Single());});ThrowsAny(()=>bad.GetPageLinks(1));ThrowsAny(()=>PdfExporter.Build(bad));}
        using var po=Mutate(a,(p,x)=>{if(p==a.GetPagePath(3))x.Root!.Add(OfdObjectLink.Actions(Target(a)));});Throws<NotSupportedException>(()=>po.GetPageLinks(3));
        using var duplicate=Mutate(a,(p,x)=>{if(p==a.GetPagePath(1)){var g=x.Descendants(OfdXml.Namespace+"PathObject").First();g.Add(new XElement(g.Element(OfdXml.Namespace+"Actions")!));}});ThrowsAny(()=>duplicate.GetPageLinks(1));
    }
    private static void Boundaries()
    {
        using var a=Linked();using var signed=Mutate(a,(p,x)=>{if(p=="OFD.xml")x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","not-opened"));});Throws<NotSupportedException>(()=>new OfdLinkEditor(signed));
        using var alias=Mutate(a,(p,x)=>{if(p==a.GetDocumentPath())x.Root!.Add(OfdXml.Element("Attachments","/alias.xml"));},new(){["alias.xml"]=OfdXml.Serialize(AttachmentList.ToXml([new("a","page","/"+a.GetPagePath(1))]))});Throws<NotSupportedException>(()=>new OfdLinkEditor(alias).Remove(1,Object(alias)));
        using var template=Mutate(a,(p,x)=>{if(p==a.GetDocumentPath())x.Root!.RequireElement("CommonData").Add(OfdXml.Element("TemplatePage",new XAttribute("ID",9999),new XAttribute("BaseLoc","/"+a.GetPagePath(1)),new XAttribute("ZOrder","Background")));if(p==a.GetPagePath(3))x.Root!.AddFirst(OfdXml.Element("Template",new XAttribute("TemplateID",9999)));});Equal(true,template.GetPageLinks(3).Single().IsTemplate);
        using var ambiguous=Mutate(a,(p,x)=>{if(p==a.GetPagePath(1)){var g=x.Descendants(OfdXml.Namespace+"PathObject").First();var copy=new XElement(g);copy.Element(OfdXml.Namespace+"Actions")!.Remove();g.AddAfterSelf(copy);}});Throws<InvalidDataException>(()=>ambiguous.GetPageLinks(1));
    }
    private static void Budgets()
    {
        using var small=Linked();var consumed=0;
        IEnumerable<MergeSource> Lazy(){for(var i=0;i<10;i++){if(++consumed>4)throw new InvalidOperationException("Deferred budget did not stop input enumeration.");yield return new(small,Pages:[1]);}}
        Throws<InvalidDataException>(()=>OfdMerger.Build(Lazy(),limits:new(MaxTotalBytes:OfdXml.Serialize(small.GetPage(1).ToXml()).LongLength*2+100)));Equal(true,consumed<=4);
        using var a=Linked(256);Equal(256,a.GetPageLinks(1).Count);Throws<InvalidDataException>(()=>OfdMerger.Build([new(a,Pages:Enumerable.Repeat(1,17).Append(2).ToArray())]));using var plain=Plain(257);var e=new OfdLinkEditor(plain);for(var i=0;i<256;i++)e.Set(1,Object(plain,i),Target(plain));Throws<InvalidDataException>(()=>e.Set(1,Object(plain,256),Target(plain)));using var good=Open(e.Build());Equal(256,good.GetPageLinks(1).Count);
    }
    private static void Aliases()
    {
        using var a=Linked(256);using var alias=Mutate(a,(p,x)=>{if(p=="OFD.xml")for(var i=1;i<64;i++)x.Root!.Add(new XElement(x.Root.Elements().First()));});var first=alias.GetPageLinks(1);for(var i=1;i<64;i++)Equal(true,ReferenceEquals(first,alias.GetPageLinks(1,i)));Equal(256,alias.ObjectLinkUsage.ResolvedLinks);Equal(256,alias.ObjectLinkUsage.PhysicalLinks);Equal(1,alias.ObjectLinkUsage.ValidatedScopes);
    }
    private static void DistinctScopes()
    {
        using var a=Linked(256);var b=new OfdPackageBuilder();foreach(var p in a.Parts.Where(p=>p!="OFD.xml"))b.AddPart(p,a.ReadPart(p));var roots=new List<DocumentBody>();
        for(var i=0;i<17;i++){var xml=a.GetDocument().ToXml();for(var n=0;n<a.GetPageCount();n++)xml.Root!.RequireElement("Pages").Elements().ElementAt(n).SetAttributeValue("BaseLoc","/"+a.GetPagePath(n+1));var path="scopes/Document-"+i+".xml";b.AddXml(path,xml);roots.Add(new(new("scope-"+i),path));}b.AddXml("OFD.xml",new OfdRoot(roots).ToXml());using var r=Open(b);for(var i=0;i<16;i++)_=r.GetPageLinks(1,i);Equal(4096,r.ObjectLinkUsage.ResolvedLinks);Throws<InvalidDataException>(()=>r.GetPageLinks(1,16));Equal(4096,r.ObjectLinkUsage.ResolvedLinks);
    }
    private static void Pdf()
    {using var a=Linked();var text=Encoding.ASCII.GetString(PdfExporter.Build(a));Equal(true,text.Contains("/Subtype /Link"));Equal(true,text.Contains(" /Annots ["));Equal(true,text.Contains("/Border [0 0 0]"));Equal(true,text.Contains("/XYZ"));Equal(false,text.Contains("/URI"));Equal(false,text.Contains("/OpenAction"));}
    private static void ValidationScopes()
    {
        using var a=Plain();var b=new OfdPackageBuilder();foreach(var p in a.Parts.Where(p=>p!="OFD.xml"))b.AddPart(p,a.ReadPart(p));var roots=new List<DocumentBody>();
        var xml=a.GetDocument().ToXml();for(var n=0;n<a.GetPageCount();n++)xml.Root!.RequireElement("Pages").Elements().ElementAt(n).SetAttributeValue("BaseLoc","/"+a.GetPagePath(n+1));
        for(var i=0;i<4097;i++){var path="scopes/empty-"+i+".xml";b.AddXml(path,xml);roots.Add(new(new("empty-"+i),path));}b.AddXml("OFD.xml",new OfdRoot(roots).ToXml());using var r=Open(b);
        for(var i=0;i<4096;i++)_=r.GetPageLinks(1,i);Equal(4096,r.ObjectLinkUsage.ValidatedScopes);
        for(var i=0;i<3;i++)Throws<InvalidDataException>(()=>r.GetPageLinks(1,4096));Equal(0,r.ObjectLinkUsage.CachedFailures);Equal(4096,r.ObjectLinkUsage.ValidatedScopes);
    }
    private static void Pixels()
    {using var a=Plain();using var linked=Open(new OfdLinkEditor(a).Set(1,Object(a),Target(a)).Build());Exact(PageRasterizer.Render(a,1,100,80),PageRasterizer.Render(linked,1,100,80));using var cleared=Open(new OfdLinkEditor(linked).Remove(1,Object(linked)).Build());Exact(PdfExporter.Build(a),PdfExporter.Build(cleared));}
    private static void Polygon()
    {
        using var a=Plain();using var linked=Open(new OfdLinkEditor(a).Set(1,Object(a),Target(a)).Build());Exact(PolygonRasterizer.Render(a,1,100,80),PolygonRasterizer.Render(linked,1,100,80));
        using var bad=Mutate(linked,(p,x)=>{if(p==linked.GetPagePath(1))x.Descendants(OfdXml.Namespace+"Dest").Single().SetAttributeValue("PageID",888);});Throws<InvalidDataException>(()=>PolygonRasterizer.Render(bad,1,100,80));
    }
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte difference.");}
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    private static void ThrowsAny(Action action){try{action();}catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or NotSupportedException or FormatException or System.Xml.XmlException){return;}throw new Exception("Expected explicit rejection.");}
}
