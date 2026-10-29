using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class TwentyNinthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("explicit Region has one exact rectangular closed contour and normative child order",Model),
        ("rectangle parsing accepts both windings corners and redundant return but never an envelope",Contours),
        ("Region rejects curves unions foreign XML attributes mixed text and excessive point strings",Malformed),
        ("Region coordinates require identity CTM and contained owner-local hit rectangle",Coordinates),
        ("hit rectangle rather than whole owner determines physical application viewport eligibility",Viewport),
        ("target-only updates retain Region while explicit default reset changes activation area",Lifecycle),
        ("invalid Region update remove and world edits leave previous editor state intact",Atomic),
        ("shared template Region applies to every host and preserves source identities",Templates),
        ("merge rebinds target pages while preserving distinct source Region geometry",Merge),
        ("basic reorder duplicate crop and target deletion validate actual Region not owner envelope",Pages),
        ("independent destination quarter turn preserves source Region with no source transform",TargetRotation),
        ("Region source transforms refuse and drawing Clip boundaries are not silently removed",SourceTransforms),
        ("identity composition keeps Region across template flatten appearance and text edits",Composition),
        ("explicit Region instances consume existing physical reader output and template work budgets",Budgets),
        ("raw Region snapshots immutable and missing signed automatic external actions fail closed",Snapshot),
        ("PDF and native output keep smaller hit rectangle without changing body pixels or Unicode",Pixels),
        ("real five-page CJK template Region annotations attachments navigation fixtures",Fixtures),
    ];
    private static readonly DateOnly Date=new(2026,10,28);
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdReader Plain(bool cjk=false,int shapes=1)
    {
        var b=new FixedDocumentBuilder(new("c41659711fbb450aa6b2a6ad61107829",Title:"Region 中文",CreationDate:new(2020,1,2)),new(0,0,120,100));
        OfdId? font=cjk?b.AddEmbeddedFont("OFL Layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        var t=b.AddTemplate("区域模板",new(20,30,100,80),LayerType.Foreground);
        for(var i=0;i<shapes;i++)t.AddPath(PathData.Parse("M 30 30 L 60 30 L 60 40 L 30 40 C"),new(0,0,120,100),stroke:false,fill:true,fillColor:new(220,40,20));
        if(cjk){t.AddText("中文测试",new(0,0,120,100),font!.Value,5,x:31,y:53);var image=b.AddRgbImage(2,1,[255,0,0,0,170,220]);t.AddImage(image,new(55,60,20,10));}
        for(var n=1;n<=5;n++)
        {
            var p=b.AddPage(new(0,0,120,100));if(n<5)p.UseTemplate(t.Id);if(n==4)p.UseTemplate(t.Id,LayerType.Foreground);
            p.AddPath(PathData.Parse("M 65 35 L 85 35 L 85 43 L 65 43 C"),new(0,0,120,100),stroke:false,fill:true,fillColor:new(30,100,200));
            if(cjk)p.AddText("OFDRW.NET",new(30,73,60,7),font!.Value,3,x:1,y:5);
        }
        return Open(b.BuildPackage());
    }
    private static OfdId Tid(OfdReader r)=>r.GetDocument().Templates.Single().Id;
    private static OfdId Tobj(OfdReader r)=>r.GetTemplate(Tid(r)).Objects[0].Id!.Value;
    private static OfdId Hobj(OfdReader r,int page=2)=>r.GetPage(page).Objects[0].Id!.Value;
    private static NavigationTarget Target(OfdReader r)=>new(new(r.GetDocument().Pages[4].Id,DestinationKind.XYZ,40,60,1.25));
    private static OfdLinkRegion Region()=>new(new(32,32,10,5));
    private static OfdReader Linked(){using var a=Plain();return Open(new OfdLinkEditor(a).SetTemplateRegion(Tid(a),Tobj(a),Target(a),Region()).SetRegion(2,Hobj(a),Target(a),new(new(70,37,5,4))).Build());}
    private static OfdReader Mutate(OfdReader r,Action<string,XDocument> action)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);action(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    private static void Model()
    {
        using var r=Linked();var l=r.GetTemplate(Tid(r)).Links.Single();Equal(new Box(0,0,120,100),l.Boundary);Equal(new Box(32,32,10,5),l.HitBox);Equal(true,r.GetPageLinks(1).Single().HasExplicitRegion);var x=r.GetTemplate(Tid(r)).ToXml().Descendants(OfdXml.Namespace+"Action").Single();Equal("Region,Goto",string.Join(',',x.Elements().Select(e=>e.Name.LocalName)));
        var hit=r.GetPageLinks(1).Single();for(var x1=20;x1<=65;x1++)for(var y=20;y<=60;y++)Equal(x1>=32&&x1<=42&&y>=32&&y<=37,hit.HitTest(new(x1,y)));
    }
    private static void Contours()
    {
        Point[] corners=[new(32,32),new(42,32),new(42,37),new(32,37)];
        for(var start=0;start<4;start++)foreach(var direction in new[]{1,-1})foreach(var repeat in new[]{false,true})
        {var p=Enumerable.Range(0,4).Select(i=>corners[(start+direction*i+8)%4]).ToArray();var area=OfdXml.Element("Area",new XAttribute("Start",p[0]),p.Skip(1).Select(v=>OfdXml.Element("Line",new XAttribute("Point1",v))),repeat?OfdXml.Element("Line",new XAttribute("Point1",p[0])):null,OfdXml.Element("Close"));Equal(Region().Rectangle,OfdLinkRegion.Parse(OfdXml.Element("Region",area)).Rectangle);}
        var bad=Region().ToXml();bad.Descendants(OfdXml.Namespace+"Line").First().SetAttributeValue("Point1","40 34");ThrowsAny(()=>OfdLinkRegion.Parse(bad));
        bad=Region().ToXml();var lines=bad.Descendants(OfdXml.Namespace+"Line").ToArray();lines[0].SetAttributeValue("Point1","42 37");lines[1].SetAttributeValue("Point1","42 32");ThrowsAny(()=>OfdLinkRegion.Parse(bad));
    }
    private static void Malformed()
    {
        foreach(var edit in new Action<XElement>[] {x=>x.Add(new XElement(x.Elements().Single())),x=>x.SetAttributeValue("CTM","1 0 0 1 0 0"),x=>x.Elements().Single().SetAttributeValue("CTM","1 0 0 1 0 0"),x=>x.Elements().Single().SetAttributeValue("Rule","NonZero"),x=>x.Descendants(OfdXml.Namespace+"Close").Remove(),x=>x.Descendants(OfdXml.Namespace+"Line").First().Name=OfdXml.Namespace+"Move",x=>x.Descendants(OfdXml.Namespace+"Line").First().Name=XName.Get("Line","urn:foreign"),x=>x.Elements().Single().Add("mixed"),x=>x.Elements().Single().SetAttributeValue("Start",new string('1',257)),x=>x.Elements().Single().Add(Enumerable.Range(0,1000).Select(_=>OfdXml.Element("Line",new XAttribute("Point1","32 32"))))})
        {var xml=Region().ToXml();edit(xml);ThrowsAny(()=>OfdLinkRegion.Parse(xml));}
        ThrowsAny(()=>new OfdLinkRegion(new(0,0,.001,2)));ThrowsAny(()=>new OfdLinkRegion(new(0,0,0,2)));
    }
    private static void Coordinates()
    {
        using var a=Plain();foreach(var matrix in new[]{"1 0 0 1 1 0","2 0 0 1 0 0","0 1 -1 0 0 0","1 0.0000001 0 1 0 0"})
        {using var changed=Mutate(a,(p,x)=>{if(p==a.GetTemplatePath(Tid(a)))x.Descendants(OfdXml.Namespace+"PathObject").First().SetAttributeValue("CTM",matrix);});Throws<NotSupportedException>(()=>new OfdLinkEditor(changed).SetTemplateRegion(Tid(changed),Tobj(changed),Target(changed),Region()));}
        using var origin=Mutate(a,(p,x)=>{if(p==a.GetTemplatePath(Tid(a)))x.Descendants(OfdXml.Namespace+"PathObject").First().SetAttributeValue("Boundary","1 0 120 100");});using var nonzero=Open(new OfdLinkEditor(origin).SetTemplateRegion(Tid(origin),Tobj(origin),Target(origin),Region()).Build());Equal(new Box(33,32,10,5),nonzero.GetPageLinks(1).Single().Boundary);
        Throws<NotSupportedException>(()=>new OfdLinkEditor(a).SetTemplateRegion(Tid(a),Tobj(a),Target(a),new(new(-1,1,4,4))));
    }
    private static void Viewport()
    {
        using var a=Plain();using var b=Mutate(a,(p,x)=>{if(p==a.GetPagePath(1))x.Root!.RequireElement("Area").RequireElement("PhysicalBox").Value="20 25 70 50";});using var r=Open(new OfdLinkEditor(b).SetTemplateRegion(Tid(b),Tobj(b),Target(b),Region()).Build());Equal(Region().Rectangle,r.GetPageLinks(1).Single().Boundary);Equal(true,PdfExporter.Build(r).Length>100);
        using var app=Mutate(a,(p,x)=>{if(p==a.GetPagePath(1))x.Root!.RequireElement("Area").Add(OfdXml.Element("ApplicationBox","40 0 80 100"));});Throws<NotSupportedException>(()=>new OfdLinkEditor(app).SetTemplateRegion(Tid(app),Tobj(app),Target(app),Region()));
    }
    private static void Lifecycle()
    {
        using var a=Linked();using var kept=Open(new OfdLinkEditor(a).SetTemplate(Tid(a),Tobj(a),new(new(a.GetDocument().Pages[0].Id))).Build());Equal(Region().Rectangle,kept.GetPageLinks(1).Single().Boundary);Equal(true,kept.GetPageLinks(1).Single().HasExplicitRegion);
        using var reset=Open(new OfdLinkEditor(a).SetTemplateDefaultBoundary(Tid(a),Tobj(a),Target(a)).Build());Equal(new Box(0,0,120,100),reset.GetPageLinks(1).Single().Boundary);Equal(false,reset.GetPageLinks(1).Single().HasExplicitRegion);
        using var removed=Open(new OfdLinkEditor(a).RemoveTemplate(Tid(a),Tobj(a)).Build());Equal(0,removed.GetPageLinks(1).Count);Equal(1,removed.GetPageLinks(2).Count);
        foreach(var p in a.Parts.Where(p=>p!=a.GetTemplatePath(Tid(a))))Exact(a.ReadPart(p),kept.ReadPart(p));
    }
    private static void Atomic()
    {
        using var a=Linked();var e=new OfdLinkEditor(a);Throws<NotSupportedException>(()=>e.SetTemplateRegion(Tid(a),Tobj(a),Target(a),new(new(115,95,10,10))));using(var same=Open(e.Build()))Equal(Region().Rectangle,same.GetPageLinks(1).Single().Boundary);
        var page=new OfdEditor(a);Throws<NotSupportedException>(()=>page.RotatePage(1,90));Throws<NotSupportedException>(()=>page.TransformObject(2,Hobj(a),new(1,0,0,1,2,3)));using var good=Open(page.Build());Equal(Region().Rectangle,good.GetPageLinks(1).Single().Boundary);
    }
    private static void Templates(){using var a=Linked();Equal("1,2,1,2,0",string.Join(',',Enumerable.Range(1,5).Select(n=>a.GetPageLinks(n).Count)));var l=a.GetPageLinks(4);Equal(true,l.All(v=>v.HasExplicitRegion&&v.IsTemplate));Equal(false,l[0].TemplateInstance==l[1].TemplateInstance);Equal(l[0].ObjectId,l[1].ObjectId);}
    private static void Merge(){using var a=Linked();using var b=Linked();using var r=Open(OfdMerger.Build([new(a),new(b)]));Equal(2,r.GetDocument().Templates.Count);Equal(r.GetDocument().Pages[4].Id,r.GetPageLinks(1).Single().Destination.PageId);Equal(r.GetDocument().Pages[9].Id,r.GetPageLinks(6).Single().Destination.PageId);Equal(Region().Rectangle,r.GetPageLinks(6).Single().Boundary);Equal(true,r.GetPageLinks(6).Single().HasExplicitRegion);}
    private static void Pages(){using var a=Linked();using var r=Open(new OfdEditor(a).Reorder([4,1,2,3,5]).DuplicatePage(2,3).CropPage(4,new(25,25,80,70)).Build());Equal(6,r.GetPageCount());Equal(Region().Rectangle,r.GetPageLinks(4).First().Boundary);Throws<NotSupportedException>(()=>new OfdEditor(a).CropPage(1,new(35,0,85,100)).Build());Throws<NotSupportedException>(()=>new OfdEditor(a).RemovePages([5]).Build());}
    private static void TargetRotation(){using var a=Linked();using var r=Open(new OfdEditor(a).RotatePage(5,90).Build());Equal(Region().Rectangle,r.GetPageLinks(1).Single().Boundary);Equal(true,r.GetPageLinks(1).Single().HasExplicitRegion);Equal(40d,r.GetPageLinks(1).Single().Destination.Left);Equal(40d,r.GetPageLinks(1).Single().Destination.Top);Equal(0,r.GetDocument().Templates.Count);}
    private static void SourceTransforms()
    {
        using var a=Linked();foreach(var degrees in new[]{90,180,270})Throws<NotSupportedException>(()=>new OfdEditor(a).RotatePage(4,degrees));
        using var outside=Mutate(a,(p,x)=>{if(p==a.GetPagePath(1))x.Root!.RequireElement("Area").RequireElement("PhysicalBox").Value="20 25 70 50";});var e=new OfdEditor(outside);e.RotatePage(5,90);Throws<NotSupportedException>(()=>e.Build());Throws<NotSupportedException>(()=>e.Build());Equal(new Box(20,25,70,50),outside.GetPageBox(1));using var same=Open(e.RemovePages([1]).Build());Equal(4,same.GetPageCount());Equal(true,same.GetPageLinks(1).Any(l=>l.HasExplicitRegion));
    }
    private static void Composition(){using var a=Linked();using var r=Open(new OfdEditor(a).SetObjectAppearance(2,Hobj(a),new(FillColor:new(10,20,30))).Build());Equal(Region().Rectangle,r.GetPageLinks(1).Single().Boundary);Equal(true,r.GetPageLinks(1).Single().HasExplicitRegion);Equal(new Box(70,37,5,4),r.GetPageLinks(2).Last().Boundary);}
    private static void Budgets(){using var a=Plain(shapes:256);using var r=Mutate(a,(p,x)=>{if(p==a.GetTemplatePath(Tid(a)))foreach(var g in x.Descendants(OfdXml.Namespace+"PathObject"))g.Add(OfdObjectLink.Actions(Target(a),Region()));});Equal(256,r.GetPageLinks(1).Count);Throws<InvalidDataException>(()=>r.GetPageLinks(4));Throws<InvalidDataException>(()=>OfdMerger.Build([new(r,Pages:Enumerable.Repeat(1,17).Append(5).ToArray())]));}
    private static void Snapshot(){using(var source=Linked())foreach(var edit in new Action<XElement>[] {g=>g.Add(OfdXml.Element("Clips"),OfdXml.Element("Clips")),g=>g.Add(new XElement(XName.Get("Clips","urn:foreign"))),g=>g.Parent!.SetAttributeValue("CTM","1 0 0 1 2 0"),g=>g.Document!.Root!.SetAttributeValue("CTM","1 0 0 1 0 0")}){using var invalid=Mutate(source,(p,x)=>{if(p==source.GetTemplatePath(Tid(source)))edit(x.Descendants(OfdXml.Namespace+"PathObject").Single());});ThrowsAny(()=>invalid.GetPageLinks(1));}var region=Region();var xml=region.ToXml();xml.Elements().Single().SetAttributeValue("Start","0 0");Equal(new Box(32,32,10,5),OfdLinkRegion.Parse(region.ToXml()).Rectangle);using var a=Linked();using var bad=Mutate(a,(p,x)=>{if(p==a.GetTemplatePath(Tid(a)))x.Descendants(OfdXml.Namespace+"Action").Single().SetAttributeValue("Event","PO");});Throws<NotSupportedException>(()=>bad.GetPageLinks(1));}
    private static void Pixels(){using var a=Plain();using var b=Open(new OfdLinkEditor(a).SetTemplateRegion(Tid(a),Tobj(a),Target(a),Region()).Build());Exact(PageRasterizer.Render(a,1,240,200),PageRasterizer.Render(b,1,240,200));var text=Encoding.ASCII.GetString(PdfExporter.Build(b));Equal(true,text.Contains("/Subtype /Link"));using var c=Open(new OfdLinkEditor(b).RemoveTemplate(Tid(b),Tobj(b)).Build());Exact(PdfExporter.Build(a),PdfExporter.Build(c));}
    private static void Fixtures()
    {
        using var a=Plain(cjk:true);var font=a.GetTemplate(Tid(a)).TextObjects.Single().Font;var notes=new OfdAnnotationEditor(a,Date);notes.AddRectangle(1,new(new(10,60,10,5),new(100,70,30),"OFDRW.NET",Date,ReadOnly:false));notes.AddImage(2,new(new(90,85,10,10),180,"OFDRW.NET",Date,ReadOnly:false),PngEncoder.EncodeRgb(2,1,[200,80,30,10,140,210]));notes.AddText(3,new(new(30,83,65,15),font,"中文 OFD",4,1,8,new(90,40,180,160),"OFDRW.NET",Date,ReadOnly:false));using var annotated=Open(notes.Build());var pdf=PdfExporter.Build(annotated,flattenAnnotations:true);
        using var attached=Open(new OfdAttachmentEditor(annotated).Add(new("text","../说明.txt"),Encoding.UTF8.GetBytes("中文 Region payload")).Add(new("empty","empty.bin"),[]).Add(new("pdf","reference.pdf"),pdf).Build());var ids=attached.GetDocument().Pages;
        using var basis=Open(new OfdNavigationEditor(attached).Set(new([new("Start",new(ids[0].Id)),new("End 结束",new(ids[4].Id))],[new("首页",new(Bookmark:"Start")),new("目标",new(Bookmark:"End 结束"))])).Build());
        var editor=new OfdLinkEditor(basis);var objects=basis.GetTemplate(Tid(basis)).Objects;editor.SetTemplateRegion(Tid(basis),objects[0].Id!.Value,Target(basis),Region());editor.SetTemplateRegion(Tid(basis),objects[1].Id!.Value,new(Bookmark:"End 结束"),new(new(31,46,22,10)));editor.SetTemplate(Tid(basis),objects[2].Id!.Value,new(new(ids[1].Id,DestinationKind.XYZ,40,60,0)));editor.SetRegion(2,Hobj(basis),new(new(ids[0].Id)),new(new(70,37,5,4)));
        var dir=ThirdTests.AssetDirectory;Directory.CreateDirectory(dir);new OfdLinkEditor(basis).Build().Write(Path.Combine(dir,"region-base.ofd"),overwrite:true);editor.Build().Write(Path.Combine(dir,"region-source.ofd"),overwrite:true);using var result=Open(editor.Build());Equal(16,Enumerable.Range(1,5).Sum(p=>result.GetPageLinks(p).Count));PdfExporter.Write(result,Path.Combine(dir,"region-source.pdf"),flattenAnnotations:true,embedAttachments:true);
    }
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected{a},actual{b}");}
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte difference");}
    private static void Throws<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    private static void ThrowsAny(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or System.Xml.XmlException){return;}throw new Exception("Expected refusal");}
}
