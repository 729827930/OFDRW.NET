using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Writer;

internal static class FortyEighthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("cell image assets snapshot bytes and actually decode PNG and JPEG compression",Assets),
        ("cell image nine alignments retain explicit independent dimensions and shared resource identity",Geometry),
        ("mixed image table rows paginate with repeated image headers and no fictitious text lines",Pagination),
        ("failed image cell additions leave source byte pixel image and cell reservations intact",Atomic),
        ("image cells reject ambiguous text styles invalid dimensions and overflow before writes",Overflow),
        ("shared image inputs and repeated placements obey aggregate and emitted image budgets",Budgets),
        ("Chinese image forms reflow and survive actual rendering PDF editing and merge",Fixtures)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    private static byte[] Logo=>PngEncoder.EncodeRgb(4,2,[230,20,30,230,20,30,20,100,220,20,100,220,30,180,60,30,180,60,220,160,10,220,160,10]);
    private static FlowDocument Create(FlowPage? page=null,FlowLimits? limits=null,bool chinese=false)
    {var d=new FlowDocument(page??new(100,80,5,5,5,5),new("owned-image-table"),limits);d.AddFont("Owned/licensed",chinese?Font:SyntheticFont.Create());return d;}
    private static FlowTableCell Cell(FlowImageAsset a,double width=8,double height=6,FlowAlignment x=FlowAlignment.Left,FlowVerticalAlignment y=FlowVerticalAlignment.Center,double min=0)=>new("",VerticalAlignment:y,MinimumHeight:min){Image=new(a,width,height,x)};
    private static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static void Assets()
    {
        var bytes=Logo;var asset=new FlowImageAsset(bytes);bytes[0]=0;Equal(4,asset.PixelWidth);Equal(2,asset.PixelHeight);var d=Create();d.AddStyledTable([new[]{Cell(asset)}],[1],new(1),repeatHeader:false);using var r=Open(d.Build().Package);Equal(true,PdfExporter.Build(r).Length>1000);Equal(true,PageRasterizer.Render(r,1,100,80).Any(v=>v!=255));
        var jpeg=JpegFixture.Create();Equal(8,new FlowImageAsset(jpeg).PixelWidth);jpeg[JpegFixture.EntropyOffset(jpeg)]=128;Equal(8,JpegImageInfo.Read(jpeg).Width);Throws<InvalidDataException>(()=>new FlowImageAsset(jpeg));var png=Logo;png[^1]^=1;Throws<InvalidDataException>(()=>new FlowImageAsset(png));Throws<NotSupportedException>(()=>new FlowImageAsset([]));
    }
    private static void Geometry()
    {
        var asset=new FlowImageAsset(Logo);foreach(var vertical in Enum.GetValues<FlowVerticalAlignment>())
        {var d=Create();d.AddStyledTable([new[]{Cell(asset,x:FlowAlignment.Left,y:vertical,min:30),Cell(asset,x:FlowAlignment.Center,y:vertical),Cell(asset,x:FlowAlignment.Right,y:vertical)}],[1,1,1],new(1),padding:2,repeatHeader:false);var result=d.Build();Equal(0,result.Lines.Count);using var r=Open(result.Package);var images=r.GetPage(1).Objects.Where(o=>o.Kind=="ImageObject").ToArray();Equal(3,images.Length);Equal(1,images.Select(o=>o.ResourceId).Distinct().Count());var y=vertical switch{FlowVerticalAlignment.Top=>7d,FlowVerticalAlignment.Center=>17d,_=>27d};for(var i=0;i<3;i++)Equal(new Box(new[]{7d,46d,85d}[i],y,8,6),images[i].Boundary!.Value);Equal(1,r.Parts.Count(p=>p.EndsWith(".png",StringComparison.Ordinal)));}
    }
    private static void Pagination()
    {
        var asset=new FlowImageAsset(Logo);var d=Create(new(40,40,2,2,2,2));d.AddStyledTable([new[]{Cell(asset,height:6)},new[]{Cell(asset,height:20)},new[]{Cell(asset,height:20)},new[]{Cell(asset,height:20)}],[1],new(1),padding:1);var f=d.Build();Equal(3,f.PageCount);Equal(0,f.Lines.Count);using var r=Open(f.Package);for(var i=1;i<=3;i++)Equal(2,r.GetPage(i).Objects.Count(o=>o.Kind=="ImageObject"));Equal(1,r.Parts.Count(p=>p.EndsWith(".png",StringComparison.Ordinal)));
    }
    private static void Atomic()
    {
        var asset=new FlowImageAsset(Logo);var raw=SyntheticFont.Create();var d=Create(limits:new(MaxImages:1,MaxCells:2,MaxBinaryBytes:raw.Length+Logo.Length));
        Throws<ArgumentException>(()=>d.AddStyledTable([new[]{Cell(asset),Cell(asset,width:0)}],[1,1],new(1)));d.AddStyledTable([new[]{Cell(asset)}],[1],new(1),repeatHeader:false);Equal(1,d.Build().PageCount);Throws<InvalidDataException>(()=>d.AddStyledTable([new[]{Cell(asset)}],[1],new(1),repeatHeader:false));
        var next=Create(limits:new(MaxImages:1,MaxCells:2));Throws<ArgumentException>(()=>next.AddStyledTable([new[]{Cell(asset),Cell(asset)with{Text="A"}}],[1,1],new(1)));next.AddImage(Logo,width:8);Equal(1,next.Build().PageCount);
    }
    private static void Overflow()
    {
        var asset=new FlowImageAsset(Logo);foreach(var cell in new[]{Cell(asset,width:double.NaN),Cell(asset,height:-1),Cell(asset,width:5001),Cell(asset,x:(FlowAlignment)99),Cell(asset)with{Style=new(1)},Cell(asset)with{Text="A"}}){var d=Create();Throws<ArgumentException>(()=>d.AddStyledTable([new[]{cell}],[1],new(1)));}
        foreach(var cell in new[]{Cell(asset,width:88),Cell(asset,height:71)}){var d=Create();d.AddStyledTable([new[]{cell}],[1],new(1),padding:2,repeatHeader:false);using var target=new MemoryStream();target.WriteByte(7);Throws<NotSupportedException>(()=>d.Write(target));Equal((byte)7,target.ToArray().Single());}
        var missing=Create();Throws<ArgumentNullException>(()=>missing.AddStyledTable([new FlowTableCell[]{new(""){Image=new(null!,8,6)}}],[1],new(1)));
    }
    private static void Budgets()
    {
        var asset=new FlowImageAsset(Logo);var repeats=Create(new(40,40,2,2,2,2),new(MaxImages:3));repeats.AddStyledTable([new[]{Cell(asset)},new[]{Cell(asset,height:20)},new[]{Cell(asset,height:20)}],[1],new(1),padding:1);Throws<InvalidDataException>(()=>repeats.Build());
        var good=Create(new(40,40,2,2,2,2),new(MaxImages:4));good.AddStyledTable([new[]{Cell(asset)},new[]{Cell(asset,height:20)},new[]{Cell(asset,height:20)}],[1],new(1),padding:1);Equal(2,good.Build().PageCount);
        var big=new FlowImageAsset(PngEncoder.EncodeRgb(1024,1024,new byte[1024*1024*3]));var input=Create();Throws<InvalidDataException>(()=>input.AddStyledTable(Enumerable.Range(0,9).Select(_=>(IReadOnlyList<FlowTableCell>)new[]{Cell(big)}).ToArray(),[1],new(1)));input.AddStyledTable([new[]{Cell(asset)}],[1],new(1),repeatHeader:false);Equal(1,input.Build().PageCount);
        var emitted=Create(new(40,40,2,2,2,2));emitted.AddStyledTable([new[]{Cell(big)},..Enumerable.Range(0,5).Select(_=>(IReadOnlyList<FlowTableCell>)new[]{new FlowTableCell("A",MinimumHeight:20)})],[1],new(1),padding:1); // Input1MP; repeated header5MP remains allowed.
        Equal(5,emitted.Build().PageCount);var pixelCap=Create(new(40,40,2,2,2,2));pixelCap.AddStyledTable([new[]{Cell(big)},..Enumerable.Range(0,9).Select(_=>(IReadOnlyList<FlowTableCell>)new[]{new FlowTableCell("A",MinimumHeight:20)})],[1],new(1),padding:1);Throws<InvalidDataException>(()=>pixelCap.Build());var work=Create(limits:new(MaxWork:1));work.AddStyledTable([new[]{Cell(asset)}],[1],new(1),repeatHeader:false);Throws<InvalidDataException>(()=>work.Build());
    }
    private static FlowResult Form(double width)
    {
        var d=Create(new(width,100,8,8,8,8),chinese:true);var png=new FlowImageAsset(Logo);var jpg=new FlowImageAsset(JpegFixture.Create());IReadOnlyList<FlowTableCell>[] rows=[new FlowTableCell[]{new("编号",MinimumHeight:12),new("内容",new(1,Size:5,Color:new(20,80,160))),Cell(png,x:FlowAlignment.Center)},..Enumerable.Range(1,8).Select(i=>(IReadOnlyList<FlowTableCell>)new FlowTableCell[]{new(i.ToString(System.Globalization.CultureInfo.InvariantCulture),VerticalAlignment:FlowVerticalAlignment.Bottom,MinimumHeight:20),new("中文表格自动分页，内容不能丢失。",new(1,Size:4,Color:new(10,80,180))),Cell(i%2==0?jpg:png,x:(FlowAlignment)(i%3),y:(FlowVerticalAlignment)(i%3))})];d.AddStyledTable(rows,[1,3,2],new(1,Size:4),padding:1.5);return d.Build();
    }
    private static void Fixtures()
    {
        var a=Form(120);var b=Form(60);Equal(3,a.PageCount);Equal(4,b.PageCount);Equal(true,b.Lines.Count>a.Lines.Count);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"cell-logo.png"),Logo);
        foreach(var(name,f)in new[]{("source",a),("narrow",b)})
        {f.Package.Write(Path.Combine(ThirdTests.AssetDirectory,"image-table-"+name+".ofd"),overwrite:true);using var r=Open(f.Package);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"image-table-"+name+".pdf"),PdfExporter.Build(r));Equal(2,r.Parts.Count(p=>p.EndsWith(".png",StringComparison.Ordinal)||p.EndsWith(".jpg",StringComparison.Ordinal)));var edit=new Ofdrw.Tool.OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90);using var e=Open(edit.Build());using var merged=Open(Ofdrw.Tool.OfdMerger.Build([new(r),new(e)]));Equal(f.PageCount*2+1,merged.GetPageCount());Equal(true,PageRasterizer.Render(r,1,240,200).Any(v=>v!=255));}
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
