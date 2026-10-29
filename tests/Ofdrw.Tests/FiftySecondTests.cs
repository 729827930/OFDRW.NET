using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class FiftySecondTests
{
    public static readonly (string Name,Action Run)[] Cases=
    [
        ("column spans use weighted logical starts and independently measured border positions",Geometry),
        ("column spans remove only covered row dividers and retain continuous horizontal ink",Borders),
        ("column spans widen wrapping while empty rich image and content modes preserve provenance",Modes),
        ("column span validation rolls back source reservations and snapshots mutable inputs",Atomic),
        ("column span source cell budgets count logical grid slots",GridBudget),
        ("spanned headers repeat with shared image line glyph decoration and work limits",Repeats),
        ("spanned CJK forms export native PDF edit and merge across three pages",Fixtures),
        ("default and explicit unit column spans retain deterministic legacy bytes",Legacy)
    ];
    private static FlowDocument Create(FlowPage? page=null,FlowLimits? limits=null,bool cjk=false)
    {var d=new FlowDocument(page??new(70,80,5,5,5,5),new("owned-column-spans"),limits);d.AddFont("Owned",cjk?File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf")):SyntheticFont.Create());return d;}
    private static FlowImageAsset Image()=>new(PngEncoder.EncodeRgb(1,1,[230,20,30]));
    private static FlowTableCell C(string text="",int span=1)=>new(text){ColumnSpan=span,VerticalAlignment=FlowVerticalAlignment.Top};
    private static void Add(FlowDocument d,IReadOnlyList<IReadOnlyList<FlowTableCell>> rows,IReadOnlyList<double>? weights=null,bool repeat=false)=>d.AddStyledTable(rows,weights??[1,2,3],new(1,Size:4),padding:1,repeatHeader:repeat);
    private static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static void Geometry()
    {
        var d=Create();Add(d,[new[]{C("A",2),C("A")},new[]{C("A"),C("A",2)}]);var f=d.Build();Equal("0,2,0,1",string.Join(',',f.Lines.Select(l=>l.Column)));Equal("0,0,1,1",string.Join(',',f.Lines.Select(l=>l.Row)));Near(6,f.Lines[0].X);Near(36,f.Lines[1].X);Near(6,f.Lines[2].X);Near(16,f.Lines[3].X);Near(6,f.Lines[0].Y);Near(12.8,f.Lines[2].Y);
        using var r=Open(f.Package);var borders=r.GetPage(1).Objects.Where(o=>o.Kind=="PathObject").Select(o=>o.Boundary!.Value).ToArray();Equal(10,borders.Length);Near(35,borders[3].X);Near(15,borders[8].X);Near(60,borders[0].Width);Near(6.8,borders[3].Height);
    }
    private static void Borders()
    {
        var d=Create();Add(d,[new[]{C("",2),C()},new[]{C(),C("",2)}]);using var r=Open(d.Build().Package);var rgb=PageRasterizer.Render(r,1,700,800);
        bool Dark(int x,int y)=>rgb[(y*700+x)*3]<100;
        // At ten pixels/mm the logical boundaries are x=150 and x=350.
        Equal(false,Dark(150,80));Equal(true,Dark(350,80));Equal(true,Dark(150,150));Equal(false,Dark(350,150));
        foreach(var x in new[]{100,150,250,350,500,600}){Equal(true,Dark(x,50));Equal(true,Dark(x,117));Equal(true,Dark(x,185));}
    }
    private static void Modes()
    {
        var wide=Create();Add(wide,[new[]{C("AAAAAA",2),C()}]);var narrow=Create();Add(narrow,[new[]{C("AAAAAA"),C(),C()}]);Equal(1,wide.Build().Lines.Count(l=>l.Text.Length>0));Equal(2,narrow.Build().Lines.Count(l=>l.Column==0));
        var d=Create();Add(d,[new[]{C()with{Spans=[new("AB")],ColumnSpan=2},C()},new[]{C()with{ColumnSpan=3,Content=[new FlowCellBlock(Text:"A"),new FlowCellBlock(Image:new(Image(),20,4,FlowAlignment.Right)),new FlowCellBlock(Spans:[new("B")])]}},new[]{C()with{ColumnSpan=3,Image=new(Image(),40,3,FlowAlignment.Center)}}]);var f=d.Build();Equal("0,2,0,0",string.Join(',',f.Lines.Select(l=>l.Column)));Equal("0,2",string.Join(',',f.Lines.Where(l=>l.ContentIndex!=null).Select(l=>l.ContentIndex)));using var r=Open(f.Package);var images=r.GetPage(1).Objects.Where(o=>o.Kind=="ImageObject").ToArray();Equal(2,images.Length);Near(44,images[0].Boundary!.Value.X);Near(20,images[0].Boundary!.Value.Width);Near(15,images[1].Boundary!.Value.X);Near(40,images[1].Boundary!.Value.Width);
    }
    private static void Atomic()
    {
        foreach(var span in new[]{0,17,int.MaxValue})Throws<ArgumentException>(()=>Add(Create(),[new[]{C("A",span)}]));foreach(var badRow in new[]{new[]{C("A",2)},new[]{C("A",2),C("B",2)},Array.Empty<FlowTableCell>()})Throws<ArgumentException>(()=>Add(Create(),[badRow]));
        var d=Create(limits:new(MaxBlocks:1,MaxCells:3,MaxScalars:2,MaxSpans:1,MaxImages:1){MaxCellContentBlocks=2});
        Throws<ArgumentException>(()=>Add(d,[new[]{C()with{ColumnSpan=2,Content=[new FlowCellBlock(Spans:[new("A")]),new FlowCellBlock(Image:new(Image(),4,2))]}}]));
        FlowSpan[] spans=[new("A")];FlowCellBlock[] content=[new FlowCellBlock(Spans:spans),new FlowCellBlock(Image:new(Image(),4,2))];FlowTableCell[] row=[C()with{ColumnSpan=3,Content=content}];double[] weights=[1,2,3];Add(d,[row],weights);row[0]=C("MISSING");weights[0]=100;spans[0]=new("MISSING");content[0]=new FlowCellBlock(Text:"MISSING");using var r=Open(d.Build().Package);Equal("A",string.Concat(r.GetPageText(1)));
    }
    private static void GridBudget()
    {
        var d=Create(limits:new(MaxCells:6));Add(d,[new[]{C("A",3)},new[]{C("B",3)}]);Throws<InvalidDataException>(()=>Add(d,[new[]{C("A",3)}]));Equal("AB",string.Concat(d.Build().Lines.Select(l=>l.Text)));var fail=Create(limits:new(MaxCells:5));Throws<InvalidDataException>(()=>Add(fail,[new[]{C("A",3)},new[]{C("B",3)}]));Add(fail,[new[]{C("A",3)}]);Equal("A",fail.Build().Lines.Single().Text);
    }
    private static FlowDocument Header(FlowLimits? limits=null,bool cjk=false)
    {
        var d=Create(new(70,40,2,2,2,2),limits,cjk);Add(d,[new[]{C()with{ColumnSpan=3,MinimumHeight=10,Content=[new FlowCellBlock(Spans:[new(cjk?"表头":"A"){Underline=new()}]),new FlowCellBlock(Image:new(Image(),4,2))]}},..Enumerable.Range(0,3).Select(_=>(IReadOnlyList<FlowTableCell>)new[]{C(cjk?"中文内容":"B",2)with{MinimumHeight=20},C(cjk?"文":"A")})],repeat:true);return d;
    }
    private static void Repeats()
    {
        var exact=new FlowLimits(MaxImages:3,MaxLines:9,MaxOutputGlyphs:9,MaxTextObjects:9){MaxDecorations=3};var f=Header(exact).Build();Equal(3,f.PageCount);Equal(3,f.Lines.Count(l=>l.Header));Equal(true,f.Lines.Where(l=>l.Header).All(l=>l.Column==0&&l.ContentIndex==0));using var r=Open(f.Package);Equal(3,Enumerable.Range(1,3).Sum(p=>r.GetPage(p).Objects.Count(o=>o.Kind=="ImageObject")));
        foreach(var limit in new[]{exact with{MaxImages=2},exact with{MaxLines=8},exact with{MaxOutputGlyphs=8},exact with{MaxTextObjects=8},exact with{MaxDecorations=2},exact with{MaxWork=1}}){using var s=new MemoryStream();s.WriteByte(7);Throws<InvalidDataException>(()=>Header(limit).Write(s));Equal((byte)7,s.ToArray().Single());}
        var fresh=Create(new(70,40,2,2,2,2));fresh.AddParagraph("A",new(1,Size:4,After:10));Add(fresh,[new[]{C("A",3)with{MinimumHeight=10}},new[]{C("B",3)with{MinimumHeight=20}}],repeat:true);Equal(2,fresh.Build().PageCount);Equal(true,fresh.Build().Lines.Where(l=>l.Block==1).All(l=>l.Page==2));
        var oversized=Create(new(70,40,2,2,2,2));Add(oversized,[new[]{C("A",3)with{MinimumHeight=18}},new[]{C("B",3)with{MinimumHeight=20}}],repeat:true);Throws<NotSupportedException>(()=>oversized.Build());
    }
    private static void Fixtures()
    {
        var f=Header(cjk:true).Build();Equal(3,f.PageCount);f.Package.Write(Path.Combine(ThirdTests.AssetDirectory,"column-span-table-source.ofd"),overwrite:true);using var r=Open(f.Package);var pdf=PdfExporter.Build(r);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"column-span-table-source.pdf"),pdf);Equal(true,System.Text.Encoding.ASCII.GetString(pdf).Contains("/Subtype /Type3",StringComparison.Ordinal));Equal(3,string.Concat(Enumerable.Range(1,3).SelectMany(p=>r.GetPageText(p))).Split("中文内容",StringSplitOptions.None).Length-1);using var e=Open(new Ofdrw.Tool.OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90).Build());using var m=Open(Ofdrw.Tool.OfdMerger.Build([new(r),new(e)]));Equal(7,m.GetPageCount());Equal(true,PageRasterizer.Render(r,3,140,80).Any(v=>v!=255));
    }
    private static void Legacy()
    {
        var a=Create();var b=Create();a.AddStyledTable([new[]{new FlowTableCell("A"),new FlowTableCell("B"),new FlowTableCell("")}],[1,2,3],new(1,Size:4),padding:1,repeatHeader:false);Add(b,[new[]{C("A"),C("B"),C()}]);using var x=new MemoryStream();using var y=new MemoryStream();a.Write(x);b.Write(y);Equal(true,x.ToArray().SequenceEqual(y.ToArray()));Equal(1,new FlowTableCell("A").ColumnSpan);
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Near(double e,double a){if(Math.Abs(e-a)>1e-9)throw new Exception($"Expected {e:R}, actual {a:R}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
