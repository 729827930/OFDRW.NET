using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class ObjectImageTests
{
 internal static readonly(string,Action)[] Cases=[
 ("Object image replacement isolates other host objects pages and templates",Isolation),
 ("Object image snapshots survive duplicate rotate crop overlay and remove",Composition),
 ("Object image replacement refuses nonimages removed targets mixed selection and invalid input",Refusals),
 ("Object image failed attempts input pixels operation resources and binary output budgets hold",Budgets),
 ("Object image PNG JPEG snapshots and unsigned unrestricted admission hold",Inputs),
 ("Chinese per-object image editing converts duplicates rotates and merges",Documents)];
 static void Yes(bool v){if(!v)throw new Exception("Object image assertion failed");}
 static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or NotSupportedException or InvalidDataException or KeyNotFoundException){return;}throw new Exception("Expected object image refusal");}
 static byte[] Png()=>PngEncoder.EncodeRgba(2,2,[20,160,70,255,240,70,10,180,50,70,220,0,80,20,160,255]);
 static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
 static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
 static OfdReader Source()
 {
  var d=new FixedDocumentBuilder(new("object-image233",Title:"中文图片更新",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var image=d.AddRgbImage(2,2,[240,20,50,240,20,50,240,20,50,240,20,50]);var t=d.AddTemplate();t.AddImage(image,new(5,5,10,10));
  for(var n=0;n<2;n++){var p=d.AddPage().UseTemplate(t.Id);p.AddText("中文表单",new(20,5,50,10),font,4,y:5);p.AddImage(image,new(10,20,20,20));p.AddImage(image,new(45,20,20,20));}
  return Open(d.BuildPackage());
 }
 static OfdId Id(OfdReader r)=>r.GetPage(1).Objects.First(o=>o.Kind=="ImageObject").Id!.Value;
 static OfdEditor Edit(OfdReader r,EditLimits? l=null)=>new(r,modificationDate:new(2026,11,5),limits:l);
 static byte[][] Images(OfdReader r,int page)=>r.GetPage(page).Objects.Where(o=>o.Kind=="ImageObject").Select(o=>r.GetPageResources(page).ReadImageData(o.ResourceId!.Value)).ToArray();
 static void Isolation()
 {
  using var s=Source();var old=Images(s,1)[0];using var n=Open(Edit(s).ReplaceImage(1,Id(s),Png()).Build());var a=Images(n,1);Yes(a.Length==3&&a[0].SequenceEqual(old)&&a[1].SequenceEqual(Png())&&a[2].SequenceEqual(old));Yes(Images(n,2).All(b=>b.SequenceEqual(old)));Yes(Images(s,1).All(b=>b.SequenceEqual(old)));_=PdfExporter.Build(n);
 }
 static void Composition()
 {
  using var s=Source();var old=Images(s,1)[0];var e=Edit(s).ReplaceImage(1,Id(s),Png()).DuplicatePage(1,2);e.ReplaceImage(2,Id(s),old).RotatePage(1,90).CropPage(2,new(0,0,70,50));using var n=Open(e.Build());Yes(n.GetPageCount()==3&&Images(n,1).Count(b=>b.SequenceEqual(Png()))==1&&Images(n,2).All(b=>b.SequenceEqual(old)));_=PdfExporter.Build(n);
  using var removed=Open(Edit(s).ReplaceImage(1,Id(s),Png()).RemoveObject(1,Id(s)).Build());Yes(Images(removed,1).All(b=>b.SequenceEqual(old)));Yes(!removed.Parts.Any(p=>p.EndsWith("EditedImages.xml",StringComparison.Ordinal)));
  using var over=Open(Edit(s).ReplaceImage(1,Id(s),Png()).OverlayPage(1,s,2,dx:2,dy:2).Build());Yes(Images(over,1).Count(b=>b.SequenceEqual(Png()))==1);_=PdfExporter.Build(over);
 }
 static void Refusals()
 {
  using var s=Source();Refuse(()=>Edit(s).ReplaceImage(1,s.GetPage(1).TextObjects.First().Id,Png()));Refuse(()=>Edit(s).RemoveObject(1,Id(s)).ReplaceImage(1,Id(s),Png()));Refuse(()=>Edit(s).OverlayPage(1,s,2).ReplaceImage(1,Id(s),Png()));Refuse(()=>Edit(s).ReplaceImage(1,new(999999),Png()));
  var masked=new OfdPackageBuilder();foreach(var path in s.Parts){var data=s.ReadPart(path);if(path==s.GetPagePath(1)){using var stream=new MemoryStream(data);var x=OfdXml.Load(stream);var image=x.Descendants(OfdXml.Namespace+"ImageObject").First();image.SetAttributeValue("ImageMask",image.RequireAttribute("ResourceID"));data=OfdXml.Serialize(x);}masked.AddPart(path,data);}using(var m=Open(masked))Refuse(()=>Edit(m).ReplaceImage(1,Id(m),Png()));
  var e=Edit(s).ReplaceImage(1,Id(s),Png());var before=Bytes(e.Build());Refuse(()=>e.ReplaceImage(1,Id(s),[1,2,3]));Yes(before.SequenceEqual(Bytes(e.Build())));
 }
 static void Budgets()
 {
  using var s=Source();var e=Edit(s,new(){MaxReplacementImageAttempts=1});Refuse(()=>e.ReplaceImage(1,new(999999),Png()));Refuse(()=>e.ReplaceImage(1,Id(s),Png()));
  foreach(var l in new[]{new EditLimits(){MaxReplacementImageBytes=1},new EditLimits(){MaxReplacementImagePixels=1},new EditLimits(){MaxReplacementImageBytesTotal=1},new EditLimits(MaxOperationWork:1)})Refuse(()=>Edit(s,l).ReplaceImage(1,Id(s),Png()));
  var input=Edit(s,new(){MaxReplacementImageBytesTotal=Png().Length});Refuse(()=>input.ReplaceImage(1,Id(s),new byte[Png().Length]));Refuse(()=>input.ReplaceImage(1,Id(s),Png()));
  Refuse(()=>Edit(s,new(Merge:new(MaxResources:2))).ReplaceImage(1,Id(s),Png()).Build());var binary=s.GetResourcePaths().SelectMany(p=>Ofdrw.Core.ResourceDocument.Parse(s.ReadXmlPart(p)).Resources).Where(r=>r.Kind is ResourceKind.Font or ResourceKind.MultiMedia).Sum(r=>s.GetResources().ReadData(r.Id).LongLength);
  Refuse(()=>Edit(s,new(Merge:new(MaxBinaryBytes:binary))).ReplaceImage(1,Id(s),Png()).Build());Refuse(()=>Edit(s,new(){MaxReplacementImageAttempts=0}));
 }
 static void Inputs()
 {
  using var s=Source();var bytes=Png();var e=Edit(s).ReplaceImage(1,Id(s),bytes);Array.Fill<byte>(bytes,0);using var n=Open(e.Build());Yes(Images(n,1).Any(b=>b.SequenceEqual(Png())));
  var jpg=Ofdrw.Imaging.JpegEncoder.EncodeRgb(2,1,[20,160,70,200,70,10]);using var j=Open(Edit(s).ReplaceImage(1,Id(s),jpg).Build());Yes(Images(j,1).Any(b=>b.SequenceEqual(jpg)));_=PdfExporter.Build(j);
  foreach(var signed in new[]{true,false})
  {
   var p=new OfdPackageBuilder();foreach(var path in s.Parts){var data=s.ReadPart(path);if(path==(signed?"OFD.xml":s.GetDocumentPath())){using var stream=new MemoryStream(data);var x=OfdXml.Load(stream);if(signed)x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","never-read"));else x.Root!.Add(OfdXml.Element("Permissions",OfdXml.Element("Edit",false)));data=OfdXml.Serialize(x);}p.AddPart(path,data);}using var bad=Open(p);Refuse(()=>Edit(bad));
  }
 }
 static void Documents()
 {
  using var s=Source();var path=Path.Combine(ThirdTests.AssetDirectory,"object-image");Directory.CreateDirectory(path);var original=new OfdPackageBuilder();foreach(var p in s.Parts)original.AddPart(p,s.ReadPart(p));original.Write(Path.Combine(path,"source.ofd"),true);File.WriteAllBytes(Path.Combine(path,"replacement.png"),Png());
  var result=Edit(s).ReplaceImage(1,Id(s),Png()).Build();result.Write(Path.Combine(path,"updated.ofd"),true);using var r=Open(result);File.WriteAllBytes(Path.Combine(path,"updated.pdf"),PdfExporter.Build(r));var ed=Edit(r).RotatePage(1,90).Build();ed.Write(Path.Combine(path,"edited.ofd"),true);using var er=Open(ed);var merge=OfdMerger.Build([new(er,Pages:[1]),new(r,Pages:[2])]);merge.Write(Path.Combine(path,"merged.ofd"),true);using var mr=Open(merge);File.WriteAllBytes(Path.Combine(path,"merged.pdf"),PdfExporter.Build(mr));
  File.WriteAllText(Path.Combine(path,"plan.json"),JsonSerializer.Serialize(new{modificationDate="2026-11-05",operations=new[]{new{action="replace-image",page=1,@object=Id(s).Value,file="replacement.png"}}}));
 }
}
