using System.Xml.Linq;
using Ofdrw.Core;using Ofdrw.Reader;using Ofdrw.Writer;using Ofdrw.Tool;using Ofdrw.Packaging;using Ofdrw.Font;using Ofdrw.Graphics;using Ofdrw.Converter;
internal static class FortySixthTests
{
 internal static readonly(string Name,Action Run)[] Cases=[
  ("region omitted axes inherit declared origins rather than final glyph cursors",Anchors),
  ("empty TextCodes establish and reset axes without emitting source hits",Empty),
  ("anchor state is object query and reader local and empty anchors obey budgets",Isolation),
  ("real multicode form anchors survive replacement rotation crop and merge",Pipeline),
  ("owned CJK template image nested anchor fixture writes reopens and draws",Fixture)
 ];
 private static OfdReader Open(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
 private static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
 private static TextCode Code(string text,double? x=null,double? y=null,string? dx=null,string? dy=null)=>new(text,x,y,dx,dy);
 private static OfdPackageBuilder Raw(params TextCode[] codes)
 {
  var d=new FixedDocumentBuilder(new("anchor46"),new(0,0,100,100));var f=d.AddFont("No font lookup for source baselines");d.AddPage().AddText("A",new(10,20,80,70),f,3,x:1,y:2);using var r=Open(d.BuildPackage());return Replace(r,codes,new(2,1,3,4,7,11));
 }
 private static OfdPackageBuilder Replace(OfdReader r,IReadOnlyList<TextCode> codes,AffineMatrix? matrix=null)
 {
  var b=new OfdPackageBuilder();foreach(var name in r.Parts)
  {if(name==r.GetPagePath(1)){var x=r.ReadXmlPart(name);var old=r.GetPage(1).TextObjects.Single();var model=old with{Codes=Array.AsReadOnly(codes.ToArray()),Style=matrix is{}m?new(Transform:m):old.Style};var xml=OfdPage.Create(new(1),[model]).ToXml().Descendants(OfdXml.Namespace+"TextObject").Single();x.Descendants(OfdXml.Namespace+"TextObject").Single().ReplaceWith(xml);b.AddXml(name,x);}else b.AddPart(name,r.ReadPart(name));}return b;
 }
 private static IReadOnlyList<TextRegionHit> Hits(OfdReader r)=>r.GetPageTextInRegion(1,new(0,0,500,500));
 private static void Anchors()
 {
  using var r=Open(Raw(Code("A𠀀B",1,2,"g 2 10","1"),Code("C",y:9),Code("D",x:4),Code("E")));var h=Hits(r);Equal(4,h.Count);Equal(new Point(25,40),h[0].Characters[0].Baseline);Equal(new Point(71,68),h[0].Characters[2].Baseline);Equal(new Point(46,68),h[1].Characters[0].Baseline);Equal(new Point(52,71),h[2].Characters[0].Baseline);Equal(h[2].Characters[0].Baseline,h[3].Characters[0].Baseline);Equal(2,h[0].Characters[1].Utf16Length);
 }
 private static void Empty()
 {
  using var r=Open(Raw(Code("",x:1),Code("",y:2),Code("A"),Code("",x:6),Code("B"),Code("",y:8),Code("𠀀C",dy:"2")));var h=Hits(r);Equal(true,h.Select(v=>v.CodeIndex).SequenceEqual(new[]{2,4,6}));Equal(new Point(25,40),h[0].Characters[0].Baseline);Equal(new Point(35,45),h[1].Characters[0].Baseline);Equal(new Point(53,69),h[2].Characters[0].Baseline);Equal(new Point(59,77),h[2].Characters[1].Baseline);
  using var only=Open(Raw(Code("",x:1)));Equal(0,Hits(only).Count);using var bad=Open(Raw(Code("A",1,2),Code("",x:1000000001)));Throws(()=>Hits(bad));
 }
 private static void Isolation()
 {
  using var valid=Open(Raw(Code("A",1,2),Code("B",y:8)));var expected=Hits(valid).Last().Characters[0].Baseline;Equal(expected,Hits(valid).Last().Characters[0].Baseline);
  using var invalid=Open(Raw(Code("A",y:2)));Throws(()=>Hits(invalid));Equal(expected,Hits(valid).Last().Characters[0].Baseline);
  using var empty=Open(Raw(Code("",x:1),Code("",y:2),Code("A")));Throws(()=>empty.GetPageTextInRegion(1,new(0,0,500,500),limits:new(MaxCodes:2)));Equal(2L,empty.TextRegionUsage.Codes);Equal(0L,empty.TextRegionUsage.SelectedScalars);
 }
 private static OfdPackageBuilder Form()
 {
  var metrics=SfntFont.Load(Font);var d=new FixedDocumentBuilder(new("anchor-form46",CreationDate:new(2026,10,29)),new(0,0,100,80));var f=d.AddEmbeddedFont("OFL CJK",Font);var image=d.AddRgbImage(2,1,[230,50,20,20,150,210]);var leaf=d.AddComposite(40,40,c=>c.AddText("中文",new(0,0,38,38),f,4,x:2,y:6));var parent=d.AddComposite(44,44,c=>c.AddComposite(leaf,new(1,1,40,40),new(Transform:new(.9,.125,.125,.9,0,0))));var t=d.AddTemplate("Header",new(0,0,100,80));t.AddText("中文",new(2,2,90,8),f,3,x:1,y:5);
  for(var i=0;i<2;i++){var page=d.AddPage().UseTemplate(t.Id);page.AddText("中文",new(5,12,45,56),f,4,x:2,y:7,horizontalScale:i==0?1:1.1);page.AddImage(image,new(5,70,10,5));page.AddComposite(parent,new(52,30,45,45));}
  using var r=Open(d.BuildPackage());var b=new OfdPackageBuilder();
  foreach(var name in r.Parts)
  {
   if(!name.EndsWith(".xml")){b.AddPart(name,r.ReadPart(name));continue;}var x=r.ReadXmlPart(name);
   foreach(var text in x.Descendants(OfdXml.Namespace+"TextObject").ToArray())
   {
    var box=Box.Parse(text.RequireAttribute("Boundary"));if(box.Width is not(45 or 38))continue;var size=OfdXml.ParseNumber(text.RequireAttribute("Size"));var scale=text.Attribute("HScale")is{}hs?OfdXml.ParseNumber(hs.Value):1;
    TextCode Measured(string value,double? xx,double? yy)=>new(value,xx,yy,value.Length==0?null:string.Join(' ',metrics.Measure(value,size).Glyphs.SkipLast(1).Select(g=>OfdXml.Number(g.Advance*scale))));
    var codes=new[]{Measured("中文",2,box.Width==45?7:6),Measured("测试",null,box.Width==45?19:16),Measured("",box.Width==45?22:18,null),Measured(box.Width==45?"ABC123":"ABC",null,box.Width==45?35:26)};
    var model=new TextObject(OfdId.Parse(text.RequireAttribute("ID")),box,OfdId.Parse(text.RequireAttribute("Font")),size,Array.AsReadOnly(codes),HorizontalScale:scale);text.ReplaceWith(OfdPage.Create(new(1),[model]).ToXml().Descendants(OfdXml.Namespace+"TextObject").Single());
   }
   b.AddXml(name,x);
  }return b;
 }
 private static string All(OfdReader r,int page)=>string.Join('|',r.GetPageTextInRegion(page,new(-100,-100,300,300),includeTemplatesAndComposites:true).Select(h=>h.Text));
 private static void Pipeline()
 {
  using var r=Open(Form());var full=All(r,1);Equal("中文|中文|测试|ABC123|中文|测试|ABC",full);var id=r.GetPage(1).TextObjects.Single().Id;Equal("ABC123",r.GetPageTextInRegion(1,new(25,43,25,10)).Single().Text);
  using var e=Open(new OfdEditor(r,modificationDate:new(2026,10,29)).ReplaceTextCodes(1,id,["测试","中文","","XYZ789"]).DuplicatePage(1,2).RotatePage(2,90).Build());Equal("XYZ789",e.GetPageTextInRegion(2,new(27,25,10,25),includeTemplatesAndComposites:true).Single().Text);Equal(All(e,1),All(e,2));using var merged=Open(OfdMerger.Build([new(r),new(e)]));Equal(5,merged.GetPageCount());Equal(All(e,1),All(merged,3));_=PdfExporter.Build(merged);
 }
 private static void Fixture()
 {using var r=Open(Form());var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);var p=Form();p.Write(Path.Combine(folder,"anchor-form.ofd"),overwrite:true);_=PageRasterizer.Render(r,1,200,160);_=PdfExporter.Build(r);Equal(All(r,1),All(r,2));}
 private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected{expected},actual{actual}");}
 private static void Throws(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected explicit refusal.");}
}
