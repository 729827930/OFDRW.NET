using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class ObjectOrderTests
{
    internal static readonly (string,Action)[] Cases = [
        ("Sibling object order changes actual overlap and text order while preserving IDs parts and companions", Painting),
        ("Nested and empty PageBlock sibling permutations preserve parentage and repeat deterministically", Nested),
        ("Rejected incomplete duplicate foreign page and oversized object orders preserve accepted state", Failures),
        ("Object ordering rejects ambiguous IDs anonymous blocks unknown page and graphic semantics", Malformed),
        ("Object ordering refuses hidden font image ICC and passive business payload aliases of an active page", Aliases),
        ("Object ordering refuses signed restricted and aliased page declarations before rewrite", Boundaries),
        ("Ordered documents compose with annotation attachment navigation merge and page rotation flows", Composition),
        ("Object ordering has an explicit cumulative operation bound", Budget),
        ("Object-order selectors cannot escape Content Layer PageBlock structural paths", StructuralPaths),
        ("Object ordering refuses second or unported resource data fields before projection", DuplicateResourceFields),
        ("Failed object ordering consumes attempted XML input before parsing and selection", FailedInputWork)
    ];
    private static readonly DateOnly Date = new(2026,11,3);
    private static readonly byte[] Business = Encoding.UTF8.GetBytes("<data xmlns='urn:order'>中文保留</data>\n");
    private static void Eq<T>(T a,T b) { if (!Equals(a,b)) throw new Exception($"Expected {a}; actual {b}"); }
    private static void Same(byte[] a,byte[] b) { if (!a.SequenceEqual(b)) throw new Exception("Bytes differ"); }
    private static void Refuse<T>(Action f)where T:Exception { try { f(); } catch(T) { return; } throw new Exception("Expected "+typeof(T).Name); }
    private static OfdReader Open(OfdPackageBuilder p) { using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s); }
    private static OfdReader Basis(bool companions=true)
    {
        var d=new FixedDocumentBuilder(new("order-unit",Title:"中文对象顺序"),new(0,0,120,90));
        var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var image=d.AddRgbImage(1,1,[20,150,100]);
        var t=d.AddTemplate();t.AddPath(PathData.Parse("M 0 0 L 5 0 L 5 5 L 0 5 C"),new(105,75,5,5),stroke:false,fill:true,fillColor:new(50,180,60));
        var first=d.AddPage().UseTemplate(t.Id);var last=d.AddPage().AddText("B",new(10,10,20,10),f,4,y:6);
        var box=PathData.Parse("M 0 0 L 30 0 L 30 25 L 0 25 C");
        first.AddBlock(b=>
        {
            b.AddPath(box,new(10,10,30,25),stroke:false,fill:true,fillColor:new(220,30,40));
            b.AddPath(box,new(20,15,30,25),stroke:false,fill:true,fillColor:new(30,70,220));
            b.AddText("A中",new(10,55,50,10),f,4,y:6);
            b.AddBlock(n=>{n.AddImage(image,new(70,10,10,10));n.AddText("B",new(70,30,20,10),f,4,y:6);});
            b.AddBlock(_=>{});
        });
        using var plain=Open(d.BuildPackage());var a=new OfdAnnotationEditor(plain,Date);a.AddRectangle(1,new(new(95,50,10,10),new(100,70,30),"owned",Date));
        using var annotated=Open(a.Build());
        using var navigated=Open(new OfdNavigationEditor(annotated).Set(new([new("last",new(last.Id))],[new("Last",new(Bookmark:"last"))])).Build());
        var text=navigated.GetPage(1).TextObjects.First().Id;
        using var linked=Open(new OfdLinkEditor(navigated).Set(1,text,new(Bookmark:"last")).Build());
        if(!companions)return Open(new OfdLinkEditor(navigated).Set(1,text,new(Bookmark:"last")).Build());
        using var attached=Open(new OfdAttachmentEditor(linked).Add(new("order-proof","保留.txt"),[0,255,3]).Build());
        return Open(new OfdCustomTagsEditor(attached).Build([new CustomTagContent("urn:order",Business)]));
    }
    private static ObjectOrderContainer MainGroup(OfdObjectOrderEditor e)=>e.GetContainers(1).Single(c=>c.Kind=="PageBlock"&&c.Children.Count==5);
    private static void Preserved(OfdReader a,OfdReader b)
    {
        Eq(string.Join('|',a.Parts),string.Join('|',b.Parts));
        foreach(var p in a.Parts.Where(p=>p!=a.GetPagePath(1)))Same(a.ReadPart(p),b.ReadPart(p));
        Eq(a.GetDocument().MaxUnitId,b.GetDocument().MaxUnitId);Eq(a.GetDocument().Pages[0].Id,b.GetDocument().Pages[0].Id);
        var old=a.GetPage(1).Objects.ToDictionary(o=>o.Id!.Value,o=>o.ToXml().ToString(SaveOptions.DisableFormatting));
        foreach(var o in b.GetPage(1).Objects)Eq(old[o.Id!.Value],o.ToXml().ToString(SaveOptions.DisableFormatting));
        b.ValidateAllLinks();Eq(1,b.GetPageLinks(1).Count);Eq(1,b.GetPageAnnotationAppearances(1).Count);
    }
    private static string Order(OfdObjectOrderEditor e,OfdId id)=>string.Join(',',e.GetContainers(1).Single(c=>c.Id==id).Children);
    private static void Painting()
    {
        using var s=Basis();var e=new OfdObjectOrderEditor(s);var parent=MainGroup(e);var ids=parent.Children.Reverse().ToArray();
        e.Reorder(1,parent.Id,ids);using var r=Open(e.Build());Preserved(s,r);
        Eq("A中B",string.Concat(s.GetPageText(1)));Eq("BA中",string.Concat(r.GetPageText(1)));
        Same(Business,r.ReadCustomTag(1));Same([0,255,3],r.ReadAttachment("order-proof"));
        var before=PageRasterizer.Render(s,1,240,180);var after=PageRasterizer.Render(r,1,240,180);var at=(50*240+60)*3;
        Eq((byte)30,before[at]);Eq((byte)70,before[at+1]);Eq((byte)220,before[at+2]);
        Eq((byte)220,after[at]);Eq((byte)30,after[at+1]);Eq((byte)40,after[at+2]);
        Eq(string.Join(',',ids),Order(new(r),parent.Id));Eq(true,PdfExporter.BuildWithOptions(r,new(FlattenAnnotations:true,EmbedAttachments:true,EmbedCustomTags:true)).Length>1000);
    }
    private static void Nested()
    {
        using var s=Basis();var e=new OfdObjectOrderEditor(s);var groups=e.GetContainers(1);var nested=groups.Single(c=>c.Kind=="PageBlock"&&c.Children.Count==2);var empty=groups.Single(c=>c.Kind=="PageBlock"&&c.Children.Count==0);
        e.Reorder(1,nested.Id,nested.Children.Reverse().ToArray()).Reorder(1,empty.Id,[]);using var r=Open(e.Build());Preserved(s,r);Same(PageRasterizer.Render(s,1,120,90),PageRasterizer.Render(r,1,120,90));
        using var repeated=Open(new OfdObjectOrderEditor(r).Reorder(1,nested.Id,nested.Children.Reverse().ToArray()).Build());Same(r.ReadPart(r.GetPagePath(1)),repeated.ReadPart(repeated.GetPagePath(1)));
        using var restored=Open(new OfdObjectOrderEditor(r).Reorder(1,nested.Id,nested.Children).Build());Eq(Order(new(s),nested.Id),Order(new(restored),nested.Id));
    }
    private static void Failures()
    {
        using var s=Basis();var e=new OfdObjectOrderEditor(s);var p=MainGroup(e);var good=p.Children.Reverse().ToArray();e.Reorder(1,p.Id,good);
        Refuse<ArgumentException>(()=>e.Reorder(1,p.Id,good.Skip(1).ToArray()));
        var duplicate=good.ToArray();duplicate[0]=duplicate[1];Refuse<ArgumentException>(()=>e.Reorder(1,p.Id,duplicate));
        var foreign=good.ToArray();foreign[0]=new(999999);Refuse<ArgumentException>(()=>e.Reorder(1,p.Id,foreign));
        Refuse<KeyNotFoundException>(()=>e.Reorder(1,new(999999),good));Refuse<ArgumentOutOfRangeException>(()=>e.Reorder(0,p.Id,good));
        Refuse<ArgumentNullException>(()=>e.Reorder(1,p.Id,null!));Refuse<InvalidDataException>(()=>e.Reorder(1,p.Id,new OfdId[4097]));
        using var result=Open(e.Build());Preserved(s,result);Eq(string.Join(',',good),Order(new(result),p.Id));
    }
    private static OfdReader Mutate(OfdReader s,Action<string,XDocument> edit,Dictionary<string,byte[]>? extra=null)
    {
        var p=new OfdPackageBuilder();foreach(var n in s.Parts){var data=s.ReadPart(n);if(n.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)){using var b=new MemoryStream(data,false);var x=OfdXml.Load(b);edit(n,x);data=OfdXml.Serialize(x);}p.AddPart(n,data);}if(extra!=null)foreach(var(k,v)in extra)p.AddPart(k,v);return Open(p);
    }
    private static void Malformed()
    {
        using var s=Basis();var main=MainGroup(new(s));
        using(var anonymous=Mutate(s,(n,x)=>{if(n==s.GetPagePath(1))x.Descendants(OfdXml.Namespace+"PageBlock").First().Attribute("ID")!.Remove();}))
            Refuse<InvalidDataException>(()=>new OfdObjectOrderEditor(anonymous).GetContainers(1));
        using(var bad=Mutate(s,(n,x)=>{if(n==s.GetPagePath(1))x.Root!.Element(OfdXml.Namespace+"Content")!.Add(OfdXml.Element("Unknown"));}))
            Refuse<NotSupportedException>(()=>new OfdObjectOrderEditor(bad).GetContainers(1));
        using(var bad=Mutate(s,(n,x)=>{if(n==s.GetPagePath(1))x.Root!.Add(OfdXml.Element("Actions"));}))
            Refuse<NotSupportedException>(()=>new OfdObjectOrderEditor(bad).GetContainers(1));
        using(var bad=Mutate(s,(n,x)=>{if(n==s.GetPagePath(1))x.Descendants(OfdXml.Namespace+"PathObject").Last().Attribute("ID")!.Value=x.Descendants(OfdXml.Namespace+"PathObject").First().RequireAttribute("ID");}))
            Refuse<InvalidDataException>(()=>new OfdObjectOrderEditor(bad).Reorder(1,main.Id,main.Children));
    }
    private static void Aliases()
    {
        using var s=Basis();var main=MainGroup(new(s));var font=s.GetPage(1).TextObjects.First().Font;
        foreach(var kind in new[]{"font","image","icc"})
        {
            var path="/"+s.GetPagePath(1);var id=kind=="font"?font:new OfdId(900001);
            var entry=kind switch
            {
                "font"=>OfdXml.Element("Fonts",OfdXml.Element("Font",new XAttribute("ID",id),new XAttribute("FontName","aliased"),OfdXml.Element("FontFile",path))),
                "image"=>OfdXml.Element("MultiMedias",OfdXml.Element("MultiMedia",new XAttribute("ID",id),new XAttribute("Type","Image"),OfdXml.Element("MediaFile",path))),
                _=>OfdXml.Element("ColorSpaces",OfdXml.Element("ColorSpace",new XAttribute("ID",id),new XAttribute("Type","RGB"),new XAttribute("Profile",path)))
            };
            using var alias=WithResource(s,entry);
            Refuse<NotSupportedException>(()=>new OfdObjectOrderEditor(alias).Reorder(1,main.Id,main.Children));
        }
        var tag=new OfdCustomTag("urn:alias","/"+s.GetPagePath(1));
        using var opaque=Mutate(s,(n,x)=>{if(n==s.GetDocumentPath())x.Root!.Element(OfdXml.Namespace+"CustomTags")!.Value="/order-tags.xml";},new(){["order-tags.xml"]=OfdXml.Serialize(new OfdCustomTags([tag]).ToXml())});
        Refuse<NotSupportedException>(()=>new OfdObjectOrderEditor(opaque).Reorder(1,main.Id,main.Children));
    }
    private static OfdReader WithResource(OfdReader source,XElement collection)
        =>Mutate(source,(n,x)=>
        {
            if(n!=source.GetDocumentPath())return;
            var common=x.Root!.Element(OfdXml.Namespace+"CommonData")!;
            var declaration=OfdXml.Element("PublicRes","/order-alias.xml");
            if(common.Element(OfdXml.Namespace+"DocumentRes")is{}local)local.AddBeforeSelf(declaration);else common.Add(declaration);
            var max=collection.Elements().Select(e=>OfdId.Parse(e.RequireAttribute("ID")).Value).DefaultIfEmpty().Max();
            if(max>source.GetDocument().MaxUnitId)common.Element(OfdXml.Namespace+"MaxUnitID")!.Value=max.ToString(System.Globalization.CultureInfo.InvariantCulture);
        },new(){["order-alias.xml"]=OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Res",collection)))});

    private static void StructuralPaths()
    {
        using var source=Basis();
        foreach(var location in new[]{"area","graphic"})
        {
            using var bad=Mutate(source,(n,x)=>
            {
                if(n!=source.GetPagePath(1))return;
                var foreign=OfdXml.Element("PageBlock",new XAttribute("ID",900001));
                if(location=="graphic")x.Descendants(OfdXml.Namespace+"PathObject").First().Add(foreign);
                else
                {
                    var area=x.Root!.Element(OfdXml.Namespace+"Area");
                    if(area==null){area=OfdXml.Element("Area",OfdXml.Element("PhysicalBox","0 0 120 90"));x.Root.AddFirst(area);}
                    area.Add(foreign);
                }
            });
            Refuse<NotSupportedException>(()=>new OfdObjectOrderEditor(bad).GetContainers(1));
            Refuse<NotSupportedException>(()=>new OfdObjectOrderEditor(bad).Reorder(1,new(900001),[]));
        }
    }
    private static void DuplicateResourceFields()
    {
        using var source=Basis();var parent=MainGroup(new(source));
        var font=source.GetPageResources(1).Resources.First(r=>r.Descriptor.Kind==ResourceKind.Font).DataPath!;
        var image=source.GetPageResources(1).Resources.First(r=>r.Descriptor.Kind==ResourceKind.MultiMedia).DataPath!;
        foreach(var kind in new[]{"font","image","profile"})
        {
            XElement collection;
            if(kind=="font")collection=OfdXml.Element("Fonts",OfdXml.Element("Font",new XAttribute("ID",900002),new XAttribute("FontName","duplicate"),OfdXml.Element("FontFile","/"+font),OfdXml.Element("FontFile","/"+source.GetPagePath(1))));
            else if(kind=="image")collection=OfdXml.Element("MultiMedias",OfdXml.Element("MultiMedia",new XAttribute("ID",900002),new XAttribute("Type","Image"),OfdXml.Element("MediaFile","/"+image),OfdXml.Element("MediaFile","/"+source.GetPagePath(1))));
            else collection=OfdXml.Element("ColorSpaces",OfdXml.Element("ColorSpace",new XAttribute("ID",900002),new XAttribute("Type","RGB"),new XAttribute("Profile","/"+image),new XAttribute(XNamespace.Get("urn:unported")+"Profile","/"+source.GetPagePath(1))));
            using var bad=WithResource(source,collection);
            Refuse<InvalidDataException>(()=>new OfdObjectOrderEditor(bad).Reorder(1,parent.Id,parent.Children));
        }
        var nested=OfdXml.Element("Fonts",OfdXml.Element("Font",new XAttribute("ID",900003),new XAttribute("FontName","nested"),OfdXml.Element("Extension",OfdXml.Element("FontFile","/"+source.GetPagePath(1)))));
        using var unsupported=WithResource(source,nested);
        Refuse<NotSupportedException>(()=>new OfdObjectOrderEditor(unsupported).GetContainers(1));
    }
    private static void FailedInputWork()
    {
        using var source=Basis(false);
        using var large=Mutate(source,(n,x)=>{if(n==source.GetPagePath(1))x.Descendants(OfdXml.Namespace+"TextCode").First().Value=new string('A',1_000_000);});
        var editor=new OfdObjectOrderEditor(large);var refused=0;var budget=false;
        for(var i=0;i<OfdObjectOrderEditor.MaxOperations;i++)
        {
            try{editor.Reorder(1,new(999999),[]);throw new Exception("Unknown container accepted.");}
            catch(KeyNotFoundException){refused++;}
            catch(InvalidDataException e)when(e.Message.Contains("input-work",StringComparison.Ordinal)){budget=true;break;}
        }
        Eq(true,budget);Eq(true,refused>1&&refused<OfdObjectOrderEditor.MaxOperations-1);
        Eq(1_000_000,large.GetPage(1).TextObjects.First().Codes.First().Text.Length);
        Same(source.ReadPart(source.GetDocumentPath()),large.ReadPart(large.GetDocumentPath()));
    }
    private static void Boundaries()
    {
        using var s=Basis();var main=MainGroup(new(s));
        using(var signed=Mutate(s,(n,x)=>{if(n=="OFD.xml")x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","must-not-follow"));}))Refuse<NotSupportedException>(()=>new OfdObjectOrderEditor(signed));
        using(var restricted=Mutate(s,(n,x)=>{if(n==s.GetDocumentPath())x.Root!.Element(OfdXml.Namespace+"Pages")!.AddBeforeSelf(OfdXml.Element("Permissions",OfdXml.Element("Edit",false)));}))Refuse<NotSupportedException>(()=>new OfdObjectOrderEditor(restricted));
        using(var aliased=Mutate(s,(n,x)=>{if(n==s.GetDocumentPath()){var pages=x.Root!.Element(OfdXml.Namespace+"Pages")!;pages.Elements().Last().Attribute("BaseLoc")!.Value=pages.Elements().First().RequireAttribute("BaseLoc");}}))Refuse<NotSupportedException>(()=>new OfdObjectOrderEditor(aliased).Reorder(1,main.Id,main.Children));
    }
    private static void Composition()
    {
        using var s=Basis();var e=new OfdObjectOrderEditor(s);var p=MainGroup(e);using var ordered=Open(e.Reorder(1,p.Id,p.Children.Reverse().ToArray()).Build());
        using var cleared=Open(new OfdCustomTagsEditor(ordered).Build([]));
        using var rotated=Open(new OfdEditor(cleared,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build());rotated.ValidateAllLinks();Eq(3,rotated.GetPageCount());Same([0,255,3],rotated.ReadAttachment("order-proof"));Eq(1,rotated.GetPageAnnotationAppearances(1).Count);
        var other=new FixedDocumentBuilder(new("order-other"),new(0,0,120,90));other.AddPage().AddPath(PathData.Parse("M 0 0 L 1 0 L 1 1 C"),new(10,10,1,1));using var second=Open(other.BuildPackage());
        using var merged=Open(OfdMerger.Build([new(cleared),new(second)]));Eq(3,merged.GetPageCount());merged.ValidateAllLinks();Same([0,255,3],merged.ReadAttachment("order-proof"));Eq(1,merged.GetPageAnnotationAppearances(1).Count);
    }
    private static void Budget()
    {
        using var s=Basis();var e=new OfdObjectOrderEditor(s);var empty=e.GetContainers(1).Single(c=>c.Kind=="PageBlock"&&c.Children.Count==0);
        for(var n=1;n<OfdObjectOrderEditor.MaxOperations;n++)e.Reorder(1,empty.Id,[]);
        Refuse<InvalidDataException>(()=>e.Reorder(1,empty.Id,[]));Refuse<InvalidDataException>(()=>e.Build());
    }
}
