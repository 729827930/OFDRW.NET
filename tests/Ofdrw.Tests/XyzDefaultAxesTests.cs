using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class XyzDefaultAxesTests
{
    internal static readonly (string,Action)[] Cases=[
        ("XYZ omitted axes retain declaration absence and evaluate as OFD world zero",Model),
        ("XYZ missing ASCII empty and explicit zero coordinates share one effective target",Empty),
        ("XYZ default point validates both physical and application viewports without clamping",Viewport),
        ("XYZ defaults resolve before target rotation crop and first surviving merge mapping",Editing),
        ("XYZ default targets survive direct named and reused template links",Links),
        ("XYZ malformed axes actions and budgets fail atomically with unchanged body",Failures),
        ("Chinese default XYZ navigation and explicit-zero control fixtures are generated",Fixture)
    ];
    static readonly XNamespace O=OfdXml.Namespace;
    static readonly DateOnly Date=new(2026,11,4);
    static readonly PathData Rect=PathData.Parse("M 0 0 L 12 0 L 12 6 L 0 6 C");
    static XElement FirstDest(XDocument x)=>x.Root!.Element(O+"Bookmarks")!.Elements().First().Element(O+"Dest")!;
    static void Eq<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    static void Yes(bool b){if(!b)throw new Exception("XYZ default axis mismatch");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is NotSupportedException or InvalidDataException or FormatException or ArgumentException or KeyNotFoundException or System.Xml.XmlException){return;}throw new Exception("Expected XYZ refusal");}
    static OfdReader Open(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
    static OfdPackageBuilder Copy(OfdReader r,Action<XDocument>? doc=null)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts)if(p==r.GetDocumentPath()&&doc!=null){var x=r.ReadXmlPart(p);doc(x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));return b;}
    static OfdNavigation Definition(OfdId page,bool explicitZero=false)=>new([
        new("全缺省",new(page,DestinationKind.XYZ,explicitZero?0:null,explicitZero?0:null)),
        new("缺省Left",new(page,DestinationKind.XYZ,explicitZero?0:null,12,1.25)),
        new("缺省Top",new(page,DestinationKind.XYZ,15,explicitZero?0:null,0))],
        [new("中文目录",children:[new("原点",new(Bookmark:"全缺省")),new("只声明Top",new(new(page,DestinationKind.XYZ,explicitZero?0:null,12))),new("只声明Left",new(Bookmark:"缺省Top"))])]);
    static FixedDocumentBuilder Document(bool explicitZero=false,bool navigation=true,bool links=true)
    {
        var d=new FixedDocumentBuilder(new("40daa73254cc47b38aa2da2380371cbfe",Title:"中文缺省坐标 XYZ",CreationDate:Date),new(-10,-20,100,80));
        var f=d.AddEmbeddedFont("Owned OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var t=d.AddTemplate("重复页眉",new(-10,-20,100,80));t.AddPath(Rect,new(45,-8,12,6),false,true,fillColor:new(70,100,180));
        var a=d.AddPage().UseTemplate(t.Id).AddText("中文测试 XYZ",new(-5,-10,60,12),f,3,x:1,y:6).AddPath(Rect,new(5,20,12,6),false,true,fillColor:new(40,90,170));
        var b=d.AddPage().UseTemplate(t.Id).AddText("中文表单 Go",new(-5,-10,60,12),f,3,x:1,y:6).AddPath(Rect,new(5,20,12,6),false,true,fillColor:new(90,130,40));
        if(navigation)d.Navigation=Definition(b.Id,explicitZero);
        if(links){a.SetLastObjectLink(new(new(b.Id,DestinationKind.XYZ,explicitZero?0:null,12)));b.SetLastObjectLink(new(Bookmark:"全缺省"));}
        return d;
    }
    static void Model()
    {
        foreach(var d in new[]{new OfdDestination(new(1),DestinationKind.XYZ),new(new(1),DestinationKind.XYZ,Left:15),new(new(1),DestinationKind.XYZ,Top:12)})
        {d.Validate();var xml=d.ToXml();Eq(d.Left==null,xml.Element(O+"Left")==null);Eq(d.Top==null,xml.Element(O+"Top")==null);var nav=OfdNavigation.ParseDocument(new(OfdXml.Element("Document",OfdXml.Element("Bookmarks",OfdXml.Element("Bookmark",new XAttribute("Name","x"),xml)))));Eq(d,nav.Bookmarks[0].Destination);}
        using var r=Open(Document().BuildPackage());Eq(null,r.GetNavigation().Bookmarks[0].Destination.Left);Eq(null,r.GetNavigation().Bookmarks[0].Destination.Top);Eq(12d,r.GetNavigation().Bookmarks[1].Destination.Top);
        Eq(0,(int)DestinationKind.Fit);Eq(1,(int)DestinationKind.XYZ);var(a,b,c,e,z)=new OfdDestination(new(2),DestinationKind.XYZ,Top:4);Eq(new OfdId(2),a);Eq(DestinationKind.XYZ,b);Eq(null,c);Eq(4d,e);Eq(null,z);
    }
    static void Empty()
    {
        using var source=Open(Document().BuildPackage());using var control=Open(Document(true).BuildPackage());Yes(PdfExporter.Build(source).SequenceEqual(PdfExporter.Build(control)));
        foreach(var raw in new[]{""," \t\r\n","0"," -0 ","0.0","0e0"})
        {using var r=Open(Copy(source,x=>{var d=FirstDest(x);d.Add(OfdXml.Element("Left",raw),OfdXml.Element("Top",raw));}));var d=r.GetNavigation().Bookmarks[0].Destination;Eq(0d,d.Left);Eq(0d,d.Top);Yes(PdfExporter.Build(source).SequenceEqual(PdfExporter.Build(r)));}
    }
    static void Viewport()
    {
        var zero=new OfdDestination(new(1),DestinationKind.XYZ);OfdNavigation.ValidateDestination(zero,new(new(-10,-20,100,80),new(-2,-2,20,20)));OfdNavigation.ValidateDestination(zero,new(new(0,0,10,10)));
        foreach(var a in new[]{new PageArea(new(1,0,10,10)),new(new(0,1,10,10)),new(new(-10,-20,100,80),new(1,0,20,20)),new(new(-10,-20,100,80),new(-2,1,20,20))})Refuse(()=>OfdNavigation.ValidateDestination(zero,a));
        var d=Document(links:false);var bytes=Bytes(d.BuildPackage());using var basis=Open(d.BuildPackage());var ids=basis.GetDocument().Pages;d.Navigation=new([new("outside",new(ids[0].Id,DestinationKind.XYZ,Left:999))]);Refuse(()=>d.BuildPackage());d.Navigation=Definition(ids[1].Id);Yes(bytes.SequenceEqual(Bytes(d.BuildPackage())));
    }
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);return m.ToArray();}
    static void Editing()
    {
        using var r=Open(Document().BuildPackage());var expected=new[]{(90,50d,-10d),(180,80d,40d),(270,10d,70d)};
        foreach(var(degrees,x,y)in expected){using var e=Open(new OfdEditor(r,modificationDate:Date).RotatePage(2,degrees).Build());var v=e.GetNavigation().Bookmarks[0].Destination;Eq(x,v.Left);Eq(y,v.Top);Eq(1.25,e.GetNavigation().Bookmarks[1].Destination.Zoom);Eq(x,e.GetPageLinks(2)[0].Destination.Left);_=PdfExporter.Build(e);}
        using var cropped=Open(new OfdEditor(r,modificationDate:Date).CropPage(2,new(-2,-2,30,30)).Build());Eq(0d,cropped.GetNavigation().Bookmarks[0].Destination.Left);Refuse(()=>new OfdEditor(r,modificationDate:Date).CropPage(2,new(1,1,30,30)).Build());
        using var repeated=Open(OfdMerger.Build([new(r,Pages:[2,1,2])]));Eq(repeated.GetDocument().Pages[0].Id,repeated.GetNavigation().Bookmarks[0].Destination.PageId);Eq(0d,repeated.GetNavigation().Bookmarks[0].Destination.Left);Eq(0d,repeated.GetNavigation().Bookmarks[0].Destination.Top);
        using var plain=Open(Document(navigation:false,links:false).BuildPackage());using var m=Open(OfdMerger.Build([new(r),new(plain)]));Eq(4,m.GetPageCount());_=PdfExporter.Build(m);
        using var sentinel=new MemoryStream();sentinel.Write([3,4]);sentinel.Position=1;Refuse(()=>OfdMerger.Write([new(r,Pages:[1])],sentinel));Yes(sentinel.Position==1&&sentinel.ToArray().SequenceEqual(new byte[]{3,4}));
    }
    static void Links()
    {
        using var r=Open(Document().BuildPackage());Eq(null,r.GetPageLinks(1)[0].Destination.Left);Eq(12d,r.GetPageLinks(1)[0].Destination.Top);Eq(null,r.GetPageLinks(2)[0].Destination.Top);
        var template=r.GetDocument().Templates.Single().Id;var id=r.GetTemplate(template).Objects.Single().Id!.Value;
        using var linked=Open(new OfdLinkEditor(r).SetTemplate(template,id,new(new(r.GetDocument().Pages[1].Id,DestinationKind.XYZ,Left:15))).Build());for(var i=1;i<=2;i++){Eq(2,linked.GetPageLinks(i).Count);var link=linked.GetPageLinks(i).Single(v=>v.TemplateId!=null);Eq(null,link.Destination.Top);}
        using var edited=Open(new OfdEditor(linked,modificationDate:Date).DuplicatePage(1,3).RotatePage(2,90).Build());for(var i=1;i<=3;i++)Yes(edited.GetPageLinks(i).All(v=>v.Destination.Left!=null&&v.Destination.Top!=null));_=PdfExporter.Build(edited);
    }
    static void Failures()
    {
        using var r=Open(Document().BuildPackage());
        foreach(var mutation in new Action<XDocument>[] {x=>FirstDest(x).Add(OfdXml.Element("Left","NaN")),x=>FirstDest(x).Add(OfdXml.Element("Top","Infinity")),x=>FirstDest(x).Add(OfdXml.Element("Left","1000000001")),x=>FirstDest(x).Add(OfdXml.Element("Left","\u00a0")),x=>FirstDest(x).Add(OfdXml.Element("Top","\u00a012\u00a0")),x=>FirstDest(x).Add(OfdXml.Element("Left",0),OfdXml.Element("Left",0)),x=>FirstDest(x).Add(OfdXml.Element("Top",new XAttribute("value",0))),x=>FirstDest(x).Add(OfdXml.Element("Top",OfdXml.Element("Child"))),x=>x.Descendants(O+"Action").First().SetAttributeValue("Event","DO"),x=>x.Descendants(O+"Action").First().Add(OfdXml.Element("URI","https://example.invalid/not-opened"))})
        {using var bad=Open(Copy(r,mutation));Refuse(()=>bad.GetNavigation());using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse(()=>PdfExporter.Write(bad,output));Yes(output.Position==1&&output.ToArray().SequenceEqual(new byte[]{7,8}));}
        var dest=new OfdDestination(new(1),DestinationKind.XYZ);Refuse(()=>new OfdNavigation(Enumerable.Range(0,257).Select(i=>new OfdBookmark("x"+i,dest))));foreach(var zoom in new[]{double.NaN,double.PositiveInfinity,.01,65})Refuse(()=>(dest with{Zoom=zoom}).Validate());
        using var plain=Open(Document(navigation:false,links:false).BuildPackage());for(var page=1;page<=2;page++)Yes(PageRasterizer.Render(r,page,200,160).SequenceEqual(PageRasterizer.Render(plain,page,200,160)));
    }
    static void Fixture()
    {
        var w=ThirdTests.AssetDirectory;Directory.CreateDirectory(w);Document().BuildPackage().Write(Path.Combine(w,"xyz-defaults.ofd"),overwrite:true);Document(true).BuildPackage().Write(Path.Combine(w,"xyz-defaults-explicit.ofd"),overwrite:true);Document(navigation:false,links:false).BuildPackage().Write(Path.Combine(w,"xyz-defaults-body.ofd"),overwrite:true);using var r=Open(Document().BuildPackage());File.WriteAllBytes(Path.Combine(w,"xyz-defaults.pdf"),PdfExporter.Build(r));for(var i=1;i<=2;i++)File.WriteAllBytes(Path.Combine(w,$"xyz-defaults-{i}.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(r,i,200,160)));
    }
}
