using System.Text;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class OverlayNavigationTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Navigation-free overlays preserve host bookmarks outlines and paint order",Preserve),
        ("Overlay navigation survives axis rotation repeated pages and first surviving target selection",Transforms),
        ("Donor navigation and mixed-page links reject atomically without consuming edit operations",Refusals),
        ("Overlay still refuses removed or cropped navigation targets before stream output",Missing),
        ("Navigable overlay retains attachments annotations and links on untouched pages",Data),
        ("Real Chinese navigation overlay fixtures retain scoped resources and merge destinations",Workflow)
    ];
    static readonly DateOnly Date=new(2026,11,4);
    static readonly string Font=Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf");
    static void Eq<T>(T x,T y){if(!Equals(x,y))throw new Exception($"Expected {x}, actual {y}");}
    static void Refuse<T>(Action run)where T:Exception{try{run();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream(Bytes(p));return OfdReader.Open(s);}
    static FixedDocumentBuilder HostBuilder(int linkedPage=0)
    {
        var d=new FixedDocumentBuilder(new("overlay-nav185",Title:"中文表单",CreationDate:Date),new(10,20,100,80));var f=d.AddEmbeddedFont("Owned OFL CJK",File.ReadAllBytes(Font));var first=d.AddPage();first.AddText("中文表单",new(20,30,60,12),f,4,y:6);var second=d.AddPage();second.AddText("中文测试",new(20,30,60,12),f,4,y:6);
        if(linkedPage!=0)(linkedPage==1?first:second).SetLastObjectLink(new(new(first.Id,DestinationKind.XYZ,30,40)));
        d.Navigation=new([new("开始",new(first.Id,DestinationKind.XYZ,30,40,1.25)),new("横向",new(first.Id,DestinationKind.FitH,Top:50)),new("纵向",new(first.Id,DestinationKind.FitV,Left:40)),new("范围",new(first.Id,DestinationKind.FitR,20,30){Right=50,Bottom=60}),new("结束",new(second.Id))],[new("目录",children:[new("开始",new(Bookmark:"开始")),new("范围",new(new(first.Id,DestinationKind.FitR,20,30){Right=50,Bottom=60}))],expanded:false)]);return d;
    }
    static OfdReader Host(int linkedPage=0)=>Open(HostBuilder(linkedPage).BuildPackage());
    static OfdReader Donor(bool navigation=false)
    {
        var d=new FixedDocumentBuilder(new("plain-overlay185",CreationDate:Date),new(0,0,100,80));var page=d.AddPage();var font=new CanvasFontAsset("Owned OFL CJK",File.ReadAllBytes(Font));new VectorCanvas(new(0,0,100,80)).Translate(45,35).Rotate(-30d).SetGlobalAlpha(.35).SetFillColor(new(160,50,60)).FillText("中文测试",font,6,-12,0).DrawTo(page);
        if(navigation)d.Navigation=new([new("donor",new(page.Id))]);return Open(d.BuildPackage());
    }
    static void Check(OfdReader r,int first=0,int second=1,bool rotated=false)
    {
        var nav=r.GetNavigation();Eq(5,nav.Bookmarks.Count);Eq(1,nav.Outlines.Count);Eq(false,nav.Outlines[0].Expanded);Eq("开始",nav.Outlines[0].Children[0].Target!.Bookmark);var pages=r.GetDocument().Pages;Eq(pages[first].Id,nav.Bookmarks[0].Destination.PageId);Eq(pages[second].Id,nav.Bookmarks[4].Destination.PageId);var point=nav.Bookmarks[0].Destination;Eq(rotated?70d:30d,point.Left!.Value);Eq(40d,point.Top!.Value);Eq(1.25,point.Zoom!.Value);
        Eq(rotated?DestinationKind.FitV:DestinationKind.FitH,nav.Bookmarks[1].Destination.Kind);Eq(rotated?DestinationKind.FitH:DestinationKind.FitV,nav.Bookmarks[2].Destination.Kind);
        if(rotated){Eq(60d,nav.Bookmarks[1].Destination.Left!.Value);Eq(50d,nav.Bookmarks[2].Destination.Top!.Value);var rect=nav.Bookmarks[3].Destination;Eq(50d,rect.Left!.Value);Eq(30d,rect.Top!.Value);Eq(80d,rect.Right!.Value);Eq(60d,rect.Bottom!.Value);}
    }
    static void Preserve()
    {
        using var host=Host();using var donor=Donor();foreach(var behind in new[]{false,true})
        {using var r=Open(new OfdEditor(host,modificationDate:Date).OverlayPage(1,donor,1,dx:10,dy:20,behind:behind).Build());Check(r);using var clear=Open(new OfdEditor(host,modificationDate:Date).ClearNavigation().OverlayPage(1,donor,1,dx:10,dy:20,behind:behind).Build());Eq(true,PageRasterizer.Render(r,1,200,160).SequenceEqual(PageRasterizer.Render(clear,1,200,160)));_=PdfExporter.Build(r);}
    }
    static void Transforms()
    {
        using var host=Host();using var donor=Donor();using var r=Open(new OfdEditor(host,modificationDate:Date).OverlayPage(1,donor,1,dx:10,dy:20,behind:true).RotatePage(1,90).DuplicatePage(1,1).Reorder([2,3,1]).Build());Eq(3,r.GetPageCount());Check(r,rotated:true);_=PdfExporter.Build(r);
    }
    static void Refusals()
    {
        using var host=Host();using var donor=Donor();using var nav=Donor(true);var e=new OfdEditor(host,modificationDate:Date,limits:new(MaxOperations:1));var original=Bytes(e.Build());Refuse<NotSupportedException>(()=>e.OverlayPage(1,nav,1));Refuse<ArgumentOutOfRangeException>(()=>e.OverlayPage(1,donor,1,dx:double.NaN));Refuse<ArgumentOutOfRangeException>(()=>e.OverlayPage(1,donor,99));Eq(true,original.SequenceEqual(Bytes(e.Build())));e.OverlayPage(1,donor,1,dx:10,dy:20);Refuse<InvalidDataException>(()=>e.RotatePage(1,90));using var accepted=Open(e.Build());Check(accepted);
        using var linked=Host(1);var mixed=new OfdEditor(linked,modificationDate:Date);var before=Bytes(mixed.Build());Refuse<NotSupportedException>(()=>mixed.OverlayPage(1,donor,1,dx:10,dy:20));Eq(true,before.SequenceEqual(Bytes(mixed.Build())));
        var aliasPackage=new OfdPackageBuilder();foreach(var name in host.Parts)if(name!="OFD.xml")aliasPackage.AddPart(name,host.ReadPart(name));aliasPackage.AddXml("OFD.xml",new OfdRoot([new(new("alias0"),host.GetDocumentPath()),new(new("alias1"),host.GetDocumentPath())]).ToXml());using var alias=Open(aliasPackage);
        try{new OfdEditor(host,modificationDate:Date).OverlayPage(1,alias,1,documentIndex:1);throw new Exception("Expected donor alias refusal");}catch(NotSupportedException ex){Eq(true,ex.Message.StartsWith("Overlay source document navigation",StringComparison.Ordinal));}
        var bounded=new OfdEditor(host,modificationDate:Date,limits:new(MaxComponentInstances:1));Refuse<InvalidDataException>(()=>bounded.OverlayPage(1,donor,1));using var still=Open(bounded.Build());Check(still);
    }
    static void Missing()
    {
        using var host=Host();using var donor=Donor();var removed=new OfdEditor(host,modificationDate:Date).OverlayPage(1,donor,1,dx:10,dy:20).RemovePages([2]);using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse<NotSupportedException>(()=>removed.Write(output));Eq(1L,output.Position);Eq(true,output.ToArray().SequenceEqual(new byte[]{7,8}));using var cleared=Open(removed.ClearNavigation().Build());Eq(false,cleared.GetNavigation().HasContent);
        var crop=new OfdEditor(host,modificationDate:Date).OverlayPage(1,donor,1,dx:10,dy:20).CropPage(1,new(40,50,30,30));Refuse<NotSupportedException>(()=>crop.Build());
    }
    static void Data()
    {
        using var host=Host();using var donor=Donor();using var plain=Open(new OfdNavigationEditor(host).Clear().Build());
        var edit=new OfdAnnotationEditor(plain,Date);edit.AddRectangle(1,new(new(60,60,10,10),new(30,160,70),"owned",Date));
        using var notes=Open(edit.Build());using var attached=Open(new OfdAttachmentEditor(notes).Add(new("host-data","中文.txt"),Encoding.UTF8.GetBytes("owned payload")).Build());
        using var restored=Open(new OfdNavigationEditor(attached).Set(host.GetNavigation()).Build());
        var target=new NavigationTarget(new(host.GetDocument().Pages[0].Id,DestinationKind.XYZ,30,40));
        using var annotated=Open(new OfdLinkEditor(restored).Set(2,restored.GetPage(2).Objects.Single().Id!.Value,target).Build());
        var e=new OfdEditor(annotated,modificationDate:Date);Refuse<NotSupportedException>(()=>e.OverlayPage(1,donor,1,dx:10,dy:20));
        var package=e.OverlayPage(1,donor,1,dx:10,dy:20,annotationLayers:true).RotatePage(1,90).Build();using var r=Open(package);Check(r,rotated:true);
        Eq(true,r.ReadAttachment("host-data").SequenceEqual(Encoding.UTF8.GetBytes("owned payload")));Eq(1,r.GetPageAnnotationAppearances(1).Count);var link=r.GetPageLinks(2).Single();Eq(70d,link.Destination.Left!.Value);Eq(40d,link.Destination.Top!.Value);Refuse<NotSupportedException>(()=>PdfExporter.Build(r));Refuse<NotSupportedException>(()=>PdfExporter.Build(r,flattenAnnotations:true));_=PdfExporter.Build(r,flattenAnnotations:true,embedAttachments:true);
        Directory.CreateDirectory(ThirdTests.AssetDirectory);package.Write(Path.Combine(ThirdTests.AssetDirectory,"overlay-navigation-data.ofd"),overwrite:true);
    }
    static void Workflow()
    {
        using var host=Host();using var donor=Donor();var p=new OfdEditor(host,modificationDate:Date).OverlayPage(1,donor,1,dx:10,dy:20).Build();using var result=Open(p);Check(result);using var merged=Open(OfdMerger.Build([new(result),new(donor)]));Eq(3,merged.GetPageCount());Check(merged);_=PdfExporter.Build(merged);
        var a=ThirdTests.AssetDirectory;Directory.CreateDirectory(a);HostBuilder().BuildPackage().Write(Path.Combine(a,"overlay-navigation-host.ofd"),overwrite:true);var donorPack=new OfdPackageBuilder();foreach(var n in donor.Parts)donorPack.AddPart(n,donor.ReadPart(n));donorPack.Write(Path.Combine(a,"overlay-navigation-donor.ofd"),overwrite:true);p.Write(Path.Combine(a,"overlay-navigation.ofd"),overwrite:true);
    }
}
