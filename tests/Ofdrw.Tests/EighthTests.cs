using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Converter;

internal static class EighthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("automatic metric-based word fallback wraps and paginates without coordinates",Wrap),
        ("real Chinese prose reflows as available page width changes",Chinese),
        ("hard line breaks blank and trailing lines preserve source positions",HardBreaks),
        ("first-line indent applies once across continuation pages",Indent),
        ("Chinese opening closing punctuation and NBSP are never broken illegally",Punctuation),
        ("font ink overhang is included without clipping measured advances",Ink),
        ("automatic images retain aspect ratio fit a fresh body and clone bytes",Images),
        ("multiline table rows paginate with repeated headers and continue flow",Tables),
        ("tables without headers can break between their first two rows",NoHeader),
        ("unfit glyph line image geometry and header-row pairs fail before output",Overflow),
        ("flow rejects unsupported scripts controls malformed UTF16 and missing glyphs",Unicode),
        ("layout source and emitted limits include repeated table headers",Limits),
        ("flow builds deterministically with caller-owned streams and protected files",Output),
        ("flow input snapshots and failed table additions preserve usable state",Snapshots)
    ];
    private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","LayoutFont","OfdrwLayoutCJK-Regular.otf"));
    private static FlowDocument Create(FlowPage? page=null,FlowLimits? limits=null,bool chinese=false)
    {
        var d=new FlowDocument(page??new(50,60,4,4,4,4),new("0123456789ab8def8abc0123456789ab"),limits);d.AddFont("Licensed test",chinese?Font:SyntheticFont.Create());return d;
    }
    private static OfdReader Open(FlowResult result){using var m=new MemoryStream();result.Package.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static void Wrap()
    {
        var d=Create(new(20.1,40,4,4,4,4));d.AddParagraph("AAAAA",new(1,Size:10,After:0));var r=d.Build();Equal(2,r.PageCount);Equal("AA|AA|A",string.Join('|',r.Lines.Select(l=>l.Text)));Equal("1,1,2",string.Join(',',r.Lines.Select(l=>l.Page)));Equal(13d,r.Lines[0].Baseline);
        using var reader=Open(r);Equal(2,reader.GetPageCount());Equal("AAAAA",string.Concat(Enumerable.Range(1,2).SelectMany(p=>reader.GetPageText(p))));Equal(true,PdfExporter.Build(reader).Length>100);
    }
    private static void Chinese()
    {
        var text=string.Concat(Enumerable.Repeat("这是一段用于验证自动排版的中文。程序根据字体的实际宽度决定换行。",8));
        FlowResult Layout(double width){var d=Create(new(width,80,5,5,5,5),chinese:true);d.AddParagraph(text,new(1));return d.Build();}
        var narrow=Layout(55);var wide=Layout(100);Equal(true,narrow.PageCount>wide.PageCount);Equal(true,narrow.Lines.Count>wide.Lines.Count);Equal(text,string.Concat(narrow.Lines.Select(l=>l.Text)));Equal(true,narrow.Lines.All(l=>l.X>=5&&l.Y>=5&&l.Baseline<75));
        narrow.Package.Write(Path.Combine(ThirdTests.AssetDirectory,"flow-chinese.ofd"),overwrite:true);using var reader=Open(narrow);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"flow-chinese.pdf"),PdfExporter.Build(reader));
    }
    private static void HardBreaks()
    {
        var d=Create();const string text="A\n\nB\n";d.AddParagraph(text,new(1));var r=d.Build();Equal(4,r.Lines.Count);Equal(text,string.Concat(r.Lines.Select(l=>l.Text+(l.HardBreak?"\n":""))));Equal("0,2,3,5",string.Join(',',r.Lines.Select(l=>l.SourceStart)));Equal("1,0,1,0",string.Join(',',r.Lines.Select(l=>l.SourceLength)));
    }
    private static void Indent()
    {
        var d=Create(new(33,33,4,4,4,4));d.AddParagraph(new string('A',14),new(1,Size:10,FirstLineIndent:10,After:0));var r=d.Build();Equal(14d,r.Lines[0].X);Equal(true,r.Lines.Skip(1).All(l=>l.X==4));Equal(true,r.PageCount>1);
    }
    private static void Punctuation()
    {
        var d=Create(new(29,80,4,4,4,4),chinese:true);d.AddParagraph("中文（测试），你好。中文【测试】！",new(1,Size:5));var lines=d.Build().Lines;Equal(true,lines.All(l=>l.Text.Length==0||!"，。！）】".Contains(l.Text[0])&&!"（【".Contains(l.Text[^1])));
        var no=Create(new(15,40,4,4,4,4),chinese:true);no.AddParagraph("中\u00a0文",new(1,Size:5));Throws<NotSupportedException>(()=>no.Build());
        var fullwidth=Create(new(34,70,8,8,8,8),chinese:true);fullwidth.AddParagraph("中文．中文．中文．",new(1));Equal(true,fullwidth.Build().Lines.All(l=>!l.Text.StartsWith('．')));
    }
    private static void Ink()
    {
        var d=Create();d.AddParagraph("B",new(1,Size:10));var r=d.Build();Equal(true,r.Lines[0].X>4);using var reader=Open(r);var t=reader.GetPage(1).TextObjects.Single();Equal(0.1,t.Codes.Single().X!.Value);
    }
    private static void Images()
    {
        var bytes=PngEncoder.EncodeRgb(2,1,[255,0,0,0,255,0]);var d=Create(new(50,30,5,5,5,5));d.AddImage(bytes,width:100);bytes[0]=0;var r=d.Build();using var reader=Open(r);var image=reader.GetPage(1).Objects.Single();Equal(new Box(5,5,40,20),image.Boundary!.Value);Equal(true,PdfExporter.Build(reader).Length>100);
    }
    private static void Tables()
    {
        var d=Create(new(34,20,2,2,2,2));IReadOnlyList<string>[] rows=[new[]{"AB"},new[]{"AAAA"},new[]{"BBBB"},new[]{"AAAA"}];d.AddTable(rows,[1],new(1,Size:4),padding:1);d.AddParagraph("A",new(1,Size:4));var r=d.Build();Equal(4,r.PageCount);Equal(3,r.Lines.Count(l=>l.Header));Equal(3,r.Lines.Where(l=>!l.Header&&l.Row>=0).Count());using var reader=Open(r);Equal(true,reader.GetPage(1).Objects.Any(o=>o.Kind=="PathObject"));Equal(true,PdfExporter.Build(reader).Length>100);
        r.Package.Write(Path.Combine(ThirdTests.AssetDirectory,"flow-table.ofd"),overwrite:true);
        var flush=Create(new(20,10,2,2,2,2));flush.AddTable([new[]{"A"}],[1],new(1,Size:4),padding:0,repeatHeader:false);using var fr=Open(flush.Build());var pixels=Ofdrw.Graphics.PageRasterizer.Render(fr,1,200,100);Equal((byte)0,pixels[(40*200+21)*3]); // Text remains above the grid at zero padding.
    }
    private static void NoHeader()
    {
        var d=Create(new(34,17,2,2,2,2));d.AddTable([new[]{"AA"},new[]{"BB"}],[1],new(1,Size:6),padding:1,repeatHeader:false);Equal(2,d.Build().PageCount);
    }
    private static void Overflow()
    {
        var glyph=Create(new(9,30,4,4,4,4));glyph.AddParagraph("A",new(1,Size:10));Throws<NotSupportedException>(()=>glyph.Build());
        var line=Create(new(30,10,4,4,4,4));line.AddParagraph("A",new(1,Size:10));using var output=new MemoryStream();output.Write([7]);Throws<NotSupportedException>(()=>line.Write(output));Equal((byte)7,output.ToArray().Single());
        var table=Create(new(34,12,2,2,2,2));table.AddTable([new[]{"A"},new[]{"B"}],[1],new(1,Size:4),padding:1);Throws<NotSupportedException>(()=>table.Build());
        Throws<ArgumentException>(()=>Create(new(20,20,10,4,10,4)));
    }
    private static void Unicode()
    {
        foreach(var text in new[]{"A\u0301","\u0627","\t","\U0001f600"}){var d=Create();d.AddParagraph(text,new(1));Throws<NotSupportedException>(()=>d.Build());}
        var invalid=Create();invalid.AddParagraph("\ud800",new(1));Throws<ArgumentException>(()=>invalid.Build());var missing=Create();missing.AddParagraph("世",new(1));Throws<NotSupportedException>(()=>missing.Build());
        foreach(var text in new[]{"ｶﾞ","ﾡﾾ"}){var d=Create(chinese:true);d.AddParagraph(text,new(1));Throws<NotSupportedException>(()=>d.Build());}
    }
    private static void Limits()
    {
        foreach(var limit in new[]{new FlowLimits(MaxScalars:1),new(MaxPages:1),new(MaxLines:1),new(MaxOutputGlyphs:1),new(MaxWork:1),new(MaxGlyphs:1),new(MaxOutlineCommands:1)})
        {
            var d=Create(new(20.1,20,4,4,4,4),limit);Throws<InvalidDataException>(()=>{d.AddParagraph("ABABA",new(1,Size:10));d.Build();});
        }
        var blocks=Create(limits:new(MaxBlocks:1));blocks.AddParagraph("A",new(1));Throws<InvalidDataException>(()=>blocks.AddParagraph("A",new(1)));
        var cells=Create(limits:new(MaxCells:1));Throws<InvalidDataException>(()=>cells.AddTable([new[]{"A","B"}],[1,1],new(1)));
        var pictures=Create(limits:new(MaxImages:1));var png=PngEncoder.EncodeRgb(1,1,[0,0,0]);pictures.AddImage(png);Throws<InvalidDataException>(()=>pictures.AddImage(png));
        var repeat=Create(new(34,20,2,2,2,2),new(MaxOutputGlyphs:6));repeat.AddTable([new[]{"AB"},new[]{"A"},new[]{"B"},new[]{"A"}],[1],new(1,Size:4),padding:1);Throws<InvalidDataException>(()=>repeat.Build());
    }
    private static void Output()
    {
        var d=Create();d.AddParagraph("AB中",new(1));using var a=new MemoryStream();using var b=new MemoryStream();d.Write(a);d.Write(b);Equal(true,a.CanWrite);Equal(true,a.ToArray().SequenceEqual(b.ToArray()));var path=Path.Combine(ThirdTests.AssetDirectory,"flow-protected.ofd");File.WriteAllBytes(path,[8]);Throws<IOException>(()=>d.Write(path));Equal((byte)8,File.ReadAllBytes(path).Single());
    }
    private static void Snapshots()
    {
        var d=Create(limits:new(MaxScalars:4));string[] row=["A","B"];IReadOnlyList<string>[] rows=[row];double[] weights=[1,1];d.AddTable(rows,weights,new(1,Size:2),repeatHeader:false);row[0]="Unknown";weights[0]=0;Equal("AB",string.Concat(d.Build().Lines.Select(l=>l.Text)));
        Throws<ArgumentException>(()=>d.AddTable([new[]{"A"}],[1,1],new(1)));d.AddParagraph("A",new(1));Equal("ABA",string.Concat(d.Build().Lines.Select(l=>l.Text)));
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
