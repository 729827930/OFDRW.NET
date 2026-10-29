using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;
internal static class FortySecondTests
{
 internal static readonly(string Name,Action Run)[] Cases=[
  ("pattern model preserves cell shape clamps steps and rejects unsupported semantics",Model),
  ("pattern sampler uses negative floor phase transparent gaps and finite precision",Sample),
  ("pattern writer owns every cell identity and failed placement stays atomic",Owned),
  ("plain pattern document identity collisions refuse render merge and PDF",Identity),
  ("pattern cell color resolves independently and never launders profiled resources",Colors),
  ("pattern native PDF merge quarter turn and crop retain reusable cells",Pipeline),
  ("pattern PDF aggregate occurrence work charges cache hits and hidden input validates",Budgets)
 ];
 private static readonly PathData Rect=PathData.Parse("M 0 0 L 1 0 L 1 1 L 0 1 C");
 private static readonly PathData Panel=PathData.Parse("M 0 0 L 16 0 L 16 12 L 0 12 C");
 private static TilingPattern Pattern(double? step=null)=>new(new(1),2,2,Rect,new([20,160,80]),step??4,4);
 private static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);m.Position=0;return OfdReader.Open(m);}
 private static FixedDocumentBuilder Make(){var d=new FixedDocumentBuilder(new("pattern-42",CreationDate:new(2026,10,29)),new(0,0,24,20));var color=OfdColor.FromPattern(Pattern());var page=d.AddPage();page.AddPath(Panel,new(4,4,16,12),stroke:false,fill:true,style:new(FillColor:color));return d;}
 private static void Model()
 {
  var p=Pattern(-3);Equal(2d,p.XStep);Equal(4d,p.YStep);var c=OfdColor.FromPattern(p,128);var x=c.ToXml("FillColor");Equal(true,XNode.DeepEquals(x,OfdColor.FromPattern(c.ReadPattern(),128).ToXml("FillColor")));Equal(true,c.HasTilingPattern);Equal(false,c.IsBasic);
  foreach(var change in new Action<XElement>[] {p=>p.SetAttributeValue("RelativeTo","Page"),p=>p.SetAttributeValue("ReflectMethod","Row"),p=>p.SetAttributeValue("CTM","1 .1 0 1 0 0"),p=>p.RequireElement("CellContent").SetAttributeValue("ID",42),p=>p.RequireElement("CellContent").RequireElement("PathObject").SetAttributeValue("Boundary","1 0 2 2"),p=>p.RequireElement("CellContent").RequireElement("PathObject").SetAttributeValue("Visible",false)}){var raw=new XElement(x);change(raw.RequireElement("Pattern"));Throws(()=>OfdColor.Parse(raw).ReadPattern());}
  Throws(()=>new TilingPattern(new(1),0,2,Rect,new([1,2,3])));Throws(()=>new TilingPattern(new(1),2,2,PathData.Parse("M 0 0 L 2 2 L 0 2 L 2 0 C"),new([1,2,3])));Throws(()=>new TilingPattern(new(1),2,2,Rect,new([1,2,3],alpha:128)));Throws(()=>Pattern(double.NaN));
 }
 private static void Sample(){var p=new ResolvedTilingPattern(Pattern(),new(20,160,80));bool Hit(double x,double y)=>p.Sample(new(x,y),out _,out _,out _);Equal(true,Hit(.5,.5));Equal(false,Hit(1.5,.5));Equal(true,Hit(-3.5,-3.5));Equal(false,Hit(-.5,-.5));Equal(true,Hit(4,4));Equal(false,Hit(2,0));Throws(()=>Hit(1000001,0));}
 private static void Owned()
 {
  var d=Make();var raw=OfdColor.FromPattern(Pattern());var page=d.AddPage();Throws(()=>page.AddPath(Panel,new(0,0,0,1),stroke:false,fill:true,style:new(FillColor:raw)));page.AddPath(Panel,new(0,0,16,12),stroke:false,fill:true,style:new(FillColor:raw));using var r=Open(d.BuildPackage());var ids=r.Parts.Where(n=>n.EndsWith(".xml")).SelectMany(n=>r.ReadXmlPart(n).Descendants().Attributes("ID")).Select(a=>a.Value).ToArray();Equal(ids.Length,ids.Distinct().Count());Equal(new OfdId(1),raw.ReadPattern().CellId);
  var control=Make();control.AddPage().AddPath(Panel,new(0,0,16,12),stroke:false,fill:true,style:new(FillColor:raw));using var b=Open(control.BuildPackage());Equal(true,r.Parts.All(n=>r.ReadPart(n).SequenceEqual(b.ReadPart(n))));r.ValidateAllComposites();
 }
 private static OfdPackageBuilder Rewrite(OfdReader r,Action<XDocument> change){var b=new OfdPackageBuilder();foreach(var n in r.Parts){if(n==r.GetPagePath(1)){var x=r.ReadXmlPart(n);change(x);b.AddXml(n,x);}else b.AddPart(n,r.ReadPart(n));}return b;}
 private static void Identity()
 {
  using var good=Open(Make().BuildPackage());using var bad=Open(Rewrite(good,x=>{var owner=x.Descendants(OfdXml.Namespace+"PathObject").First();owner.Descendants(OfdXml.Namespace+"PathObject").Single().SetAttributeValue("ID",owner.Attribute("ID")!.Value);}));Throws(()=>PageRasterizer.Render(bad,1,96,80));Throws(()=>PdfExporter.Build(bad));Throws(()=>OfdMerger.Build([new(bad)]));Throws(()=>bad.GetRenderableSequence(1));
 }
 private static void Colors()
 {
  var d=new FixedDocumentBuilder(new("pattern-42",CreationDate:new(2026,10,29)),new(0,0,24,20));var gray=d.AddColorSpace(new(DeviceColorSpace.GRAY));var color=OfdColor.FromPattern(new(new(1),2,2,Rect,new([20,160,80],colorSpace:gray)));Throws(()=>d.AddPage().AddPath(Panel,new(0,0,16,12),stroke:false,fill:true,style:new(FillColor:color)));
  using var good=Open(Make().BuildPackage());using var bad=Open(Rewrite(good,x=>x.Descendants(OfdXml.Namespace+"PathObject").First().Descendants(OfdXml.Namespace+"FillColor").Last().SetAttributeValue("ColorSpace",9999)));Throws(()=>PageRasterizer.Render(bad,1,96,80));Throws(()=>PdfExporter.Build(bad));
 }
 private static void Pipeline()
 {
  using var r=Open(Make().BuildPackage());var bytes=PageRasterizer.Render(r,1,96,80);Equal((byte)20,bytes[(18*96+18)*3]);Equal((byte)255,bytes[(18*96+22)*3]);var pdf=System.Text.Encoding.ASCII.GetString(PdfExporter.Build(r));Equal(true,pdf.Contains("/PatternType 1"));Equal(false,pdf.Contains("/Subtype /Image"));
  using var merged=Open(OfdMerger.Build([new(r),new(r)]));Equal(true,bytes.SequenceEqual(PageRasterizer.Render(merged,2,96,80)));using var edit=Open(new OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90).Build());var rotated=PageRasterizer.Render(edit,2,80,96);for(var y=0;y<80;y++)for(var x=0;x<96;x++)for(var c=0;c<3;c++)Equal(bytes[(y*96+x)*3+c],rotated[(x*80+79-y)*3+c]);_=PdfExporter.Build(edit);
 }
 private static void Budgets()
 {
  var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,100,100));var paint=OfdColor.FromPattern(new(new(1),.1,.1,PathData.Parse("M 0 0 L .05 0 L .05 .05 L 0 .05 C"),new([1,2,3])));var page=d.AddPage();var rect=PathData.Parse("M 0 0 L 60 0 L 60 60 L 0 60 C");for(var i=0;i<3;i++)page.AddPath(rect,new(0,0,60,60),stroke:false,fill:true,style:new(FillColor:paint,Alpha:0));using var r=Open(d.BuildPackage());Throws(()=>PdfExporter.Build(r));
  using var source=Open(Make().BuildPackage());using var hidden=Open(Rewrite(source,x=>{var owner=x.Descendants(OfdXml.Namespace+"PathObject").First();owner.SetAttributeValue("Visible",false);owner.SetAttributeValue("CTM","0 0 0 1 0 0");}));Throws(()=>PdfExporter.Build(hidden));Throws(()=>PageRasterizer.Render(hidden,1,96,80));
 }
 private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected{e},actual{a}");}
 private static void Throws(Action f){try{f();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or KeyNotFoundException){return;}throw new Exception("Expected explicit refusal.");}
}
