using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class ThirtiethTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("Region object-local coordinates translate nonzero owner origin exactly once",Coordinates),
        ("Region local containment world viewport and bounded sums are separate checks",Bounds),
        ("Region cannot use graphic CTM even if rectilinear or pure translation",Matrices),
        ("Region template Area origin never becomes instance placement offset",Templates),
        ("nonzero Region target-only editing and explicit default preserve distinct geometry",Lifecycle),
        ("Region pure world translation retains raw contour and owner dimensions",Translation),
        ("Region cumulative fractional translations avoid reconstructing local contours",Fractions),
        ("Region source rotation scale shear and clip-producing translation reject atomically",Unsupported),
        ("Region page target rotation and source movement compose with page duplication",Pages),
        ("Region scoped merge rebinds destinations without changing local source contour",Merge),
        ("Region nonzero origin actual native PDF Unicode body controls and removal",Pixels),
        ("Region nonzero fixtures retain attachments navigation mixed annotations and CJK",Fixtures),
    ];
    private static readonly DateOnly Date=new(2026,10,28);
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdReader Basis(bool cjk=false)
    {
        var b=new FixedDocumentBuilder(new("504684061bce4d759ec9c531ac301630",Title:"Local Region 中文",CreationDate:new(2020,1,2)),new(10,15,120,100));
        OfdId? font=cjk?b.AddEmbeddedFont("OFL Layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        var t=b.AddTemplate("局部模板",new(100,200,50,30),LayerType.Foreground);
        t.AddPath(PathData.Parse("M 2 3 L 32 3 L 32 15 L 2 15 C"),new(20,25,40,20),stroke:false,fill:true,fillColor:new(220,40,20));
        if(cjk)t.AddText("中文测试",new(65,20,45,20),font!.Value,5,x:2,y:10);
        for(var n=1;n<=3;n++)
        {
            var p=b.AddPage(new(10,15,120,100));if(n<3)p.UseTemplate(t.Id);if(n==2)p.UseTemplate(t.Id,LayerType.Foreground);
            p.AddPath(PathData.Parse("M 1 2 L 30 2 L 30 15 L 1 15 C"),new(70,55,40,20),stroke:false,fill:true,fillColor:new(30,100,200));
            if(cjk)p.AddText("OFDRW.NET",new(30,85,60,10),font!.Value,3,x:1,y:5);
        }
        return Open(b.BuildPackage());
    }
    private static OfdId Tid(OfdReader r)=>r.GetDocument().Templates.Single().Id;
    private static OfdId Tobj(OfdReader r)=>r.GetTemplate(Tid(r)).Objects[0].Id!.Value;
    private static OfdId Hobj(OfdReader r)=>r.GetPage(2).Objects[0].Id!.Value;
    private static NavigationTarget Target(OfdReader r)=>new(new(r.GetDocument().Pages[2].Id,DestinationKind.XYZ,50,70,1.25));
    private static OfdReader Linked(){using var a=Basis();return Open(new OfdLinkEditor(a).SetTemplateRegion(Tid(a),Tobj(a),Target(a),new(new(3,4,10,5))).SetRegion(2,Hobj(a),Target(a),new(new(2,3,10,6))).Build());}
    private static OfdReader Mutate(OfdReader r,Action<string,XDocument> action)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);action(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    private static void Coordinates()
    {
        var local=new OfdLinkRegion(new(3,4,10,5));Equal(new Box(23,29,10,5),local.ToPageBox(new(20,25,40,20)));Equal(new Box(-17,-26,10,5),local.ToPageBox(new(-20,-30,40,20)));
        using var r=Linked();Equal(new Box(23,29,10,5),r.GetPageLinks(1).Single().Boundary);Equal(new Box(3,4,10,5),r.GetTemplate(Tid(r)).Links.Single().Region!.Rectangle);
        var link=r.GetPageLinks(1).Single();for(var x=15;x<=40;x++)for(var y=20;y<=40;y++)Equal(x>=23&&x<=33&&y>=29&&y<=34,link.HitTest(new(x,y)));
    }
    private static void Bounds()
    {
        foreach(var box in new[]{new Box(-1,1,3,3),new Box(1,-1,3,3),new Box(38,1,3,3),new Box(1,18,3,3)})Throws(()=>new OfdLinkRegion(box).ToPageBox(new(20,25,40,20)));
        Equal(new Box(20,25,40,20),new OfdLinkRegion(new(0,0,40,20)).ToPageBox(new(20,25,40,20)));Throws(()=>new OfdLinkRegion(new(1,1,4,4)).ToPageBox(new(999999999,0,10,10)));
        using var a=Basis();using var bad=Mutate(a,(p,x)=>{if(p==a.GetPagePath(1))x.Root!.RequireElement("Area").Add(OfdXml.Element("ApplicationBox","24 15 106 100"));});Throws(()=>new OfdLinkEditor(bad).SetTemplateRegion(Tid(bad),Tobj(bad),Target(bad),new(new(3,4,10,5))));
    }
    private static void Matrices()
    {
        using var a=Basis();foreach(var m in new[]{"1 0 0 1 1 0","2 0 0 1 0 0","0 1 -1 0 20 0","-1 0 0 -1 40 20","1 0.0000001 0 1 0 0"})
        {using var changed=Mutate(a,(p,x)=>{if(p==a.GetTemplatePath(Tid(a)))x.Descendants(OfdXml.Namespace+"PathObject").Single().SetAttributeValue("CTM",m);});Throws(()=>new OfdLinkEditor(changed).SetTemplateRegion(Tid(changed),Tobj(changed),Target(changed),new(new(3,4,10,5))));}
    }
    private static void Templates(){using var a=Linked();Equal("1,3,0",string.Join(',',Enumerable.Range(1,3).Select(n=>a.GetPageLinks(n).Count)));Equal(true,a.GetPageLinks(2).Where(l=>l.IsTemplate).All(l=>l.Boundary==new Box(23,29,10,5)));Equal(false,a.GetPageLinks(2)[0].TemplateInstance==a.GetPageLinks(2)[2].TemplateInstance);}
    private static void Lifecycle()
    {
        using var a=Linked();using var same=Open(new OfdLinkEditor(a).SetTemplate(Tid(a),Tobj(a),new(new(a.GetDocument().Pages[0].Id))).Build());Equal(new Box(23,29,10,5),same.GetPageLinks(1).Single().Boundary);Equal(new Box(3,4,10,5),same.GetTemplate(Tid(same)).Links.Single().Region!.Rectangle);
        using var reset=Open(new OfdLinkEditor(a).SetTemplateDefaultBoundary(Tid(a),Tobj(a),Target(a)).Build());Equal(new Box(20,25,40,20),reset.GetPageLinks(1).Single().Boundary);
    }
    private static void Translation()
    {
        using var a=Linked();using var r=Open(new OfdEditor(a).TransformObject(2,Hobj(a),new(1,0,0,1,-10,7)).Build());Equal(new Box(62,65,10,6),r.GetPageLinks(2).Single(l=>l.Boundary.Height==6).Boundary);Equal(new Box(23,29,10,5),r.GetPageLinks(2).First().Boundary);
        var l=r.GetPage(2).Links.Single(l=>l.Region!.Rectangle.Height==6);Equal(new Box(60,62,40,20),l.Boundary);Equal(new Box(2,3,10,6),l.Region!.Rectangle);Equal("Region,Goto",string.Join(',',r.GetPage(2).Objects.Single(o=>o.Id==l.ObjectId).ToXml().Descendants(OfdXml.Namespace+"Action").Single().Elements().Select(e=>e.Name.LocalName)));
    }
    private static void Fractions()
    {
        using var a=Linked();using var r=Open(new OfdEditor(a).TransformObject(2,Hobj(a),new(1,0,0,1,.1,.2)).TransformObject(2,Hobj(a),new(1,0,0,1,.2,.1)).Build());var l=r.GetPage(2).Links.Single(l=>l.Region!.Rectangle.Height==6);Equal(40d,l.Boundary.Width);Equal(20d,l.Boundary.Height);Equal(new Box(2,3,10,6),l.Region!.Rectangle);Equal(l.Boundary.X+2,r.GetPageLinks(2).Single(l=>l.Boundary.Height==6).Boundary.X);
    }
    private static void Unsupported()
    {
        using var a=Linked();var e=new OfdEditor(a);foreach(var m in new[]{new AffineMatrix(2,0,0,1,0,0),new(1,0,0,2,0,0),new(0,1,-1,0,100,0),new(1,.1,0,1,0,0),new(1,0,0,1,30,0)})Throws(()=>e.TransformObject(2,Hobj(a),m));Throws(()=>e.RotatePage(1,90));using var good=Open(e.Build());Equal(new Box(72,58,10,6),good.GetPageLinks(2).Single(l=>l.Boundary.Height==6).Boundary);
        using var clips=Mutate(a,(p,x)=>{if(p==a.GetTemplatePath(Tid(a)))x.Descendants(OfdXml.Namespace+"PathObject").Single().Add(OfdXml.Element("Clips",OfdXml.Element("Clip")));});Throws(()=>clips.GetPageLinks(1));
    }
    private static void Pages()
    {
        using var a=Linked();using var r=Open(new OfdEditor(a).TransformObject(2,Hobj(a),new(1,0,0,1,-10,7)).Reorder([2,1,3]).DuplicatePage(1,2).RotatePage(4,90).Build());Equal(4,r.GetPageCount());Equal(new Box(62,65,10,6),r.GetPageLinks(1).Single(l=>l.Boundary.Height==6).Boundary);Equal(new Box(62,65,10,6),r.GetPageLinks(2).Single(l=>l.Boundary.Height==6).Boundary);Equal(55d,r.GetPageLinks(1).First().Destination.Left);Equal(55d,r.GetPageLinks(1).First().Destination.Top);Equal(r.GetDocument().Pages[3].Id,r.GetPageLinks(1).First().Destination.PageId);
        Throws(()=>new OfdEditor(a).CropPage(1,new(25,15,105,100)).Build());Throws(()=>new OfdEditor(a).RemovePages([3]).Build());
    }
    private static void Merge(){using var a=Linked();using var b=Linked();using var r=Open(OfdMerger.Build([new(a),new(b)]));Equal(2,r.GetDocument().Templates.Count);Equal(r.GetDocument().Pages[5].Id,r.GetPageLinks(4).Single().Destination.PageId);Equal(new Box(23,29,10,5),r.GetPageLinks(4).Single().Boundary);Equal(new Box(3,4,10,5),r.GetTemplate(r.GetDocument().Templates[1].Id).Links.Single().Region!.Rectangle);}
    private static void Pixels()
    {
        using var a=Basis();using var b=Open(new OfdLinkEditor(a).SetTemplateRegion(Tid(a),Tobj(a),Target(a),new(new(3,4,10,5))).Build());Exact(PageRasterizer.Render(a,1,240,200),PageRasterizer.Render(b,1,240,200));using var c=Open(new OfdLinkEditor(b).RemoveTemplate(Tid(b),Tobj(b)).Build());Exact(PdfExporter.Build(a),PdfExporter.Build(c));
    }
    private static void Fixtures()
    {
        using var a=Basis(true);var font=a.GetTemplate(Tid(a)).TextObjects.Single().Font;var notes=new OfdAnnotationEditor(a,Date);notes.AddRectangle(1,new(new(15,85,10,5),new(100,70,30),"OFDRW.NET",Date,ReadOnly:false));notes.AddImage(2,new(new(110,85,10,10),180,"OFDRW.NET",Date,ReadOnly:false),PngEncoder.EncodeRgb(2,1,[200,80,30,10,140,210]));notes.AddText(3,new(new(40,95,65,15),font,"中文 OFD",4,1,8,new(90,40,180,160),"OFDRW.NET",Date,ReadOnly:false));using var annotated=Open(notes.Build());
        using var attached=Open(new OfdAttachmentEditor(annotated).Add(new("local-text","../局部.txt"),Encoding.UTF8.GetBytes("中文 Local Region payload")).Add(new("local-empty","empty.bin"),[]).Build());var ids=attached.GetDocument().Pages;using var basis=Open(new OfdNavigationEditor(attached).Set(new([new("Local End 结束",new(ids[2].Id))],[new("局部链接",new(Bookmark:"Local End 结束"))])).Build());
        var editor=new OfdLinkEditor(basis);editor.SetTemplateRegion(Tid(basis),Tobj(basis),Target(basis),new(new(3,4,10,5)));editor.SetTemplateRegion(Tid(basis),basis.GetTemplate(Tid(basis)).Objects[1].Id!.Value,new(Bookmark:"Local End 结束"),new(new(1,1,30,15)));editor.SetRegion(2,Hobj(basis),Target(basis),new(new(2,3,10,6)));
        var dir=ThirdTests.AssetDirectory;Directory.CreateDirectory(dir);new OfdLinkEditor(basis).Build().Write(Path.Combine(dir,"local-region-base.ofd"),overwrite:true);editor.Build().Write(Path.Combine(dir,"local-region-source.ofd"),overwrite:true);using var result=Open(editor.Build());Equal(7,Enumerable.Range(1,3).Sum(p=>result.GetPageLinks(p).Count));PdfExporter.Write(result,Path.Combine(dir,"local-region-source.pdf"),flattenAnnotations:true,embedAttachments:true);
    }
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected{a},actual{b}");}
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte difference");}
    private static void Throws(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or System.Xml.XmlException){return;}throw new Exception("Expected refusal");}
}
