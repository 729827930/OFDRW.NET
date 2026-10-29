using System.Text.Json;
using Ofdrw.Core;using Ofdrw.Packaging;using Ofdrw.Reader;using Ofdrw.Writer;using Ofdrw.Graphics;using Ofdrw.Converter;using Ofdrw.Tool;
internal static class FortyThirdTests
{
 internal static readonly(string Name,Action Run)[] Cases=[
  ("original seventy fixed Fraction pixels repair all sixty pattern failures",Original),
  ("joint straight path and clip coverage fixes the thirty two eligibility failures",Joint),
  ("rational pattern half-open ties retain nearby decimal perturbation direction",Perturb),
  ("pattern quarter-turn crop merge and tiled frame keep exact opaque coverage",Editing),
  ("expensive rational precision obeys original page work budget and bounded small render",Budget)
 ];
 private static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
 private static OfdReader Open(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
 private static FixedDocumentBuilder Dots()
 {
  var d=new FixedDocumentBuilder(new("precision43",CreationDate:new(2026,10,29)),new(0,0,100,80));var paint=OfdColor.FromPattern(new(new(1),2,2,Rect(1,1),new([20,160,80]),4,4));var leaf=d.AddComposite(22,22,c=>c.AddPath(Rect(20,20),new(1,1,20,20),stroke:false,fill:true,style:new(FillColor:paint)));var parent=d.AddComposite(26,26,c=>c.AddBlock(b=>b.AddComposite(leaf,new(2,2,22,22),new(Transform:new(1,.2,.25,1,0,0)))));var t=d.AddTemplate("Pattern template",new(0,0,100,80));t.AddComposite(parent,new(70,45,28,30));d.AddPage().UseTemplate(t.Id).AddComposite(parent,new(5,40,28,30));return d;
 }
 private static void Original()
 {
  using var r=Open(Dots().BuildPackage());var image=PageRasterizer.Render(r,1,200,160);using var data=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures/PatternPrecision/original70.json")));var rows=data.RootElement.GetProperty("rows").EnumerateArray().ToArray();Equal(70,rows.Length);Equal(60,rows.Count(x=>x.GetProperty("originalError").GetInt32()!=0));foreach(var row in rows){var xy=row.GetProperty("xy").EnumerateArray().Select(x=>x.GetInt32()).ToArray();var rgb=row.GetProperty("expected").EnumerateArray().Select(x=>x.GetByte()).ToArray();for(var c=0;c<3;c++)Equal(rgb[c],image[(xy[1]*200+xy[0])*3+c]);}
 }
 private static void Joint()
 {
  using var r=Open(Dots().BuildPackage());var pixels=PageRasterizer.Render(r,1,200,160);using var data=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures/PatternPrecision/additional32.json")));var rows=data.RootElement.GetProperty("rows").EnumerateArray().ToArray();Equal(32,rows.Length);foreach(var row in rows){var xy=row.GetProperty("xy").EnumerateArray().Select(x=>x.GetInt32()).ToArray();var rgb=row.GetProperty("expected").EnumerateArray().Select(x=>x.GetByte()).ToArray();for(var c=0;c<3;c++)Equal(rgb[c],pixels[(xy[1]*200+xy[0])*3+c]);}
 }
 private static void Perturb()
 {
  foreach(var (offset,left,right) in new[]{(.03125,new byte[]{20,160,80},new byte[]{255,255,255}),(.0312500000001,new byte[]{49,172,102},new byte[]{226,243,233}),(.0312499999999,new byte[]{20,160,80},new byte[]{255,255,255})})
  {var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,4,4));d.AddPage().AddPath(Rect(4,4),new(0,0,4,4),stroke:false,fill:true,style:new(Transform:new(1,0,0,1,offset,0),FillColor:OfdColor.FromPattern(new(new(1),2,2,Rect(1,1),new([20,160,80]),4,4))));using var r=Open(d.BuildPackage());var pixels=PageRasterizer.Render(r,1,8,8);for(var c=0;c<3;c++){Equal(left[c],pixels[c]);Equal(right[c],pixels[2*3+c]);}}
 }
 private static void Editing()
 {
  using var r=Open(Dots().BuildPackage());var rgb=PageRasterizer.Render(r,1,200,160);using var edit=Open(new OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90).Build());var rotated=PageRasterizer.Render(edit,2,160,200);for(var y=0;y<160;y++)for(var x=0;x<200;x++)for(var c=0;c<3;c++)Equal(rgb[(y*200+x)*3+c],rotated[(x*160+159-y)*3+c]);using var merged=Open(OfdMerger.Build([new(r),new(r)]));Equal(true,rgb.SequenceEqual(PageRasterizer.Render(merged,2,200,160)));_=PdfExporter.Build(edit);
 }
 private static void Budget()
 {
  var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,4,4));var path=new PathData([new("M",0,0),new("L",1,1e-300),new("L",1,1),new("L",0,1),new("C")]);d.AddPage().AddPath(Rect(4,4),new(0,0,4,4),stroke:false,fill:true,style:new(FillColor:OfdColor.FromPattern(new(new(1),2,2,path,new([20,160,80]),4,4))));using var r=Open(d.BuildPackage());_=PageRasterizer.Render(r,1,4,4);try{_=PageRasterizer.Render(r,1,64,64);}catch(InvalidDataException e)when(e.Message=="Page drawing work limit exceeded."){return;}throw new Exception("Expensive exact arithmetic must not bypass original work budget.");
 }
 private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected{e},actual{a}");}
}
