using System.Text.Json;
using Ofdrw.Core;using Ofdrw.Writer;using Ofdrw.Reader;using Ofdrw.Tool;using Ofdrw.Packaging;using Ofdrw.Converter;using Ofdrw.Graphics;
var dir=Path.GetFullPath(args[0]);var checks=new List<object>();
void Check(string name,bool pass){checks.Add(new{name,pass});if(!pass)throw new Exception(name);}
void Reject<T>(string name,Action action)where T:Exception{try{action();}catch(T){Check(name,true);return;}throw new Exception("Accepted "+name);}
byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b)));
var date=new DateOnly(2026,10,28);var doc=new FixedDocumentBuilder(new("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"),new(0,0,60,40));
for(int i=0;i<2;i++)doc.AddPage().AddPath(PathData.Parse("M 0 0 L 60 0 L 60 40 L 0 40 C"),new(0,0,60,40),false,true,fillColor:new(30,80,130));
var b=doc.BuildPackage();b.Write(Path.Combine(dir,"body.ofd"));using var source=Open(b);var png=File.ReadAllBytes(Path.Combine(dir,"owned-2x3.png"));
ImageAnnotationDefinition Def(int rotation)=>new(new(12,8,12,18),128,"独立作者",date,"asymmetric owned six cells",ReadOnly:false,Rotation:rotation);
var e=new OfdAnnotationEditor(source,date);var own=png.ToArray();var id=e.AddImage(1,Def(0),own);Array.Clear(own);var second=e.AddImage(2,Def(0),png);
using var r=Open(e.Build());var n=(ImageAnnotation)r.GetPageAnnotationAppearances(1).Single();Check("owned PNG snapshot",r.GetResources().ReadImageData(n.ResourceId).SequenceEqual(png));Check("new asset dedup",((ImageAnnotation)r.GetPageAnnotationAppearances(2).Single()).ResourceId==n.ResourceId);
Check("full collection survives legacy throw",r.GetAnnotationAppearances().Sum(x=>x.Annotations.Count)==2);Reject<NotSupportedException>("legacy full Path-only rejection",()=>r.GetAnnotations());Check("full cache after legacy throw",r.GetPageAnnotationAppearances(1).Count==1);
foreach(var part in source.Parts.Where(p=>p!="OFD.xml"&&p!=source.GetDocumentPath()))Check("unchanged source part "+part,source.ReadPart(part).SequenceEqual(r.ReadPart(part)));
var before=Bytes(e.Build());Reject<NotSupportedException>("unsupported rotation atomic",()=>e.AddImage(1,Def(45),png));Reject<NotSupportedException>("bad PNG atomic",()=>e.AddImage(1,Def(0),new byte[]{1,2,3}));Check("failed image operations no output mutation",before.SequenceEqual(Bytes(e.Build())));
foreach(var rot in new[]{0,90,180,270}){
var editor=new OfdAnnotationEditor(source,date);editor.AddImage(1,Def(rot),png);var pack=editor.Build();pack.Write(Path.Combine(dir,$"orientation-{rot}.ofd"));using var rr=Open(pack);File.WriteAllBytes(Path.Combine(dir,$"orientation-{rot}.pdf"),PdfExporter.Build(rr,flattenAnnotations:true));File.WriteAllBytes(Path.Combine(dir,$"orientation-{rot}-native.png"),PngEncoder.EncodeRgb(240,160,PageRasterizer.Render(rr,1,240,160)));
Check($"orientation {rot} parse",((ImageAnnotation)rr.GetPageAnnotationAppearances(1).Single()).Image.Rotation==rot);
}
var clip=new OfdAnnotationEditor(source,date);clip.AddImage(1,Def(0)with{Viewport=new(12,8,6,18)},png);using(var cr=Open(clip.Build()))File.WriteAllBytes(Path.Combine(dir,"viewport-native.png"),PngEncoder.EncodeRgb(240,160,PageRasterizer.Render(cr,1,240,160)));
var moved=new OfdAnnotationEditor(r,date);moved.UpdateImage(1,id,Def(90)with{Remark="empty bytes retain asset"}).Move(1,id,2);using(var mr=Open(moved.Build())){var list=mr.GetPageAnnotationAppearances(2);Check("move appends order",list.Last().Id==id);Check("update no bytes retains asset",((ImageAnnotation)list.Last()).ResourceId==n.ResourceId);Check("move stamps fixed date",list.Last().Metadata.LastModificationDate==date);}
var locked=new OfdAnnotationEditor(r,date);locked.UpdateImage(1,id,Def(0)with{ReadOnly=true});using(var lr=Open(locked.Build())){var le=new OfdAnnotationEditor(lr,date);Reject<NotSupportedException>("readonly cannot unlock",()=>le.UpdateImage(1,id,Def(0)));Reject<NotSupportedException>("readonly remove",()=>le.Remove(1,id));}
Reject<NotSupportedException>("default PDF refuses images",()=>PdfExporter.Build(r));
File.WriteAllText(Path.Combine(dir,"api-checks.json"),JsonSerializer.Serialize(new{passed=true,checks},new JsonSerializerOptions{WriteIndented=true}));
