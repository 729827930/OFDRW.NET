using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class ShapedTableTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Table shaping wraps complete ligatures and recomputes line-edge positioning",Wrap),
        ("Table shaping covers whole rows connected row spans and both split modes",Modes),
        ("Shaped Content inherits and overrides scripts preserving source block indices and images",Content),
        ("Table shaping is explicit compatible and rejects rich or unknown scripts atomically",Admission),
        ("Table shaping enforces Unicode font work line and output budgets",Limits),
        ("Chinese shaped table PDF edit merge and repeated headers remain usable",Documents)
    ];
    static byte[] Font(string p)=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures",p));
    static FlowDocument Flow(FlowPage? page=null,FlowLimits? limits=null){var f=new FlowDocument(page??new(70,60,5,8,5,8),new("shaped-table237",Title:"中文型号表格",CreationDate:new(2026,11,5)),limits);f.AddFont("Caller licensed font 1",Font("SinglePosition/mixed.ttf"));f.AddFont("Caller licensed font 2",Font("LayoutFont/OfdrwLayoutCJK-Regular.otf"));return f;}
    static TableTextStyle Latin(double size=4,FlowAlignment align=FlowAlignment.Left)=>new(1,size,Alignment:align){ShapingScript="latn"};
    static TableTextStyle Cjk()=>new(2,4){ShapingScript="hani"};
    static void Yes(bool b){if(!b)throw new Exception("Shaped table assertion failed");}
    static void Near(double a,double b){if(Math.Abs(a-b)>1e-9)throw new Exception($"Expected {a}, actual {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected table shape refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static string Join(IEnumerable<FlowLine> ls)=>string.Concat(ls.Select(l=>l.Text+(l.HardBreak?"\n":"")));
    static FlowResult Build(FlowDocument f,FlowTableCell[][] rows,TableRowFlow mode=TableRowFlow.Whole,bool header=false)=>f.AddStyledTable(rows,[1,1],Latin(),1,header,mode).Build();
    static void Wrap()
    {
        var r=Flow(new(18.5,60,5,5,5,5)).AddStyledTable([[new("AV")]],[1],Latin(10),1,false).Build();Yes(r.Lines.Select(l=>l.Text).SequenceEqual(new[]{"A","V"}));Near(6.4,r.Lines[0].Width);Near(5.6,r.Lines[1].Width);
        var lig=Flow(new(25,80,5,5,5,5)).AddStyledTable([[new("office office AVA")]],[1],Latin(8),1,false).Build();Yes(Join(lig.Lines)=="office office AVA");Yes(lig.Lines.All(l=>!l.Text.EndsWith("f",StringComparison.Ordinal)&&!l.Text.StartsWith("fi",StringComparison.Ordinal)));using var reader=Open(lig.Package);Yes(reader.ReadXmlPart(reader.GetPagePath(1)).Descendants(OfdXml.Namespace+"CGTransform").Any(e=>e.Attribute("CodeCount")?.Value=="3"));
    }
    static void Modes()
    {
        foreach(var mode in Enum.GetValues<TableRowFlow>())
        {var r=Build(Flow(),[[new("AV office"),new("中文",Cjk())]],mode);using var reader=Open(r.Package);Yes(reader.ReadXmlPart(reader.GetPagePath(1)).Descendants(OfdXml.Namespace+"CGTransform").Any());_=PdfExporter.Build(reader);}
        var spanning=Build(Flow(),[[new("office"){RowSpan=2},new("AV")],[new("Toto")]]);Yes(spanning.PageCount==1&&spanning.Lines.Count==3);
        var text=string.Join('\n',Enumerable.Repeat("AV office",16));foreach(var mode in new[]{TableRowFlow.SplitOversizedText,TableRowFlow.SplitOversizedContent}){var r=Build(Flow(),[[new("中文",Cjk()){ColumnSpan=2}],[new(text),new("中文",Cjk())]],mode,true);Yes(r.PageCount>1&&Join(r.Lines.Where(l=>l.Row==1&&l.Column==0))==text);}
    }
    static void Content()
    {
        var a=new FlowImageAsset(PngEncoder.EncodeRgb(1,1,[40,80,120]));var r=Build(Flow(),[[new(""){Content=[new(Text:"AV\r\n\rA\n",After:2),new(Image:new(a,5,5)),new(Text:"中文",Style:Cjk()),new(Spans:[new("AV")],Style:new(1,4))]},new("office")]],TableRowFlow.SplitOversizedContent);Yes(Join(r.Lines.Where(l=>l.Column==0&&l.ContentIndex==0))=="AV\n\nA\n");Yes(r.Lines.Single(l=>l.ContentIndex==2).Text=="中文");using var reader=Open(r.Package);_=PdfExporter.Build(reader);
        var u=Flow();var font=u.AddFont("Owned UVS",Font("VariationCmap/variation.ttf"));const string text="一\U000E0101二\U000E0100";var uv=Build(u,[[new(text,new(font,4){ShapingScript="hani"}){ColumnSpan=2}]]);Yes(Join(uv.Lines)==text);
        foreach(var align in Enum.GetValues<FlowAlignment>()){var x=Build(Flow(),[[new("AV",Latin(4,align)){ColumnSpan=2}]]).Lines.Single();Yes(x.X>=6&&x.X+x.Width<=64+1e-9);}
    }
    static void Admission()
    {
        FlowTableCell[][] rows=[[new("office"),new("AV")]];var a=Flow().AddStyledTable(rows,[1,1],new(1,4),1,false).Build();var b=Flow().AddStyledTable(rows,[1,1],new(1,4){ShapingScript=null},1,false).Build();Yes(Bytes(a.Package).SequenceEqual(Bytes(b.Package)));
        var old=new TableTextStyle(1,4,1.2,FlowAlignment.Left);var(font,size,spacing,align)=old;Yes(font==1&&size==4&&spacing==1.2&&align==FlowAlignment.Left);
        foreach(var cell in new[]{new FlowTableCell(""){Spans=[new("AV")]},new FlowTableCell(""){Content=[new(Spans:[new("AV")])]},new FlowTableCell("AV",new(1){ShapingScript="arab"})})
        {var f=Flow(limits:new(MaxBlocks:1));Refuse(()=>Build(f,[[cell,new("V")]]));f.AddParagraph("AV",new(1));Yes(f.Build().PageCount==1);}
    }
    static void Limits()
    {
        foreach(var t in new[]{"A\u0301","\u0627","\t","\uD800","A\uFE00",new string('A',16385)})Refuse(()=>Build(Flow(),[[new(t),new("V")]]));
        foreach(var limit in new[]{new FlowLimits(MaxWork:1),new FlowLimits(MaxScalars:2),new FlowLimits(MaxOutputGlyphs:1),new FlowLimits(MaxGlyphs:1),new FlowLimits(MaxOutlineCommands:1),new FlowLimits(MaxLines:1),new FlowLimits(MaxTextObjects:1)})Refuse(()=>Build(Flow(limits:limit),[[new("AV office"),new("Toto")]]));
        using var target=new MemoryStream();target.Write("sentinel"u8);Refuse(()=>Flow(new(11,40,5,5,5,5)).AddStyledTable([[new("ffi")]],[1],Latin(8),0,false).Write(target));Yes(target.ToArray().SequenceEqual("sentinel"u8.ToArray()));
    }
    static void Documents()
    {
        var f=Flow();f.SetHeaderFooter(new("中文表单",2,3),new("{page}/{pages}",2,3));var latin=string.Join('\n',Enumerable.Repeat("AV office",8));var chinese=string.Join('\n',Enumerable.Repeat("中文表单",9));FlowTableCell[][] rows=[[new("项目",Cjk()),new("说明",Cjk())],[new("",VerticalAlignment:FlowVerticalAlignment.Top){Content=[new(Text:latin,After:2),new(Text:"Toto AV",Style:Latin(5,FlowAlignment.Right))]},new(chinese,Cjk(),FlowVerticalAlignment.Top)],[new("结束",Cjk()){ColumnSpan=2}]];var r=Build(f,rows,TableRowFlow.SplitOversizedContent,true);Yes(r.PageCount>=2);var dir=Path.Combine(ThirdTests.AssetDirectory,"shaped-table");Directory.CreateDirectory(dir);r.Package.Write(Path.Combine(dir,"source.ofd"),true);File.WriteAllText(Path.Combine(dir,"flow.json"),JsonSerializer.Serialize(new{r.PageCount,r.Lines,r.TableFragments,r.PageTexts}));
        object CStyle()=>new{font=2,size=4,shapingScript="hani"};object[][] planRows=[[new{text="项目",style=CStyle()},new{text="说明",style=CStyle()}],[new{text="",verticalAlignment="top",content=new object[]{new{text=latin,after=2},new{text="Toto AV",style=new{font=1,size=5,alignment="right",shapingScript="latn"}}}},new{text=chinese,style=CStyle(),verticalAlignment="top"}],[new{text="结束",style=CStyle(),columnSpan=2}]];
        File.WriteAllText(Path.Combine(dir,"plan.json"),JsonSerializer.Serialize(new{rows=planRows,columnWeights=new[]{1,1},style=new{font=1,size=4,shapingScript="latn"},page=new{width=70,height=60,left=5,top=8,right=5,bottom=8},padding=1,repeatHeader=true,rowFlow="splitOversizedContent",info=new{docId="shaped-table237",title="中文型号表格",creationDate="2026-11-05"},header=new{text="中文表单",font=2,size=3},footer=new{text="{page}/{pages}",font=2,size=3}}));
        using var reader=Open(r.Package);File.WriteAllBytes(Path.Combine(dir,"source.pdf"),PdfExporter.Build(reader));var edited=new OfdEditor(reader,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er,Pages:[1]),new(reader,Pages:[r.PageCount])]);merged.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(merged);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr));
    }
}
