using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;
var output=Path.GetFullPath(args[0]);Directory.CreateDirectory(output);var font=File.ReadAllBytes(args[1]);var ttf=File.ReadAllBytes(args[2]);
OfdReader Open(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);m.Position=0;return OfdReader.Open(m);}
FixedDocumentBuilder Source(string label,int n){var d=new FixedDocumentBuilder(new("owned-"+label,Title:label,Author:"Owned reviewer",CreationDate:new(2020,1,2)),new(20,30,80,60));var f=d.AddEmbeddedFont("Owned OFL layout",font);for(int i=1;i<=n;i++)d.AddPage().AddText(label+i,new(25,35,60,10),f,5,y:7);return d;}
using var a=Open(Source("A",4).BuildPackage());using var b=Open(Source("B",2).BuildPackage());var rng=new Random(120022);int randomPass=0;
for(int test=0;test<200;test++){
 var e=new OfdEditor(a,modificationDate:new(2026,10,27));var expected=new List<string>{"A1","A2","A3","A4"};
 for(int op=0;op<20;op++)switch(rng.Next(6)){
  case 0:if(expected.Count>1){var i=rng.Next(expected.Count);e.RemovePages([i+1]);expected.RemoveAt(i);}break;
  case 1:{var i=rng.Next(expected.Count);var j=rng.Next(expected.Count);e.MovePage(i+1,j+1);var s=expected[i];expected.RemoveAt(i);expected.Insert(j,s);break;}
  case 2:if(expected.Count<15){var i=rng.Next(expected.Count);var j=rng.Next(expected.Count+1);e.DuplicatePage(i+1,j+1);expected.Insert(j,expected[i]);}break;
  case 3:{var order=Enumerable.Range(1,expected.Count).OrderBy(_=>rng.Next()).ToArray();e.Reorder(order);expected=order.Select(i=>expected[i-1]).ToList();break;}
  case 4:if(expected.Count<15){var n=rng.Next(1,3);var j=rng.Next(expected.Count+1);e.InsertPages(j+1,b,numbers:[n]);expected.Insert(j,"B"+n);}break;
  case 5:e.SetMetadata(e.Metadata with{Title="Owned edit "+test});break;
 }
 using var r=Open(e.Build());var actual=Enumerable.Range(1,r.GetPageCount()).Select(i=>string.Concat(r.GetPageText(i))).ToArray();if(!expected.SequenceEqual(actual))throw new Exception("Edit model mismatch "+test);randomPass++;
}
var crop=new Box(30,40,40,30);using var cut=Open(new OfdEditor(a,modificationDate:new(2026,10,27)).CropPage(1,crop).Build());var full=PageRasterizer.Render(a,1,400,300);var small=PageRasterizer.Render(cut,1,200,150);for(int y=0;y<150;y++)for(int x=0;x<200;x++)for(int c=0;c<3;c++)if(full[((y+50)*400+x+50)*3+c]!=small[(y*200+x)*3+c])throw new Exception("Crop pixel mismatch");
var ed=new OfdEditor(a,modificationDate:new(2026,10,27));using var first=Open(ed.Build());using var same=Open(ed.Build());if(first.Root.Documents[0].Info.DocId!=same.Root.Documents[0].Info.DocId)throw new Exception("Nondeterministic identity");ed.SetMetadata(ed.Metadata with{Title="changed"});using var changed=Open(ed.Build());if(first.Root.Documents[0].Info.DocId==changed.Root.Documents[0].Info.DocId)throw new Exception("Unhashed metadata");
var selection=new FixedDocumentBuilder(new("selection",Title:"Owned copy/selection probe"),new(20,30,80,60));var cjk=selection.AddEmbeddedFont("Owned OFL layout",font);var latin=selection.AddEmbeddedFont("Audited OFL Liberation",ttf);var tpl=selection.AddTemplate("Background",new(20,30,80,60));tpl.AddText("TPL",new(25,68,60,12),latin,5,y:6);
var page=selection.AddPage().SetArea(new(new(20,30,80,60),new(20,30,80,48))).UseTemplate(tpl.Id);page.AddText("HOST 中文",new(25,36,60,12),cjk,5,y:6).AddShapedText("office",new(25,45,60,12),cjk,6,y:7).AddText("ALPHA",new(22,55,70,25),latin,5,x:2,y:8,style:new(Transform:new(.965925826,.258819045,-.258819045,.965925826,0,0),FillColor:new OfdColor([0,50,180],alpha:128))).AddText("CLIPPED",new(25,80,60,9),latin,4,y:6).AddText("HIDDEN",new(55,80,40,9),latin,4,y:6,style:new(Alpha:0));selection.AddPage().AddText("SECOND",new(25,36,60,12),latin,5,y:6);
var package=selection.BuildPackage();package.Write(Path.Combine(output,"selection.ofd"));using var sr=Open(package);File.WriteAllBytes(Path.Combine(output,"selection.pdf"),PdfExporter.Build(sr));var multi=new OfdPackageBuilder();foreach(var part in sr.Parts.Where(p=>p!="OFD.xml")){multi.AddPart(part,sr.ReadPart(part));multi.AddPart(part.Replace("Doc_0/","Doc_1/",StringComparison.Ordinal),sr.ReadPart(part));}multi.AddXml("OFD.xml",new OfdRoot([new(new("first"),"Doc_0/Document.xml"),new(new("second"),"Doc_1/Document.xml")]).ToXml());multi.Write(Path.Combine(output,"multi.ofd"));using var mr=Open(multi);File.WriteAllBytes(Path.Combine(output,"multi.pdf"),PdfExporter.Build(mr));
Source("A",4).Write(Path.Combine(output,"source-a.ofd"));Source("B",2).Write(Path.Combine(output,"source-b.ofd"));var expectedText=new[]{"TPLHOST 中文officeALPHACLIPPEDHIDDEN","SECOND"};File.WriteAllText(Path.Combine(output,"expected-text.json"),JsonSerializer.Serialize(expectedText));
File.WriteAllText(Path.Combine(output,"editor-model.json"),JsonSerializer.Serialize(new{passed=true,randomCases=randomPass,operationsPerCase=20,cropExactPixels=true,metadataIdentityBound=true,callerReadersStillOpen=a.GetPageCount()==4&&b.GetPageCount()==2},new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine("Editor200cases/crop/identity/selection complete");
