using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class GroupedPathCollectionTests
{
 internal static readonly(string,Action)[] Cases=[
  ("Grouped multi-path annotations retain depth-first order all identities and immutable structure",Read),
  ("Grouped multi-path annotation edits preserve structure while rebinding all leaves",Editing),
  ("Grouped multi-path page transforms and merge retain every hidden and visible leaf",Transforms),
  ("Grouped annotation rejects hidden mixed contents metadata duplicate identities and lossy replacement",Rejects),
  ("Grouped multi-path depth block leaf and command budgets remain bounded",Budgets),
  ("Grouped Chinese handwritten appearance generates reusable PDF and editmerge samples",Samples)
 ];
 static readonly XNamespace O=OfdXml.Namespace;
 static readonly DateOnly Date=new(2026,11,5);
 static string Fixture=>Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../samples/documents/multi-path-annotations/source.ofd"));
 static void Yes(bool v){if(!v)throw new Exception("Grouped path collection assertion failed");}
 static void Same(byte[]a,byte[]b)=>Yes(a.SequenceEqual(b));
 static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected grouped multi-path refusal");}
 static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
 static OfdPackageBuilder Change(OfdReader r,Action<string,XDocument> edit)
 {var b=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(n);edit(n,x);b.AddXml(n,x);}else b.AddPart(n,r.ReadPart(n));}return b;}
 static OfdPackageBuilder Source()
 {
  using var r=OfdReader.Open(Fixture);var next=r.GetDefinitionIds().Concat(r.GetAnnotationAppearances().SelectMany(p=>p.Annotations).SelectMany(a=>a.DefinitionIds)).Max(x=>x.Value);var max=next+8;
  return Change(r,(n,x)=>{if(n==r.GetDocumentPath())x.Root!.RequireElement("CommonData").RequireElement("MaxUnitID").Value=max.ToString();if(x.Root!.Name!=O+"PageAnnot")return;
   foreach(var note in x.Root.Elements()){var app=note.RequireElement("Appearance");var leaves=app.Elements().ToArray();app.RemoveNodes();app.Add(leaves[0],OfdXml.Element("PageBlock",new XAttribute("ID",++next),leaves[1],OfdXml.Element("PageBlock",new XAttribute("ID",++next),leaves[2])),OfdXml.Element("PageBlock",new XAttribute("ID",++next),leaves[3]),OfdXml.Element("PageBlock",new XAttribute("ID",++next)));}
  });
 }
 static GroupedAnnotation Note(OfdReader r)=>(GroupedAnnotation)r.GetPageAnnotationAppearances(1).Single();
 static string Shape(XElement x)=>x.Name.LocalName+"("+string.Join(",",x.Elements().Where(e=>e.Name==O+"PageBlock"||e.Name==O+"PathObject").Select(Shape))+")";
 static void Read()
 {
  using var r=Open(Source());using var control=OfdReader.Open(Fixture);var a=Note(r);Yes(a.Structure.Blocks==4&&a.Structure.Objects==4&&a.Structure.Depth==2&&a.DrawingObjectCount==4&&a.DefinitionIds.Count==9);Yes(a.Primitive is PathCollectionAnnotation);
  Yes(a.DrawingObjects.Select(o=>o.Id).SequenceEqual(control.GetPageAnnotationAppearances(1).Single().DrawingObjects.Select(o=>o.Id)));Refuse(()=>{_=a.DrawingObject;});var raw=a.ToXml();raw.RequireElement("Appearance").RemoveNodes();Yes(Note(r).Structure.Objects==4);
  for(var n=1;n<=2;n++)Same(PageRasterizer.Render(r,n,200,160),PageRasterizer.Render(control,n,200,160));
 }
 static void Editing()
 {
  using var r=Open(Source());var a=Note(r);using var wrapped=Open(new OfdAnnotationEditor(r,Date).WrapInPageBlocks(1,a.Id,2).Build());var w=Note(wrapped);Yes(w.Structure.Blocks==6&&w.Structure.Depth==4&&w.DrawingObjectCount==4);Same(PageRasterizer.Render(r,1,200,160),PageRasterizer.Render(wrapped,1,200,160));
  using var flat=Open(new OfdAnnotationEditor(wrapped,Date).UnwrapPageBlocks(1,w.Id).Build());Yes(flat.GetPageAnnotationAppearances(1).Single()is PathCollectionAnnotation);Same(PageRasterizer.Render(r,1,200,160),PageRasterizer.Render(flat,1,200,160));
  using var moved=Open(new OfdAnnotationEditor(r,new(2026,11,6)).Move(1,a.Id,2).Build());Yes(moved.GetPageAnnotationAppearances(1).Count==0);var movedNote=(GroupedAnnotation)moved.GetPageAnnotationAppearances(2).Single(n=>n.Id==a.Id);Yes(Shape(a.ToXml().RequireElement("Appearance"))==Shape(movedNote.ToXml().RequireElement("Appearance")));Yes(movedNote.Metadata.LastModificationDate==new DateOnly(2026,11,6));
 }
 static void Transforms()
 {
  using var r=Open(Source());using var c=OfdReader.Open(Fixture);var shape=Shape(Note(r).ToXml().RequireElement("Appearance"));
  foreach(var angle in new[]{90,180,270}){using var a=Open(new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,200,160)).RotatePage(1,angle).Build());using var b=Open(new OfdEditor(c,modificationDate:Date).FitPage(1,new(0,0,200,160)).RotatePage(1,angle).Build());Yes(Shape(Note(a).ToXml().RequireElement("Appearance"))==shape);Same(PageRasterizer.Render(a,1,200,160),PageRasterizer.Render(b,1,200,160));}
  using var crop=Open(new OfdEditor(r,modificationDate:Date).CropPage(1,new(20,25,45,35)).DuplicatePage(1,3).Build());using var merged=Open(OfdMerger.Build([new(crop),new(r)]));var ids=merged.GetAnnotationAppearances().SelectMany(p=>p.Annotations).SelectMany(a=>a.DefinitionIds).ToArray();Yes(ids.Length==45&&ids.Distinct().Count()==45);Yes(merged.GetAnnotationAppearances().SelectMany(p=>p.Annotations).All(a=>a.DrawingObjectCount==4&&!((PathCollectionAnnotation)((GroupedAnnotation)a).Primitive).Paths[3].AppearanceVisible));_=PdfExporter.Build(merged,flattenAnnotations:true);
 }
 static void Rejects()
 {
  using var r=Open(Source());var raw=Note(r).ToXml();foreach(var mode in new[]{"alpha","ctm","text","appearance-text","mixed","duplicate","note-id","hidden","unknown"})
  {
   var x=new XElement(raw);var app=x.RequireElement("Appearance");var block=app.Descendants(O+"PageBlock").First();var paths=app.Descendants(O+"PathObject").ToArray();switch(mode){case"alpha":block.SetAttributeValue("Alpha",100);break;case"ctm":block.SetAttributeValue("CTM","1 0 0 1 0 0");break;case"text":block.Add("bad");break;case"appearance-text":app.Add("bad");break;case"mixed":paths[2].Name=O+"TextObject";break;case"duplicate":block.SetAttributeValue("ID",paths[3].RequireAttribute("ID"));break;case"note-id":paths[2].SetAttributeValue("ID",x.RequireAttribute("ID"));break;case"hidden":x.SetAttributeValue("Visible",false);paths[3].RequireElement("AbbreviatedData").Value="M -1 -1 L 5 5";break;case"unknown":block.Add(OfdXml.Element("Action"));break;}
   Refuse(()=>GroupedAnnotation.Parse(x,_=>new ColorSpaceDefinition()));
  }
  var a=Note(r);var replacement=a.Primitive.ToXml();replacement.RequireElement("Appearance").Elements().Last().Remove();var shorter=PathCollectionAnnotation.Parse(replacement,r.GetResources().GetColorSpace);Refuse(()=>a.ReplacePrimitive(shorter));
  using var invalid=Open(Change(r,(n,x)=>{if(x.Root!.Name==O+"PageAnnot")x.Descendants(O+"PageBlock").First().SetAttributeValue("Visible",false);}));using var output=new MemoryStream();output.Write([1,2]);output.Position=1;Refuse(()=>PdfExporter.Write(invalid,output,flattenAnnotations:true));Same([1,2],output.ToArray());Yes(output.Position==1);
 }
 static void Budgets()
 {
  using var r=Open(Source());var a=Note(r);Refuse(()=>GroupedAnnotation.Wrap(a,Enumerable.Range(100,7).Select(n=>new OfdId((uint)n))));
  var raw=a.ToXml();var app=raw.RequireElement("Appearance");for(var i=0;i<61;i++)app.Add(OfdXml.Element("PageBlock",new XAttribute("ID",100+i)));Refuse(()=>GroupedAnnotation.Parse(raw,_=>new ColorSpaceDefinition()));
  raw=a.ToXml();raw.Descendants(O+"AbbreviatedData").First().Value="M 1 1 "+string.Concat(Enumerable.Repeat("L 2 2 ",2049));Refuse(()=>GroupedAnnotation.Parse(raw,_=>new ColorSpaceDefinition()));
  raw=a.ToXml();app=raw.RequireElement("Appearance");var leaf=app.Descendants(O+"PathObject").First();for(var i=0;i<61;i++){var copy=new XElement(leaf);copy.SetAttributeValue("ID",200+i);app.Add(copy);}Refuse(()=>GroupedAnnotation.Parse(raw,_=>new ColorSpaceDefinition()));
 }
 static void Samples()
 {var folder=Path.Combine(ThirdTests.AssetDirectory,"grouped-path-annotations");Directory.CreateDirectory(folder);var source=Source();source.Write(Path.Combine(folder,"source.ofd"),true);using var r=Open(source);File.WriteAllBytes(Path.Combine(folder,"source.pdf"),PdfExporter.Build(r,flattenAnnotations:true));var edited=new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,200,160)).RotatePage(1,90).Build();edited.Write(Path.Combine(folder,"edited.ofd"),true);using var e=Open(edited);var merged=OfdMerger.Build([new(e),new(r,Pages:[1])]);merged.Write(Path.Combine(folder,"merged.ofd"),true);using var m=Open(merged);File.WriteAllBytes(Path.Combine(folder,"merged.pdf"),PdfExporter.Build(m,flattenAnnotations:true));}
}
