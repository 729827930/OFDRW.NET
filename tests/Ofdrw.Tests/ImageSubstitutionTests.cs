using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class ImageSubstitutionTests
{
 internal static readonly(string,Action)[] Cases=[
 ("Image substitution explicit primary and alternate select different pixels without changing geometry",Selection),
 ("Image substitution default refusal and invalid enums IDs resources do not silently fall back",Failures),
 ("Image substitution keeps original binary mask dimensions and selected image budgets",Masks),
 ("Image substitution templates Composite and shared resources survive edit and merge ID rebinding",Editing),
 ("Image substitution dependency shadow missing reference and replacement policies refuse",Scopes),
 ("Chinese alternate-image multi-page documents and original controls are generated",Documents)];
 static readonly XNamespace O=OfdXml.Namespace;
 static void Yes(bool v){if(!v)throw new Exception("Image substitution assertion failed");}
 static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
 static void Refuse(Action f){try{f();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or KeyNotFoundException or FormatException){return;}throw new Exception("Expected explicit image source refusal");}
 static OfdReader Open(OfdPackageBuilder p){using var m=new MemoryStream();p.Write(m);return OfdReader.Open(new MemoryStream(m.ToArray(),false));}
 static OfdPackageBuilder Mutate(OfdPackageBuilder p,Action<string,XDocument> f)
 {using var r=Open(p);var result=new OfdPackageBuilder();foreach(var path in r.Parts){if(path.EndsWith(".xml",StringComparison.Ordinal)){var xml=r.ReadXmlPart(path);f(path,xml);result.AddXml(path,xml);}else result.AddPart(path,r.ReadPart(path));}return result;}
 static OfdPackageBuilder Source(bool nested=true)
 {
  var d=new FixedDocumentBuilder(new("substitution235",Title:"中文高分辨率表单",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var primary=d.AddRgbImage(1,1,[220,20,40]);var alternate=d.AddRgbaImage(2,2,[20,130,200,255,40,200,50,128,180,40,210,0,230,200,10,255]);
  OfdId? vector=null;OfdId? template=null;
  if(nested){vector=d.AddComposite(10,10,c=>c.AddImage(primary,new(0,0,10,10)));var t=d.AddTemplate();t.AddImage(primary,new(2,2,8,8));template=t.Id;}
  for(var i=0;i<2;i++){var page=d.AddPage();if(template!=null)page.UseTemplate(template.Value);page.AddText("中文表单",new(15,5,55,10),font,4,y:5).AddImage(primary,new(10,20,25,25));if(vector!=null)page.AddComposite(vector.Value,new(45,20,20,20));}
  return Mutate(d.BuildPackage(),(_,xml)=>{foreach(var img in xml.Descendants(O+"ImageObject"))img.SetAttributeValue("Substitution",alternate);});
 }
 static OfdPackageBuilder Control(OfdPackageBuilder p,bool alternate)=>Mutate(p,(_,x)=>{foreach(var i in x.Descendants(O+"ImageObject")){if(alternate&&i.Attribute("Substitution")is{}a)i.SetAttributeValue("ResourceID",a.Value);i.Attribute("Substitution")?.Remove();}});
 static byte[] Render(OfdReader r,int page,ImageSourceMode mode)=>PageRasterizer.RenderWithOptions(r,page,160,120,new(){ImageSources=mode});
 static void Compare(OfdReader a,OfdReader b,ImageSourceMode mode)
 {Yes(a.GetPageCount()==b.GetPageCount());for(var i=1;i<=a.GetPageCount();i++){Same(Render(a,i,mode),PageRasterizer.Render(b,i,160,120));_=SvgPageExporter.Build(a,i,new(){ImageSources=mode});}_=PdfExporter.BuildWithOptions(a,new(){ImageSources=mode});}
 static void Selection()
 {
  var p=Source();using var r=Open(p);using var a=Open(Control(p,true));using var b=Open(Control(p,false));Compare(r,a,ImageSourceMode.PreferSubstitution);Compare(r,b,ImageSourceMode.Primary);Yes(!Render(r,1,ImageSourceMode.Primary).SequenceEqual(Render(r,1,ImageSourceMode.PreferSubstitution)));
  using var plain=Open(Control(p,false));Same(PageRasterizer.Render(plain,1,160,120),Render(plain,1,ImageSourceMode.PreferSubstitution));
 }
 static void Failures()
 {
  using var r=Open(Source());Refuse(()=>PageRasterizer.Render(r,1,160,120));Refuse(()=>PdfExporter.Build(r));Refuse(()=>SvgPageExporter.Build(r,1));
  Refuse(()=>Render(r,1,(ImageSourceMode)99));Refuse(()=>PdfExporter.BuildWithOptions(r,new(){ImageSources=(ImageSourceMode)99}));Refuse(()=>SvgPageExporter.Build(r,1,new(){ImageSources=(ImageSourceMode)99}));
  foreach(var value in new[]{"0","not-id","999999"}){using var bad=Open(Mutate(Source(false),(_,x)=>{foreach(var i in x.Descendants(O+"ImageObject"))i.SetAttributeValue("Substitution",value);}));Refuse(()=>Render(bad,1,ImageSourceMode.PreferSubstitution));Refuse(()=>PdfExporter.BuildWithOptions(bad,new(){ImageSources=ImageSourceMode.PreferSubstitution}));Refuse(()=>SvgPageExporter.Build(bad,1,new(){ImageSources=ImageSourceMode.PreferSubstitution}));if(value=="999999")_=Render(bad,1,ImageSourceMode.Primary);}
 }
 static void Masks()
 {
  var d=new FixedDocumentBuilder(new("substitution-mask"),new(0,0,20,20));var a=d.AddRgbImage(1,1,[255,0,0]);var b=d.AddRgbImage(2,1,[0,255,0,0,0,255]);var mask=d.AddRgbImage(2,1,[255,255,255,0,0,0]);d.AddPage().AddImage(a,new(0,0,20,20));var p=Mutate(d.BuildPackage(),(_,x)=>{foreach(var i in x.Descendants(O+"ImageObject")){i.SetAttributeValue("Substitution",b);i.SetAttributeValue("ImageMask",mask);}});using var r=Open(p);using var c=Open(Control(p,true));Compare(r,c,ImageSourceMode.PreferSubstitution);Refuse(()=>Render(r,1,ImageSourceMode.Primary));Refuse(()=>PdfExporter.BuildWithOptions(r,new(){ImageSources=ImageSourceMode.Primary}));
  Refuse(()=>SvgPageExporter.Build(r,1,new(){ImageSources=ImageSourceMode.PreferSubstitution,MaxWork=1}));
 }
 static void Editing()
 {
  var p=Source();foreach(var mode in new[]{ImageSourceMode.Primary,ImageSourceMode.PreferSubstitution})
  {using var r=Open(p);using var control=Open(Control(p,mode==ImageSourceMode.PreferSubstitution));var a=new OfdEditor(r,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build();var b=new OfdEditor(control,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build();using var ar=Open(a);using var br=Open(b);Compare(ar,br,mode);using var am=Open(OfdMerger.Build([new(r),new(ar)]));using var bm=Open(OfdMerger.Build([new(control),new(br)]));Compare(am,bm,mode);}
 }
 static void Scopes()
 {
  using var r=Open(Source());var host=r.GetPage(1).Objects.First(o=>o.Kind=="ImageObject");Refuse(()=>new OfdEditor(r).ReplaceImage(1,host.Id!.Value,PngEncoder.EncodeRgb(1,1,[0,0,0])));
  using var missing=Open(Mutate(Source(),(_,x)=>{foreach(var i in x.Descendants(O+"CompositeGraphicUnit").Descendants(O+"ImageObject"))i.SetAttributeValue("Substitution","999999");}));Refuse(()=>Render(missing,1,ImageSourceMode.PreferSubstitution));
  var shadow=new OfdPackageBuilder();var primary=r.GetPageResources(1).Get(host.ResourceId!.Value).DataPath!;foreach(var path in r.Parts){if(path==r.GetPagePath(1)){var x=r.ReadXmlPart(path);x.Root!.AddFirst(OfdXml.Element("PageRes","/shadow.xml"));shadow.AddXml(path,x);}else shadow.AddPart(path,r.ReadPart(path));}
  shadow.AddXml("shadow.xml",OfdXml.Document(OfdXml.Element("Res",new XAttribute("BaseLoc","/"),OfdXml.Element("MultiMedias",OfdXml.Element("MultiMedia",new XAttribute("ID",host.Substitution!.Value),new XAttribute("Type","Image"),new XAttribute("Format","PNG"),OfdXml.Element("MediaFile","/"+primary))))));using var sr=Open(shadow);Refuse(()=>Render(sr,1,ImageSourceMode.PreferSubstitution));
  var p=Mutate(Source(false),(_,x)=>{var media=x.Descendants(O+"MultiMedia").LastOrDefault();if(media!=null)media.SetAttributeValue("Type","Audio");});using var wrong=Open(p);Refuse(()=>Render(wrong,1,ImageSourceMode.PreferSubstitution));
 }
 static void Documents()
 {
  var dir=Path.Combine(ThirdTests.AssetDirectory,"image-substitution");Directory.CreateDirectory(dir);var p=Source();p.Write(Path.Combine(dir,"source.ofd"),true);
  foreach(var mode in new[]{ImageSourceMode.Primary,ImageSourceMode.PreferSubstitution}){var label=mode==ImageSourceMode.Primary?"primary":"alternate";var c=Control(p,mode==ImageSourceMode.PreferSubstitution);c.Write(Path.Combine(dir,label+".ofd"),true);using var r=Open(c);File.WriteAllBytes(Path.Combine(dir,label+".pdf"),PdfExporter.Build(r));}
  using var source=Open(p);var ed=new OfdEditor(source,modificationDate:new(2026,11,5)).DuplicatePage(1,3).RotatePage(3,90).Build();ed.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(ed);OfdMerger.Build([new(er,Pages:[3]),new(source,Pages:[2])]).Write(Path.Combine(dir,"merged.ofd"),true);
  File.WriteAllText(Path.Combine(dir,"edit.json"),JsonSerializer.Serialize(new{modificationDate="2026-11-05",operations=new object[]{new{action="duplicate",page=1,before=3},new{action="rotate",page=3,degrees=90}}}));
 }
}
