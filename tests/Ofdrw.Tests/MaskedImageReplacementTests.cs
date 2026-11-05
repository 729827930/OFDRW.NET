using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class MaskedImageReplacementTests
{
 internal static readonly(string,Action)[] Cases=[
 ("Masked replacement preserves mask bytes other hosts templates pages and caller snapshot",Isolation),
 ("Masked replacement PNG alpha and JPEG keep binary polarity through edit merge",Composition),
 ("Masked replacement resolves page-local mask not shadowed document ID",Scopes),
 ("Masked replacement rejects implicit missing soft colored transparent mismatched and damaged masks",Refusals),
 ("Masked replacement charges failed attempts and both encoded inputs before decoding",Budgets),
 ("Chinese masked image replacement real documents and CLI plan",Documents)];
 static void Yes(bool v){if(!v)throw new Exception("Masked replacement assertion failed");}
 static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or NotSupportedException or InvalidDataException or KeyNotFoundException){return;}throw new Exception("Expected masked replacement refusal");}
 static byte[] Png()=>PngEncoder.EncodeRgba(2,2,[20,160,70,255,240,70,10,180,50,70,220,0,80,20,160,255]);
 static byte[] Mask()=>PngEncoder.EncodeRgba(2,2,[255,255,255,255,255,255,255,255,0,0,0,255,0,0,0,255]);
 static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
 static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
 static OfdReader Source()
 {
  var d=new FixedDocumentBuilder(new("masked-replace238",Title:"中文图片更新",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var image=d.AddRgbImage(2,2,[240,20,50,240,20,50,240,20,50,240,20,50]);var mask=d.AddEncodedImage(Mask(),"PNG");var t=d.AddTemplate();t.AddMaskedImage(image,mask,new(5,5,10,10));
  for(var n=0;n<2;n++){var p=d.AddPage().UseTemplate(t.Id);p.AddText("中文表单",new(20,5,50,10),font,4,y:5);p.AddMaskedImage(image,mask,new(10,20,20,20));p.AddMaskedImage(image,mask,new(45,20,20,20));}return Open(d.BuildPackage());
 }
 static OfdId Id(OfdReader r)=>r.GetPage(1).Objects.First(o=>o.Kind=="ImageObject").Id!.Value;
 static OfdEditor Edit(OfdReader r,EditLimits? l=null)=>new(r,modificationDate:new(2026,11,5),limits:l);
 static OfdEditor Replace(OfdEditor e,OfdReader r,byte[] image)=>e.ReplaceImage(1,Id(r),image,ImageReplacementMaskMode.PreserveBinary);
 static byte[][] Images(OfdReader r,int page)=>r.GetPage(page).Objects.Where(o=>o.Kind=="ImageObject").Select(o=>r.GetPageResources(page).ReadImageData(o.ResourceId!.Value)).ToArray();
 static void Masks(OfdReader r){for(var p=1;p<=r.GetPageCount();p++)foreach(var o in r.GetPage(p).Objects.Where(o=>o.Kind=="ImageObject"))Yes(r.GetPageResources(p).ReadImageData(o.ImageMask!.Value).SequenceEqual(Mask()));}
 static OfdReader Change(OfdReader r,Action<string,XDocument> xml,Dictionary<string,byte[]>? extra=null)
 {var p=new OfdPackageBuilder();foreach(var n in r.Parts){var b=r.ReadPart(n);if(n.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(n);xml(n,x);b=OfdXml.Serialize(x);}p.AddPart(n,extra!=null&&extra.TryGetValue(n,out var value)?value:b);}if(extra!=null)foreach(var f in extra)if(!r.Parts.Contains(f.Key))p.AddPart(f.Key,f.Value);return Open(p);}
 static void Isolation()
 {using var s=Source();var old=Images(s,1)[0];var png=Png();var e=Replace(Edit(s),s,png);Array.Fill<byte>(png,0);using var r=Open(e.Build());Yes(Images(r,1).Select(b=>Convert.ToHexString(b)).SequenceEqual(new[]{old,Png(),old}.Select(Convert.ToHexString)));Yes(Images(r,2).All(b=>b.SequenceEqual(old)));Masks(r);Yes(Images(s,1).All(b=>b.SequenceEqual(old)));_=PdfExporter.Build(r);}
 static void Composition()
 {using var s=Source();var jpeg=Ofdrw.Imaging.JpegEncoder.EncodeRgb(2,2,[20,160,70,200,70,10,40,50,60,90,100,110]);using var j=Open(Replace(Edit(s),s,jpeg).Build());Yes(Images(j,1).Any(b=>b.SequenceEqual(jpeg)));Masks(j);_=PdfExporter.Build(j);
  using var edited=Open(Replace(Edit(s),s,Png()).DuplicatePage(1,2).RotatePage(1,90).CropPage(2,new(0,0,70,50)).Build());Masks(edited);using var merged=Open(OfdMerger.Build([new(edited,Pages:[1]),new(j,Pages:[1])]));Masks(merged);_=PdfExporter.Build(merged);_=PageRasterizer.Render(merged,1,120,160);
  using var removed=Open(Replace(Edit(s),s,Png()).RemoveObject(1,Id(s)).Build());Yes(!removed.Parts.Any(p=>p.EndsWith("EditedImages.xml",StringComparison.Ordinal)));}
 static void Scopes()
 {using var s=Source();var mask=s.GetPage(1).Objects.First(o=>o.Kind=="ImageObject").ImageMask!.Value;var wrong=PngEncoder.EncodeRgba(1,1,[0,0,0,255]);var old=s.GetResources().Get(mask).DataPath!;
  var local=ResourceDocument.Create(media:[new(mask,"Image","/local-mask.png","PNG")],baseLocation:".");using var shadow=Change(s,(n,x)=>{if(n==s.GetPagePath(1))x.Root!.Element(OfdXml.Namespace+"Content")!.AddBeforeSelf(OfdXml.Element("PageRes","/local.xml"));},new(){["local.xml"]=OfdXml.Serialize(local.ToXml()),["local-mask.png"]=Mask(),[old]=wrong});
  // Call must validate the page-local mask, even though the document resource is wrong-sized.
  Replace(Edit(shadow),shadow,Png());using var wrongLocal=Change(shadow,(_,_)=>{},new(){["local-mask.png"]=wrong});Refuse(()=>Replace(Edit(wrongLocal),wrongLocal,Png()));}
 static void Refusals()
 {using var s=Source();Refuse(()=>Edit(s).ReplaceImage(1,Id(s),Png()));Refuse(()=>Edit(s).ReplaceImage(1,Id(s),Png(),(ImageReplacementMaskMode)999));Refuse(()=>Replace(Edit(s),s,PngEncoder.EncodeRgba(1,1,[1,2,3,255])));
  var path=s.GetResources().Get(s.GetPage(1).Objects.First(o=>o.Kind=="ImageObject").ImageMask!.Value).DataPath!;
  foreach(var bytes in new[]{PngEncoder.EncodeRgba(2,2,Enumerable.Repeat(new byte[]{128,128,128,255},4).SelectMany(x=>x).ToArray()),Png(),Mask()[..^1],new byte[]{1,2,3}}){using var bad=Change(s,(_,_)=>{},new(){[path]=bytes});Refuse(()=>Replace(Edit(bad),bad,Png()));}
  foreach(var value in new[]{"missing","substitution","format","type"}){using var bad=Change(s,(n,x)=>{if(n==s.GetPagePath(1)){var o=x.Descendants(OfdXml.Namespace+"ImageObject").First();if(value=="missing")o.Attribute("ImageMask")!.Remove();if(value=="substitution")o.SetAttributeValue("Substitution",o.RequireAttribute("ResourceID"));}if(value is "format" or "type")foreach(var o in x.Descendants(OfdXml.Namespace+"MultiMedia").Where(o=>o.Attribute("ID")?.Value==s.GetPage(1).Objects.First(o=>o.Kind=="ImageObject").ImageMask!.Value.ToString()))o.SetAttributeValue(value=="format"?"Format":"Type",value=="format"?"JPEG":"Video");});Refuse(()=>Replace(Edit(bad),bad,Png()));}
  var e=Replace(Edit(s),s,Png());var before=Bytes(e.Build());Refuse(()=>Replace(e,s,[1,2,3]));Yes(before.SequenceEqual(Bytes(e.Build())));}
 static void Budgets()
 {using var s=Source();var attempt=Edit(s,new(){MaxReplacementImageAttempts=1});Refuse(()=>Replace(attempt,s,[1,2,3]));Refuse(()=>Replace(attempt,s,Png()));
  foreach(var l in new[]{new EditLimits(){MaxReplacementImageBytes=1},new EditLimits(){MaxReplacementImagePixels=1},new EditLimits(){MaxReplacementImageBytesTotal=Png().Length+Mask().Length-1}})Refuse(()=>Replace(Edit(s,l),s,Png()));
  Replace(Edit(s,new(){MaxReplacementImageBytesTotal=Png().Length+Mask().Length}),s,Png());var e=Edit(s,new(){MaxReplacementImageBytesTotal=3+Mask().Length});Refuse(()=>Replace(e,s,[1,2,3]));Refuse(()=>Replace(e,s,Png()));}
 static void Documents()
 {using var s=Source();var dir=Path.Combine(ThirdTests.AssetDirectory,"masked-image-replacement");Directory.CreateDirectory(dir);var raw=new OfdPackageBuilder();foreach(var p in s.Parts)raw.AddPart(p,s.ReadPart(p));raw.Write(Path.Combine(dir,"source.ofd"),true);File.WriteAllBytes(Path.Combine(dir,"replacement.png"),Png());File.WriteAllBytes(Path.Combine(dir,"mask.png"),Mask());
  var updated=Replace(Edit(s),s,Png()).Build();updated.Write(Path.Combine(dir,"updated.ofd"),true);using var r=Open(updated);File.WriteAllBytes(Path.Combine(dir,"updated.pdf"),PdfExporter.Build(r));var edited=Edit(r).RotatePage(1,90).Build();edited.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er,Pages:[1]),new(r,Pages:[2])]);merged.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(merged);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr));File.WriteAllText(Path.Combine(dir,"plan.json"),JsonSerializer.Serialize(new{modificationDate="2026-11-05",operations=new[]{new{action="replace-image",page=1,@object=Id(s).Value,file="replacement.png",mask="preserve-binary"}}}));}
}
