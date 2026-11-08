using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Layout;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class HeaderRowSpanTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Merged header RowSpan validates only inside the leading header band",Bounds),
        ("Two-row merged header repeats once per page and preserves flow row indices",Repeat),
        ("Merged header content and MinimumHeight fit without clipping",Fits),
        ("Rich and image header spans combine with column spans",Kinds),
        ("Merged header rows survive PDF rotate and merge",Pipeline),
        ("Existing non-spanning header output remains deterministic",Legacy),
        ("Chinese merged-header samples emit OFD PDF SVG and native controls",Samples)
    ];
    static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static FlowDocument New(FlowLimits? limits=null){var f=new FlowDocument(new(70,55,5,5,5,5),new("header-span258",Title:"中文表单",CreationDate:new(2026,11,12)),limits);f.AddFont("OFL",Font());return f;}
    static void Yes(bool value){if(!value)throw new Exception("Header RowSpan assertion failed");}
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected header RowSpan refusal");}
    static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    static IReadOnlyList<IReadOnlyList<FlowTableCell>> Merged(int bodyRows=12)
    {
        var first=new FlowTableCell[]{new FlowTableCell("中文表单"){ColumnSpan=2,RowSpan=2}};
        var rows=new List<IReadOnlyList<FlowTableCell>>{first,Array.Empty<FlowTableCell>()};
        for(var i=0;i<bodyRows;i++)rows.Add([new FlowTableCell("中文"),new FlowTableCell("表单")]);
        return rows;
    }
    static void Bounds()
    {
        var valid=Merged(4).Select(r=>r.ToArray()).ToArray();
        Yes(New().AddStyledTableWithHeaders(valid,[1,1],new(1,4),2).Build().PageCount>=1);
        var crossing=Merged(4).Select(r=>r.ToArray()).ToArray();crossing[1]=[new FlowTableCell("中文"){RowSpan=2},new FlowTableCell("表单")];
        Refuse(()=>New().AddStyledTableWithHeaders(crossing,[1,1],new(1),2));
        var overlap=Merged(4).Select(r=>r.ToArray()).ToArray();overlap[1]=[new FlowTableCell("中文"),new FlowTableCell("表单")];
        Refuse(()=>New().AddStyledTableWithHeaders(overlap,[1,1],new(1),2));
        foreach(var mode in new[]{TableRowFlow.SplitOversizedText,TableRowFlow.SplitOversizedContent})
            Refuse(()=>New().AddStyledTableWithHeaders(valid,[1,1],new(1),2,rowFlow:mode));
        var noHeader=Merged(4).Skip(2).Select(r=>r.ToArray()).ToArray();noHeader[0]=[new FlowTableCell("中文"){RowSpan=2},new FlowTableCell("表单")];noHeader[1]=[new FlowTableCell("中文")];
        Yes(New().AddStyledTableWithHeaders(noHeader,[1,1],new(1,4),0).Build().PageCount>=1);
        var over=Merged(4).Select(r=>r.ToArray()).ToArray();over[0]=[new FlowTableCell("中文"){ColumnSpan=2,RowSpan=17}];
        Refuse(()=>New().AddStyledTableWithHeaders(over,[1,1],new(1),2));
    }
    static void Repeat()
    {
        var result=New().AddStyledTableWithHeaders(Merged(),[1,1],new(1,4),2).Build();
        Yes(result.PageCount>=2);
        var spanning=result.Lines.Where(l=>l.Text=="中文表单").ToArray();
        Eq(result.PageCount,spanning.Length);
        Yes(spanning.All(l=>l.Header&&l.Row==0));
        foreach(var page in result.Lines.GroupBy(l=>l.Page))
        {
            var lines=page.ToArray();
            Yes(lines.Where(l=>l.Header).All(l=>l.Row<2));
            Yes(lines.Where(l=>!l.Header).All(l=>l.Row>=2));
            Yes(lines.TakeWhile(l=>l.Header).Count()==lines.Count(l=>l.Header));
        }
        Yes(Enumerable.Range(2,12).SequenceEqual(result.Lines.Where(l=>!l.Header).Select(l=>l.Row).Distinct().Order()));
    }
    static void Fits()
    {
        var rows=Merged(6).Select(r=>r.ToArray()).ToArray();
        rows[0]=[new FlowTableCell(""){ColumnSpan=2,RowSpan=2,MinimumHeight=20,Content=[new(Text:"中文表单"),new(Text:"表单中文")]}];
        var result=New().AddStyledTableWithHeaders(rows,[1,1],new(1,4),2).Build();
        Eq(result.PageCount,result.Lines.Count(l=>l.Text=="中文表单"));
        Yes(result.Lines.Where(l=>l.Text=="中文表单").All(l=>l.Header&&l.Row==0));
        var tooTall=Merged(6).Select(r=>r.ToArray()).ToArray();tooTall[0]=[new FlowTableCell("中文"){ColumnSpan=2,RowSpan=2,MinimumHeight=500}];
        Refuse(()=>New().AddStyledTableWithHeaders(tooTall,[1,1],new(1),2).Build());
    }
    static void Kinds()
    {
        var rich=Merged(4).Select(r=>r.ToArray()).ToArray();
        rich[0]=[new FlowTableCell(""){ColumnSpan=2,RowSpan=2,Spans=[new FlowSpan("中文表单")]}];
        var richResult=New().AddStyledTableWithHeaders(rich,[1,1],new(1,4),2).Build();
        Yes(richResult.Lines.Any(l=>l.Text=="中文表单"&&l.Header));
        var image=new FlowCellImage(new FlowImageAsset(PngEncoder.EncodeRgb(2,1,[255,0,0,0,0,255])),16,4);
        var withImage=Merged(4).Select(r=>r.ToArray()).ToArray();
        withImage[0]=[new FlowTableCell(""){ColumnSpan=2,RowSpan=2,Image=image}];
        var imageResult=New().AddStyledTableWithHeaders(withImage,[1,1],new(1,4),2).Build();
        using var reader=Open(imageResult.Package);
        Eq(true,PdfExporter.Build(reader).Length>1000);
        Eq(true,SvgPageExporter.Build(reader,1).Length>1000);
        _=Ofdrw.Graphics.PageRasterizer.Render(reader,1,200,160);
    }
    static void Pipeline()
    {
        var result=New().AddStyledTableWithHeaders(Merged(8),[1,1],new(1,4),2).Build();
        using var reader=Open(result.Package);
        var pdf=PdfExporter.Build(reader);Eq(true,pdf.Length>1000);
        using var edited=Open(new OfdEditor(reader,modificationDate:new(2026,11,12)).RotatePage(1,90).DuplicatePage(1,result.PageCount+1).Build());
        Eq(result.PageCount+1,edited.GetPageCount());Eq(true,PdfExporter.Build(edited).Length>1000);
        using var merged=Open(OfdMerger.Build([new(edited),new(reader,Pages:[1])]));
        Eq(result.PageCount+2,merged.GetPageCount());Eq(true,PdfExporter.Build(merged).Length>1000);
        Eq(true,Encoding.Latin1.GetString(pdf).Contains("/Subtype /Link",StringComparison.Ordinal)==false);
    }
    static void Legacy()
    {
        static IReadOnlyList<IReadOnlyList<FlowTableCell>> Plain()=>Enumerable.Range(0,10).Select(i=>(IReadOnlyList<FlowTableCell>)new[]{new FlowTableCell("中文"),new FlowTableCell("表单")}).ToArray();
        var a=New().AddStyledTableWithHeaders(Plain(),[1,1],new(1,4),2).Build();
        var b=New().AddStyledTableWithHeaders(Plain(),[1,1],new(1,4),2).Build();
        Yes(Bytes(a.Package).SequenceEqual(Bytes(b.Package)));
        foreach(var page in a.Lines.GroupBy(l=>l.Page))Yes(page.Where(l=>l.Header).Select(l=>l.Row).Distinct().SequenceEqual(new[]{0,1}));
        var once=New().AddStyledTableWithHeaders(Plain(),[1,1],new(1,4),2).Build();
        Yes(once.Lines.Where(l=>l.Header).All(l=>l.Row<2));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"header-rowspan");Directory.CreateDirectory(folder);
        var rows=Merged(16).Select(r=>r.ToArray()).ToArray();
        rows[0]=[new FlowTableCell(""){ColumnSpan=2,RowSpan=2,Content=[new(Text:"中文表单"),new(Text:"中文表单")]}];
        var result=New().AddStyledTableWithHeaders(rows,[1,1],new(1,4),2).Build();
        result.Package.Write(Path.Combine(folder,"source.ofd"),true);
        using var reader=Open(result.Package);
        File.WriteAllBytes(Path.Combine(folder,"source.pdf"),PdfExporter.Build(reader));
        for(var page=1;page<=result.PageCount;page++)File.WriteAllBytes(Path.Combine(folder,$"page-{page}.svg"),SvgPageExporter.Build(reader,page,new(PixelsPerMillimeter:2)));
        File.WriteAllBytes(Path.Combine(folder,"page-1.png"),PngEncoder.EncodeRgb(200,160,Ofdrw.Graphics.PageRasterizer.Render(reader,1,200,160)));
        File.WriteAllText(Path.Combine(folder,"flow.json"),JsonSerializer.Serialize(new{result.PageCount,result.Lines}));
    }
}
