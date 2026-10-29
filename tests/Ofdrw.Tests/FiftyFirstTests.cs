using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class FiftyFirstTests
{
    public static readonly (string Name,Action Run)[] Cases=
    [
        ("cell block streams preserve text image rich text order and measured whole-cell alignment",Order),
        ("cell block styles replace cell defaults while nullable span fields inherit block style",Styles),
        ("cell block normalized source offsets restart for empty CRLF and supplementary text",Sources),
        ("late cell block validation rolls back every shared source reservation and snapshots aliases",Atomic),
        ("cell block streams reject ambiguous modes invalid spacing and unsplit overflow atomically",Reject),
        ("repeated cell block headers share exact emitted image line glyph and decoration budgets",Budgets),
        ("Chinese multi-block forms render export edit merge and legacy bytes stay stable",Fixtures)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    private static FlowDocument Create(FlowPage? page=null,FlowLimits? limits=null,bool chinese=false)
    {var d=new FlowDocument(page??new(50,80,5,5,5,5),new("owned-cell-block-stream"),limits);d.AddFont("Owned/licensed",chinese?Font:SyntheticFont.Create());return d;}
    private static FlowImageAsset Image()=>new(PngEncoder.EncodeRgb(1,1,[230,20,30]));
    private static FlowTableCell Cell(params FlowCellBlock[] blocks)=>new(""){Content=blocks};
    private static void Table(FlowDocument d,FlowTableCell c,TableTextStyle? style=null)=>d.AddStyledTable([new[]{c}],[1],style??new(1,Size:4),padding:1,repeatHeader:false);
    private static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static void Order()
    {
        foreach(var alignment in new[]{FlowVerticalAlignment.Top,FlowVerticalAlignment.Center,FlowVerticalAlignment.Bottom})
        {
            var d=Create();Table(d,Cell(new FlowCellBlock(Text:"A",After:2),new FlowCellBlock(Image:new(Image(),8,6,FlowAlignment.Right),After:3),new FlowCellBlock(Spans:[new("B")],After:4))with{MinimumHeight=40,VerticalAlignment=alignment});var f=d.Build();
            // Content is 4.8 + 2 + 6 + 3 + 4.8 + 4 = 24.6; padded free space is 13.4.
            var offset=alignment==FlowVerticalAlignment.Top?0:alignment==FlowVerticalAlignment.Center?6.7:13.4;
            Equal("A|B",string.Join('|',f.Lines.Select(x=>x.Text)));Equal("0,2",string.Join(',',f.Lines.Select(x=>x.ContentIndex)));Near(6+offset,f.Lines[0].Y);Near(21.8+offset,f.Lines[1].Y);
            using var r=Open(f.Package);var objects=r.GetPage(1).Objects.Where(x=>x.Kind is "TextObject" or "ImageObject").ToArray();Equal("TextObject,ImageObject,TextObject",string.Join(',',objects.Select(x=>x.Kind)));var image=objects[1].Boundary!.Value;Near(36,image.X);Near(12.8+offset,image.Y);Near(8,image.Width);Near(6,image.Height);Equal("AB",string.Concat(r.GetPageText(1)));
        }
        var wrapped=Create(new(24.1,60,5,5,5,5));Table(wrapped,Cell(new FlowCellBlock(Spans:[new("A"),new("AAA")],Style:new(1,Size:10)),new FlowCellBlock(Text:"B"))with{VerticalAlignment=FlowVerticalAlignment.Top});var wf=wrapped.Build();Equal("AA|AA|B",string.Join('|',wf.Lines.Select(x=>x.Text)));Equal("0,2,0",string.Join(',',wf.Lines.Select(x=>x.SourceStart)));Equal("0,0,1",string.Join(',',wf.Lines.Select(x=>x.ContentIndex)));Near(6,wf.Lines[0].Y);Near(18,wf.Lines[1].Y);Near(30,wf.Lines[2].Y);
    }
    private static void Styles()
    {
        var d=Create();var second=d.AddFont("Second owned",SyntheticFont.Create());Table(d,Cell(new FlowCellBlock(Text:"A"),new FlowCellBlock(Spans:[new("A"),new("B",Font:second,Size:3)],Style:new(1,Size:4,Color:new(200,20,30))))with{Style=new(1,Size:8,Alignment:FlowAlignment.Right,Color:new(20,30,200)),VerticalAlignment=FlowVerticalAlignment.Top});var f=d.Build();Near(39.2,f.Lines[0].X);Near(6,f.Lines[1].X);Near(9.6,f.Lines[0].Height);Near(4.8,f.Lines[1].Height);using var r=Open(f.Package);var t=r.GetPage(1).TextObjects.ToArray();Equal("8,4,3",string.Join(',',t.Select(x=>x.Size)));Equal("200,20,30",string.Join(',',t[1].Style!.FillColor!.Values!));Equal(true,t[1].Font!=t[2].Font);Equal("200,20,30",string.Join(',',t[2].Style!.FillColor!.Values!));
    }
    private static void Sources()
    {
        var d=Create();Table(d,Cell(new FlowCellBlock(Text:"A\r\nB\r"),new FlowCellBlock(Text:""),new FlowCellBlock(Spans:[new("A\r"),new("\nB\n")])));var f=d.Build();Equal("A|B|||A|B|",string.Join('|',f.Lines.Select(x=>x.Text)));Equal("0,2,4,0,0,2,4",string.Join(',',f.Lines.Select(x=>x.SourceStart)));Equal("0,0,0,1,2,2,2",string.Join(',',f.Lines.Select(x=>x.ContentIndex)));Equal("1,1,0,0,1,1,0",string.Join(',',f.Lines.Select(x=>x.SourceLength)));
        var supplementary=Create();Table(supplementary,Cell(new FlowCellBlock(Text:"\U0001f600")));Throws<NotSupportedException>(()=>supplementary.Build());
        var malformed=Create();Table(malformed,Cell(new FlowCellBlock(Text:"\ud800")));Throws<ArgumentException>(()=>malformed.Build());
        foreach(var bad in new[]{"A\u0001","A\u0301"}){var invalid=Create();Table(invalid,Cell(new FlowCellBlock(Text:bad)));Throws<NotSupportedException>(()=>invalid.Build());}
        // Give the owned format-12 font a supplementary Han mapping, independent of installed fonts.
        var bytes=SyntheticFont.Create();var cmap=SyntheticFont.TableOffset(bytes,"cmap");var twelve=cmap+(int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(cmap+16));SyntheticFont.Put32(bytes,twelve+40,0x20000);SyntheticFont.Put32(bytes,twelve+44,0x20000);var han=new FlowDocument(new(50,80,5,5,5,5),new("owned-supplementary-cell"));han.AddFont("Owned supplementary Han",bytes);Table(han,Cell(new FlowCellBlock(Text:"\U00020000\nA"),new FlowCellBlock(Text:"B")));var hf=han.Build();Equal("0,3,0",string.Join(',',hf.Lines.Select(x=>x.SourceStart)));Equal("2,1,1",string.Join(',',hf.Lines.Select(x=>x.SourceLength)));using var hr=Open(hf.Package);Equal("\U00020000AB",string.Concat(hr.GetPageText(1)));
        var spaces=Create(chinese:true);Table(spaces,Cell(new FlowCellBlock(Text:"中  "),new FlowCellBlock(Text:"文")));using var r=Open(spaces.Build().Package);Equal("中  文",string.Concat(r.GetPageText(1)));
    }
    private static void Atomic()
    {
        var image=Image();var limits=new FlowLimits(MaxBlocks:1,MaxCells:1,MaxSpans:1,MaxScalars:2,MaxImages:1,MaxBinaryBytes:SyntheticFont.Create().Length+PngEncoder.EncodeRgb(1,1,[230,20,30]).Length){MaxCellContentBlocks=3};var d=Create(limits:limits);
        Throws<ArgumentException>(()=>Table(d,Cell(new FlowCellBlock(Text:"A"),new FlowCellBlock(Image:new(image,8,6)),new FlowCellBlock(Spans:[new("B",LetterSpacing:-1)]))));
        FlowSpan[] spans=[new("B")];FlowCellBlock[] blocks=[new FlowCellBlock(Text:"A"),new FlowCellBlock(Image:new(image,8,6)),new FlowCellBlock(Spans:spans)];Table(d,new(""){Content=blocks});blocks[0]=new FlowCellBlock(Text:"MISSING");spans[0]=new("MISSING");using var a=new MemoryStream();using var b=new MemoryStream();d.Write(a);d.Write(b);Equal(true,a.ToArray().SequenceEqual(b.ToArray()));using var r=Open(d.Build().Package);Equal("AB",string.Concat(r.GetPageText(1)));
        var aggregate=Create(limits:new(){MaxCellContentBlocks=2});Table(aggregate,Cell(new FlowCellBlock(Text:"A")));Throws<InvalidDataException>(()=>Table(aggregate,Cell(new FlowCellBlock(Text:"B"),new FlowCellBlock(Text:"A"))));Table(aggregate,Cell(new FlowCellBlock(Text:"B")));Equal("AB",string.Concat(aggregate.Build().Lines.Select(x=>x.Text)));
    }
    private static void Reject()
    {
        var image=Image();foreach(var bad in new[]{Cell(),Cell(new FlowCellBlock()),Cell(new FlowCellBlock(Text:"A",Spans:[new("B")])),Cell(new FlowCellBlock(Image:new(image,8,6),Style:new(1))),Cell(new FlowCellBlock(Text:"A",After:double.NaN)),Cell(new FlowCellBlock(Text:"A",After:-1)),Cell(new FlowCellBlock(Text:"A",After:101)),Cell(new FlowCellBlock(Text:"A"))with{Text="B"},Cell(new FlowCellBlock(Text:"A"))with{Spans=[new("B")]},Cell(new FlowCellBlock(Text:"A"))with{Image=new(image,8,6)},Cell(Enumerable.Repeat(new FlowCellBlock(Text:"A"),65).ToArray())})Throws<ArgumentException>(()=>Table(Create(),bad));
        foreach(var c in new[]{Cell(new FlowCellBlock(Image:new(image,39,6))),Cell(new FlowCellBlock(Text:"A",After:70))}){var d=Create();Table(d,c);using var s=new MemoryStream();s.WriteByte(7);Throws<NotSupportedException>(()=>d.Write(s));Equal((byte)7,s.ToArray().Single());}
        var pair=Create(new(40,30,2,2,2,2));pair.AddStyledTable([new[]{Cell(new FlowCellBlock(Text:"A"))with{MinimumHeight=10}},new[]{Cell(new FlowCellBlock(Text:"B"))with{MinimumHeight=20}}],[1],new(1,Size:4),padding:1);Throws<NotSupportedException>(()=>pair.Build());Throws<ArgumentOutOfRangeException>(()=>Create(limits:new(){MaxCellContentBlocks=0}));
    }
    private static FlowDocument Header(FlowLimits limits)
    {
        var d=Create(new(40,40,2,2,2,2),limits);d.AddStyledTable([new[]{Cell(new FlowCellBlock(Spans:[new("A"){Underline=new()}]),new FlowCellBlock(Image:new(Image(),4,2)))with{MinimumHeight=10}},..Enumerable.Range(0,3).Select(_=>(IReadOnlyList<FlowTableCell>)new[]{Cell(new FlowCellBlock(Text:"B"))with{MinimumHeight=20}})],[1],new(1,Size:4),padding:1);return d;
    }
    private static void Budgets()
    {
        var exact=new FlowLimits(MaxImages:3,MaxLines:6,MaxOutputGlyphs:6,MaxTextObjects:6,MaxSpans:1){MaxDecorations=3,MaxCellContentBlocks=5};var f=Header(exact).Build();Equal(3,f.PageCount);Equal(3,f.Lines.Count(x=>x.Header));using var r=Open(f.Package);Equal(3,Enumerable.Range(1,3).Sum(p=>r.GetPage(p).Objects.Count(x=>x.Kind=="ImageObject")));
        foreach(var limit in new[]{exact with{MaxImages=2},exact with{MaxLines=5},exact with{MaxOutputGlyphs=5},exact with{MaxTextObjects=5},exact with{MaxDecorations=2},exact with{MaxWork=1},exact with{MaxCellContentBlocks=4}}){using var s=new MemoryStream();s.WriteByte(7);Throws<InvalidDataException>(()=>Header(limit).Write(s));Equal((byte)7,s.ToArray().Single());}
    }
    private static void Fixtures()
    {
        var d=Create(new(100,90,6,6,6,6),chinese:true);var image=Image();d.AddStyledTable([new[]{Cell(new FlowCellBlock(Text:"编号"))with{MinimumHeight=12},Cell(new FlowCellBlock(Text:"内容"))with{MinimumHeight=12}},..Enumerable.Range(1,6).Select(i=>(IReadOnlyList<FlowTableCell>)new[]{Cell(new FlowCellBlock(Text:i.ToString(System.Globalization.CultureInfo.InvariantCulture))),Cell(new FlowCellBlock(Text:"中文表格",After:1),new FlowCellBlock(Image:new(image,8,4,FlowAlignment.Center),After:1),new FlowCellBlock(Spans:[new("内容不能丢失。"){Underline=new()}]))with{MinimumHeight=24}})],[1,3],new(1,Size:3),padding:1);var f=d.Build();Equal(3,f.PageCount);f.Package.Write(Path.Combine(ThirdTests.AssetDirectory,"cell-block-table-source.ofd"),overwrite:true);using var r=Open(f.Package);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"cell-block-table-source.pdf"),PdfExporter.Build(r));Equal(6,string.Concat(Enumerable.Range(1,3).SelectMany(p=>r.GetPageText(p))).Split("中文表格内容不能丢失。",StringSplitOptions.None).Length-1);Equal(true,PageRasterizer.Render(r,1,200,180).Any(v=>v!=255));using var e=Open(new Ofdrw.Tool.OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90).Build());using var merged=Open(Ofdrw.Tool.OfdMerger.Build([new(r),new(e)]));Equal(7,merged.GetPageCount());
        var legacy=Create();Table(legacy,new("A"));var explicitNull=Create();Table(explicitNull,new("A"){Content=null});using var a=new MemoryStream();using var b=new MemoryStream();legacy.Write(a);explicitNull.Write(b);Equal(true,a.ToArray().SequenceEqual(b.ToArray()));Equal(true,legacy.Build().Lines.All(x=>x.ContentIndex==null));Equal(false,System.Text.Json.JsonSerializer.Serialize(legacy.Build().Lines).Contains("ContentIndex",StringComparison.Ordinal));
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Near(double e,double a){if(Math.Abs(e-a)>1e-9)throw new Exception($"Expected {e:R}, actual {a:R}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
