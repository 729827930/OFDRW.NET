using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class FlowImageBlockTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Flow explicit images retain independent dimensions alignment and body advancement",Placement),
        ("Flow explicit images paginate whole blocks exact edges and explicit blank pages",Pagination),
        ("Flow images share snapshotted resources with positioned images and table cells",Resources),
        ("Flow explicit image invalid geometry and failed admission leave budgets unchanged",Refusals),
        ("Flow explicit image source output and pagination limits remain aggregate",Bounds),
        ("Flow explicit image native PDF rotated duplicate merge and legacy output remain usable",Output)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static readonly byte[] Logo=PngEncoder.EncodeRgb(2,1,[230,20,30,20,140,210]);
    static FlowDocument Flow(FlowLimits? limits=null,FlowPage? page=null,bool font=false)
    {var d=new FlowDocument(page??new(80,60,10,10,10,10),new("flow-image-unit"),limits);if(font)d.AddFont("Owned",SyntheticFont.Create());return d;}
    static byte[] Bytes(FlowResult r){using var s=new MemoryStream();r.Package.Write(s);return s.ToArray();}
    static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static void Placement()
    {
        var asset=new FlowImageAsset(Logo);var d=Flow(font:true);
        foreach(var a in new[]{FlowAlignment.Left,FlowAlignment.Center,FlowAlignment.Right})d.AddImageBlock(asset,20,5,a,1);
        d.AddParagraph("A",new(1,Size:3,After:0));var r=d.Build();Eq(1,r.PageCount);Eq(28d,r.Lines.Single().Y);
        Eq("10,30,50",string.Join(',',r.ImageBlocks!.Select(t=>t.Content.X)));Eq("10,16,22",string.Join(',',r.ImageBlocks!.Select(t=>t.Content.Y)));
        using var read=Open(r.Package);var xml=read.GetPage(1).ToXml();var images=xml.Descendants(OfdXml.Namespace+"ImageObject").ToArray();Eq(3,images.Length);
        Eq("20 0 0 5 0 0",images[1].Attribute("CTM")!.Value);Eq("30 16 20 5",images[1].Attribute("Boundary")!.Value);
        Eq("ImageObject,ImageObject,ImageObject,TextObject",string.Join(',',read.GetPage(1).Objects.Select(o=>o.Kind)));
        var(package,pages,lines)=r;Eq(1,pages);Eq(1,lines.Count);
    }
    static void Pagination()
    {
        var a=new FlowImageAsset(Logo);var r=Flow().AddImageBlock(a,60,40,after:0).AddImageBlock(a,20,4,after:0).Build();Eq(2,r.PageCount);Eq(10d,r.ImageBlocks![1].Content.Y);
        r=Flow().AddImageBlock(a,20,39.999,after:0).AddImageBlock(a,20,.001,after:0).Build();Eq(1,r.PageCount);
        r=Flow().AddImageBlock(a,20,39.999,after:0).AddImageBlock(a,20,.0010000001,after:0).Build();Eq(2,r.PageCount);
        r=Flow().AddPageBreak().AddPageBreak().AddImageBlock(a,60,40,after:5000).AddImageBlock(a,20,1,after:0).AddPageBreak().Build();Eq(4,r.PageCount);Eq(3,r.ImageBlocks![0].Page);Eq(4,r.ImageBlocks[1].Page);
        r=Flow(page:new(80.2,60.1,10.1,10.2,10.2,10.1)).AddImageBlock(a,19.9,10.1,FlowAlignment.Center,0).Build();Eq(30.1d,r.ImageBlocks!.Single().Content.X);
    }
    static void Resources()
    {
        var raw=Logo.ToArray();var asset=new FlowImageAsset(raw);raw.AsSpan().Clear();var d=Flow(font:true);
        d.AddPositionedImage(asset,new(0,0,5,5)).AddImageBlock(asset,20,5,after:0).AddStyledTable([new FlowTableCell[]{new(""){Image=new(asset,12,5)}}],[1],new(1),repeatHeader:false);
        var r=d.Build();using var reader=Open(r.Package);Eq(1,reader.GetPage(1).Objects.Where(o=>o.Kind=="ImageObject").Select(o=>o.ResourceId).Distinct().Count());Eq(1,reader.Parts.Count(p=>p.EndsWith(".png",StringComparison.Ordinal)));Eq(true,Bytes(r).SequenceEqual(Bytes(d.Build())));
    }
    static void Refusals()
    {
        var a=new FlowImageAsset(Logo);var d=Flow(new(MaxBlocks:1,MaxImages:1,MaxBinaryBytes:Logo.Length));
        Refuse<ArgumentNullException>(()=>d.AddImageBlock(null!,20,5));
        foreach(var v in new[]{0,-1,.0001,double.NaN,double.PositiveInfinity,5001})Refuse<ArgumentException>(()=>d.AddImageBlock(a,v,5));
        Refuse<ArgumentException>(()=>d.AddImageBlock(a,20,5,(FlowAlignment)9));Refuse<ArgumentException>(()=>d.AddImageBlock(a,20,5,after:-1));
        Refuse<NotSupportedException>(()=>d.AddImageBlock(a,60.0000000001,5));Refuse<NotSupportedException>(()=>d.AddImageBlock(a,20,40.0000000001));Refuse<NotSupportedException>(()=>d.AddImageBlock(a,20,5,after:1e-30));
        Eq(1,d.AddImageBlock(a,20,5).Build().ImageBlocks!.Count);
    }
    static void Bounds()
    {
        var a=new FlowImageAsset(Logo);Refuse<InvalidDataException>(()=>Flow(new(MaxBlocks:1)).AddPageBreak().AddImageBlock(a,20,5));
        Refuse<InvalidDataException>(()=>Flow(new(MaxBinaryBytes:Logo.Length-1)).AddImageBlock(a,20,5));
        var d=Flow(new(MaxImages:1)).AddImageBlock(a,20,5);Refuse<InvalidDataException>(()=>d.AddPositionedImage(a,new(0,0,20,10)));
        Refuse<InvalidDataException>(()=>Flow(new(MaxWork:1)).AddImageBlock(a,20,5).Build());
        Refuse<InvalidDataException>(()=>Flow(new(MaxPages:1)).AddImageBlock(a,20,40).AddImageBlock(a,20,1).Build());
        var big=new FlowImageAsset(PngEncoder.EncodeRgb(1024,1024,new byte[1024*1024*3]));d=Flow();for(var i=0;i<8;i++)d.AddImageBlock(big,5,1,after:0);Refuse<InvalidDataException>(()=>d.AddImageBlock(big,5,1));Eq(8,d.Build().ImageBlocks!.Count);
    }
    static void Output()
    {
        var a=new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[255,0,0]));var result=Flow().AddImageBlock(a,20,10,FlowAlignment.Center,0).AddImageBlock(a,20,10,FlowAlignment.Right,0).Build();using var r=Open(result.Package);var raw=PageRasterizer.Render(r,1,320,240);
        foreach(var(x,y)in new[]{(160,60),(240,100)})Eq(true,raw.AsSpan((y*320+x)*3,3).SequenceEqual(new byte[]{255,0,0}));Eq(true,PdfExporter.Build(r).Length>500);
        using var edit=Open(new OfdEditor(r,modificationDate:new(2026,11,3)).RotatePage(1,90).DuplicatePage(1,2).Build());Eq(true,PageRasterizer.Render(edit,1,240,320).SequenceEqual(PageRasterizer.Render(edit,2,240,320)));
        using var merge=Open(OfdMerger.Build([new(r),new(edit)]));Eq(3,merge.GetPageCount());Eq(true,PageRasterizer.Render(merge,1,320,240).SequenceEqual(raw));Eq(true,PdfExporter.Build(merge).Length>500);
        var legacy=Flow().AddImage(Logo,width:20,after:0).Build();Eq(null,legacy.ImageBlocks);using var lr=Open(legacy.Package);Eq(new Box(10,10,20,10),lr.GetPage(1).Objects.Single().Boundary);
    }
}
