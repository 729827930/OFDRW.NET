using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class SixtyFifthTests
{
    internal static readonly(string Name,Action Run)[] Cases=
    [
        ("axis destination wire preserves legacy enum ABI and OFD zero defaults",Model),
        ("FitH FitV validate only their actual viewport axis without clamping",Viewport),
        ("axis destinations map nonzero origins through all page quarterturns",Rotation),
        ("axis navigation survives scoped repeated-page merge and refuses removed targets",Merge),
        ("object CLICK targets and bookmarks share axis destination remapping",Links),
        ("axis PDF destinations are numeric while native body and Unicode stay unchanged",Pdf),
        ("real Chinese axis navigation source fixtures retain embedded font and attachments",Assets)
    ];
    private static readonly DateOnly Date=new(2026,10,30);
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdPackageBuilder Copy(OfdReader r){var b=new OfdPackageBuilder();foreach(var n in r.Parts)b.AddPart(n,r.ReadPart(n));return b;}
    private static OfdReader Plain(string attachmentId="axis-note")
    {
        var b=new FixedDocumentBuilder(new("owned-axis65",Title:"中文 OFD"),new(10,20,100,80));
        var f=b.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));
        b.AddPage().AddText("中文 OFD",new(15,25,70,15),f,4,x:1,y:8).AddPath(PathData.Parse("M 0 0 L 20 0 L 20 10 L 0 10 C"),new(25,50,20,10),stroke:false,fill:true,fillColor:new(40,90,150));
        b.AddPage(new(0,0,100,80)).AddText("中文 OFD",new(5,5,70,15),f,4,x:1,y:8);
        using var r=Open(b.BuildPackage());return Open(new OfdAttachmentEditor(r).Add(new(attachmentId,"中文.txt"),Encoding.UTF8.GetBytes("Owned axis navigation evidence")).Build());
    }
    private static OfdNavigation Definition(OfdReader r,string prefix="")
    {
        var pages=r.GetDocument().Pages;return new([
            new(prefix+"H",new(pages[0].Id,DestinationKind.FitH,Top:35)),new(prefix+"V",new(pages[0].Id,DestinationKind.FitV,Left:25)),
            new(prefix+"DefaultH",new(pages[1].Id,DestinationKind.FitH)),new(prefix+"DefaultV",new(pages[1].Id,DestinationKind.FitV))],
            [new("中文目录",children:[new("Width",new(Bookmark:prefix+"H")),new("Height",new(new(pages[0].Id,DestinationKind.FitV,Left:25))),new("零 Top",new(Bookmark:prefix+"DefaultH"))])]);
    }
    private static OfdReader Source(bool links=false,string prefix="")
    {
        using var plain=Plain(prefix+"axis-note");using var nav=Open(new OfdNavigationEditor(plain).Set(Definition(plain,prefix)).Build());
        if(!links)return Open(Copy(nav));
        var path=nav.GetPage(1).Objects.Single(o=>o.Kind=="PathObject").Id!.Value;var text=nav.GetPage(2).Objects.Single().Id!.Value;
        return Open(new OfdLinkEditor(nav).Set(1,path,new(Bookmark:prefix+"DefaultV")).Set(2,text,new(Bookmark:prefix+"H")).Build());
    }
    private static void Model()
    {
        Eq(0,(int)DestinationKind.Fit);Eq(1,(int)DestinationKind.XYZ);
        using var r=Source();var nav=r.GetNavigation();Eq(DestinationKind.FitH,nav.Bookmarks[0].Destination.Kind);Eq(null,nav.Bookmarks[2].Destination.Top);
        var xml=r.GetDocument().ToXml();var dest=xml.Root!.Element(OfdXml.Namespace+"Bookmarks")!.Elements().ElementAt(2).RequireElement("Dest");Eq(false,dest.Elements().Any());
        dest.Add(OfdXml.Element("Top"," \t\r\n"));Eq(0d,OfdNavigation.ParseDocument(xml).Bookmarks[2].Destination.Top);dest.Element(OfdXml.Namespace+"Top")!.Value="\u00a0";Refuse(()=>OfdNavigation.ParseDocument(xml));dest.Element(OfdXml.Namespace+"Top")!.Value="\u00a00\u00a0";Refuse(()=>OfdNavigation.ParseDocument(xml));
        foreach(var d in new[]{new OfdDestination(new(1),DestinationKind.FitH,Left:1),new(new(1),DestinationKind.FitV,Top:1),new(new(1),DestinationKind.FitH,Zoom:0),new(new(1),DestinationKind.FitV,Left:double.NaN),new(new(1),DestinationKind.FitH,Top:1e10)})Refuse(d.Validate);
        new OfdDestination(new(1),DestinationKind.XYZ,Left:1).Validate();Eq(null,new OfdDestination(new(1),DestinationKind.XYZ,Left:1).Top);
    }
    private static void Viewport()
    {
        var area=new PageArea(new(10,20,100,80),new(30,40,50,30));
        OfdNavigation.ValidateDestination(new(new(1),DestinationKind.FitH,Top:50),area);OfdNavigation.ValidateDestination(new(new(1),DestinationKind.FitV,Left:40),area);
        Refuse(()=>OfdNavigation.ValidateDestination(new(new(1),DestinationKind.FitH),area));Refuse(()=>OfdNavigation.ValidateDestination(new(new(1),DestinationKind.FitV,Left:20),area));
        using var plain=Plain();var id=plain.GetDocument().Pages[0].Id;Refuse(()=>plain.ValidateNavigation(new([new("outside",new(id,DestinationKind.FitH))])));
        using var h=Open(new OfdNavigationEditor(plain).Set(new([new("onlyH",new(id,DestinationKind.FitH,Top:35))])).Build());
        using var cropped=Open(new OfdEditor(h,modificationDate:Date).CropPage(1,new(50,25,30,30)).Build());Eq(35d,cropped.GetNavigation().Bookmarks[0].Destination.Top);
        Refuse(()=>new OfdEditor(h,modificationDate:Date).CropPage(1,new(20,45,50,20)).Build());
    }
    private static void Rotation()
    {
        using var r=Source();var expected=new[]{(90,DestinationKind.FitV,75d,DestinationKind.FitH,35d),(180,DestinationKind.FitH,85d,DestinationKind.FitV,95d),(270,DestinationKind.FitV,25d,DestinationKind.FitH,105d)};
        foreach(var(a,hKind,hAxis,vKind,vAxis)in expected)
        {using var result=Open(new OfdEditor(r,modificationDate:Date).RotatePage(1,a).Build());var bs=result.GetNavigation().Bookmarks;Eq(hKind,bs[0].Destination.Kind);Eq(hAxis,hKind==DestinationKind.FitH?bs[0].Destination.Top:bs[0].Destination.Left);Eq(vKind,bs[1].Destination.Kind);Eq(vAxis,vKind==DestinationKind.FitH?bs[1].Destination.Top:bs[1].Destination.Left);Eq("H",result.GetNavigation().Outlines[0].Children[0].Target!.Bookmark);}
    }
    private static void Merge()
    {
        using var a=Source();using var b=Source(prefix:"B:");using var merged=Open(OfdMerger.Build([new(a,Pages:[2,1,1]),new(b)]));var books=merged.GetNavigation().Bookmarks;
        Eq(merged.GetDocument().Pages[1].Id,books[0].Destination.PageId);Eq(merged.GetDocument().Pages[0].Id,books[2].Destination.PageId);Eq(DestinationKind.FitH,books[0].Destination.Kind);Eq(0d,books[2].Destination.Top);
        using var sentinel=new MemoryStream();sentinel.WriteByte(7);Refuse(()=>OfdMerger.Write([new(a,Pages:[1])],sentinel));Exact([7],sentinel.ToArray());using var repeated=Open(OfdMerger.Build([new(a),new(a)]));Eq(4,repeated.GetPageCount());Eq(repeated.GetDocument().Pages[0].Id,repeated.GetNavigation().Bookmarks[0].Destination.PageId);
    }
    private static void Links()
    {
        using var r=Source(links:true);Eq(DestinationKind.FitV,r.GetPageLinks(1).Single().Destination.Kind);Eq(DestinationKind.FitH,r.GetPageLinks(2).Single().Destination.Kind);
        using var turned=Open(new OfdEditor(r,modificationDate:Date).RotatePage(1,90).RotatePage(2,270).Build());Eq(DestinationKind.FitH,turned.GetPageLinks(1).Single().Destination.Kind);Eq(100d,turned.GetPageLinks(1).Single().Destination.Top);Eq(DestinationKind.FitV,turned.GetPageLinks(2).Single().Destination.Kind);Eq(75d,turned.GetPageLinks(2).Single().Destination.Left);
        Eq(true,Encoding.ASCII.GetString(PdfExporter.Build(turned,embedAttachments:true)).Contains("/Subtype /Link"));
    }
    private static void Pdf()
    {
        using var plain=Plain();using var r=Source();for(var n=1;n<=2;n++){Exact(PageRasterizer.Render(plain,n,200,160),PageRasterizer.Render(r,n,200,160));Eq(string.Concat(plain.GetPageText(n)),string.Concat(r.GetPageText(n)));}
        var text=Encoding.ASCII.GetString(PdfExporter.Build(r,embedAttachments:true));Eq(true,text.Contains("/FitH "));Eq(true,text.Contains("/FitV "));Eq(false,text.Contains("/FitH null"));Eq(false,text.Contains("/FitV null"));Eq(true,text.Contains("/EmbeddedFiles"));
        using var cleared=Open(new OfdNavigationEditor(r).Clear().Build());Exact(PdfExporter.Build(plain,embedAttachments:true),PdfExporter.Build(cleared,embedAttachments:true));
    }
    private static void Assets()
    {
        var dir=ThirdTests.AssetDirectory;Directory.CreateDirectory(dir);using var plain=Plain();using var source=Source(links:true);
        Copy(plain).Write(Path.Combine(dir,"axis65-base.ofd"),overwrite:true);Copy(source).Write(Path.Combine(dir,"axis65-source.ofd"),overwrite:true);PdfExporter.Write(source,Path.Combine(dir,"axis65-source.pdf"),embedAttachments:true);
    }
    private static void Eq<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    private static void Exact(byte[]a,byte[]b){if(!a.SequenceEqual(b))throw new Exception("Expected exact bytes");}
    private static void Refuse(Action f){try{f();}catch(Exception e)when(e is ArgumentException or FormatException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected explicit refusal");}
}
