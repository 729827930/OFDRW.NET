using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Writer;

internal static class FiftyThirdTests
{
    public static readonly (string Name,Action Run)[] Cases=
    [
        ("row span rectangles skip occupied columns and preserve origin geometry",Geometry),
        ("row span height deficits and whole rectangle alignment are deterministic",Heights),
        ("row span coverage validation is atomic across all resource modes",Atomic),
        ("connected row span groups paginate together with repeated headers",Pagination),
        ("row span mixed modes retain source order resource identity and budgets",Modes),
        ("unit row spans preserve existing deterministic bytes",Legacy)
    ];
    private static FlowDocument D(FlowPage? page=null,FlowLimits? limits=null)
    {var d=new FlowDocument(page??new(70,80,5,5,5,5),new("independent-row-span"),limits);d.AddFont("Owned",SyntheticFont.Create());return d;}
    private static FlowTableCell C(string text="",int rs=1,int cs=1,double h=0,FlowVerticalAlignment align=FlowVerticalAlignment.Top)=>new(text,VerticalAlignment:align,MinimumHeight:h){RowSpan=rs,ColumnSpan=cs};
    private static void Add(FlowDocument d,IReadOnlyList<IReadOnlyList<FlowTableCell>> rows,bool repeat=false,double padding=1)=>d.AddStyledTable(rows,[1,2,3],new(1,Size:4),padding,repeat);
    private static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static void Geometry()
    {
        var d=D();Add(d,[new[]{C("A",2),C("B",1,2)},new[]{C("AA"),C("BB")},new[]{C("AB",2,3)},Array.Empty<FlowTableCell>()]);var f=d.Build();
        Eq("0:0,0:1,1:1,1:2,2:0",string.Join(',',f.Lines.Select(l=>$"{l.Row}:{l.Column}")));Eq("ABAABBAB",string.Concat(f.Lines.Select(l=>l.Text)));Near(6,f.Lines[0].X);Near(16.04,f.Lines[1].X);Near(16,f.Lines[2].X);Near(36.04,f.Lines[3].X);Near(12.8,f.Lines[2].Y);Near(19.6,f.Lines[4].Y);
        using var r=Open(f.Package);var pixels=PageRasterizer.Render(r,1,700,800);bool Ink(int x,int y)=>pixels[(y*700+x)*3]<100;
        Eq(false,Ink(100,117));Eq(true,Ink(250,117));Eq(false,Ink(350,80));Eq(true,Ink(350,150));Eq(false,Ink(150,230));
    }
    private static void Heights()
    {
        foreach(var (align,y) in new[]{(FlowVerticalAlignment.Top,6d),(FlowVerticalAlignment.Center,12.6),(FlowVerticalAlignment.Bottom,19.2)})
        {var d=D();Add(d,[new[]{C("A",2,1,20,align),C("B",1,2)},new[]{C("AA",1,2)},new[]{C("BB",1,3)}]);var f=d.Build();Near(y,f.Lines.Single(l=>l.Text=="A").Y);Near(12.8,f.Lines.Single(l=>l.Text=="AA").Y);Near(26,f.Lines.Single(l=>l.Text=="BB").Y);}
        var tiny=D();Add(tiny,[new[]{C("",2,3)with{Image=new(new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[0,0,0])),.01,.01)}},Array.Empty<FlowTableCell>(),new[]{C("A",1,3)}],padding:.05);Near(5.45,tiny.Build().Lines.Single().Y);
        var empty=D();Add(empty,[new[]{C("",2,3)with{Image=new(new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[0,0,0])),.1,.1)}},Array.Empty<FlowTableCell>(),new[]{C("A",1,3)}],padding:0);Near(5.4,empty.Build().Lines.Single().Y);
    }
    private static void Atomic()
    {
        var bad=new List<IReadOnlyList<IReadOnlyList<FlowTableCell>>>{new[]{new[]{C("A",0,3)}},new[]{new[]{C("A",17,3)}},new[]{new[]{C("A",2,3)}},new[]{new[]{C("A",1,2)}},new[]{Array.Empty<FlowTableCell>()},new[]{new[]{C("A"),C("B",2),C("AA")},new[]{C("BB",1,2)}}};
        foreach(var rows in bad){var d=D(limits:new(MaxBlocks:1,MaxCells:6,MaxScalars:100));Throws<ArgumentException>(()=>Add(d,rows));Add(d,[new[]{C("A",2,3)},Array.Empty<FlowTableCell>()]);Eq("A",d.Build().Lines.Single().Text);}
        var rollback=D(limits:new(MaxBlocks:1,MaxCells:6,MaxScalars:2,MaxImages:1,MaxSpans:1){MaxCellContentBlocks=2});
        var asset=new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[200,10,20]));
        var richImage=C("",2,2)with{Content=[new(Spans:[new("A")]),new(Image:new(asset,4,2))]};
        Throws<ArgumentException>(()=>Add(rollback,[new[]{richImage},Array.Empty<FlowTableCell>()]));
        Add(rollback,[new[]{richImage with{ColumnSpan=3}},Array.Empty<FlowTableCell>()]);Eq("A",rollback.Build().Lines.Single().Text);
        var header=D();Throws<NotSupportedException>(()=>Add(header,[new[]{C("A",2,3)},Array.Empty<FlowTableCell>()],repeat:true));
        foreach(var maximum in new[]{0,-1,int.MinValue})Throws<ArgumentOutOfRangeException>(()=>D(limits:new(MaxCells:maximum)));
        var budget=D(limits:new(MaxCells:5));Throws<System.IO.InvalidDataException>(()=>Add(budget,[new[]{C("A",2,3)},Array.Empty<FlowTableCell>()]));Add(budget,[new[]{C("B",1,3)}]);Eq("B",budget.Build().Lines.Single().Text);
    }
    private static FlowDocument Groups(FlowLimits? limits=null,bool richHeader=false)
    {var d=D(new(70,40,2,2,2,2),limits);var header=richHeader?C("",1,3,10)with{Content=[new(Spans:[new("A"){Underline=new()}]),new(Image:new(new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[200,10,20])),4,2))]}:C("A",1,3,8);Add(d,[new[]{header},new[]{C("B",2,1,24),C("AA",1,2,12)},new[]{C("BB",1,2,12)},new[]{C("AB",2,3,24)},Array.Empty<FlowTableCell>()],repeat:true);return d;}
    private static void Pagination()
    {
        var f=Groups().Build();Eq(2,f.PageCount);Eq("ABAABB",string.Concat(f.Lines.Where(l=>l.Page==1).Select(l=>l.Text)));Eq("AAB",string.Concat(f.Lines.Where(l=>l.Page==2).Select(l=>l.Text)));Eq(1,f.Lines.Count(l=>l.Text=="B"));Eq(true,f.Lines.Where(l=>l.Header).All(l=>l.Row==0));
        Eq(2,Groups(new(MaxImages:2){MaxDecorations=2},richHeader:true).Build().PageCount);
        foreach(var repeatedLimit in new[]{new FlowLimits(MaxImages:1),new FlowLimits(){MaxDecorations=1}}){using var output=new MemoryStream();output.WriteByte(42);Throws<InvalidDataException>(()=>Groups(repeatedLimit,richHeader:true).Write(output));Eq((byte)42,output.ToArray().Single());}
        var d=D(new(70,40,2,2,2,2));d.AddParagraph("A",new(1,Size:4,After:8));Add(d,[new[]{C("B",1,3,8)},new[]{C("AA",2,3,24)},Array.Empty<FlowTableCell>()],repeat:true);Eq(true,d.Build().Lines.Where(l=>l.Block==1).All(l=>l.Page==2));
        var chain=D(new(70,42,2,2,2,2));Add(chain,[new[]{C("A",1,3,6)},new[]{C("B",2,1),C("AA",1,2,10)},new[]{C("AB",2),C("BB",1,1,10)},new[]{C("A",1,1,10),C("B")},new[]{C("AA",1,3,10)}],repeat:true);var chained=chain.Build();Eq(2,chained.PageCount);Eq(true,chained.Lines.Where(l=>l.Row is >=1 and <=3).All(l=>l.Page==1));Eq(2,chained.Lines.Single(l=>l.Row==4).Page);
        var huge=D(new(70,40,2,2,2,2));Add(huge,[new[]{C("A",1,3,8)},new[]{C("B",2,3,30)},Array.Empty<FlowTableCell>()],repeat:true);Throws<NotSupportedException>(()=>huge.Build());
        foreach(var limits in new[]{new FlowLimits(MaxPages:1),new FlowLimits(MaxLines:5),new FlowLimits(MaxOutputGlyphs:5),new FlowLimits(MaxTextObjects:5),new FlowLimits(MaxWork:1)}){using var output=new MemoryStream();output.WriteByte(42);Throws<System.IO.InvalidDataException>(()=>Groups(limits).Write(output));Eq((byte)42,output.ToArray().Single());}
    }
    private static FlowDocument Mixed(FlowLimits? limits=null)
    {var d=D(limits:limits);var image=new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[200,10,20]));Add(d,[new[]{C("",2,1)with{Content=[new(Text:"A"),new(Image:new(image,4,2)),new(Spans:[new("B"){Underline=new()}])]},C("",1,2)with{Spans=[new("AA"){Underline=new()}]}},new[]{C("",1,2)with{Image=new(image,4,2)}}]);return d;}
    private static void Modes()
    {
        var f=Mixed().Build();Eq("ABAA",string.Concat(f.Lines.Select(l=>l.Text)));Eq("0,2",string.Join(',',f.Lines.Where(l=>l.ContentIndex!=null).Select(l=>l.ContentIndex)));using var r=Open(f.Package);var images=r.GetPage(1).Objects.Where(o=>o.Kind=="ImageObject").ToArray();Eq(2,images.Length);Eq(images[0].ResourceId,images[1].ResourceId);
        var directory=Path.Combine(ThirdTests.AssetDirectory,"row-span-independent");Directory.CreateDirectory(directory);f.Package.Write(Path.Combine(directory,"mixed.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(directory,"mixed.pdf"),PdfExporter.Build(r));
        foreach(var limits in new[]{new FlowLimits(MaxImages:1),new FlowLimits(MaxSpans:1),new FlowLimits(MaxLines:2),new FlowLimits(MaxOutputGlyphs:2),new FlowLimits(MaxTextObjects:2),new FlowLimits(){MaxDecorations=1},new FlowLimits(){MaxCellContentBlocks=2}})Throws<InvalidDataException>(()=>Mixed(limits).Build());
    }
    private static void Legacy()
    {Eq(1,new FlowTableCell("A").RowSpan);var a=D();var b=D();a.AddStyledTable([new[]{new FlowTableCell("A"),new FlowTableCell("B"),new FlowTableCell("AA")}],[1,2,3],new(1,Size:4),1,false);b.AddStyledTable([new[]{new FlowTableCell("A"){RowSpan=1},new FlowTableCell("B"){RowSpan=1},new FlowTableCell("AA"){RowSpan=1}}],[1,2,3],new(1,Size:4),1,false);using var x=new MemoryStream();using var y=new MemoryStream();a.Write(x);b.Write(y);Eq(true,x.ToArray().SequenceEqual(y.ToArray()));}
    private static void Eq<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Near(double e,double a){if(Math.Abs(e-a)>1e-8)throw new Exception($"Expected {e:R}, actual {a:R}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
