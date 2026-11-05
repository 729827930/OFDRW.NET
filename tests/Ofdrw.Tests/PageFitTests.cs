using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Imaging;

internal static class PageFitTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Page fit scales Chinese text paths images and templates without changing normalized pixels",Geometry),
        ("Page fit letterboxes rather than stretching and preserves original crop viewport",Clipping),
        ("Page fit maps navigation and default link rectangles while retaining explicit zoom",Navigation),
        ("Page fit composes with rotation object edits overlay duplication and merge",Composition),
        ("Page fit unsupported annotations regions geometry and work limits reject atomically",Refusals),
        ("Page fit preserves application and print boxes plus PageBlock Composite geometry",ScopedGeometry),
        ("Page fit emits reproducible Chinese two-page form and cropped fixtures",Fixtures)];
    static readonly DateOnly Date=new(2026,11,5);
    static readonly Box Original=new(10,20,80,60);
    static void Yes(bool b){if(!b)throw new Exception("Page fit assertion failed");}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or NotSupportedException or InvalidDataException){return;}throw new Exception("Expected fit refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static OfdPackageBuilder Source(bool navigation=false)
    {
        var d=new FixedDocumentBuilder(new("fit226",Title:"中文表单纸张适配",CreationDate:Date),Original);
        var f=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var image=d.AddEncodedImage(PngEncoder.EncodeRgb(2,2,[255,0,0,0,180,0,0,0,255,210,190,0]),"PNG");
        var t=d.AddTemplate();t.AddText("中文表单",new(15,23,65,10),f,4,y:6);
        var first=d.AddPage().UseTemplate(t.Id);first.AddPath(PathData.Parse("M 2 2 L 24 2 L 24 14 L 2 14 C"),new(15,40,28,18),true,true,new(180,30,50),new(80,150,200),new(LineWidth:1.5));first.AddImage(image,new(50,40,24,24));first.AddText("中文测试",new(15,65,65,10),f,4,y:6);
        var second=d.AddPage().UseTemplate(t.Id);second.AddText("中文测试",new(15,40,65,12),f,4,y:6);
        if(navigation){second.SetLastObjectLink(new(new(first.Id,DestinationKind.XYZ,30,40)));d.Navigation=new([new("点",new(first.Id,DestinationKind.XYZ,30,40,1.25)),new("横",new(first.Id,DestinationKind.FitH,Top:40)),new("纵",new(first.Id,DestinationKind.FitV,Left:30)),new("框",new(first.Id,DestinationKind.FitR,20,30){Right=50,Bottom=60})],[new("中文目录",new(Bookmark:"点"))]);}
        return d.BuildPackage();
    }
    static byte[] Pixels(OfdReader r,int page,int w,int h)=>PageRasterizer.Render(r,page,w,h);
    static void Geometry()
    {
        using var r=Open(Source());var before=r.Parts.ToDictionary(p=>p,p=>r.ReadPart(p));
        foreach(var box in new[]{new Box(0,0,160,120),new(-10,7,40,30),Original})
        {using var fitted=Open(new OfdEditor(r,modificationDate:Date).FitPage(1,box).Build());Eq(box,fitted.GetPageBox(1));Yes(Pixels(r,1,320,240).SequenceEqual(Pixels(fitted,1,320,240)));Eq("中文表单中文测试",string.Concat(fitted.GetPage(1).TextObjects.SelectMany(x=>x.Codes).Select(x=>x.Text)));_=PdfExporter.Build(fitted);_=SvgPageExporter.Build(fitted,1);}
        foreach(var p in before)Yes(r.ReadPart(p.Key).SequenceEqual(p.Value));
    }
    static void Clipping()
    {
        using var r=Open(Source());using var fit=Open(new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,160,160)).Build());var input=Pixels(r,1,320,240);var expected=Enumerable.Repeat((byte)255,320*320*3).ToArray();for(var y=0;y<240;y++)Array.Copy(input,y*320*3,expected,(y+40)*320*3,320*3);Yes(expected.SequenceEqual(Pixels(fit,1,320,320)));
        using var crop=Open(new OfdEditor(r,modificationDate:Date).CropPage(1,new(15,40,60,30)).Build());using var cf=Open(new OfdEditor(r,modificationDate:Date).CropPage(1,new(15,40,60,30)).FitPage(1,new(0,0,120,120)).Build());var cropped=Pixels(crop,1,240,120);var result=Enumerable.Repeat((byte)255,240*240*3).ToArray();for(var y=0;y<120;y++)Array.Copy(cropped,y*240*3,result,(y+60)*240*3,240*3);Yes(result.SequenceEqual(Pixels(cf,1,240,240)));
    }
    static void Navigation()
    {
        using var r=Open(Source(true));using var fit=Open(new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,160,160)).FitPage(2,new(0,0,160,160)).Build());var n=fit.GetNavigation().Bookmarks;Eq(40d,n[0].Destination.Left!.Value);Eq(60d,n[0].Destination.Top!.Value);Eq(1.25,n[0].Destination.Zoom!.Value);Eq(60d,n[1].Destination.Top!.Value);Eq(40d,n[2].Destination.Left!.Value);Eq(20d,n[3].Destination.Left!.Value);Eq(40d,n[3].Destination.Top!.Value);Eq(80d,n[3].Destination.Right!.Value);Eq(100d,n[3].Destination.Bottom!.Value);
        var link=fit.GetPageLinks(2).Single();Eq(new Box(10,60,130,24),link.Boundary);Eq(40d,link.Destination.Left!.Value);Eq(60d,link.Destination.Top!.Value);_=PdfExporter.Build(fit);
    }
    static void Composition()
    {
        using var r=Open(Source());var id=r.GetPage(1).Objects.First().Id!.Value;
        using var changed=Open(new OfdEditor(r,modificationDate:Date).TransformObject(1,id,new(1,0,0,1,2,1)).RotatePage(1,90).Build());using var fit=Open(new OfdEditor(r,modificationDate:Date).TransformObject(1,id,new(1,0,0,1,2,1)).RotatePage(1,90).FitPage(1,new(0,0,120,160)).Build());Yes(Pixels(changed,1,240,320).SequenceEqual(Pixels(fit,1,240,320)));
        using var overlay=Open(new OfdEditor(r,modificationDate:Date).OverlayPage(1,r,2,dx:0,dy:10).Build());using var fitted=Open(new OfdEditor(r,modificationDate:Date).OverlayPage(1,r,2,dx:0,dy:10).FitPage(1,new(0,0,160,120)).DuplicatePage(1,3).Build());Yes(Pixels(overlay,1,320,240).SequenceEqual(Pixels(fitted,1,320,240)));using var merged=Open(OfdMerger.Build([new(fitted),new(r)]));Eq(5,merged.GetPageCount());_=PdfExporter.Build(merged);
    }
    static void Refusals()
    {
        using var r=Open(Source());var e=new OfdEditor(r,modificationDate:Date,limits:new(MaxOperations:1));Refuse(()=>e.FitPage(1,new(0,0,0,10)));Refuse(()=>e.FitPage(1,new(double.NaN,0,10,10)));foreach(var b in new[]{new Box(0,0,5001,10),new(0,0,.01,.01)})Refuse(()=>e.FitPage(1,b));e.FitPage(1,new(0,0,160,120));Refuse(()=>e.RotatePage(1,90));using var valid=Open(e.Build());Eq(new Box(0,0,160,120),valid.GetPageBox(1));
        var transformed=new OfdEditor(r,modificationDate:Date,limits:new(MaxOperations:2));transformed.TransformObject(1,r.GetPage(1).Objects.First().Id!.Value,new(1000,0,0,1000,0,0));Refuse(()=>transformed.FitPage(1,new(0,0,160,120)));transformed.ClearNavigation();using var stillOriginal=Open(transformed.Build());Eq(Original,stillOriginal.GetPageBox(1));
        var limited=new OfdEditor(r,modificationDate:Date,limits:new(MaxOperationWork:1));Refuse(()=>limited.FitPage(1,new(0,0,160,120)));limited.ClearNavigation();using var unchanged=Open(limited.Build());Eq(Original,unchanged.GetPageBox(1));
        var noteEditor=new OfdAnnotationEditor(r,Date);noteEditor.AddRectangle(1,new(new(20,40,10,10),new(100,0,0),"owned",Date));using var notes=Open(noteEditor.Build());var ne=new OfdEditor(notes,modificationDate:Date,limits:new(MaxOperations:1));Refuse(()=>ne.FitPage(1,new(6000,0,160,120)));ne.RotatePage(1,90);_=ne.Build();
        var obj=r.GetPage(1).Objects.First();using var linked=Open(new OfdLinkEditor(r).SetRegion(1,obj.Id!.Value,new(new(r.GetDocument().Pages[1].Id)),new(new(3,3,5,5))).Build());var le=new OfdEditor(linked,modificationDate:Date,limits:new(MaxOperations:1));Refuse(()=>le.FitPage(1,new(0,0,160,120)));le.ClearNavigation();_=le.Build();
    }
    static void ScopedGeometry()
    {
        var d=new FixedDocumentBuilder(new("fit-scoped"),Original);var unit=d.AddComposite(20,20,c=>c.AddPath(PathData.Parse("M 0 0 L 20 0 L 20 20 L 0 20 C"),new(0,0,20,20),false,true,fillColor:new(40,90,180)));
        d.AddPage().SetArea(new(Original,new(15,25,60,40),new(20,30,40,20),new(9,19,82,62))).AddBlock(b=>b.AddComposite(unit,new(12,22,40,40),new(Transform:new(2,0,0,2,0,0))));
        using var source=Open(d.BuildPackage());using var fitted=Open(new OfdEditor(source,modificationDate:Date).FitPage(1,new(0,0,160,120)).Build());
        var area=fitted.GetPageArea(1);Eq(new Box(10,10,120,80),area.ApplicationBox!.Value);Eq(new Box(20,20,80,40),area.ContentBox!.Value);Eq(new Box(-2,-2,164,124),area.BleedBox!.Value);Yes(Pixels(source,1,320,240).SequenceEqual(Pixels(fitted,1,320,240)));Refuse(()=>PdfExporter.Build(source));Refuse(()=>PdfExporter.Build(fitted));_=SvgPageExporter.Build(fitted,1);
    }
    static void Fixtures()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"page-fit");Directory.CreateDirectory(dir);Source(false).Write(Path.Combine(dir,"plain.ofd"),overwrite:true);Source(true).Write(Path.Combine(dir,"source.ofd"),overwrite:true);using var r=Open(Source(true));new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,160,160)).FitPage(2,new(0,0,160,160)).Build().Write(Path.Combine(dir,"fitted.ofd"),overwrite:true);
        using var plain=Open(Source());new OfdEditor(plain,modificationDate:Date).CropPage(1,new(15,40,60,30)).FitPage(1,new(0,0,120,120)).Build().Write(Path.Combine(dir,"cropped.ofd"),overwrite:true);
    }
}
