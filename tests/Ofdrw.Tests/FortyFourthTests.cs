using System.Xml.Linq;
using Ofdrw.Core;using Ofdrw.Writer;using Ofdrw.Reader;using Ofdrw.Packaging;using Ofdrw.Graphics;using Ofdrw.Converter;using Ofdrw.Tool;
internal static class FortyFourthTests
{
 internal static readonly(string Name,Action Run)[] Cases=[
  ("affine pattern model retains arranged lattice matrix and inverse sample phase",Model),
  ("affine lattice leaves owner geometry unchanged through page rotation and merge",Editing),
  ("hidden singular oversized and unstable pattern transforms refuse",Invalid),
  ("compressed pattern lattice obeys native local and PDF aggregate cell budgets",Budget),
  ("real affine pattern CJK image template nested clipped document writes and reopens",Fixture)
 ];
 private static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
 private static TilingPattern Paint(AffineMatrix m)=>new(new(1),2,2,Rect(1,1),new([20,160,80]),m,4,3);
 private static OfdReader Open(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
 private static readonly AffineMatrix[] Matrices=[new(0,1,-1,0,1,-.5),new(1,.25,.5,1,-.75,.5),new(-1,0,0,1,0,1),new(1,0,0,1,.5,-.25)];
 private static void Model()
 {
  foreach(var m in Matrices){var p=Paint(m);var color=OfdColor.FromPattern(p);Equal(m,color.ReadPattern().Transform);Equal(true,XNode.DeepEquals(color.ToXml("FillColor"),OfdColor.FromPattern(color.ReadPattern()).ToXml("FillColor")));var resolved=new ResolvedTilingPattern(p,new(20,160,80));Equal(true,resolved.Sample(m.Transform(new(.5,.5)),out _,out _,out _));Equal(false,resolved.Sample(m.Transform(new(2.5,.5)),out _,out _,out _));Equal(true,resolved.Sample(m.Transform(new(-3.5,-2.5)),out _,out _,out _));}
  Equal(null,Paint(AffineMatrix.Identity).ToXml().Attribute("CTM"));
 }
 private static FixedDocumentBuilder Plain()
 {
  var d=new FixedDocumentBuilder(new("affine-pattern44",CreationDate:new(2026,10,29)),new(2,3,40,32));var page=d.AddPage();
  for(var i=0;i<Matrices.Length;i++)page.AddPath(Rect(16,12),new(3+(i%2)*20,4+(i/2)*16,16,12),stroke:false,fill:true,style:new(FillColor:OfdColor.FromPattern(Paint(Matrices[i])),Transform:new(.8,.1,.125,.9,0,0)));
  return d;
 }
 private static void Editing()
 {
  using var r=Open(Plain().BuildPackage());var original=PageRasterizer.Render(r,1,80,64);using var e=Open(new OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90).Build());var turned=PageRasterizer.Render(e,2,64,80);
  for(var y=0;y<64;y++)for(var x=0;x<80;x++)for(var c=0;c<3;c++)Equal(original[(y*80+x)*3+c],turned[(x*64+63-y)*3+c]);
  using var merge=Open(OfdMerger.Build([new(r),new(e)]));Equal(3,merge.GetDocument().Pages.Count);Equal(true,original.SequenceEqual(PageRasterizer.Render(merge,2,80,64)));_=PdfExporter.Build(merge);
  for(var i=0;i<Matrices.Length;i++)Equal(Matrices[i],e.GetPage(2).Objects[i].Style.FillColor!.ReadPattern().Transform);
 }
 private static void Invalid()
 {
  foreach(var m in new[]{new AffineMatrix(0,0,0,1,0,0),new(1,1,1,1.0000000000001,0,0),new(1000001,0,0,1,0,0),new(1,0,0,1,1000001,0),new(.0000001,0,0,1,0,0)})Throws(()=>Paint(m));
  using var r=Open(Plain().BuildPackage());var b=new OfdPackageBuilder();foreach(var name in r.Parts){if(name==r.GetPagePath(1)){var x=r.ReadXmlPart(name);var leaf=x.Descendants(OfdXml.Namespace+"PathObject").First();leaf.SetAttributeValue("Visible",false);leaf.Descendants(OfdXml.Namespace+"Pattern").Single().SetAttributeValue("CTM","0 0 0 1 0 0");b.AddXml(name,x);}else b.AddPart(name,r.ReadPart(name));}using var bad=Open(b);Throws(()=>PageRasterizer.Render(bad,1,20,16));Throws(()=>PdfExporter.Build(bad));Throws(()=>OfdMerger.Build([new(bad)]));
 }
 private static void Budget()
 {
  var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,40,32));d.AddPage().AddPath(Rect(40,32),new(0,0,40,32),stroke:false,fill:true,style:new(FillColor:OfdColor.FromPattern(Paint(new(.000001,0,0,.000001,0,0)))));using var r=Open(d.BuildPackage());Throws(()=>PageRasterizer.Render(r,1,1,1));Throws(()=>PdfExporter.Build(r));
 }
 private static void Fixture()
 {
  var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);Plain().BuildPackage().Write(Path.Combine(folder,"affine-pattern-plain.ofd"),overwrite:true);
  var d=new FixedDocumentBuilder(new("affine-pattern-CJK44",CreationDate:new(2026,10,29)),new(0,0,80,60));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var image=d.AddRgbImage(2,2,new byte[]{255,0,0,0,255,0,0,0,255,255,255,0});
  var leaf=d.AddComposite(24,24,c=>c.AddPath(Rect(24,24),new(0,0,24,24),stroke:false,fill:true,style:new(FillColor:OfdColor.FromPattern(Paint(Matrices[1])),Clips:ClipSet.Polygon(Rect(22,20),transformWithObject:true))));var parent=d.AddComposite(30,30,c=>c.AddComposite(leaf,new(2,2,24,24),new(Transform:new(1,.125,.25,1,0,0))));var template=d.AddTemplate("affine lattice",new(0,0,80,60));template.AddComposite(parent,new(40,25,30,30));
  var p=d.AddPage().UseTemplate(template.Id);p.AddText("中文测试",new(2,2,70,12),font,4,x:1,y:7);p.AddImage(image,new(4,25,10,10));p.AddComposite(parent,new(20,20,30,30));
  using var r=Open(d.BuildPackage());Equal("中文测试",string.Concat(r.GetPageTextWithTemplates(1)));d.BuildPackage().Write(Path.Combine(folder,"affine-pattern-source.ofd"),overwrite:true);_=PageRasterizer.Render(r,1,160,120);_=PdfExporter.Build(r);
 }
 private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected{expected},actual{actual}");}
 private static void Throws(Action f){try{f();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected explicit refusal.");}
}
