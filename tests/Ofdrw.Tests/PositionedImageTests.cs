using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class PositionedImageTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Positioned images preserve body flow and exact independent size and call order",Placement),
        ("Positioned images start initial or explicit-break pages without a full-body implicit break",Pages),
        ("Positioned images share immutable asset resources across table and page instances",Resources),
        ("Positioned image strict frame and malformed input failures do not consume budgets",Refusals),
        ("Positioned images share source output pixel count binary block and work budgets",Bounds),
        ("Positioned image alpha order actual native PDF edit duplicate merge and deterministic rebuild",Output)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static readonly byte[] Logo=PngEncoder.EncodeRgb(2,1,[230,20,30,20,140,210]);
    static FlowDocument Flow(FlowLimits? limits=null,FlowPage? page=null,bool font=true)
    {var d=new FlowDocument(page??new(80,60,10,10,10,10),new("positioned-image-unit"),limits);if(font)d.AddFont("Owned",SyntheticFont.Create());return d;}
    static byte[] Bytes(FlowResult r){using var s=new MemoryStream();r.Package.Write(s);return s.ToArray();}
    static OfdReader Open(FlowResult r){using var s=new MemoryStream(Bytes(r));return OfdReader.Open(s);}
    static void Placement()
    {
        var d=Flow();d.AddParagraph("A",new(1,4,After:0)).AddPositionedImage(new(Logo),new(2,1,30,4),128).AddParagraph("B",new(1,4,After:0));var r=d.Build();
        Eq(1,r.PageCount);Eq(2,r.Lines.Count);Eq(r.Lines[0].Y+r.Lines[0].Height,r.Lines[1].Y);
        var t=r.PositionedImages!.Single();Eq(new FlowPositionedImageTrace(1,1,new(2,1,30,4),2,1,128),t);
        using var read=Open(r);Eq("TextObject,ImageObject,TextObject",string.Join(',',read.GetPage(1).Objects.Select(o=>o.Kind)));
        var xml=read.GetPage(1).ToXml().Descendants(OfdXml.Namespace+"ImageObject").Single();Eq("2 1 30 4",xml.Attribute("Boundary")!.Value);Eq("30 0 0 4 0 0",xml.Attribute("CTM")!.Value);Eq("128",xml.Attribute("Alpha")!.Value);
        var old=Flow().AddParagraph("A",new(1)).Build();var(package,pages,lines)=old;Eq(1,pages);Eq(null,old.PositionedImages);
    }
    static void Pages()
    {
        var asset=new FlowImageAsset(Logo);var h=Flow().AddParagraph("A",new(1,4,After:0)).Build().Lines.Single().Height;
        Eq(1,Flow(page:new(80,20+h,10,10,10,10)).AddParagraph("A",new(1,4,After:0)).AddPositionedImage(asset,new(0,0,20,1)).Build().PageCount);
        var d=Flow(font:false).AddPositionedImage(asset,new(0,0,20,10)).AddPageBreak().AddPageBreak().AddPositionedImage(asset,new(1,45,20,10)).AddPageBreak();var r=d.Build();
        Eq(3,r.PageCount);Eq(0,r.Lines.Count);Eq(3,r.PositionedImages![1].Page);Eq(3,r.PositionedImages[1].Block);
    }
    static void Resources()
    {
        var raw=Logo.ToArray();var asset=new FlowImageAsset(raw);raw.AsSpan().Clear();
        var d=Flow().AddPositionedImage(asset,new(0,0,12,5)).AddStyledTable([new FlowTableCell[]{new(""){Image=new(asset,12,5)}}],[1],new(1),repeatHeader:false).AddPageBreak().AddPositionedImage(asset,new(65,55,15,5));
        var r=d.Build();using var reader=Open(r);var objects=Enumerable.Range(1,r.PageCount).SelectMany(p=>reader.GetPage(p).Objects).Where(o=>o.Kind=="ImageObject").ToArray();Eq(3,objects.Length);Eq(1,objects.Select(o=>o.ResourceId).Distinct().Count());Eq(1,reader.Parts.Count(p=>p.EndsWith(".png",StringComparison.Ordinal)));Eq(true,Bytes(r).SequenceEqual(Bytes(d.Build())));
    }
    static void Refusals()
    {
        var d=Flow(new(MaxBlocks:1,MaxImages:1,MaxBinaryBytes:SyntheticFont.Create().Length+Logo.Length));var a=new FlowImageAsset(Logo);
        Refuse<ArgumentNullException>(()=>d.AddPositionedImage(null!,new(0,0,20,10)));
        foreach(var box in new[]{new Box(-1,0,1,1),new Box(0,-1,1,1),new Box(79,0,2,1),new Box(0,59,1,2),new Box(0,0,.0001,1),new Box(1e-30,0,1,1)})Refuse<NotSupportedException>(()=>d.AddPositionedImage(a,box));
        Refuse<NotSupportedException>(()=>Flow(page:new(20,30,1,1,1,1)).AddPositionedImage(a,new(1e-28,0,20,1)));
        Refuse<ArgumentException>(()=>d.AddPositionedImage(a,default));
        Refuse<NotSupportedException>(()=>new FlowImageAsset([1,2,3]));
        Eq(1,d.AddPositionedImage(a,new(0,0,20,10)).Build().PageCount);
    }
    static void Bounds()
    {
        var a=new FlowImageAsset(Logo);Refuse<InvalidDataException>(()=>Flow(new(MaxBlocks:1),font:false).AddPageBreak().AddPositionedImage(a,new(0,0,20,10)));
        var d=Flow(new(MaxImages:1),font:false).AddPositionedImage(a,new(0,0,20,10));Refuse<InvalidDataException>(()=>d.AddImage(Logo));
        Refuse<InvalidDataException>(()=>Flow(new(MaxBinaryBytes:Logo.Length-1),font:false).AddPositionedImage(a,new(0,0,20,10)));
        Refuse<InvalidDataException>(()=>Flow(new(MaxWork:1),font:false).AddPositionedImage(a,new(0,0,20,10)).Build());
        Refuse<InvalidDataException>(()=>Flow(new(MaxPages:1),font:false).AddPositionedImage(a,new(0,0,20,10)).AddPageBreak().AddPositionedImage(a,new(0,0,20,10)).Build());
        var big=new FlowImageAsset(PngEncoder.EncodeRgb(1024,1024,new byte[1024*1024*3]));var pixels=Flow(font:false);
        for(var i=0;i<8;i++)pixels.AddPositionedImage(big,new(0,0,10,10));Refuse<InvalidDataException>(()=>pixels.AddPositionedImage(big,new(0,0,10,10)));Eq(8,pixels.Build().PositionedImages!.Count);
    }
    static void Output()
    {
        var red=new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[255,0,0]));var blue=new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[0,0,255]));
        var f=Flow(font:false).AddPositionedImage(red,new(10,10,20,10)).AddPositionedImage(blue,new(15,10,20,10)).AddPositionedImage(red,new(40,10,10,10),128).AddPositionedImage(blue,new(55,10,10,10),0).Build();
        using var r=Open(f);var px=PageRasterizer.Render(r,1,320,240);void Color(int x,byte[] wanted){var i=(60*320+x)*3;Eq(true,px.AsSpan(i,3).SequenceEqual(wanted));}
        Color(48,[255,0,0]);Color(80,[0,0,255]);Color(180,[255,127,127]);Color(240,[255,255,255]);Eq(true,PdfExporter.Build(r).Length>500);
        using var e=OpenPackage(new OfdEditor(r,modificationDate:new(2026,11,3)).RotatePage(1,90).DuplicatePage(1,2).Build());Eq(2,e.GetPageCount());Eq(true,PageRasterizer.Render(e,1,240,320).SequenceEqual(PageRasterizer.Render(e,2,240,320)));
        using var m=OpenPackage(OfdMerger.Build([new(r),new(e)]));Eq(3,m.GetPageCount());Eq(true,PageRasterizer.Render(m,1,320,240).SequenceEqual(px));Eq(true,PdfExporter.Build(m).Length>500);
    }
    static OfdReader OpenPackage(Ofdrw.Packaging.OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
}
