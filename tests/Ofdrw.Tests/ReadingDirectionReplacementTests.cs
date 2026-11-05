using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Packaging;

internal static class ReadingDirectionReplacementTests
{
 internal static readonly(string,Action)[] Cases=[
  ("reading-axis replacement measures all sixteen axes and variable glyph widths",Directions),
  ("reading-axis replacement retains empty anchors and handles supplementary scalars",Scalars),
  ("reading-axis replacement refuses malformed input shaping and unsupported source semantics",Refusals),
  ("reading-axis replacement atomically rejects overflow and charges failed attempts",Budgets),
  ("reading-axis replacement survives page transformation duplication and merge",Editing),
  ("Chinese reading-axis form replacements produce reusable source edited and PDF samples",Samples)
 ];
 static readonly DateOnly Date=new(2026,11,5);
 static readonly XNamespace O=OfdXml.Namespace;
 static byte[] Font=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
 static void Yes(bool v){if(!v)throw new Exception("Reading-axis assertion failed");}
 static void Same(byte[] a,byte[] b)=>Yes(a.SequenceEqual(b));
 static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException){return;}throw new Exception("Expected reading-axis refusal");}
 static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
 static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p)));
 static OfdPackageBuilder Mutate(OfdPackageBuilder p,Action<XElement> edit)
 {using var r=Open(p);var b=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(n);foreach(var t in x.Descendants(O+"TextObject").ToArray())edit(t);b.AddXml(n,x);}else b.AddPart(n,r.ReadPart(n));}return b;}
 static OfdPackageBuilder Source(int read=90,int character=0,byte[]? font=null)
 {var d=new FixedDocumentBuilder(new("reading243",Title:"中文表单",CreationDate:Date),new(0,0,100,80));var f=d.AddEmbeddedFont("OFL CJK",font??Font);d.AddPage().AddText("中文",new(5,5,90,70),f,4,x:35,y:35);return Mutate(d.BuildPackage(),t=>{t.SetAttributeValue("ReadDirection",read);t.SetAttributeValue("CharDirection",character);t.SetAttributeValue("HScale",.75);var c=t.Element(O+"TextCode")!;c.SetAttributeValue("DeltaX","g 1 3");c.SetAttributeValue("DeltaY","0");});}
 static OfdId Id(OfdReader r)=>r.GetPage(1).Objects.Single().Id!.Value;
 static XElement Text(OfdReader r)=>r.GetPage(1).Objects.Single().ToXml();
 static OfdPackageBuilder Edit(OfdReader r,params string[] texts)=>new OfdEditor(r,modificationDate:Date).ReplaceTextCodesAlongReadingDirection(1,Id(r),texts).Build();
 static void Directions()
 {
  var font=SfntFont.Load(Font);var widths="Wi中A".Select(c=>font.GetGlyphMetrics(font.GetGlyphId(c)).AdvanceWidth*(4d/font.UnitsPerEm)*.75).ToArray();
  foreach(var read in new[]{0,90,180,270})foreach(var character in new[]{0,90,180,270})
  {using var source=Open(Source(read,character));using var output=Open(Edit(source,"Wi中A"));var t=Text(output);var c=t.Element(O+"TextCode")!;Yes(c.Value=="Wi中A"&&c.RequireAttribute("X")=="35"&&c.RequireAttribute("Y")=="35");Yes(t.RequireAttribute("ReadDirection")==read.ToString()&&t.RequireAttribute("CharDirection")==character.ToString());var attr=read%180==0?"DeltaX":"DeltaY";Yes(c.Attribute(attr=="DeltaX"?"DeltaY":"DeltaX")==null);var values=c.RequireAttribute(attr).Split(' ').Select(OfdXml.ParseNumber).ToArray();for(var i=0;i<3;i++){var expected=(read>=180?-1:1)*(read%180==character%180?widths[i+(read!=character?1:0)]:4);Yes(Math.Abs(values[i]-expected)<1e-12);}if(read!=0)Refuse(()=>new OfdEditor(source).ReplaceTextCodes(1,Id(source),["Wi中A"]));}
 }
 static void Scalars()
 {
  using var s=Open(Mutate(Source(270,90,SyntheticFont.Create(supplementary:0x20000)),t=>{var c=t.Element(O+"TextCode")!;c.Value="A";t.Add(OfdXml.Element("TextCode",new XAttribute("X",45),""),OfdXml.Element("TextCode","A"));}));
  using var o=Open(Edit(s,"中\U00020000A","","AB"));var c=Text(o).Elements(O+"TextCode").ToArray();Yes(c[0].Value.Length==4&&c[0].RequireAttribute("DeltaY").Split(' ').Length==2);Yes(c[1].Value==""&&c[1].Attribute("DeltaY")==null&&c[1].RequireAttribute("X")=="45"&&c[2].Attribute("X")==null&&c[2].Attribute("Y")==null);Yes(PdfExporter.Build(o).Length>1000);
 }
 static void Refusals()
 {
  foreach(var text in new[]{"\uD800","A\u0301","\u202eA","😀","\n"}){using var s=Open(Source());Refuse(()=>Edit(s,text));}
  foreach(var kind in new[]{"map","clip","stroke","direction","delta","repeat","origin","size","scale"})
  {using var s=Open(Mutate(Source(),t=>{switch(kind){case"map":t.Add(new OfdGlyphTransform(0,[1]).ToXml());break;case"clip":t.Add(ClipSet.Polygon(PathData.Parse("M 0 0 L 1 0 L 1 1 C")).ToXml());break;case"stroke":t.SetAttributeValue("Stroke",true);break;case"direction":t.SetAttributeValue("ReadDirection",45);break;case"delta":t.Element(O+"TextCode")!.SetAttributeValue("DeltaY","NaN");break;case"repeat":t.Element(O+"TextCode")!.SetAttributeValue("DeltaX","g 16385 1");break;case"origin":t.Element(O+"TextCode")!.Attribute("X")!.Remove();break;case"size":t.SetAttributeValue("Size",0);break;case"scale":t.SetAttributeValue("HScale",0);break;}}));Refuse(()=>Edit(s,"中文"));}
 }
 static void Budgets()
 {
  using var s=Open(Source());var e=new OfdEditor(s,modificationDate:Date);Refuse(()=>e.ReplaceTextCodesAlongReadingDirection(1,Id(s),[new string('中',100)]));using(var unchanged=Open(e.Build()))Yes(string.Concat(unchanged.GetPageText(1))=="中文");e.ReplaceTextCodesAlongReadingDirection(1,Id(s),["中文表单"]);using(var changed=Open(e.Build()))Yes(string.Concat(changed.GetPageText(1))=="中文表单");Refuse(()=>e.ReplaceTextCodesAlongReadingDirection(1,Id(s),["文"]));
  var failed=new OfdEditor(s,limits:new(MaxOperations:1));Refuse(()=>failed.ReplaceTextCodesAlongReadingDirection(1,Id(s),[new string('中',100)]));Refuse(()=>failed.ReplaceTextCodesAlongReadingDirection(1,Id(s),["文"]));
  foreach(var limits in new EditLimits[]{new(MaxTextCharacters:2),new(MaxFontBytes:1),new(MaxOperationWork:1)})Refuse(()=>new OfdEditor(s,limits:limits).ReplaceTextCodesAlongReadingDirection(1,Id(s),["中文表单"]));
  bool Accept(int budget){try{_=new OfdEditor(s,limits:new(MaxOperationWork:budget)).ReplaceTextCodesAlongReadingDirection(1,Id(s),["中文表单"]).Build();return true;}catch(Exception ex)when(ex is InvalidDataException or ArgumentException){return false;}}
  var low=1;var high=1000000;Yes(Accept(high));while(low<high){var mid=low+(high-low)/2;if(Accept(mid))high=mid;else low=mid+1;}Yes(Accept(low)&&!Accept(low-1));
  using var stream=new MemoryStream([1,2,3],true);stream.Position=1;Refuse(()=>new OfdEditor(s,limits:new(MaxOperationWork:1)).ReplaceTextCodesAlongReadingDirection(1,Id(s),["中文"]).Write(stream));Same([1,2,3],stream.ToArray());Yes(stream.Position==1);
 }
 static void Editing()
 {using var s=Open(Source());using var e=Open(Edit(s,"中文表单"));using var direct=Open(Mutate(Source(),t=>{var c=t.Element(O+"TextCode")!;c.Value="中文表单";c.Attribute("DeltaX")!.Remove();c.SetAttributeValue("DeltaY","4 4 4");}));using var a=Open(new OfdEditor(e,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,2).Build());using var b=Open(new OfdEditor(direct,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,2).Build());using var merged=Open(OfdMerger.Build([new(a),new(e)]));using var control=Open(OfdMerger.Build([new(b),new(direct)]));for(var p=1;p<=3;p++){var box=merged.GetPageBox(p);Same(PageRasterizer.Render(merged,p,(int)box.Width*2,(int)box.Height*2),PageRasterizer.Render(control,p,(int)box.Width*2,(int)box.Height*2));}Yes(PdfExporter.Build(merged).Length>1000);}
 static void Samples()
 {
  var d=new FixedDocumentBuilder(new("reading-forms243",Title:"中文方向表单",CreationDate:Date),new(0,0,200,120));var font=d.AddEmbeddedFont("OFL CJK",Font);var template=d.AddTemplate("中文表头");template.AddText("中文表单",new(5,2,190,12),font,5,y:8);
  for(var page=0;page<2;page++){var p=d.AddPage().UseTemplate(template.Id);for(var i=0;i<8;i++)p.AddText("中文",new(2+i%4*49,17+i/4*50,48,48),font,4,x:24,y:24);}
  var ordinal=0;var pkg=Mutate(d.BuildPackage(),t=>{if(t.Element(O+"TextCode")!.Value!="中文")return;var axis=ordinal++;t.SetAttributeValue("ReadDirection",(axis/4%4)*90);t.SetAttributeValue("CharDirection",(axis%4)*90);t.SetAttributeValue("HScale",.75);});
  var root=Path.Combine(ThirdTests.AssetDirectory,"reading-replacement");Directory.CreateDirectory(root);pkg.Write(Path.Combine(root,"source.ofd"),true);using var source=Open(pkg);var editor=new OfdEditor(source,modificationDate:Date);for(var p=1;p<=2;p++)foreach(var t in source.GetPage(p).Objects)editor.ReplaceTextCodesAlongReadingDirection(p,t.Id!.Value,["Wi中A文"]);var edited=editor.Build();edited.Write(Path.Combine(root,"edited.ofd"),true);using var er=Open(edited);File.WriteAllBytes(Path.Combine(root,"edited.pdf"),PdfExporter.Build(er));var transformed=new OfdEditor(er,modificationDate:Date).RotatePage(1,90).DuplicatePage(2,3).Build();using var tr=Open(transformed);var merged=OfdMerger.Build([new(tr,Pages:[1]),new(er,Pages:[2])]);merged.Write(Path.Combine(root,"merged.ofd"),true);using var mr=Open(merged);File.WriteAllBytes(Path.Combine(root,"merged.pdf"),PdfExporter.Build(mr));
 }
}
