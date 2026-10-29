using System.Xml.Linq;
using Ofdrw.Core;using Ofdrw.Writer;using Ofdrw.Reader;using Ofdrw.Packaging;using Ofdrw.Tool;using Ofdrw.Converter;using Ofdrw.Graphics;
internal static class FortyFifthTests
{
 internal static readonly(string Name,Action Run)[] Cases=[
  ("region source origins preserve Unicode scalars CTM phase and half open boundaries",Geometry),
  ("region delta repeats pad last and absent axes remain stationary",Deltas),
  ("region geometry restrictions and failed-query budgets refuse before returning partial hits",Boundaries),
  ("region template vector and page edit merge scopes preserve source text and origins",Pipeline),
  ("real CJK form region fixture writes reopens renders and exports searchable PDF",Fixture)
 ];
 private static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);m.Position=0;return OfdReader.Open(m);}
 private static OfdPackageBuilder Raw(string text,string? dx,string? dy=null,string? matrix=null,bool anchors=true,double boundaryX=10)
 {
  var d=new FixedDocumentBuilder(new("region45"),new(0,0,100,100));var font=d.AddFont("Source baseline only, no system lookup");d.AddPage().AddText("A",new(10,20,70,70),font,3,x:1,y:2);using var r=Open(d.BuildPackage());var b=new OfdPackageBuilder();foreach(var name in r.Parts){if(name==r.GetPagePath(1)){var x=r.ReadXmlPart(name);var t=x.Descendants(OfdXml.Namespace+"TextObject").Single();t.SetAttributeValue("CTM",matrix);t.SetAttributeValue("Boundary",new Box(boundaryX,20,70,70));var c=t.RequireElement("TextCode");c.Value=text;c.SetAttributeValue("DeltaX",dx);c.SetAttributeValue("DeltaY",dy);if(!anchors)c.Attribute("X")!.Remove();b.AddXml(name,x);}else b.AddPart(name,r.ReadPart(name));}return b;
 }
 private static void Geometry()
 {
  using var r=Open(Raw("A𠀀BC","g 3 2","1","2 1 .5 2 3 4"));var h=r.GetPageTextInRegion(1,new(16,29,9,8)).Single();Equal("A𠀀",h.Text);Equal(2,h.Characters.Count);Equal(new Point(16,29),h.Characters[0].Baseline);Equal(new Point(20.5,33),h.Characters[1].Baseline);Equal(1,h.Characters[1].Utf16Start);Equal(2,h.Characters[1].Utf16Length);Equal(0x20000,h.Characters[1].UnicodeScalar);Equal(0,r.GetPageTextInRegion(1,new(25,29,1,8)).Count);Equal("BC",r.GetPageTextInRegion(1,new(25,37,10,10)).Single().Text);
  var copy=h.Characters.ToArray();copy[0]=default;Equal(new Point(16,29),h.Characters[0].Baseline);
  using var tiny=Open(Raw("A",null,boundaryX:999999999));Equal("A",tiny.GetPageTextInRegion(1,new(1e9,22,1e-300,1e-300)).Single().Text);
 }
 private static void Deltas()
 {
  using var r=Open(Raw("ABCD","g 1 2 3"));var h=r.GetPageTextInRegion(1,new(0,0,100,100)).Single();Equal(true,h.Characters.Select(c=>c.Baseline.X).SequenceEqual(new[]{11d,13d,16d,19d}));Equal(true,h.Characters.All(c=>c.Baseline.Y==22));
  using var absent=Open(Raw("A B",null));var all=absent.GetPageTextInRegion(1,new(11,22,1,1)).Single();Equal("A B",all.Text);Equal(true,all.Characters.All(c=>c.Baseline==new Point(11,22)));
 }
 private static void Boundaries()
 {
  using var r=Open(Raw("ABC","1"));foreach(var limits in new[]{new TextRegionLimits(MaxScalars:1),new(MaxSelectedScalars:1),new(MaxSnapshotCharacters:1),new(MaxOutputReservationBytes:1),new(MaxWork:1)})Throws(()=>r.GetPageTextInRegion(1,new(0,0,100,100),limits:limits));Equal(5L,r.TextRegionUsage.Queries);
  using var missing=Open(Raw("A","1",anchors:false));Throws(()=>missing.GetPageTextInRegion(1,new(0,0,100,100)));using var huge=Open(Raw("A","g 2147483647 1"));Throws(()=>huge.GetPageTextInRegion(1,new(0,0,100,100)));
  using var repeated=Open(Raw("A","1"));for(var i=0;i<256;i++)_=repeated.GetPageTextInRegion(1,new(0,0,100,100));Throws(()=>repeated.GetPageTextInRegion(1,new(0,0,100,100)));Equal(256L,repeated.TextRegionUsage.Queries);
 }
 private static FixedDocumentBuilder Form()
 {
  var d=new FixedDocumentBuilder(new("region-form45",CreationDate:new(2026,10,29)),new(0,0,100,80));var f=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var leaf=d.AddComposite(25,15,c=>c.AddText("ABC123",new(1,1,22,12),f,3,x:1,y:6));var mid=d.AddComposite(30,20,c=>c.AddComposite(leaf,new(1,1,25,15),new(Transform:new(1,.125,.25,1,0,0))));var template=d.AddTemplate("region template",new(0,0,100,80));template.AddText("中文",new(70,2,25,10),f,3,x:1,y:6);
  for(var i=0;i<2;i++){var page=d.AddPage().UseTemplate(template.Id);page.AddBlock(c=>c.AddText("中文测试",new(5,5,70,12),f,4,x:2,y:7));page.AddText("ABC123",new(5,20,70,10),f,4,x:2,y:7);page.AddComposite(mid,new(50,40,35,25));}return d;
 }
 private static string Text(OfdReader r,int page,bool expanded=true)=>string.Join('|',r.GetPageTextInRegion(page,new(-100,-100,300,300),includeTemplatesAndComposites:expanded).Select(h=>h.Text));
 private static void Pipeline()
 {
  using var r=Open(Form().BuildPackage());Equal("中文测试|ABC123",Text(r,1,false));Equal("ABC123",r.GetPageTextInRegion(1,new(5,20,70,10)).Single().Text);var h=r.GetPageTextInRegion(1,new(0,0,100,80),includeTemplatesAndComposites:true);Equal(4,h.Count);Equal(1,h.Count(h=>h.IsTemplate));Equal(1,h.Count(h=>h.CompositeOwnerId!=null));
  using var edit=Open(new OfdEditor(r,modificationDate:new(2026,10,29)).DuplicatePage(1,2).RotatePage(2,90).Build());Equal(Text(r,1),Text(edit,2));using var merged=Open(OfdMerger.Build([new(r),new(edit)]));Equal(5,merged.GetPageCount());Equal(Text(r,1),Text(merged,3));_=PdfExporter.Build(merged);
 }
 private static void Fixture()
 {
  var d=Form();using var r=Open(d.BuildPackage());var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);d.BuildPackage().Write(Path.Combine(folder,"region-form.ofd"),overwrite:true);_=PageRasterizer.Render(r,1,200,160);_=PdfExporter.Build(r);Equal(4,r.GetPageTextInRegion(2,new(0,0,100,80),includeTemplatesAndComposites:true).Count);
 }
 private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected{expected},actual{actual}");}
 private static void Throws(Action f){try{f();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected explicit refusal.");}
}
