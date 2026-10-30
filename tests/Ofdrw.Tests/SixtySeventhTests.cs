using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class SixtySeventhTests
{
    internal static readonly(string Name,Action Run)[] Cases=
    [
        ("FitR extends destination ABI without changing old XML or JSON",Model),
        ("FitR nullable axes use upstream zero defaults and strict scalar XML",Defaults),
        ("FitR requires finite positive geometry inside physical and application viewports",Viewport),
        ("FitR rectangles and CLICK targets bind through all quarter turns",Rotation),
        ("FitR merge binds first surviving page and refuses lost targets atomically",Merge),
        ("FitR crop accepts complete target and refuses partial target clipping",Crop),
        ("FitR PDF arrays preserve target rectangles without changing body pixels",Pdf),
        ("FitR shares existing navigation occurrence and malformed action budgets",Boundaries)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, got {b}");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or OverflowException or KeyNotFoundException){return;}throw new Exception("Expected refusal");}
    static OfdReader Open(OfdPackageBuilder b){var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    static OfdPackageBuilder Copy(OfdReader r){var b=new OfdPackageBuilder();foreach(var n in r.Parts)b.AddPart(n,r.ReadPart(n));return b;}
    static OfdDestination Rect(OfdId page,double left=25,double top=35,double right=65,double bottom=60)=>new(page,DestinationKind.FitR,left,top){Right=right,Bottom=bottom};
    static OfdReader Plain()
    {
        var b=new FixedDocumentBuilder(new("rectangle67",Title:"中文矩形导航"),new(10,20,100,80));
        var f=b.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")));
        b.AddPage().AddText("中文 OFD",new(15,25,75,15),f,4,x:1,y:8).AddPath(PathData.Parse("M 0 0 L 20 0 L 20 10 L 0 10 C"),new(30,50,20,10),stroke:false,fill:true,fillColor:new(30,90,150));
        b.AddPage(new(0,0,100,80)).AddText("中文 OFD",new(5,5,75,15),f,4,x:1,y:8);return Open(b.BuildPackage());
    }
    static OfdReader Source(string prefix="",bool link=false)
    {
        using var p=Plain();var ids=p.GetDocument().Pages;var nav=new OfdNavigation([new(prefix+"Rect",Rect(ids[0].Id)),new(prefix+"Zero",new(ids[1].Id,DestinationKind.FitR){Right=40,Bottom=30})],[new("中文目录",new(Bookmark:prefix+"Rect")),new("Direct",new(Rect(ids[0].Id)))]);
        using var n=Open(new OfdNavigationEditor(p).Set(nav).Build());if(!link)return Open(Copy(n));var id=n.GetPage(2).Objects.Single().Id!.Value;return Open(new OfdLinkEditor(n).Set(2,id,new(Rect(ids[0].Id))).Build());
    }
    static void Model()
    {
        Eq(0,(int)DestinationKind.Fit);Eq(1,(int)DestinationKind.XYZ);Eq(2,(int)DestinationKind.FitH);Eq(3,(int)DestinationKind.FitV);Eq(4,(int)DestinationKind.FitR);
        Eq(true,typeof(OfdDestination).GetConstructors().Any(c=>c.GetParameters().Length==5));
        var old=new OfdDestination(new(1),DestinationKind.XYZ,12,13,2);var(a,b,c,d,e)=old;Eq(12d,c);Eq(13d,d);Eq(2d,e);
        Eq("<Dest Type=\"XYZ\" PageID=\"1\" xmlns=\"http://www.ofdspec.org/2016\"><Left>12</Left><Top>13</Top><Zoom>2</Zoom></Dest>",old.ToXml().ToString(SaveOptions.DisableFormatting));
        Eq(false,JsonSerializer.Serialize(old).Contains("Right"));Eq(false,JsonSerializer.Serialize(old).Contains("Bottom"));
        var rectangle=Rect(new(1));rectangle.Validate();Eq(true,rectangle.ToXml().Elements().Select(x=>x.Name.LocalName).SequenceEqual(new[]{"Left","Right","Top","Bottom"}));
        foreach(var kind in new[]{DestinationKind.Fit,DestinationKind.XYZ,DestinationKind.FitH,DestinationKind.FitV})Refuse(()=>(old with{Kind=kind,Right=20}).Validate());
    }
    static void Defaults()
    {
        using var r=Source();var xml=r.GetDocument().ToXml();var ds=xml.Root!.RequireElement("Bookmarks").Elements().ElementAt(1).RequireElement("Dest");Eq(null,r.GetNavigation().Bookmarks[1].Destination.Left);Eq(false,ds.Elements().Any(e=>e.Name.LocalName=="Left"));
        ds.Add(OfdXml.Element("Left"," \t\r\n"));Eq(0d,OfdNavigation.ParseDocument(xml).Bookmarks[1].Destination.Left);
        foreach(var bad in new[]{"\u00a0","\u00a00\u00a0","NaN","Infinity","1e999"}){ds.RequireElement("Left").Value=bad;Refuse(()=>OfdNavigation.ParseDocument(xml));}
        ds.RequireElement("Left").Value="0";ds.Add(OfdXml.Element("Right",40));Refuse(()=>OfdNavigation.ParseDocument(xml));
        var negative=new OfdDestination(new(1),DestinationKind.FitR,-10,-10);negative.Validate();OfdNavigation.ValidateDestination(negative,new(new(-20,-20,40,40)));
    }
    static void Viewport()
    {
        var a=new PageArea(new(10,20,100,80),new(20,30,60,40));OfdNavigation.ValidateDestination(Rect(new(1),20,30,80,70),a);
        foreach(var d in new[]{Rect(new(1),19,30,80,70),Rect(new(1),20,29,80,70),Rect(new(1),20,30,81,70),Rect(new(1),20,30,80,71)})Refuse(()=>OfdNavigation.ValidateDestination(d,a));
        foreach(var d in new[]{Rect(new(1),25,35,25,60),Rect(new(1),25,35,65,35),Rect(new(1),65,35,25,60),Rect(new(1))with{Right=double.NaN},Rect(new(1))with{Bottom=double.PositiveInfinity},Rect(new(1))with{Zoom=0},Rect(new(1))with{Right=1e10}})Refuse(d.Validate);
        Refuse(()=>new OfdDestination(new(1),DestinationKind.FitR).Validate());
    }
    static void Check(OfdDestination d,double l,double t,double r,double b){Eq(DestinationKind.FitR,d.Kind);Eq(l,d.Left);Eq(t,d.Top);Eq(r,d.Right);Eq(b,d.Bottom);}
    static void Rotation()
    {
        using var r=Source(link:true);
        foreach(var v in new[]{(90,50d,35d,75d,75d),(180,55d,60d,95d,85d),(270,25d,65d,50d,105d)})
        {using var n=Open(new OfdEditor(r,modificationDate:new(2026,1,2)).RotatePage(1,v.Item1).Build());Check(n.GetNavigation().Bookmarks[0].Destination,v.Item2,v.Item3,v.Item4,v.Item5);Check(n.GetPageLinks(2).Single().Destination,v.Item2,v.Item3,v.Item4,v.Item5);}
    }
    static void Merge()
    {
        using var a=Source();using var b=Source("B:");using var m=Open(OfdMerger.Build([new(a,Pages:[2,1,1]),new(b)]));var nav=m.GetNavigation();Eq(m.GetDocument().Pages[1].Id,nav.Bookmarks[0].Destination.PageId);Check(nav.Bookmarks[0].Destination,25,35,65,60);Eq(5,m.GetPageCount());
        using var sentinel=new MemoryStream();sentinel.WriteByte(9);Refuse(()=>OfdMerger.Write([new(a,Pages:[2])],sentinel));Eq(true,sentinel.ToArray().SequenceEqual(new byte[]{9}));
    }
    static void Crop()
    {
        using var p=Plain();using var n=Open(new OfdNavigationEditor(p).Set(new([new("R",Rect(p.GetDocument().Pages[0].Id))])).Build());
        using var good=Open(new OfdEditor(n).CropPage(1,new(20,30,60,40)).Build());Check(good.GetNavigation().Bookmarks[0].Destination,25,35,65,60);
        Refuse(()=>new OfdEditor(n).CropPage(1,new(30,30,50,40)).Build());Refuse(()=>new OfdEditor(n).CropPage(1,new(20,40,60,30)).Build());
    }
    static void Pdf()
    {
        using var p=Plain();using var n=Source(link:true);var pdf=Encoding.ASCII.GetString(PdfExporter.Build(n));Eq(true,pdf.Contains(" /FitR "));Eq(true,pdf.Contains("/Subtype /Link"));Eq(false,pdf.Contains("/FitR null"));
        for(var page=1;page<=2;page++)Eq(true,PageRasterizer.Render(p,page,200,160).SequenceEqual(PageRasterizer.Render(n,page,200,160)));
    }
    static void Boundaries()
    {
        using var p=Plain();var d=Rect(p.GetDocument().Pages[0].Id);Refuse(()=>new OfdNavigation(Enumerable.Range(0,257).Select(i=>new OfdBookmark("B"+i,d))));
        var xml=p.GetDocument().ToXml();xml.Root!.Add(new OfdNavigation([new("R",d)]).ToElements());xml.Descendants(OfdXml.Namespace+"Dest").Single().Add(OfdXml.Element("URI","not-executed"));Refuse(()=>OfdNavigation.ParseDocument(xml));
        Refuse(()=>p.ValidateNavigation(new([new("missing",Rect(new(999999)))])));
    }
}
