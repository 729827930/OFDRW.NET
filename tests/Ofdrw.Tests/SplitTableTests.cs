using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class SplitTableTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Oversized text rows split into bounded fragments without losing source or repeating short cells",LongRows),
        ("Split tables keep small rows whole repeat headers and continue after preceding content",Pagination),
        ("Split table rich spans Unicode variations and column spans retain source and style",RichAndSpans),
        ("Default unsplit output remains byte-identical and split subset refusal is atomic",Compatibility),
        ("Split table empty cells terminal breaks oversized lines and cumulative budgets are bounded",Limits),
        ("Chinese long-cell table converts rotates and merges with repeated headers and page bands",Documents)
    ];
    static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static FlowDocument Flow(FlowPage? page=null,FlowLimits? limits=null){var f=new FlowDocument(page??new(70,60,5,8,5,8),new("split-table232",Title:"中文表格分页",CreationDate:new(2026,11,5)),limits);f.AddFont("Caller licensed font 1",Font());return f;}
    static void Yes(bool b){if(!b)throw new Exception("Split table assertion failed");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected split table refusal");}
    static string Join(IEnumerable<FlowLine> lines)=>string.Concat(lines.Select(l=>l.Text+(l.HardBreak?"\n":"")));
    static byte[] Bytes(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static FlowTableCell[][] Rows()=>[[new("项目"),new("说明")],[new(string.Join('\n',Enumerable.Repeat("中文测试",19)),VerticalAlignment:FlowVerticalAlignment.Top),new("项目",VerticalAlignment:FlowVerticalAlignment.Bottom)],[new("结束"),new("中文表单")],[new(string.Join('\n',Enumerable.Repeat("表格说明",12))){ColumnSpan=2}]];
    static FlowResult Build(FlowDocument f,FlowTableCell[][] rows,bool header=true)=>f.AddStyledTable(rows,[1,2],new(1,4),1,header,TableRowFlow.SplitOversizedText).Build();
    static void LongRows()
    {
        var rows=Rows();var r=Build(Flow(),rows);Yes(r.PageCount>=5);Yes(r.TableFragments!=null&&r.TableFragments.Any(f=>f.ContinuesNext));
        for(var row=1;row<rows.Length;row++)for(var c=0;c<rows[row].Length;c++)Yes(Join(r.Lines.Where(l=>l.Row==row&&l.Column==c))==rows[row][c].Text);
        Yes(r.Lines.Count(l=>l.Row==1&&l.Column==1)==1);
        foreach(var frag in r.TableFragments!){Yes(frag.Boundary.Y>=8&&frag.Boundary.Y+frag.Boundary.Height<=52+1e-9);if(frag.ContinuedFromPrevious)Yes(frag.Row==1||frag.Row==3);}
        using var reader=Open(r.Package);_=PdfExporter.Build(reader);
    }
    static void Pagination()
    {
        var f=Flow();f.AddParagraph("表前文字",new(1,4,After:32));var r=Build(f,Rows());Yes(r.Lines.First(l=>l.Row==0&&l.Header).Page>r.Lines.First().Page);
        Yes(r.Lines.Where(l=>l.Row==2).Select(l=>l.Page).Distinct().Count()==1);foreach(var page in r.TableFragments!.Select(x=>x.Page).Distinct())Yes(r.TableFragments!.Any(x=>x.Page==page&&x.Header));
        var noHeader=Build(Flow(),Rows(),false);Yes(noHeader.TableFragments!.All(x=>!x.Header));Yes(Join(noHeader.Lines.Where(l=>l.Row==0&&l.Column==0))=="项目");
        var one=Build(Flow(),[[new("表头"),new("中文")]]);Yes(one.PageCount==1&&one.TableFragments!.Count==1);
    }
    static void RichAndSpans()
    {
        var f=Flow();var uv=f.AddFont("Owned UVS",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/VariationCmap/variation.ttf")));var text=string.Join('\n',Enumerable.Repeat("一\U000E0101二\U000E0100",20));
        FlowTableCell[][] rows=[[new("表头"){ColumnSpan=2}],[new(""){Spans=[new(text,Font:uv,Size:4){UnicodeVariations=true}],ColumnSpan=2}]];var r=Build(f,rows);Yes(r.PageCount>1&&Join(r.Lines.Where(l=>l.Row==1))==text);Yes(r.Lines.Where(l=>l.Row==1).All(l=>l.Column==0));using var reader=Open(r.Package);_=PdfExporter.Build(reader);Yes(reader.GetPage(1).TextObjects.Count()>1);
        var wrapped=string.Concat(Enumerable.Repeat("中文测试",70));var mixed=Flow().AddStyledTable([[new("表头"){ColumnSpan=2}],[new(""){Spans=[new(wrapped,Size:4){Underline=new()},new("\n中文",Size:7)]},new("测试",new(1,6,Alignment:FlowAlignment.Right),FlowVerticalAlignment.Center)]],[1,2],new(1,4),1,true,TableRowFlow.SplitOversizedText).Build();
        Yes(mixed.PageCount>1&&Join(mixed.Lines.Where(l=>l.Row==1&&l.Column==0))==wrapped+"\n中文");Yes(mixed.Lines.Where(l=>l.Row==1&&l.Column==0).Select(l=>l.Height).Distinct().Count()>1);using var mr=Open(mixed.Package);_=PdfExporter.Build(mr);

    }
    static void Compatibility()
    {
        FlowTableCell[][] small=[[new("头"),new("列")],[new("中文"),new("测试")]];var a=Flow().AddStyledTable(small,[1,2],new(1,4),1,true).Build();var b=Flow().AddStyledTable(small,[1,2],new(1,4),1,true,TableRowFlow.Whole).Build();var c=Build(Flow(),small);Yes(Bytes(a.Package).SequenceEqual(Bytes(b.Package))&&Bytes(a.Package).SequenceEqual(Bytes(c.Package)));Yes(a.TableFragments==null&&c.TableFragments!.Count==2);
        Yes(Flow().AddStyledTable(small,[1,2],new(1,4),0).Build().PageCount==1);
        Refuse(()=>Flow().AddStyledTable(Rows(),[1,2],new(1,4),1,true).Build());
        var f=Flow(limits:new(MaxBlocks:1));Refuse(()=>f.AddStyledTable([[new("x"){RowSpan=2},new("y")],[new("z")]], [1,2],new(1),1.5,true,TableRowFlow.SplitOversizedText));f.AddParagraph("中文",new(1));Yes(f.Build().PageCount==1);
        foreach(var cell in new[]{new FlowTableCell("x",MinimumHeight:1),new FlowTableCell(""){Content=[new(Text:"x")]},new FlowTableCell(""){Image=new(new(Ofdrw.Writer.PngEncoder.EncodeRgb(1,1,[0,0,0])),1,1)}})Refuse(()=>Flow().AddStyledTable([[cell]],[1],new(1),1.5,true,TableRowFlow.SplitOversizedText));
        Refuse(()=>Flow().AddStyledTable(small,[1,2],new(1),1.5,true,(TableRowFlow)42));
    }
    static void Limits()
    {
        var r=Build(Flow(),[[new(""),new("")],[new("A\n\n"),new("")]],false);Yes(Join(r.Lines.Where(l=>l.Row==1&&l.Column==0))=="A\n\n");
        Refuse(()=>Build(Flow(new(70,20,5,8,5,8)),Rows()));
        foreach(var l in new[]{new FlowLimits(MaxPages:1),new FlowLimits(MaxLines:3),new FlowLimits(MaxOutputGlyphs:4),new FlowLimits(MaxWork:4),new FlowLimits(MaxTextObjects:2)})Refuse(()=>Build(Flow(limits:l),Rows()));
        // Decorations count underlines, not table grid paths; both contracts remain explicit.
        Yes(Build(Flow(limits:new(){MaxDecorations=2}),Rows()).PageCount>1);
        Refuse(()=>Build(Flow(limits:new(){MaxDecorations=2}),[[new("头"),new("列")],[new(""){Spans=[new("中文\n测试\n表格"){Underline=new()}]},new("")]]));
        Refuse(()=>Build(Flow(),[[new("A\u0301"),new("bad")]]));using var target=new MemoryStream();target.Write("sentinel"u8);Refuse(()=>Flow(new(70,20,5,8,5,8)).AddStyledTable(Rows(),[1,2],new(1,4),1.5,true,TableRowFlow.SplitOversizedText).Write(target));Yes(target.ToArray().SequenceEqual("sentinel"u8.ToArray()));
    }
    static void Documents()
    {
        var f=Flow();f.SetHeaderFooter(new("中文表格",1,3),new("{page}/{pages}",1,3));var rows=Rows();var r=Build(f,rows);var dir=Path.Combine(ThirdTests.AssetDirectory,"split-table");Directory.CreateDirectory(dir);r.Package.Write(Path.Combine(dir,"source.ofd"),true);File.WriteAllText(Path.Combine(dir,"flow.json"),JsonSerializer.Serialize(new{r.PageCount,r.Lines,r.TableFragments,r.PageTexts,Rows=rows.Select(row=>row.Select(c=>c.Text))}));
        var plan=new{rows=rows.Select(row=>row.Select(c=>new{text=c.Text,columnSpan=c.ColumnSpan,verticalAlignment=c.VerticalAlignment.ToString().ToLowerInvariant()})),columnWeights=new[]{1,2},style=new{font=1,size=4},page=new{width=70,height=60,left=5,top=8,right=5,bottom=8},padding=1,repeatHeader=true,rowFlow="splitOversizedText",info=new{docId="split-table232",title="中文表格分页",creationDate="2026-11-05"},header=new{text="中文表格",font=1,size=3},footer=new{text="{page}/{pages}",font=1,size=3}};
        File.WriteAllText(Path.Combine(dir,"plan.json"),JsonSerializer.Serialize(plan));using var reader=Open(r.Package);File.WriteAllBytes(Path.Combine(dir,"source.pdf"),PdfExporter.Build(reader));var edited=new OfdEditor(reader,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er,Pages:[1]),new(reader,Pages:[r.PageCount])]);merged.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(merged);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr));
    }
}
