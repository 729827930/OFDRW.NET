using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class FiftiethTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("Span underline keeps default geometry RGBA advance and text-then-path order",Defaults),
        ("custom negative underline extents enlarge shared line bounds before placement",Custom),
        ("underlines split at wraps and do not bridge undecorated runs",Wrap),
        ("empty CRLF and whitespace underline behavior retains Unicode source text",Empty),
        ("invalid underline snapshots keep shared source counters and caller collections isolated",Atomic),
        ("repeated underlines obey decoration work and fresh-page containment budgets",Budgets),
        ("Chinese decorated tables generate reopen render PDF edit and merge without clipping",Fixtures)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    private static FlowDocument Create(FlowPage? page=null,FlowLimits? limits=null,bool chinese=false)
    {var d=new FlowDocument(page??new(50,80,5,5,5,5),new("owned-underline-flow"),limits);d.AddFont("Owned/licensed",chinese?Font:SyntheticFont.Create());return d;}
    private static FlowSpan Under(string text,FlowUnderline? options=null)=>new(text){Underline=options??new()};
    private static FlowTableCell Rich(params FlowSpan[] spans)=>new(""){Spans=spans};
    private static OfdReader Open(Ofdrw.Packaging.OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static void Defaults()
    {
        var d=Create();d.AddRichParagraph([Under("AA")with{Color=new(20,80,160,127),LetterSpacing=1}],new(1,Size:4,After:0));var f=d.Build();Near(5.3,f.Lines.Single().Height);using var r=Open(f.Package);var o=r.GetPage(1).Objects.ToArray();Equal("TextObject,PathObject",string.Join(',',o.Select(x=>x.Kind)));var p=o[1];Near(.2,p.Style!.LineWidth!.Value);Equal("Butt",p.Style.Cap);Equal((byte)127,p.Style.StrokeColor!.Alpha);Equal("20,80,160",string.Join(',',p.Style.StrokeColor.Values!));Near(6.8,p.Boundary!.Value.Width);Near(4.8,p.Path!.Commands[0].Operands[1]);Near(6.8,p.Path.Commands[1].Operands[0]);Near(3.6,r.GetPage(1).TextObjects.Single().Codes[0].Y!.Value);Equal("AA",string.Concat(r.GetPageText(1)));Equal(true,PdfExporter.Build(r).Length>1000);
    }
    private static void Custom()
    {
        var d=Create();d.AddRichParagraph([Under("A",new(-6,.8))],new(1,Size:4,After:0));var f=d.Build();Near(8,f.Lines[0].Height);Near(11.8,f.Lines[0].Baseline);using var r=Open(f.Package);var p=r.GetPage(1).Objects.Single(x=>x.Kind=="PathObject");Near(.8,p.Path!.Commands[0].Operands[1]);Near(.8,p.Style!.LineWidth!.Value);Equal(true,p.Path.Commands[0].Operands[1]-.4>=0);Equal(true,p.Path.Commands[0].Operands[1]+.4<=p.Boundary!.Value.Height);
        var bytes=SyntheticFont.Create();var metric=SyntheticFont.TableOffset(bytes,"hmtx")+4;bytes[metric]=bytes[metric+1]=0;
        FlowDocument Zero(){var z=new FlowDocument(new(50,80,5,5,5,5),new("owned-zero-advance"));z.AddFont("Owned zero-advance",bytes);return z;}
        var zero=Zero();zero.AddRichParagraph([Under("A",new(70,.2))],new(1,Size:4));var zf=zero.Build();Near(4.8,zf.Lines[0].Height);using var zr=Open(zf.Package);Equal(0,zr.GetPage(1).Objects.Count(o=>o.Kind=="PathObject"));
        var tiny=Zero();tiny.AddRichParagraph([Under("A")with{LetterSpacing=double.Epsilon}],new(1,Size:4));using var sentinel=new MemoryStream();sentinel.WriteByte(7);Throws<NotSupportedException>(()=>tiny.Write(sentinel));Equal((byte)7,sentinel.ToArray().Single());
    }
    private static void Wrap()
    {
        var d=Create(new(24.1,60,5,5,5,5));d.AddRichParagraph([Under("AAA"),new("A")],new(1,Size:10,After:0));var f=d.Build();Equal("AA|AA",string.Join('|',f.Lines.Select(l=>l.Text)));using var r=Open(f.Package);var paths=r.GetPage(1).Objects.Where(x=>x.Kind=="PathObject").ToArray();Equal(2,paths.Length);Near(12,paths[0].Boundary!.Value.Width);Near(6,paths[1].Boundary!.Value.Width);Equal("AAAA",string.Concat(r.GetPageText(1)));Equal("TextObject,PathObject,TextObject,PathObject,TextObject",string.Join(',',r.GetPage(1).Objects.Select(x=>x.Kind)));
    }
    private static void Empty()
    {
        var d=Create(limits:new(){MaxDecorations=2});d.AddRichParagraph([Under("A\r"),Under("\n"),Under("B\n")],new(1,Size:4));var f=d.Build();Equal("A\nB\n",string.Concat(f.Lines.Select(l=>l.Text+(l.HardBreak?"\n":""))));using var r=Open(f.Package);Equal(2,r.GetPage(1).Objects.Count(o=>o.Kind=="PathObject"));var empty=Create();empty.AddRichParagraph([Under("",new(100,100))],new(1,Size:4));using var er=Open(empty.Build().Package);Equal(0,er.GetPage(1).Objects.Count());
        var spaces=Create(chinese:true);spaces.AddRichParagraph([Under("   ")],new(1,Size:3));using var sr=Open(spaces.Build().Package);Equal("   ",string.Concat(sr.GetPageText(1)));Equal(1,sr.GetPage(1).Objects.Count(o=>o.Kind=="PathObject"));Equal(true,PageRasterizer.Render(sr,1,200,320).Any(p=>p!=255));
    }
    private static void Atomic()
    {
        foreach(var bad in new[]{new FlowUnderline(double.NaN,.1),new(101,.1),new(-101,.1),new(0,-1),new(0,double.Epsilon),new(0,101),new(0,double.PositiveInfinity)})
        {var d=Create(limits:new(MaxSpans:2,MaxCells:2,MaxBlocks:1,MaxScalars:2));Throws<ArgumentException>(()=>d.AddStyledTable([new[]{Rich(Under("A")),Rich(Under("B",bad))}],[1,1],new(1)));d.AddStyledTable([new[]{Rich(Under("A")),Rich(new FlowSpan("B"))}],[1,1],new(1),repeatHeader:false);Equal(1,d.Build().PageCount);}
        FlowSpan[] source=[Under("A")];var snap=Create();snap.AddRichParagraph(source,new(1));source[0]=new("MISSING");using var a=new MemoryStream();using var b=new MemoryStream();snap.Write(a);snap.Write(b);Equal(true,a.ToArray().SequenceEqual(b.ToArray()));using var read=Open(snap.Build().Package);Equal(1,read.GetPage(1).Objects.Count(o=>o.Kind=="PathObject"));Throws<ArgumentOutOfRangeException>(()=>Create(limits:new(){MaxDecorations=0}));
    }
    private static void Budgets()
    {
        FlowDocument Header(int max){var d=Create(new(40,40,2,2,2,2),new(){MaxDecorations=max});d.AddStyledTable([new[]{Rich(Under("A"),Under("B"))with{MinimumHeight=8}},..Enumerable.Range(0,3).Select(_=>(IReadOnlyList<FlowTableCell>)new[]{new FlowTableCell("A",MinimumHeight:20)})],[1],new(1,Size:4),padding:1);return d;}
        var fail=Header(5);using var target=new MemoryStream();target.WriteByte(7);Throws<InvalidDataException>(()=>fail.Write(target));Equal((byte)7,target.ToArray().Single());var pass=Header(6);var f=pass.Build();Equal(3,f.PageCount);using var r=Open(f.Package);Equal(6,Enumerable.Range(1,3).Sum(i=>r.GetPage(i).Objects.Count(o=>o.Kind=="PathObject"&&o.Style?.LineWidth!=null)));
        var overflow=Create();overflow.AddRichParagraph([Under("A",new(70,.2))],new(1,Size:4));Throws<NotSupportedException>(()=>overflow.Build());var work=Create(limits:new(MaxWork:1));work.AddRichParagraph([Under("A")],new(1));Throws<InvalidDataException>(()=>work.Build());
    }
    private static FlowResult Form(double width)
    {
        var d=Create(new(width,100,8,8,8,8),chinese:true);var second=d.AddFont("Second explicit licensed",Font);var image=new FlowImageAsset(File.ReadAllBytes(Path.Combine(ThirdTests.AssetDirectory,"cell-logo.png")));IReadOnlyList<FlowTableCell>[] rows=[new[]{Rich(new FlowSpan("编"),Under("号")with{Font=second})with{MinimumHeight=12},Rich(Under("内")with{Size=5,Color=new(220,20,30)},new("容",Font:second,Size:3,Color:new(10,150,30))),new FlowTableCell(""){Image=new(image,8,6,FlowAlignment.Center)}},..Enumerable.Range(1,8).Select(i=>(IReadOnlyList<FlowTableCell>)new[]{new FlowTableCell(i.ToString(System.Globalization.CultureInfo.InvariantCulture),VerticalAlignment:FlowVerticalAlignment.Bottom,MinimumHeight:20),Rich(Under("中文")with{Font=second,Size=5,Color=new(220,20,30)},Under("表格自动分页，",new(.8,.2))with{Size=4},Under("内容不能丢失。")with{Size=3,Color=new(10,150,30),LetterSpacing=.1})with{Style=new(1,Size:4,Color:new(10,80,180))},new FlowTableCell(""){Image=new(image,8,6,(FlowAlignment)(i%3)),VerticalAlignment=(FlowVerticalAlignment)(i%3)}})];d.AddStyledTable(rows,[1,3,2],new(1,Size:4),padding:1.5);return d.Build();
    }
    private static void Fixtures()
    {
        var a=Form(120);var b=Form(60);Equal(3,a.PageCount);Equal(4,b.PageCount);foreach(var(name,f)in new[]{("source",a),("narrow",b)}){f.Package.Write(Path.Combine(ThirdTests.AssetDirectory,"underline-table-"+name+".ofd"),overwrite:true);using var r=Open(f.Package);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"underline-table-"+name+".pdf"),PdfExporter.Build(r));Equal(true,r.GetPage(1).Objects.Any(o=>o.Kind=="PathObject"&&o.Style?.Cap=="Butt"));Equal(true,PageRasterizer.Render(r,1,240,200).Any(v=>v!=255));var ed=new Ofdrw.Tool.OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90);using var e=Open(ed.Build());using var m=Open(Ofdrw.Tool.OfdMerger.Build([new(r),new(e)]));Equal(f.PageCount*2+1,m.GetPageCount());}
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Near(double e,double a){if(Math.Abs(e-a)>1e-10)throw new Exception($"Expected {e:R}, actual {a:R}.");}
    private static void Throws<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
