using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Tool;

internal static class PathCollectionAnnotationTests
{
 internal static readonly(string,Action)[] Cases=[
  ("Multi-path appearance retains ordered paints identities and immutable snapshots",Read),
  ("Multi-path appearance refuses mixed leaves duplicate IDs hidden invalid geometry and unequal clips",Rejects),
  ("Multi-path appearance enforces per-appearance and aggregate reader budgets",Budgets),
  ("Multi-path appearance survives exact fit rotation crop duplication and merge",Transforms),
  ("Opt-in native quadrant round strokes retain exact2ppm coverage after scaling and rotation",RoundCoverage),
  ("Multi-path annotation editor moves and removes whole appearance without dropping leaves",Editing),
  ("Chinese multi-stroke annotations match independent body controls and save reusable samples",Samples)
 ];
 static readonly DateOnly Date=new(2026,11,5);
 static readonly XNamespace O=OfdXml.Namespace;
 static void Yes(bool value){if(!value)throw new Exception("Multi-path assertion failed");}
 static void Same(byte[] a,byte[] b)=>Yes(a.SequenceEqual(b));
 static void Reject(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected multi-path refusal");}
 static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
 static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p)));
 static OfdPackageBuilder Change(OfdReader r,Action<string,XDocument> edit)
 {var output=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(n);edit(n,x);output.AddXml(n,x);}else output.AddPart(n,r.ReadPart(n));}return output;}
 static OfdPackageBuilder Source()
 {
  var d=new FixedDocumentBuilder(new("paths244",Title:"中文多笔画批注",CreationDate:Date),new(0,0,100,80));var f=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));for(var i=0;i<2;i++)d.AddPage().AddText("中文表单",new(5,3,90,12),f,5,y:8);
  using var baseReader=Open(d.BuildPackage());var e=new OfdAnnotationEditor(baseReader,Date);for(var p=1;p<=2;p++)e.AddRectangle(p,new(new(15,20,60,45),new(180,30,60,180),"owned",Date,"多笔画",ReadOnly:false));using var r=Open(e.Build());var next=r.GetDocument().MaxUnitId;
  return Change(r,(n,x)=>{if(n==r.GetDocumentPath())x.Root!.RequireElement("CommonData").RequireElement("MaxUnitID").Value=(r.GetDocument().MaxUnitId+6).ToString();if(x.Root!.Name!=O+"PageAnnot")return;foreach(var note in x.Root.Elements()){var a=note.RequireElement("Appearance");var first=a.RequireElement("PathObject");first.SetAttributeValue("Boundary","0 0 60 45");first.RequireElement("AbbreviatedData").Value="M 5 5 L 45 5 L 45 30 L 5 30 C";
   var p1=new PathObject(new(++next),new(0,0,60,45),PathData.Parse("M 8 12 Q 30 3 50 24 B 40 38 15 38 8 24"),Stroke:true,Fill:false,Style:new(LineWidth:2,Alpha:210,StrokeColor:new OfdColor([20,60,210],alpha:170)){Cap="Round",Join="Round"}).ToXml();a.Add(p1);
   var p2=new PathObject(new(++next),new(0,0,60,45),PathData.Parse("M 12 16 L 50 16 L 50 36 L 12 36 C"),Stroke:false,Fill:true,Style:new(Alpha:150,FillColor:new OfdColor([30,190,90],alpha:180))).ToXml();a.Add(p2);
   var hidden=new XElement(p1);hidden.SetAttributeValue("ID",++next);hidden.SetAttributeValue("Visible",false);a.Add(hidden);
  }});
 }
 static PathCollectionAnnotation Note(OfdReader r)=>(PathCollectionAnnotation)r.GetPageAnnotationAppearances(1).Single();
 static OfdPackageBuilder Control(OfdReader r)
 {
  var next=r.GetDefinitionIds().Max(i=>i.Value)+100;var pagePaths=Enumerable.Range(1,r.GetPageCount()).ToDictionary(n=>r.GetPagePath(n),n=>n);
  return Change(r,(path,x)=>{if(path==r.GetDocumentPath()){x.Root!.Element(O+"Annotations")?.Remove();x.Root.RequireElement("CommonData").RequireElement("MaxUnitID").Value=(next+100).ToString();}
   if(pagePaths.TryGetValue(path,out var number))foreach(var note in r.GetPageAnnotationAppearances(number)){var a=note.ToXml().RequireElement("Appearance");var boundary=a.RequireAttribute("Boundary");foreach(var original in a.Elements()){var g=new XElement(original);g.SetAttributeValue("ID",++next);g.SetAttributeValue("Boundary",boundary);x.Root!.RequireElement("Content").Add(OfdXml.Element("Layer",new XAttribute("ID",++next),new XAttribute("Type","Body"),g));}}
  });
 }
 static void Read()
 {using var r=Open(Source());var a=Note(r);Yes(a.Paths.Count==4&&a.DrawingObjectCount==4&&a.DefinitionIds.Count==5&&a.DrawingObjects.Count==4);Reject(()=>{_=a.DrawingObject;});Reject(()=>r.GetAnnotations());var raw=a.ToXml();raw.RequireElement("Appearance").Elements().Last().Remove();Yes(a.Paths.Count==4&&a.ToXml().RequireElement("Appearance").Elements().Count()==4);var drawn=a.DrawingObjects[0].ToXml();drawn.SetAttributeValue("Alpha",0);Yes(a.DrawingObjects[0].ToXml().RequireAttribute("Alpha")=="180");Yes(a.AppearanceVisible&&!a.Paths[3].AppearanceVisible);Yes(r.GetDrawingSequence(1).Count>0);}
 static void Rejects()
 {
  using var r=Open(Source());var raw=Note(r).ToXml();foreach(var mode in new[]{"duplicate","mixed","group","ctm","arc","hidden","frame","clip","flag","color"})
  {var x=new XElement(raw);var a=x.RequireElement("Appearance");var leaves=a.Elements().ToArray();switch(mode){case"duplicate":leaves[1].SetAttributeValue("ID",leaves[0].RequireAttribute("ID"));break;case"mixed":leaves[1].Name=O+"ImageObject";break;case"group":leaves[1].ReplaceWith(OfdXml.Element("PageBlock",new XAttribute("ID",9000),leaves[1]));break;case"ctm":leaves[1].SetAttributeValue("CTM","1 0 0 1 0 0");break;case"arc":leaves[1].RequireElement("AbbreviatedData").Value="M 4 4 A 2 2 0 0 1 8 8";break;case"hidden":x.SetAttributeValue("Visible",false);leaves[3].RequireElement("AbbreviatedData").Value="M -1 -1 L 5 5";break;case"frame":leaves[1].SetAttributeValue("Boundary","1 0 60 45");break;case"clip":leaves[1].Add(ClipSet.Polygon(PathData.Parse("M 5 5 L 35 5 L 35 25 L 5 25 C")).ToXml());break;case"flag":x.SetAttributeValue("NoZoom",true);break;case"color":leaves[2].RequireElement("FillColor").Add(OfdXml.Element("Unknown"));break;}
   Reject(()=>PathCollectionAnnotation.Parse(x,_=>new ColorSpaceDefinition()));
  }
  using var bad=Open(Change(r,(n,x)=>{if(x.Root!.Name==O+"PageAnnot"){var a=x.Root.Elements().First();a.SetAttributeValue("Visible",false);a.RequireElement("Appearance").Elements().Last().SetAttributeValue("CTM","1 0 0 1 0 0");}}));
  foreach(var write in new Action<Stream>[]{s=>PdfExporter.Write(bad,s,flattenAnnotations:true),s=>SvgPageExporter.Write(bad,1,s,new(FlattenAnnotations:true))}){using var s=new MemoryStream();s.Write([5,6]);s.Position=1;Reject(()=>write(s));Same([5,6],s.ToArray());Yes(s.Position==1);}
 }
 static void Budgets()
 {
  using var r=Open(Source());var raw=Note(r).ToXml();var a=raw.RequireElement("Appearance");var leaf=new XElement(a.Elements().First());a.RemoveNodes();for(var i=0;i<64;i++){var c=new XElement(leaf);c.SetAttributeValue("ID",1000+i);a.Add(c);}Yes(PathCollectionAnnotation.Parse(raw,_=>new ColorSpaceDefinition()).Paths.Count==64);var extra=new XElement(leaf);extra.SetAttributeValue("ID",9999);a.Add(extra);Reject(()=>PathCollectionAnnotation.Parse(raw,_=>new ColorSpaceDefinition()));
  a.RemoveNodes();for(var i=0;i<9;i++){var c=new XElement(leaf);c.SetAttributeValue("ID",1000+i);c.RequireElement("AbbreviatedData").Value="M 5 5 "+string.Concat(Enumerable.Range(0,254).Select(n=>n%2==0?"L 45 5 ":"L 5 30 "))+"C";a.Add(c);}Reject(()=>PathCollectionAnnotation.Parse(raw,_=>new ColorSpaceDefinition()));
  using var excess=Open(Change(r,(n,x)=>{if(x.Root!.Name!=O+"PageAnnot")return;var prototype=new XElement(x.Root.Elements().First());x.Root.RemoveNodes();for(var i=0;i<65;i++){var c=new XElement(prototype);c.SetAttributeValue("ID",1000+i*100);var app=c.RequireElement("Appearance");app.RemoveNodes();for(var j=0;j<64;j++){var child=new XElement(leaf);child.SetAttributeValue("ID",1001+i*100+j);app.Add(child);}x.Root.Add(c);}}));Reject(()=>excess.GetAnnotationAppearances());
 }
 static void Transforms()
 {
  using var r=Open(Source());using var control=Open(Control(r));foreach(var scale in new[]{.5,2d})foreach(var turn in new[]{0,90,180,270}){var e=new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,100*scale,80*scale));var c=new OfdEditor(control,modificationDate:Date).FitPage(1,new(0,0,100*scale,80*scale));if(turn!=0){e.RotatePage(1,turn);c.RotatePage(1,turn);}using var a=Open(e.Build());using var b=Open(c.Build());Yes(Note(a).Paths.Count==4&&!Note(a).Paths[3].AppearanceVisible);Same(PageRasterizer.Render(a,1,200,160),PageRasterizer.Render(b,1,200,160));}
  using var crop=Open(new OfdEditor(r,modificationDate:Date).CropPage(1,new(20,25,45,35)).DuplicatePage(1,3).Build());using var merged=Open(OfdMerger.Build([new(crop),new(r)]));var ids=merged.GetAnnotationAppearances().SelectMany(p=>p.Annotations).SelectMany(a=>a.DefinitionIds).ToArray();Yes(ids.Length==ids.Distinct().Count());Yes(merged.GetPageAnnotationAppearances(1).Single().DrawingObjectCount==4);_=PdfExporter.Build(merged,flattenAnnotations:true);
 }
 static void RoundCoverage()
 {
  using var r=Open(Source());using var control=Open(Control(r));
  foreach(var turn in new[]{90,180,270})
  {
   using var a=Open(new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,200,160)).RotatePage(1,turn).Build());
   using var b=Open(new OfdEditor(control,modificationDate:Date).FitPage(1,new(0,0,200,160)).RotatePage(1,turn).Build());
   Same(PageRasterizer.RenderAtPixelsPerMillimeterWithOptions(a,1,2,new(){QuadrantRoundStrokes=true}),PageRasterizer.RenderAtPixelsPerMillimeterWithOptions(b,1,2,new(){QuadrantRoundStrokes=true}));
  }
 }
 static void Editing()
 {using var r=Open(Source());var a=Note(r);var editor=new OfdAnnotationEditor(r,Date).Move(1,a.Id,2);using var moved=Open(editor.Build());Yes(moved.GetPageAnnotationAppearances(1).Count==0&&moved.GetPageAnnotationAppearances(2).Count==2&&moved.GetPageAnnotationAppearances(2).All(n=>n.DrawingObjectCount==4));var remove=new OfdAnnotationEditor(moved,Date);remove.Remove(2,a.Id);using var removed=Open(remove.Build());Yes(removed.GetPageAnnotationAppearances(2).Count==1);using var wrapped=Open(new OfdAnnotationEditor(r,Date).WrapInPageBlocks(1,a.Id,1).Build());Yes(wrapped.GetPageAnnotationAppearances(1).Single().DrawingObjectCount==4);}
 static void Samples()
 {using var r=Open(Source());using var c=Open(Control(r));for(var p=1;p<=2;p++)Same(PageRasterizer.Render(r,p,200,160),PageRasterizer.Render(c,p,200,160));var root=Path.Combine(ThirdTests.AssetDirectory,"multi-path-annotations");Directory.CreateDirectory(root);File.WriteAllBytes(Path.Combine(root,"source.ofd"),Bytes(Source()));File.WriteAllBytes(Path.Combine(root,"control.ofd"),Bytes(Control(r)));File.WriteAllBytes(Path.Combine(root,"source.pdf"),PdfExporter.Build(r,flattenAnnotations:true));var e=new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,200,160)).RotatePage(1,90).Build();e.Write(Path.Combine(root,"edited.ofd"),true);using var er=Open(e);var merged=OfdMerger.Build([new(er),new(r,Pages:[1])]);merged.Write(Path.Combine(root,"merged.ofd"),true);using var mr=Open(merged);File.WriteAllBytes(Path.Combine(root,"merged.pdf"),PdfExporter.Build(mr,flattenAnnotations:true));}
}
