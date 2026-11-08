using System.Text.Json;
using Ofdrw.Writer;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;
internal static class MultiHeaderTableTests
{
 internal static readonly(string,Action)[] Cases=[("Multi-row table headers repeat in order before every whole body page",Whole),("Multi-row header band combines column spans and connected body row groups",Spans),("Multi-row headers remain whole with oversized text and content row fragments",Split),("Header count height span limits reject without publishing source state",Bounds),("Existing zero and one header entry points preserve original package bytes",Legacy),("Chinese multipage report repeats two headers and survives PDF rotate merge",Samples)];
 static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
 static FlowDocument New(FlowLimits? limits=null){var f=new FlowDocument(new(70,55,5,5,5,5),new("headers250",Title:"中文表单",CreationDate:new(2026,11,6)),limits);f.AddFont("OFL",Font());return f;}
 static IReadOnlyList<IReadOnlyList<string>> Rows()=>Enumerable.Range(0,14).Select(i=>(IReadOnlyList<string>)new[]{i<2?new[]{"中文","表单"}[i]:"中文",i<2?"表单":"中文"}).ToArray();
 static IReadOnlyList<IReadOnlyList<FlowTableCell>> Styled()=>Rows().Select(row=>(IReadOnlyList<FlowTableCell>)row.Select(t=>new FlowTableCell(t)).ToArray()).ToArray();
 static void Yes(bool b){if(!b)throw new Exception("Multi-header assertion failed");}
 static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected multi-header refusal");}
 static void Check(FlowResult r){Yes(r.PageCount>=2);foreach(var page in r.Lines.GroupBy(l=>l.Page)){var lines=page.ToArray();Yes(lines.Where(l=>l.Header).Select(l=>l.Row).Distinct().SequenceEqual(new[]{0,1}));Yes(lines.TakeWhile(l=>l.Header).Count()==lines.Count(l=>l.Header));Yes(lines.Where(l=>!l.Header).All(l=>l.Row>=2));}Yes(r.Lines.Where(l=>!l.Header).Select(l=>l.Row).Distinct().SequenceEqual(Enumerable.Range(2,12)));}
 static void Whole(){Check(New().AddTableWithHeaders(Rows(),[1,1],new(1,4),2).Build());var only=New().AddTableWithHeaders(Rows().Take(2).ToArray(),[1,1],new(1,4),2).Build();Yes(only.PageCount==1&&only.Lines.All(l=>l.Header));}
 static void Spans(){var rows=Styled().Select(r=>r.ToArray()).ToArray();rows[0]=[new("中文"){ColumnSpan=2}];rows[2]=[new("中文"){RowSpan=2},new("表单")];rows[3]=[new("中文")];var r=New().AddStyledTableWithHeaders(rows,[1,1],new(1,4),2).Build();Check(r);Yes(r.Lines.First(l=>l.Row==2).Page==r.Lines.First(l=>l.Row==3).Page);}
 static void Split(){foreach(var mode in new[]{TableRowFlow.SplitOversizedText,TableRowFlow.SplitOversizedContent}){var rows=Styled().Take(3).Select(r=>r.ToArray()).ToArray();rows[2]=[new(string.Join('\n',Enumerable.Repeat("中文",20))),new("表单")];if(mode==TableRowFlow.SplitOversizedContent){var image=new FlowCellImage(new FlowImageAsset(PngEncoder.EncodeRgb(2,1,[255,0,0,0,0,255])),8,2);rows[0]=[new(""){ColumnSpan=2,Content=[new(Text:"中文"),new(Image:image)]}];}var r=New().AddStyledTableWithHeaders(rows,[1,1],new(1,4),2,rowFlow:mode).Build();Yes(r.PageCount>2);foreach(var page in r.Lines.GroupBy(l=>l.Page))Yes(page.Where(l=>l.Header).Select(l=>l.Row).Distinct().SequenceEqual(new[]{0,1}));Yes(string.Concat(r.Lines.Where(l=>!l.Header&&l.Column==0).Select(l=>l.Text))==string.Concat(Enumerable.Repeat("中文",20)));Yes(r.TableFragments!.Where(f=>f.Header).All(f=>!f.ContinuesNext&&!f.ContinuedFromPrevious));}}
 static void Bounds(){foreach(var count in new[]{-1,15,17})Refuse(()=>New().AddTableWithHeaders(Rows(),[1,1],new(1),count));var f=New();var rows=Styled().Select(r=>r.ToArray()).ToArray();rows[1]=[new("中文"){RowSpan=2},new("表单")];Refuse(()=>f.AddStyledTableWithHeaders(rows,[1,1],new(1),2));f.AddTableWithHeaders(Rows(),[1,1],new(1,4),2);Check(f.Build());Refuse(()=>New().AddTableWithHeaders(Rows(),[1,1],new(1,20),2).Build());Refuse(()=>New(new(MaxPages:1)).AddTableWithHeaders(Rows(),[1,1],new(1,4),2).Build());}
 static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
 static void Legacy(){foreach(var repeat in new[]{false,true}){var a=New().AddTable(Rows(),[1,1],new(1,4),repeatHeader:repeat).Build();var b=New().AddTableWithHeaders(Rows(),[1,1],new(1,4),repeat?1:0).Build();Yes(Bytes(a.Package).SequenceEqual(Bytes(b.Package)));}}
 static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
 static void Samples(){var r=New().AddTableWithHeaders(Rows(),[1,1],new(1,4),2).Build();var dir=Path.Combine(ThirdTests.AssetDirectory,"multi-header-table");Directory.CreateDirectory(dir);r.Package.Write(Path.Combine(dir,"source.ofd"),true);File.WriteAllText(Path.Combine(dir,"flow.json"),JsonSerializer.Serialize(new{r.PageCount,r.Lines}));using var sr=Open(r.Package);File.WriteAllBytes(Path.Combine(dir,"source.pdf"),PdfExporter.Build(sr));var e=new OfdEditor(sr,modificationDate:new(2026,11,6)).RotatePage(1,90).Build();e.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(e);var m=OfdMerger.Build([new(er),new(sr,Pages:[1])]);m.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(m);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr));}
}
