using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class ThirtyFirstTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("composite definition wire immutable single-level content and no auto-fit",Model),
        ("composite nominal child and wrapper clip rectangles intersect separately",Clipping),
        ("composite native polygon clips retain even-odd holes and singular empty areas",HardClips),
        ("composite per-instance path image and CJK coordinates share one parent transform",Geometry),
        ("composite child opacity is retained but wrapper group opacity inheritance refuses",Opacity),
        ("composite nested cycles actions foreign XML and duplicate children refuse",Malformed),
        ("composite missing wrong-kind and numeric ID collisions refuse while page-local vectors resolve",Resources),
        ("composite direct paints and singular or unstable matrices refuse",Wrappers),
        ("composite definition expansion ID audit and scene budgets precede cloning",Budgets),
        ("composite direct closure failures and overlimit physical definitions are cached before repeated work",ClosureFailures),
        ("composite canonical document aliases reuse body cache without charging again",Aliases),
        ("composite physical page alias cache keeps logical PageID annotations separate",AnnotationContexts),
        ("composite merge refreshes resource child and page IDs and preserves reusable definitions",Merge),
        ("composite raw template links survive rotation composition without child selector confusion",LinkedTemplates),
        ("composite page rotation overlay crop and unrelated body edits preserve actual drawing",Editing),
        ("host composite affine selection keeps resource child IDs and appearance inaccessible",Selectors),
        ("composite real CJK PNG annotations attachments navigation and CLI fixture bytes",Fixtures),
    ];
    private static readonly DateOnly Date=new(2026,10,29);
    private static OfdReader Open(OfdPackageBuilder b,CompositeLimits? limits=null){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s,compositeLimits:limits);}
    private static OfdReader Basis(bool cjk=false)
    {
        var d=new FixedDocumentBuilder(new("a310f18fa0b7417f8757d92c600136a2",Title:"Composite 中文",CreationDate:Date),new(0,0,120,100));
        OfdId? font=cjk?d.AddEmbeddedFont("OFL Layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        var image=d.AddRgbImage(2,1,[240,60,30,30,130,210]);var pen=d.AddDrawingParameters(fillColor:new(220,40,20));
        var unit=d.AddComposite(40,30,c=>{c.AddPath(PathData.Parse("M 0 0 L 50 0 L 50 20 L 0 20 C"),new(2,3,50,20),stroke:false,fill:true,style:new(DrawParameter:pen,Alpha:160));c.AddImage(image,new(5,21,20,8));if(cjk)c.AddText("中文测试",new(1,1,36,12),font!.Value,4,x:1,y:10);});
        var t=d.AddTemplate("Composite reuse",new(0,0,120,100));t.AddPath(PathData.Parse("M 0 0 L 10 0 L 10 5 L 0 5 C"),new(90,80,12,8),stroke:false,fill:true,fillColor:new(20,100,200));t.AddComposite(unit,new(15,15,40,30));
        var p=d.AddPage(new(0,0,120,100));p.UseTemplate(t.Id);p.AddPath(PathData.Parse("M 0 0 L 8 0 L 8 5 L 0 5 C"),new(80,65,10,8),stroke:false,fill:true,fillColor:new(30,170,90));
        d.AddPage(new(0,0,120,100)).UseTemplate(t.Id).UseTemplate(t.Id,LayerType.Foreground).AddComposite(unit,new(65,25,40,30));
        d.AddPage(new(0,0,120,100)).AddComposite(unit,new(20,15,60,70),new(Transform:new(0,1.5,-1.5,0,45,0)));
        return Open(d.BuildPackage());
    }
    private static OfdId Uid(OfdReader r)=>r.GetResources().Resources.Single(v=>v.Descriptor.Kind==ResourceKind.CompositeGraphicUnit).Descriptor.Id;
    private static OfdId Tid(OfdReader r)=>r.GetDocument().Templates.Single().Id;
    private static OfdReader Mutate(OfdReader r,Action<string,XDocument> action,CompositeLimits? limits=null)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(r.GetDefinitionParts().Contains(p)||p=="OFD.xml"){var x=r.ReadXmlPart(p);action(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b,limits);}
    private static XElement Unit(XDocument x)=>x.Descendants(OfdXml.Namespace+"CompositeGraphicUnit").Single();
    private static XElement Wrapper(XDocument x)=>x.Descendants(OfdXml.Namespace+"CompositeObject").First();
    private static void Model()
    {
        using var r=Basis();var u=r.GetComposite(Uid(r));Equal(40d,u.Width);Equal(30d,u.Height);Equal(2,u.Objects.Count);Equal("CompositeGraphicUnit",u.ToXml().Name.LocalName);var x=u.ToXml();x.RequireElement("Content").RemoveNodes();Equal(2,u.Objects.Count);Equal(2,r.GetPage(3).Objects.Count==1?r.GetRenderableSequence(3).Sum(s=>s.Layer.Objects.Count):0);
        var raw=r.GetPage(3).Objects.Single();Equal("CompositeObject",raw.Kind);Equal(60d,raw.Boundary!.Value.Width);Equal(3,r.GetDrawingSequence(1).Sum(s=>s.Layer.Objects.Count));Equal(4,r.GetRenderableSequence(1).Sum(s=>s.Layer.Objects.Count));
    }
    private static void Clipping()
    {
        var d=new FixedDocumentBuilder(new("eae28188777a459d826f105668a60531"),new(0,0,100,50));
        OfdId Make(Box child)=>d.AddComposite(10,10,c=>c.AddPath(PathData.Parse("M 0 0 L 50 0 L 50 50 L 0 50 C"),child,stroke:false,fill:true,fillColor:new(255,0,0)));
        var nominal=Make(new(-2,-2,20,20));var child=Make(new(2,2,4,4));d.AddPage(new(0,0,100,50)).AddComposite(nominal,new(10,10,20,20)).AddComposite(child,new(40,10,20,20)).AddComposite(nominal,new(70,10,5,5));using var r=Open(d.BuildPackage());var rgb=PageRasterizer.Render(r,1,400,200);
        void Pixel(int x,int y,byte red,byte green,byte blue){var i=(y*4*400+x*4)*3;Equal(red,rgb[i]);Equal(green,rgb[i+1]);Equal(blue,rgb[i+2]);}
        Pixel(12,12,255,0,0);Pixel(22,12,255,255,255);Pixel(43,13,255,0,0);Pixel(47,13,255,255,255);Pixel(72,12,255,0,0);Pixel(76,12,255,255,255);
    }
    private static void HardClips()
    {
        foreach(var singular in new[]{false,true})
        {
            var area=OfdXml.Element("Area",singular?new XAttribute("CTM","0 0 0 1 0 0"):null,OfdXml.Element("Path",new XAttribute("Fill","true"),new XAttribute("Stroke","false"),new XAttribute("Rule","Even-Odd"),OfdXml.Element("AbbreviatedData","M 0 0 L 10 0 L 10 10 L 0 10 C M 3 3 L 7 3 L 7 7 L 3 7 C")));
            var clips=new ClipSet(OfdXml.Element("Clips",OfdXml.Element("Clip",area)));var d=new FixedDocumentBuilder(new(singular?"a9db07d77ccb437cabd899922a965138":"67b2809da08e43c18f0509ab5e2b9f10"),new(0,0,30,30));
            var u=d.AddComposite(20,20,c=>c.AddPath(PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C"),new(0,0,20,20),stroke:false,fill:true,fillColor:new(255,0,0),style:new(Clips:clips)));d.AddPage(new(0,0,30,30)).AddComposite(u,new(5,5,20,20));using var r=Open(d.BuildPackage());var name=singular?"composite-singular":"composite-evenodd";var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);d.BuildPackage().Write(Path.Combine(folder,name+".ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(folder,name+".pdf"),PdfExporter.Build(r));var rgb=PageRasterizer.Render(r,1,60,60);if(singular)Equal(true,rgb.All(v=>v==255));else{var i=(20*60+20)*3;Equal((byte)255,rgb[i+1]);i=(12*60+12)*3;Equal((byte)0,rgb[i+1]);}
        }
    }
    private static void Geometry()
    {
        using var r=Basis(true);Equal("中文测试",string.Concat(r.GetPageTextWithTemplates(3)));var scene=r.GetRenderableSequence(3).Single();Equal(true,scene.CompositeOwnerId!=null);Equal(Uid(r),scene.CompositeResourceId!.Value);var text=scene.Layer.Objects.Single(o=>o.Kind=="TextObject");Equal(new Point(48.5,18),text.TransformPoint(new(1,10)));var image=scene.Layer.Objects.Single(o=>o.Kind=="ImageObject");Equal(new Point(33.5,22.5),image.TransformPoint(new(0,0)));var path=scene.Layer.Objects.Single(o=>o.Kind=="PathObject");Equal(new Point(60.5,18),path.TransformPoint(new(0,0)));
        Equal(true,r.GetRenderableSequence(2).Where(s=>s.CompositeOwnerId!=null).SelectMany(s=>s.Layer.Objects).Distinct(ReferenceEqualityComparer.Instance).Count()==9);
    }
    private static void Opacity()
    {
        var d=new FixedDocumentBuilder(new("bb2d2383dc244cd58f3c87afef807311"),new(0,0,30,30));var u=d.AddComposite(20,20,c=>{foreach(var color in new[]{new RgbColor(255,0,0),new RgbColor(0,0,255)})c.AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 L 0 10 C"),new(0,0,20,20),stroke:false,fill:true,fillColor:color,style:new(Alpha:128));});d.AddPage(new(0,0,30,30)).AddComposite(u,new(5,5,20,20));using var r=Open(d.BuildPackage());var pixels=PageRasterizer.Render(r,1,60,60);var i=(16*60+16)*3;Equal((byte)127,pixels[i]);Equal((byte)63,pixels[i+1]);Equal((byte)191,pixels[i+2]);
        using var bad=Mutate(r,(p,x)=>{if(p==r.GetPagePath(1))Wrapper(x).SetAttributeValue("Alpha","128");});Throws(()=>bad.GetRenderableSequence(1));
    }
    private static void Malformed()
    {
        using var r=Basis();foreach(var change in new Action<XElement>[] {u=>u.SetAttributeValue("Width","0"),u=>u.RequireElement("Content").Elements().First().SetAttributeValue("CTM","0 0 0 1 0 0"),u=>u.RequireElement("Content").Elements().First().SetAttributeValue("CTM","1001 0 0 1 0 0"),u=>u.SetAttributeValue("Height","NaN"),u=>u.Add(OfdXml.Element("Thumbnail","1")),u=>u.RequireElement("Content").Add(OfdXml.Element("CompositeObject",new XAttribute("ID","9999"),new XAttribute("Boundary","0 0 10 10"),new XAttribute("ResourceID",Uid(r)))),u=>u.RequireElement("Content").Elements().First().Add(OfdObjectLink.Actions(new(new(r.GetDocument().Pages[0].Id)))),u=>u.RequireElement("Content").Elements().First().Name=XName.Get("PathObject","urn:foreign"),u=>u.RequireElement("Content").Add(new XElement(u.RequireElement("Content").Elements().First())),u=>u.RequireElement("Content").Add(Enumerable.Range(0,65).Select(n=>new PathObject(new((uint)(10000+n)),new(0,0,10,10),PathData.Parse("M 0 0 L 1 1"),Stroke:false).ToXml()))})
        {using var bad=Mutate(r,(p,x)=>{if(p=="Doc_0/PublicRes.xml")change(Unit(x));});Throws(()=>bad.GetRenderableSequence(1));var usage=bad.CompositeUsage;Throws(()=>bad.GetRenderableSequence(1));Equal(usage,bad.CompositeUsage);}
    }
    private static void Resources()
    {
        using var r=Basis();foreach(var value in new[]{"999999",r.GetResources().Resources.Single(v=>v.Descriptor.Kind==ResourceKind.MultiMedia).Descriptor.Id.ToString()}){using var bad=Mutate(r,(p,x)=>{if(p==r.GetPagePath(3))Wrapper(x).SetAttributeValue("ResourceID",value);});Throws(()=>bad.GetRenderableSequence(3));}
        using var duplicate=Mutate(r,(p,x)=>{if(p=="Doc_0/PublicRes.xml")Unit(x).RequireElement("Content").Elements().First().SetAttributeValue("ID",r.GetPage(1).Objects.Single().Id);});Throws(()=>duplicate.GetRenderableSequence(1));
        var pack=new OfdPackageBuilder();foreach(var p in r.Parts){if(p=="Doc_0/PublicRes.xml"){var x=r.ReadXmlPart(p);var u=Unit(x);u.Parent!.Remove();pack.AddXml(p,x);pack.AddXml("Doc_0/PageVector.xml",OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("CompositeGraphicUnits",u))));}else if(p==r.GetPagePath(3)){var x=r.ReadXmlPart(p);x.Root!.Add(OfdXml.Element("PageRes","../../PageVector.xml"));pack.AddXml(p,x);}else pack.AddPart(p,r.ReadPart(p));}using var pageOnly=Open(pack);Equal(2,pageOnly.GetRenderableSequence(3).Sum(s=>s.Layer.Objects.Count));Throws(()=>pageOnly.GetRenderableSequence(1));
    }
    private static void Wrappers()
    {
        using var r=Basis();foreach(var change in new Action<XElement>[] {e=>e.Add(new RgbColor(1,2,3).ToElement("FillColor")),e=>e.SetAttributeValue("CTM","1 1 1 1.0000000000001 0 0"),e=>e.SetAttributeValue("CTM","0 0 0 1 0 0")})
        {using var bad=Mutate(r,(p,x)=>{if(p==r.GetPagePath(3))change(Wrapper(x));});Throws(()=>bad.GetRenderableSequence(3));}
    }
    private static void Budgets()
    {
        using var r=Basis();foreach(var limit in new[]{new CompositeLimits(MaxInstances:1),new(MaxExpandedObjects:1),new(MaxDefinitionCharacters:1),new(MaxExpandedCharacters:1),new(MaxExpandedNodes:1),new(MaxAuditedIds:1),new(MaxAuditInputBytes:1),new(MaxAuditNodes:1),new(MaxDependencyVisits:1),new(MaxDependencyCharacters:1),new(MaxDependencyNodes:1)})
        {using var bad=Mutate(r,(_,_)=>{},limit);Throws(()=>bad.GetRenderableSequence(2));Equal(0,bad.CompositeUsage.Instances);var usage=bad.CompositeUsage;Throws(()=>bad.GetRenderableSequence(2));Equal(usage,bad.CompositeUsage);}
        using var small=Mutate(r,(_,_)=>{},new(MaxScenes:1));_=small.GetRenderableSequence(1);Throws(()=>small.GetRenderableSequence(2));Equal(1,small.CompositeUsage.Scenes);
    }
    private static void ClosureFailures()
    {
        using var source=Basis();using var bad=Mutate(source,(p,x)=>{if(p=="Doc_0/PublicRes.xml")Unit(x).RequireElement("Content").Elements(OfdXml.Namespace+"ImageObject").Single().SetAttributeValue("ResourceID","99999");});
        Throws(()=>bad.GetComposite(Uid(bad)));var usage=bad.CompositeUsage;Equal(true,usage.DependencyVisits>0);Equal(true,usage.CachedFailures>0);for(var i=0;i<3;i++){Throws(()=>bad.GetComposite(Uid(bad)));Equal(usage,bad.CompositeUsage);}
        using var large=Mutate(source,(p,x)=>{if(p=="Doc_0/PublicRes.xml")Unit(x).RequireElement("Content").Elements().First().RequireElement("AbbreviatedData").Value=new string(' ',256*1024);});Throws(()=>large.GetComposite(Uid(large)));usage=large.CompositeUsage;Equal(1,usage.Definitions);for(var i=0;i<3;i++){Throws(()=>large.GetComposite(Uid(large)));Equal(usage,large.CompositeUsage);}
    }
    private static void Aliases()
    {using var r=Basis();using var alias=Mutate(r,(p,x)=>{if(p=="OFD.xml")x.Root!.Add(new XElement(x.Root.Elements().First()));});_=alias.GetRenderableSequence(1);var usage=alias.CompositeUsage;_=alias.GetRenderableSequence(1,1);Equal(usage,alias.CompositeUsage);}
    private static void AnnotationContexts()
    {
        using var r=Basis();var e=new OfdAnnotationEditor(r,Date);e.AddRectangle(1,new(new(95,70,10,5),new(255,0,0),"OFDRW.NET",Date));e.AddRectangle(2,new(new(95,70,10,5),new(0,0,255),"OFDRW.NET",Date));using var annotated=Open(e.Build());using var alias=Mutate(annotated,(p,x)=>{if(p==annotated.GetDocumentPath())x.Root!.RequireElement("Pages").Elements().ElementAt(1).SetAttributeValue("BaseLoc",x.Root!.RequireElement("Pages").Elements().First().RequireAttribute("BaseLoc"));});var a=alias.GetRenderableSequence(1).Last().Layer.Objects.Single().ToXml();var b=alias.GetRenderableSequence(2).Last().Layer.Objects.Single().ToXml();Equal(false,a.ToString()==b.ToString());Equal(2,alias.CompositeUsage.Scenes);
    }
    private static void Merge()
    {
        using var a=Basis(true);using var b=Basis(true);using var r=Open(OfdMerger.Build([new(a),new(b)]));r.ValidateAllComposites();Equal(6,r.GetPageCount());Equal(2,r.GetResources().Resources.Count(v=>v.Descriptor.Kind==ResourceKind.CompositeGraphicUnit));var ids=r.GetDefinitionParts().SelectMany(p=>r.ReadXmlPart(p).Descendants().Attributes("ID").Select(x=>x.Value)).ToArray();Equal(ids.Length,ids.Distinct().Count());
        for(var p=1;p<=3;p++)Exact(PageRasterizer.Render(a,p,240,200),PageRasterizer.Render(r,p,240,200));
    }
    private static void LinkedTemplates()
    {
        using var a=Basis(true);var id=a.GetTemplate(Tid(a)).Objects.First().Id!.Value;using var linked=Open(new OfdLinkEditor(a).SetTemplate(Tid(a),id,new(new(a.GetDocument().Pages[2].Id,DestinationKind.XYZ,40,50))).Build());using var r=Open(new OfdEditor(linked,modificationDate:Date).RotatePage(1,90).Build());Equal(1,r.GetPageLinks(1).Count);Equal(2,r.GetPageLinks(2).Count);r.ValidateAllComposites();Equal(0,r.GetDocument().Templates.Count);Equal(true,PdfExporter.Build(r).Length>1000);
    }
    private static void Editing()
    {
        using var a=Basis(true);using var r=Open(new OfdEditor(a,modificationDate:Date).RotatePage(1,90).OverlayPage(2,a,3,dx:0,dy:0).CropPage(3,new(5,5,110,90)).Build());r.ValidateAllComposites();Equal(3,r.GetPageCount());Equal(true,PdfExporter.Build(r).Length>1000);
        var host=a.GetPage(1).Objects.Single().Id!.Value;using var color=Open(new OfdEditor(a,modificationDate:Date).SetObjectAppearance(1,host,new(FillColor:new(10,20,30))).Build());color.ValidateAllComposites();Equal(true,PdfExporter.Build(color).Length>1000);
    }
    private static void Selectors()
    {
        using var a=Basis();var wrapper=a.GetPage(3).Objects.Single().Id!.Value;var point=a.GetRenderableSequence(3).First().Layer.Objects.First().TransformPoint(new(1,1));
        using var moved=Open(new OfdEditor(a,modificationDate:Date).TransformObject(3,wrapper,new(1,0,0,1,2,3)).Build());var actual=moved.GetRenderableSequence(3).First().Layer.Objects.First().TransformPoint(new(1,1));Equal(true,Math.Abs(actual.X-point.X-2)<1e-9&&Math.Abs(actual.Y-point.Y-3)<1e-9);
        Throws(()=>new OfdEditor(a).SetObjectAppearance(3,wrapper,new(Visible:false)));Throws(()=>new OfdEditor(a).TransformObject(3,a.GetComposite(Uid(a)).Objects[0].Id!.Value,new(1,0,0,1,2,3)));
    }
    private static void Fixtures()
    {
        using var a=Basis(true);var e=new OfdAnnotationEditor(a,Date);e.AddRectangle(1,new(new(95,70,10,5),new(180,40,80),"OFDRW.NET",Date,ReadOnly:false));var font=a.GetResources().Resources.Single(v=>v.Descriptor.Kind==ResourceKind.Font).Descriptor.Id;e.AddText(2,new(new(10,85,65,12),font,"中文 OFD",3,1,6,new(20,50,140),"OFDRW.NET",Date,ReadOnly:false));using var ann=Open(e.Build());using var attached=Open(new OfdAttachmentEditor(ann).Add(new("vector-text","中文.txt"),Encoding.UTF8.GetBytes("Composite owned payload")).Add(new("vector-empty","empty.bin"),[]).Build());using var nav=Open(new OfdNavigationEditor(attached).Set(new([new("Vector End",new(attached.GetDocument().Pages[2].Id))],[new("矢量目标",new(Bookmark:"Vector End"))])).Build());var id=nav.GetTemplate(Tid(nav)).Objects.First().Id!.Value;using var final=Open(new OfdLinkEditor(nav).SetTemplate(Tid(nav),id,new(Bookmark:"Vector End")).Build());final.ValidateAllComposites();var dir=ThirdTests.AssetDirectory;Directory.CreateDirectory(dir);new OfdLinkEditor(final).Build().Write(Path.Combine(dir,"composite-source.ofd"),overwrite:true);PdfExporter.Write(final,Path.Combine(dir,"composite-source.pdf"),flattenAnnotations:true,embedAttachments:true);
    }
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected{a},actual{b}");}
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte difference");}
    private static void Throws(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or KeyNotFoundException or System.Xml.XmlException){return;}throw new Exception("Expected refusal");}
}
