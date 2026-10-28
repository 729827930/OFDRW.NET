using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class TwentyEighthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("template links instantiate per reference with explicit source identity and world rectangles",Instances),
        ("physical template link edits preserve all other parts identity dates and host references",Edit),
        ("template link removal updates all instances and failed edits are atomic",Remove),
        ("template Area is viewport fallback without automatic template translation or scale",Areas),
        ("template merge keeps shared definitions and rebinds overlapping input page IDs",Merge),
        ("quarter turns flatten every template link instance with independent source and target coordinates",Rotate),
        ("host object edits do not transform or hide template links with distinct identities",Objects),
        ("template links reject partial source clipping and cropped target points without clamping",Crop),
        ("deleting target pages refuses until physical template links are explicitly removed",Delete),
        ("template link aliases share physical models but duplicated references consume instance quotas",Aliases),
        ("expanded page reader merger and PDF link instance budgets count template reuse",Budgets),
        ("template reference work includes failed scope admission and cached aliases are free",Work),
        ("long physical template paths are shared and uncached path resolution is bounded",PathWork),
        ("template link editors reject part role aliases attachment aliases nested and unused templates",Boundaries),
        ("template URI automatic region foreign and missing target actions fail closed",Malformed),
        ("raw legacy template parts cannot be silently canonicalized during editing",Legacy),
        ("template link metadata preserves body pixels and removal restores PDF bytes",Pixels),
        ("template local font scopes survive link editing and fresh merge resource identities",Resources),
        ("owned CJK shared-template links attachments annotations navigation and edit fixtures",Fixtures),
    ];
    private static readonly DateOnly Date=new(2026,10,28);
    private static OfdReader Open(OfdPackageBuilder b,OfdParsingOptions? parsing=null){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s,parsing:parsing);}
    private static OfdReader Plain(int shapes=1,int pages=4,bool twice=true,bool cjk=false)
    {
        var d=new FixedDocumentBuilder(new("6d64e87618894860a5fa8f1f3cba1d28",Title:"Shared template 中文",CreationDate:new(2020,1,2)),new(0,0,100,80));
        OfdId? font=cjk?d.AddEmbeddedFont("OFL Layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        OfdId? image=cjk?d.AddRgbImage(2,1,[255,0,0,0,170,220]):null;
        var t=d.AddTemplate("共享模板 Shared",new(20,30,100,80),LayerType.Foreground);
        for(var i=0;i<shapes;i++)t.AddPath(PathData.Parse("M 0 0 L 30 0 L 30 10 L 0 10 C"),new(30,30,30,10),stroke:false,fill:true,fillColor:new(220,40,20));
        if(cjk){t.AddText("中文测试",new(30,45,60,12),font!.Value,5,x:1,y:8);t.AddImage(image!.Value,new(55,60,20,10));}
        for(var i=0;i<pages;i++)
        {
            var p=d.AddPage(i==1?new(20,30,100,80):new(0,0,100,80)).UseTemplate(t.Id,i==0?LayerType.Background:null);
            if(twice&&i==pages-1)p.UseTemplate(t.Id,LayerType.Foreground);
            if(cjk)p.AddText("OFDRW.NET",new(30,73,60,7),font!.Value,3,x:1,y:5);
            p.AddPath(PathData.Parse("M 0 0 L 20 0 L 20 8 L 0 8 C"),new(65,35,20,8),stroke:false,fill:true,fillColor:new(30,100,200));
        }
        using var source=Open(d.BuildPackage());if(pages<3)return Open(d.BuildPackage());return Mutate(source,(p,x)=>{if(p==source.GetPagePath(3))x.Root!.Element(OfdXml.Namespace+"Area")!.Remove();});
    }
    private static OfdId Template(OfdReader r)=>r.GetDocument().Templates.Single().Id;
    private static OfdId Object(OfdReader r)=>r.GetTemplate(Template(r)).Objects[0].Id!.Value;
    private static NavigationTarget Target(OfdReader r)=>new(new(r.GetDocument().Pages[1].Id,DestinationKind.XYZ,40,60,1.25));
    private static OfdReader Linked(){using var plain=Plain();return Open(new OfdLinkEditor(plain).SetTemplate(Template(plain),Object(plain),Target(plain)).Build());}
    private static OfdReader Mutate(OfdReader r,Action<string,XDocument> action,Dictionary<string,byte[]>? extra=null,OfdParsingOptions? parsing=null)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(extra?.TryGetValue(p,out var data)==true)b.AddPart(p,data);else if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);action(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}if(extra!=null)foreach(var p in extra.Where(p=>!r.Parts.Contains(p.Key)))b.AddPart(p.Key,p.Value);return Open(b,parsing);}
    private static void Instances()
    {
        using var r=Linked();Equal("1,1,1,2",string.Join(',',Enumerable.Range(1,4).Select(p=>r.GetPageLinks(p).Count)));var links=r.GetPageLinks(4);Equal(true,links.All(l=>l.IsTemplate&&l.TemplateId==Template(r)&&l.SourcePath==r.GetTemplatePath(Template(r))));Equal(0,links[0].TemplateInstance);Equal(1,links[1].TemplateInstance);Equal(links[0].ObjectId,links[1].ObjectId);Equal(new Box(30,30,30,10),links[0].Boundary);Equal(1,r.ObjectLinkUsage.PhysicalLinks);Equal(5,r.ObjectLinkUsage.ResolvedLinks);
        Equal("0,1",string.Join(',',r.GetDrawingSequence(4).Where(s=>s.IsTemplate).Select(s=>s.TemplateInstance)));
    }
    private static void Edit()
    {
        using var a=Plain();using var r=Open(new OfdLinkEditor(a).SetTemplate(Template(a),Object(a),Target(a)).Build());foreach(var p in a.Parts.Where(p=>p!=a.GetTemplatePath(Template(a))))Exact(a.ReadPart(p),r.ReadPart(p));
        using var changed=Open(new OfdLinkEditor(r).SetTemplate(Template(r),Object(r),new(new(r.GetDocument().Pages[2].Id))).Build());Equal(changed.GetDocument().Pages[2].Id,changed.GetPageLinks(4)[1].Destination.PageId);
    }
    private static void Remove()
    {
        using var a=Linked();var e=new OfdLinkEditor(a);Throws<InvalidDataException>(()=>e.SetTemplate(Template(a),Object(a),new(new(new(999999)))));using(var same=Open(e.Build()))Equal(1,same.GetPageLinks(1).Count);
        using var removed=Open(e.RemoveTemplate(Template(a),Object(a)).Build());Equal(0,removed.GetPageLinks(4).Count);Throws<KeyNotFoundException>(()=>e.RemoveTemplate(Template(a),Object(a)));using var again=Open(e.Build());Equal(0,again.GetPageLinks(1).Count);
    }
    private static void Areas()
    {using var a=Linked();Equal(new Box(0,0,100,80),a.GetPageBox(1));Equal(new Box(20,30,100,80),a.GetPageBox(3));Equal(a.GetPageLinks(1)[0].Boundary,a.GetPageLinks(3)[0].Boundary);Equal(40d,a.GetPageLinks(3)[0].Destination.Left);}
    private static void Merge()
    {
        using var a=Linked();using var b=Linked();using var r=Open(OfdMerger.Build([new(a,Pages:[4,2,1,3,2]),new(b)]));Equal(2,r.GetDocument().Templates.Count);Equal(2,r.GetPageLinks(1).Count);Equal(r.GetDocument().Pages[1].Id,r.GetPageLinks(1)[1].Destination.PageId);Equal(r.GetDocument().Pages[6].Id,r.GetPageLinks(6)[0].Destination.PageId);Equal(false,r.GetPageLinks(1)[0].TemplateId==r.GetPageLinks(6)[0].TemplateId);Equal(false,r.GetPageLinks(1)[0].ObjectId==r.GetPageLinks(6)[0].ObjectId);
        Equal(1,r.GetTemplate(r.GetPageLinks(1)[0].TemplateId!.Value).Links.Count);
    }
    private static void Rotate()
    {
        using var a=Linked();using var r=Open(new OfdEditor(a).RotatePage(1,90).RotatePage(2,270).Build());Equal(0,r.GetDocument().Templates.Count);Equal(new Box(40,30,10,30),r.GetPageLinks(1)[0].Boundary);Equal(50d,r.GetPageLinks(1)[0].Destination.Left);Equal(110d,r.GetPageLinks(1)[0].Destination.Top);Equal(2,r.GetPageLinks(4).Count);Equal(false,r.GetPageLinks(4)[0].ObjectId==r.GetPageLinks(4)[1].ObjectId);Equal(true,r.GetPageLinks(4).All(l=>!l.IsTemplate));
        using var repeated=Open(new OfdEditor(a).DuplicatePage(2,1).RotatePage(1,90).Build());var dest=repeated.GetPageLinks(2)[0].Destination;Equal(repeated.GetDocument().Pages[0].Id,dest.PageId);Equal(70d,dest.Left);Equal(50d,dest.Top);
    }
    private static void Objects()
    {
        using var a=Linked();var id=a.GetPage(1).Objects[0].Id!.Value;using var r=Open(new OfdEditor(a).TransformObject(1,id,new(1,0,0,1,4,5)).SetObjectAppearance(1,id,new(Visible:false)).Build());Equal(new Box(30,30,30,10),r.GetPageLinks(1)[0].Boundary);
        var e=new OfdEditor(a);Throws<NotSupportedException>(()=>e.OverlayPage(1,a,2));using var good=Open(e.Build());Equal(5,Enumerable.Range(1,4).Sum(p=>good.GetPageLinks(p).Count));
    }
    private static void Crop()
    {
        using var a=Linked();using var good=Open(new OfdEditor(a).CropPage(1,new(25,25,60,40)).Build());Equal(new Box(30,30,30,10),good.GetPageLinks(1)[0].Boundary);Throws<NotSupportedException>(()=>new OfdEditor(a).CropPage(1,new(35,25,40,40)).Build());Throws<NotSupportedException>(()=>new OfdEditor(a).CropPage(2,new(20,30,100,20)).Build());
        using var plain=Plain();using var app=Mutate(plain,(p,x)=>{if(p==plain.GetPagePath(1))x.Root!.RequireElement("Area").Add(OfdXml.Element("ApplicationBox","35 0 65 80"));});var e=new OfdLinkEditor(app);Throws<NotSupportedException>(()=>e.SetTemplate(Template(app),Object(app),Target(app)));using var unchanged=Open(e.Build());Equal(0,unchanged.GetPageLinks(1).Count);
    }
    private static void Delete()
    {using var a=Linked();using var s=new MemoryStream();s.WriteByte(31);Throws<NotSupportedException>(()=>OfdMerger.Write([new(a,Pages:[1,3,4])],s));Exact([31],s.ToArray());Throws<NotSupportedException>(()=>new OfdEditor(a).RemovePages([2]).Build());using var removed=Open(new OfdLinkEditor(a).RemoveTemplate(Template(a),Object(a)).Build());using var r=Open(new OfdEditor(removed).RemovePages([2]).Build());Equal(3,r.GetPageCount());}
    private static void Aliases()
    {using var a=Linked();using var aliases=Mutate(a,(p,x)=>{if(p=="OFD.xml")for(var i=1;i<64;i++){var body=new XElement(x.Root!.Elements().First());body.RequireElement("DocInfo").RequireElement("DocID").Value="alias-"+i;x.Root!.Add(body);}});var first=aliases.GetPageLinks(4);var charged=aliases.ObjectLinkUsage;for(var i=1;i<64;i++){Equal(true,ReferenceEquals(first,aliases.GetPageLinks(4,i)));Equal(true,ReferenceEquals(aliases.GetTemplatePath(Template(aliases)),aliases.GetTemplatePath(Template(aliases),i)));Equal("alias-"+i,aliases.Root.Documents[i].Info.DocId);}Equal(charged,aliases.ObjectLinkUsage);Equal(1,aliases.ObjectLinkUsage.PhysicalLinks);}
    private static OfdReader Dense(int shapes,int pages,bool twice)
    {
        using var plain=Plain(shapes,pages,twice);return Mutate(plain,(p,x)=>{if(p==plain.GetTemplatePath(Template(plain)))foreach(var g in x.Descendants(OfdXml.Namespace+"PathObject"))g.Add(OfdObjectLink.Actions(Target(plain)));});
    }
    private static void Budgets()
    {
        using var a=Dense(256,4,true);Equal(256,a.GetPageLinks(1).Count);Throws<InvalidDataException>(()=>a.GetPageLinks(4));Throws<InvalidDataException>(()=>OfdMerger.Build([new(a,Pages:Enumerable.Repeat(1,17).Append(2).ToArray())]));Throws<InvalidDataException>(()=>PdfExporter.Build(a));
        using var scopes=Dense(256,17,false);for(var i=1;i<=16;i++)_=scopes.GetPageLinks(i);Equal(4096,scopes.ObjectLinkUsage.ResolvedLinks);Throws<InvalidDataException>(()=>scopes.GetPageLinks(17));Equal(4096,scopes.ObjectLinkUsage.ResolvedLinks);
    }
    private static void Work()
    {
        using var plain=Plain();var b=new OfdPackageBuilder();foreach(var p in plain.Parts.Where(p=>p!="OFD.xml"))b.AddPart(p,plain.ReadPart(p));var host=plain.GetPage(1).ToXml();host.Root!.Elements(OfdXml.Namespace+"Template").Remove();host.Root.AddFirst(Enumerable.Range(0,4095).Select(_=>OfdXml.Element("Template",new XAttribute("TemplateID",Template(plain)))));b.AddXml("many/Host.xml",host);
        var xml=plain.GetDocument().ToXml();var common=xml.Root!.RequireElement("CommonData");common.RequireElement("TemplatePage").SetAttributeValue("BaseLoc","/"+plain.GetTemplatePath(Template(plain)));foreach(var p in xml.Root!.RequireElement("Pages").Elements())p.SetAttributeValue("BaseLoc","/many/Host.xml");var roots=new List<DocumentBody>();for(var i=0;i<246;i++){var name="many/Doc-"+i+".xml";b.AddXml(name,xml);roots.Add(new(new("scope-"+i),name));}b.AddXml("OFD.xml",new OfdRoot(roots).ToXml());using var r=Open(b);for(var i=0;i<244;i++)_=r.GetPageLinks(1,i);Throws<InvalidDataException>(()=>r.GetPageLinks(1,244));var used=r.ObjectLinkUsage;Throws<InvalidDataException>(()=>r.GetPageLinks(1,244));Equal(used,r.ObjectLinkUsage);Equal(1000000L,r.ObjectLinkUsage.TemplateReferenceWork);
    }
    private static void PathWork()
    {
        using var a=Linked();var longPath="long/"+new string('x',60000)+".xml";var b=new OfdPackageBuilder();
        foreach(var p in a.Parts){if(p==a.GetTemplatePath(Template(a)))b.AddPart(longPath,a.ReadPart(p));else if(p==a.GetDocumentPath()){var x=a.ReadXmlPart(p);x.Root!.RequireElement("CommonData").RequireElement("TemplatePage").SetAttributeValue("BaseLoc","/"+longPath);b.AddXml(p,x);}else b.AddPart(p,a.ReadPart(p));}
        using var r=Open(b);var links=r.GetPageLinks(4);Equal(true,ReferenceEquals(links[0].SourcePath,links[1].SourcePath));Equal(true,ReferenceEquals(links[0].SourcePath,r.GetTemplatePath(Template(r))));var usage=r.ObjectLinkUsage;_=r.GetPageLinks(4);_=r.GetTemplatePath(Template(r));Equal(usage,r.ObjectLinkUsage);
        var deepDoc="docs/"+new string('d',60000)+".xml";var scoped=new OfdPackageBuilder();var xml=a.GetDocument().ToXml();var common=xml.Root!.RequireElement("CommonData");common.Elements(OfdXml.Namespace+"TemplatePage").Remove();
        for(uint i=10000;i<11200;i++)common.Add(OfdXml.Element("TemplatePage",new XAttribute("ID",i),new XAttribute("BaseLoc","/"+a.GetTemplatePath(Template(a)))));
        foreach(var p in a.Parts.Where(p=>p!="OFD.xml"&&p!=a.GetDocumentPath()))scoped.AddPart(p,a.ReadPart(p));scoped.AddXml(deepDoc,xml);scoped.AddXml("OFD.xml",new OfdRoot([new(new("path-work"),deepDoc)]).ToXml());
        using var bounded=Open(scoped);uint next=10000;while(2L*(deepDoc.Length+a.GetTemplatePath(Template(a)).Length+2)<=128*1024*1024-bounded.ObjectLinkUsage.TemplatePathWorkBytes){_=bounded.GetTemplatePath(new(next++));}
        var charged=bounded.ObjectLinkUsage;Throws<InvalidDataException>(()=>bounded.GetTemplatePath(new(next)));Equal(charged,bounded.ObjectLinkUsage);_=bounded.GetTemplatePath(new(10000));Equal(charged,bounded.ObjectLinkUsage);
    }
    private static void Boundaries()
    {
        using var a=Linked();using var role=Mutate(a,(p,x)=>{if(p==a.GetDocumentPath())x.Root!.RequireElement("CommonData").RequireElement("TemplatePage").SetAttributeValue("BaseLoc","/"+a.GetPagePath(1));});Throws<NotSupportedException>(()=>new OfdLinkEditor(role).SetTemplate(Template(role),role.GetPage(1).Objects[0].Id!.Value,Target(role)));
        using var alias=Mutate(a,(p,x)=>{if(p==a.GetDocumentPath())x.Root!.Add(OfdXml.Element("Attachments","/alias.xml"));},new(){["alias.xml"]=OfdXml.Serialize(AttachmentList.ToXml([new("a","shared","/"+a.GetTemplatePath(Template(a)))]))});Throws<NotSupportedException>(()=>new OfdLinkEditor(alias).RemoveTemplate(Template(alias),Object(alias)));
        using var nested=Mutate(a,(p,x)=>{if(p==a.GetTemplatePath(Template(a)))x.Root!.AddFirst(OfdXml.Element("Template",new XAttribute("TemplateID",Template(a))));});Throws<NotSupportedException>(()=>new OfdLinkEditor(nested).RemoveTemplate(Template(nested),Object(nested)));Throws<NotSupportedException>(()=>OfdMerger.Build([new(nested)]));
    }
    private static void Malformed()
    {
        using var a=Linked();foreach(var change in new Action<XElement>[] {e=>e.SetAttributeValue("Event","PO"),e=>e.Add(OfdXml.Element("Region")),e=>e.RequireElement("Goto").ReplaceWith(OfdXml.Element("URI",new XAttribute("URI","https://invalid.example/never-opened"))),e=>e.RequireElement("Goto").RequireElement("Dest").SetAttributeValue("PageID",888),e=>e.Name=XName.Get("Action","urn:foreign")})
        {using var bad=Mutate(a,(p,x)=>{if(p==a.GetTemplatePath(Template(a)))change(x.Descendants(OfdXml.Namespace+"Action").Single());});ThrowsAny(()=>bad.GetPageLinks(1));ThrowsAny(()=>PdfExporter.Build(bad));}
    }
    private static void Legacy()
    {
        using var a=Plain();using var legacy=Mutate(a,(p,x)=>{if(p==a.GetTemplatePath(Template(a)))foreach(var e in x.Root!.DescendantsAndSelf())e.Name=XName.Get(e.Name.LocalName,OfdParsingOptions.LegacyNamespace);},parsing:new(){AllowLegacyNamespace=true});Equal(0,legacy.GetPageLinks(1).Count);Throws<NotSupportedException>(()=>new OfdLinkEditor(legacy).SetTemplate(Template(legacy),Object(legacy),Target(legacy)));
    }
    private static void Pixels()
    {using var a=Plain();using var linked=Open(new OfdLinkEditor(a).SetTemplate(Template(a),Object(a),Target(a)).Build());Exact(PageRasterizer.Render(a,1,100,80),PageRasterizer.Render(linked,1,100,80));Exact(PolygonRasterizer.Render(a,2,100,80),PolygonRasterizer.Render(linked,2,100,80));using var removed=Open(new OfdLinkEditor(linked).RemoveTemplate(Template(linked),Object(linked)).Build());Exact(PdfExporter.Build(a),PdfExporter.Build(removed));}
    private static void Resources()
    {
        using var plain=Plain(cjk:true);var tid=Template(plain);var font=plain.GetTemplate(tid).TextObjects.Single().Font;var data=plain.GetResources().Get(font).DataPath!;
        using var scoped=Mutate(plain,(p,x)=>{if(p==plain.GetTemplatePath(tid))x.Root!.AddFirst(OfdXml.Element("PageRes","/template-fonts.xml"));},new(){["template-fonts.xml"]=OfdXml.Serialize(OfdResources.CreateFonts([new(font,"Template scoped CJK",FontFile:"/"+data)],""))});
        using var linked=Open(new OfdLinkEditor(scoped).SetTemplate(tid,Object(scoped),Target(scoped)).Build());using var merged=Open(OfdMerger.Build([new(linked)]));var template=merged.GetDocument().Templates.Single().Id;var tf=merged.GetTemplate(template).TextObjects.Single().Font;var hf=merged.GetPage(1).TextObjects.Single().Font;
        Equal(false,tf==hf);Equal("Template scoped CJK",merged.GetTemplateResources(template).GetFont(tf).FontName);Equal("OFL Layout CJK",merged.GetPageResources(1).GetFont(hf).FontName);Equal(true,PdfExporter.Build(merged).Length>100);Equal(1,merged.GetPageLinks(1).Count);
    }
    private static void Fixtures()
    {
        using var plain=Plain(cjk:true);var font=plain.GetTemplate(Template(plain)).TextObjects.Single().Font;var notes=new OfdAnnotationEditor(plain,Date);notes.AddRectangle(1,new(new(10,60,10,5),new(100,70,30),"OFDRW.NET",Date,ReadOnly:false));notes.AddImage(2,new(new(90,90,10,10),180,"OFDRW.NET",Date,ReadOnly:false),PngEncoder.EncodeRgb(2,1,[200,80,30,10,140,210]));notes.AddText(3,new(new(30,83,65,15),font,"中文 OFD",4,1,8,new(90,40,180,160),"OFDRW.NET",Date,ReadOnly:false));using var annotated=Open(notes.Build());var reference=PdfExporter.Build(annotated,flattenAnnotations:true);
        using var attached=Open(new OfdAttachmentEditor(annotated).Add(new("text","../说明.txt"),Encoding.UTF8.GetBytes("中文 template payload")).Add(new("empty","empty.bin"),[]).Add(new("pdf","reference.pdf"),reference).Build());
        var ids=attached.GetDocument().Pages;using var source=Open(new OfdNavigationEditor(attached).Set(new([new("Start",new(ids[0].Id,DestinationKind.XYZ,50,40,1.25)),new("结束 End",new(ids[2].Id))],[new("共享模板",new(Bookmark:"Start")),new("结束",new(Bookmark:"结束 End"))])).Build());
        var dir=ThirdTests.AssetDirectory;Directory.CreateDirectory(dir);new OfdLinkEditor(source).Build().Write(Path.Combine(dir,"template-links-base.ofd"),overwrite:true);
        var editor=new OfdLinkEditor(source);foreach(var graphic in source.GetTemplate(Template(source)).Objects)editor.SetTemplate(Template(source),graphic.Id!.Value,graphic.Kind=="TextObject"?new(Bookmark:"结束 End"):graphic.Kind=="PathObject"?new(new(ids[0].Id,DestinationKind.XYZ,50,40,1.25)):new(new(ids[1].Id,DestinationKind.XYZ,40,60,0)));
        editor.Set(2,source.GetPage(2).TextObjects.Single().Id,new(new(ids[3].Id)));using var result=Open(editor.Build());Equal(16,Enumerable.Range(1,4).Sum(p=>result.GetPageLinks(p).Count));editor.Build().Write(Path.Combine(dir,"template-links-source.ofd"),overwrite:true);PdfExporter.Write(result,Path.Combine(dir,"template-links-source.pdf"),flattenAnnotations:true,embedAttachments:true);
    }
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte difference.");}
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    private static void ThrowsAny(Action action){try{action();}catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or NotSupportedException or FormatException or System.Xml.XmlException){return;}throw new Exception("Expected explicit rejection.");}
}
