using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class SplitContentTableTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Mixed cell streams split complete lines and whole images retaining block-local source indices",Mixed),
        ("Mixed split small rows preserve whole output and text mode refusal",Compatibility),
        ("Mixed split trailing spacing empty blocks image-only cells and column spans",Spacing),
        ("Mixed split repeated image headers and page/image/work budgets are bounded",Budgets),
        ("Mixed split rejects unsupported geometry Unicode and atomic output failures",Failures),
        ("Chinese mixed long table roundtrips PDF edit rotation and selected page merge",Documents)
    ];
    static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static byte[] Pixels()=>PngEncoder.EncodeRgb(2,2,[255,0,0,0,255,0,0,0,255,255,255,255]);
    static FlowImageAsset Asset()=>new(Pixels());
    static FlowDocument Flow(FlowLimits? limits=null){var f=new FlowDocument(new(70,60,5,8,5,8),new("split-content236",Title:"中文图文表格",CreationDate:new(2026,11,5)),limits);f.AddFont("Caller licensed font 1",Font());return f;}
    static void Yes(bool b){if(!b)throw new Exception("Split content assertion failed");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected mixed table refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static string Join(IEnumerable<FlowLine> ls)=>string.Concat(ls.Select(l=>l.Text+(l.HardBreak?"\n":"")));
    static string Long()=>string.Join('\n',Enumerable.Repeat("中文测试",13));
    static string Rich()=>string.Join('\n',Enumerable.Repeat("表格说明",8));
    static FlowTableCell[][] Rows(){var a=Asset();return [[new("中文"),new(""){Image=new(a,4,4,FlowAlignment.Center)}],[new("",VerticalAlignment:FlowVerticalAlignment.Top){Content=[new(Text:Long(),After:2),new(Image:new(a,8,8,FlowAlignment.Right),After:3),new(Spans:[new(Rich())],After:1),new(Text:"",After:2)]},new(""){Image=new(a,8,7,FlowAlignment.Center)}],[new("结束"){ColumnSpan=2}]];}
    static FlowResult Build(FlowDocument f,FlowTableCell[][] rows,bool header=true,TableRowFlow mode=TableRowFlow.SplitOversizedContent)=>f.AddStyledTable(rows,[1,2],new(1,4),1,header,mode).Build();
    static void Mixed()
    {
        var r=Build(Flow(),Rows());Yes(r.PageCount>=4);Yes(Join(r.Lines.Where(l=>l.Row==1&&l.ContentIndex==0))==Long());Yes(Join(r.Lines.Where(l=>l.Row==1&&l.ContentIndex==2))==Rich());Yes(r.Lines.Count(l=>l.Row==1&&l.ContentIndex==3)==1);
        using var reader=Open(r.Package);var images=Enumerable.Range(1,r.PageCount).SelectMany(p=>reader.GetPage(p).Objects.Where(o=>o.Kind=="ImageObject").Select(o=>(p,Boundary:o.Boundary!.Value))).ToArray();Yes(images.Length==r.PageCount+2);Yes(images.Count(x=>x.Boundary.Width==8&&x.Boundary.Height==8)==1);Yes(images.Count(x=>x.Boundary.Width==8&&x.Boundary.Height==7)==1);
        foreach(var image in images)Yes(image.Boundary.Y>=8&&image.Boundary.Y+image.Boundary.Height<=52+1e-9);
        foreach(var fragment in r.TableFragments!)Yes(fragment.Boundary.Y+fragment.Boundary.Height<=52+1e-9);
        var rich=Flow();var uv=rich.AddFont("Owned UVS",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/VariationCmap/variation.ttf")));var text=string.Join('\n',Enumerable.Repeat("一\U000E0101二\U000E0100",20));var u=Build(rich,[[new(""){ColumnSpan=2,Content=[new(Spans:[new(text,Font:uv){UnicodeVariations=true}])]}]],false);Yes(Join(u.Lines)==text&&u.Lines.All(l=>l.ContentIndex==0));using var ur=Open(u.Package);_=PdfExporter.Build(ur);
    }
    static void Compatibility()
    {
        var a=Asset();FlowTableCell[][] rows=[[new("中文"),new("测试")],[new(""){Content=[new(Text:"说明",After:2),new(Image:new(a,3,4))]},new(""){Image=new(a,5,3)}]];Yes(Bytes(Build(Flow(),rows,mode:TableRowFlow.Whole).Package).SequenceEqual(Bytes(Build(Flow(),rows).Package)));
        Refuse(()=>Build(Flow(),rows,mode:TableRowFlow.SplitOversizedText));Refuse(()=>Build(Flow(),Rows(),mode:TableRowFlow.Whole));
        FlowTableCell[][] plain=[[new("中文"),new("测试")],[new(Long()),new("结束")]];Yes(Bytes(Build(Flow(),plain).Package).SequenceEqual(Bytes(Build(Flow(),plain,mode:TableRowFlow.SplitOversizedText).Package)));
    }
    static void Spacing()
    {
        var r=Build(Flow(),[[new(""){ColumnSpan=2,Content=[new(Text:"A\n\n",After:2),new(Image:new(Asset(),8,30),After:3),new(Text:"B")]}]],false);Yes(r.PageCount==2);Yes(Join(r.Lines.Where(l=>l.ContentIndex==0))=="A\n\n");var b=r.Lines.Single(l=>l.ContentIndex==2);Yes(b.Page==2&&Math.Abs(b.Y-42)<1e-9);
        using var reader=Open(r.Package);Yes(reader.GetPage(2).Objects.Count(o=>o.Kind=="ImageObject")==1);
        var only=Build(Flow(),[[new(""){ColumnSpan=2,Content=[new(Image:new(Asset(),4,5),After:2),new(Image:new(Asset(),4,5))]}]],false);Yes(only.PageCount==1&&only.Lines.Count==0);
    }
    static void Budgets()
    {
        foreach(var limits in new[]{new FlowLimits(MaxPages:1),new FlowLimits(MaxLines:3),new FlowLimits(MaxImages:3),new FlowLimits(MaxBinaryBytes:1),new FlowLimits(MaxWork:4),new FlowLimits(MaxTextObjects:3),new FlowLimits(){MaxCellContentBlocks=3}})Refuse(()=>Build(Flow(limits),Rows()));
        var f=Flow(new(MaxBlocks:1,MaxImages:1));Refuse(()=>f.AddStyledTable(Rows(),[1,2],new(1),1,true,TableRowFlow.SplitOversizedContent));f.AddParagraph("中文",new(1));Yes(f.Build().PageCount==1);
        var noheader=Build(Flow(),Rows(),false);Yes(noheader.TableFragments!.All(t=>!t.Header));
        var one=Build(Flow(),[[new(""){ColumnSpan=2,Image=new(Asset(),8,7)}]]);Yes(one.PageCount==1&&one.TableFragments!.Single().Header);
    }
    static void Failures()
    {
        foreach(var cell in new[]{new FlowTableCell("x",MinimumHeight:1),new FlowTableCell(""){ColumnSpan=2,Image=new(Asset(),80,2)},new FlowTableCell(""){ColumnSpan=2,Content=[new(Image:new(Asset(),8,43))]},new FlowTableCell(""){ColumnSpan=2,Content=[new(Text:"x",After:50)]},new FlowTableCell(""){ColumnSpan=2,Content=[new(Text:"A\u0301")]}})Refuse(()=>Build(Flow(),[[cell]],false));
        var f=Flow(new(MaxBlocks:1));Refuse(()=>Build(f,[[new("x"){RowSpan=2},new("y")],[new("z")]],false));f.AddParagraph("中文",new(1));Yes(f.Build().PageCount==1);
        using var target=new MemoryStream();target.Write("sentinel"u8);Refuse(()=>Flow().AddStyledTable([[new(""){Content=[new(Image:new(Asset(),8,100))]}]],[1],new(1),1,false,TableRowFlow.SplitOversizedContent).Write(target));Yes(target.ToArray().SequenceEqual("sentinel"u8.ToArray()));
    }
    static void Documents()
    {
        var f=Flow();f.SetHeaderFooter(new("中文表格",1,3),new("{page}/{pages}",1,3));var r=Build(f,Rows());var dir=Path.Combine(ThirdTests.AssetDirectory,"split-content-table");Directory.CreateDirectory(dir);r.Package.Write(Path.Combine(dir,"source.ofd"),true);File.WriteAllText(Path.Combine(dir,"flow.json"),JsonSerializer.Serialize(new{r.PageCount,r.Lines,r.TableFragments,r.PageTexts}));File.WriteAllBytes(Path.Combine(dir,"image.png"),Pixels());
        object Img(double w,double h,string align)=>new{resource=1,width=w,height=h,alignment=align};
        object[][] rows=[[new{text="中文"},new{text="",image=Img(4,4,"center")}],[new{text="",verticalAlignment="top",content=new object[]{new{text=Long(),after=2},new{image=Img(8,8,"right"),after=3},new{spans=new[]{new{text=Rich()}},after=1},new{text="",after=2}}},new{text="",image=Img(8,7,"center")}],[new{text="结束",columnSpan=2}]];
        File.WriteAllText(Path.Combine(dir,"plan.json"),JsonSerializer.Serialize(new{rows,columnWeights=new[]{1,2},style=new{font=1,size=4},page=new{width=70,height=60,left=5,top=8,right=5,bottom=8},padding=1,repeatHeader=true,rowFlow="splitOversizedContent",info=new{docId="split-content236",title="中文图文表格",creationDate="2026-11-05"},header=new{text="中文表格",font=1,size=3},footer=new{text="{page}/{pages}",font=1,size=3}}));
        using var reader=Open(r.Package);File.WriteAllBytes(Path.Combine(dir,"source.pdf"),PdfExporter.Build(reader));var edited=new OfdEditor(reader,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er,Pages:[1]),new(reader,Pages:[r.PageCount])]);merged.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(merged);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr));
    }
}
