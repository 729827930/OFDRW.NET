using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Converter;

internal static class FortySeventhTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("styled table vertical placement uses exact free measured line-box height",Vertical),
        ("styled cells retain independent fonts sizes horizontal alignment and RGBA",Styles),
        ("legacy string tables retain exact bytes with explicit top cell adaptation",Legacy),
        ("styled table rows paginate repeat headers and continue paragraphs without losing text",Pagination),
        ("empty cells hard breaks CRLF and snapshots keep measured row state",Empty),
        ("invalid styled cell additions preserve block cell and text reservations",Atomic),
        ("styled table overflow and repeated header budgets reject before writing",Bounds),
        ("real Chinese styled forms reflow with paper width and survive edit merge PDF",Fixtures)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    private static FlowDocument Create(FlowPage? page=null,FlowLimits? limits=null,bool chinese=false)
    {var d=new FlowDocument(page??new(100,80,5,5,5,5),new("owned-styled-table"),limits);d.AddFont("Owned/licensed",chinese?Font:SyntheticFont.Create());return d;}
    private static OfdReader Open(FlowResult f)=>Open(f.Package);
    private static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static byte[] Bytes(FlowResult f){using var m=new MemoryStream();f.Package.Write(m);return m.ToArray();}
    private static void Vertical()
    {
        var d=Create();d.AddStyledTable([new FlowTableCell[]{new("AA",VerticalAlignment:FlowVerticalAlignment.Top,MinimumHeight:40),new("AA"),new("AA",VerticalAlignment:FlowVerticalAlignment.Bottom)}],[1,1,1],new(1,Size:10),padding:2,repeatHeader:false);var r=d.Build();
        Equal("7,19,31",string.Join(',',r.Lines.Select(l=>l.Y)));Equal("16,28,40",string.Join(',',r.Lines.Select(l=>l.Baseline)));Equal(true,r.Lines.All(l=>l.Height==12));
        using var read=Open(r);Equal("AAAAAA",string.Concat(read.GetPageText(1)));Equal(3,read.GetPage(1).TextObjects.Count());
    }
    private static void Styles()
    {
        var d=Create(chinese:true);var second=d.AddFont("Second explicit font",Font);var color=new Rgba(10,90,200,150);
        d.AddStyledTable([new FlowTableCell[]{new("中文",new(second,Size:5,Alignment:FlowAlignment.Right,Color:color),MinimumHeight:25),new("测试",new(1,Size:3,Alignment:FlowAlignment.Center))}],[1,1],new(1,Size:4),repeatHeader:false);var r=d.Build();using var read=Open(r);var objects=read.GetPage(1).TextObjects.ToArray();Equal(5d,objects[0].Size);Equal(3d,objects[1].Size);Equal(true,objects[0].Font!=objects[1].Font);Equal((byte)150,objects[0].Style!.FillColor!.Alpha);Equal("10,90,200",string.Join(',',objects[0].Style!.FillColor!.Values!));Equal(true,r.Lines[0].X>r.Lines[1].X-45);Equal(true,PdfExporter.Build(read).Length>1000);
    }
    private static void Legacy()
    {
        var legacy=Create();legacy.AddTable([new[]{"AA","BB"},new[]{"A","B"}],[1,2],new(1,Size:5),padding:1);
        var typed=Create();typed.AddStyledTable([new FlowTableCell[]{new("AA",VerticalAlignment:FlowVerticalAlignment.Top),new("BB",VerticalAlignment:FlowVerticalAlignment.Top)},new FlowTableCell[]{new("A",VerticalAlignment:FlowVerticalAlignment.Top),new("B",VerticalAlignment:FlowVerticalAlignment.Top)}],[1,2],new(1,Size:5),padding:1);
        Equal(true,Bytes(legacy.Build()).SequenceEqual(Bytes(typed.Build())));
    }
    private static void Pagination()
    {
        var d=Create(new(40,40,2,2,2,2));IReadOnlyList<FlowTableCell>[] rows=[new[]{new FlowTableCell("A",MinimumHeight:8)},..Enumerable.Range(0,5).Select(_=>(IReadOnlyList<FlowTableCell>)new[]{new FlowTableCell("BB",MinimumHeight:20)})];d.AddStyledTable(rows,[1],new(1,Size:4),padding:1);d.AddParagraph("AB",new(1,Size:4,After:0));var r=d.Build();Equal(5,r.PageCount);Equal(5,r.Lines.Count(l=>l.Header));Equal("BBBBBBBBBB",string.Concat(r.Lines.Where(l=>l.Row>0).Select(l=>l.Text)));Equal("AB",r.Lines[^1].Text);Equal(true,r.Lines.All(l=>l.Y>=2&&l.Y+l.Height<=38));
    }
    private static void Empty()
    {
        var cells=new[]{new FlowTableCell("",MinimumHeight:30),new FlowTableCell("A\r\n\r\nB\n",VerticalAlignment:FlowVerticalAlignment.Bottom)};IReadOnlyList<FlowTableCell>[] rows=[cells];double[] widths=[1,1];var d=Create();d.AddStyledTable(rows,widths,new(1,Size:4),repeatHeader:false);cells[0]=new("MISSING");widths[0]=0;var r=d.Build();Equal(5,r.Lines.Count);Equal("A\n\nB\n",string.Concat(r.Lines.Where(l=>l.Column==1).Select(l=>l.Text+(l.HardBreak?"\n":""))));Equal("AB",string.Concat(r.Lines.Select(l=>l.Text)));Equal(true,r.Lines.All(l=>l.Y+l.Height<=35+1e-9));
    }
    private static void Atomic()
    {
        foreach(var bad in new[]{new FlowTableCell("A",VerticalAlignment:(FlowVerticalAlignment)99),new("A",MinimumHeight:double.NaN),new("A",MinimumHeight:-1),new("A",MinimumHeight:5001),new("A",new(2)),new("A",new(1,Size:0)),new FlowTableCell(null!)})
        {var d=Create(limits:new(MaxCells:2,MaxScalars:2,MaxBlocks:1));Throws<ArgumentException>(()=>d.AddStyledTable([new FlowTableCell[]{new("A"),bad}],[1,1],new(1)));d.AddStyledTable([new FlowTableCell[]{new("A"),new("B")}],[1,1],new(1),repeatHeader:false);Equal("AB",string.Concat(d.Build().Lines.Select(l=>l.Text)));}
        var n=Create();Throws<ArgumentNullException>(()=>n.AddStyledTable([new FlowTableCell[]{null!}],[1],new(1)));Throws<ArgumentException>(()=>n.AddStyledTable([new FlowTableCell[]{new("A")}],[1,1],new(1)));
    }
    private static void Bounds()
    {
        foreach(var limits in new[]{new FlowLimits(MaxCells:1),new(MaxScalars:1),new(MaxLines:1),new(MaxOutputGlyphs:1),new(MaxWork:1),new(MaxPages:1),new(MaxTextObjects:1)})
        {var d=Create(new(40,40,2,2,2,2),limits);Throws<InvalidDataException>(()=>{d.AddStyledTable([new FlowTableCell[]{new("A",MinimumHeight:10)},new FlowTableCell[]{new("B",MinimumHeight:20)},new FlowTableCell[]{new("A",MinimumHeight:20)}],[1],new(1,Size:4),padding:1);d.Build();});}
        var overflow=Create(new(40,40,2,2,2,2));overflow.AddStyledTable([new FlowTableCell[]{new("A",MinimumHeight:20)},new FlowTableCell[]{new("B",MinimumHeight:20)}],[1],new(1),padding:1);using var stream=new MemoryStream();stream.WriteByte(7);Throws<NotSupportedException>(()=>overflow.Write(stream));Equal((byte)7,stream.ToArray().Single());
        var missing=Create();missing.AddStyledTable([new FlowTableCell[]{new("文")}],[1],new(1));Throws<NotSupportedException>(()=>missing.Build());
    }
    private static FlowResult Form(double width)
    {
        var d=Create(new(width,100,8,8,8,8),chinese:true);d.AddParagraph("中文表格自动分页，内容不能丢失。",new(1,Size:4));var second=d.AddFont("Explicit second licensed font",Font);
        IReadOnlyList<FlowTableCell>[] rows=[new FlowTableCell[]{new("编号",new(1,Size:4,Alignment:FlowAlignment.Center),MinimumHeight:12),new("内容",new(1,Size:5,Color:new(20,80,160))),new("说明",new(1,Size:4,Alignment:FlowAlignment.Right))},..Enumerable.Range(1,8).Select(i=>(IReadOnlyList<FlowTableCell>)new FlowTableCell[]{new(i.ToString(System.Globalization.CultureInfo.InvariantCulture),new(1,Size:4),VerticalAlignment:FlowVerticalAlignment.Bottom,MinimumHeight:20),new("中文表格自动分页，内容不能丢失。",new(second,Size:4,Color:new(10,80,180))),new("示例项目 "+i,new(1,Size:3),VerticalAlignment:FlowVerticalAlignment.Top)})];
        d.AddStyledTable(rows,[1,3,2],new(1,Size:4),padding:1.5);d.AddParagraph("分页结束。",new(1,Size:4));return d.Build();
    }
    private static void Fixtures()
    {
        var narrow=Form(75);var wide=Form(130);Equal(true,narrow.Lines.Count>wide.Lines.Count);Equal(true,narrow.PageCount>=wide.PageCount);Equal(8,narrow.Lines.Where(l=>l.Row>0&&l.Column==0).Count());
        foreach(var(name,result)in new[]{("narrow",narrow),("wide",wide)})
        {result.Package.Write(Path.Combine(ThirdTests.AssetDirectory,"styled-table-"+name+".ofd"),overwrite:true);using var read=Open(result);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"styled-table-"+name+".pdf"),PdfExporter.Build(read));var edit=new Ofdrw.Tool.OfdEditor(read,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90);using var edited=Open(edit.Build());Equal(result.PageCount+1,edited.GetPageCount());Equal(string.Concat(read.GetPageText(1)),string.Concat(edited.GetPageText(2)));using var merged=Open(Ofdrw.Tool.OfdMerger.Build([new(read),new(edited)]));Equal(result.PageCount*2+1,merged.GetPageCount());}
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
