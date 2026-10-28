// Reviewer-authored boundary controls; repository MIT license.
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Packaging;
var root=Path.GetFullPath(args[0]);var date=new DateOnly(2026,10,28);using var input=OfdReader.Open(Path.Combine(root,"source.ofd"));var rows=new List<object>();
RectangleAnnotation Rect(Box? box=null)=>new(box??new(20,20,10,10),new(40,80,200,128),"owned",date,ReadOnly:false);
OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
void Test(string label,Func<object> action){try{rows.Add(new{caseName=label,result=action()});}catch(Exception e){rows.Add(new{caseName=label,refused=true,error=e.GetType().Name,message=e.Message});}}
Test("resourceCap",()=>{var count=input.GetResources().Resources.Count;var e=new OfdAnnotationEditor(input,date,new(MaxResources:count));e.AddRectangle(1,Rect());var b=e.Build();b.Write(Path.Combine(root,"initial-resource-cap.ofd"),overwrite:true);using var r=Open(b);return new{configured=count,actual=r.GetResources().Resources.Count,exceeded=r.GetResources().Resources.Count>count};});
Test("nodeCap",()=>{var e=new OfdAnnotationEditor(input,date,new(MaxNodes:1000));for(var i=0;i<256;i++)e.AddRectangle(1,Rect());var b=e.Build();b.Write(Path.Combine(root,"initial-node-cap.ofd"),overwrite:true);using var r=Open(b);var actual=r.Parts.Where(p=>p.EndsWith(".xml")).Sum(p=>r.ReadXmlPart(p).Descendants().LongCount());return new{configured=1000,actual,exceeded=actual>1000};});
Test("tinyRoundtrip",()=>{var e=new OfdAnnotationEditor(input,date);e.AddRectangle(1,Rect(new(20,20,double.Epsilon,double.Epsilon)));var b=e.Build();b.Write(Path.Combine(root,"initial-tiny.ofd"),overwrite:true);try{using var r=Open(b);_=r.GetAnnotations();return new{roundtripFailed=false,error="",message=""};}catch(Exception x){return new{roundtripFailed=true,error=x.GetType().Name,message=x.Message};}});
OfdPackageBuilder Title(string text){var p=new OfdPackageBuilder();foreach(var name in input.Parts){if(name=="OFD.xml"){var x=input.ReadXmlPart(name);x.Root!.RequireElement("DocBody").RequireElement("DocInfo").RequireElement("Title").Value=text;p.AddXml(name,x);}else p.AddPart(name,input.ReadPart(name));}return p;}
string ID(string title){using var r=Open(Title(title));var e=new OfdAnnotationEditor(r,date);e.AddRectangle(1,Rect());using var result=Open(e.Build());return result.Root.Documents[0].Info.DocId;}
Test("metadataIdentity",()=>{var first=ID("owned title A");var second=ID("owned title B");return new{first,second,same=first==second};});rows.Add(new{caseName="creationReadOnlyDefault",actual=new RectangleAnnotation(new(1,1,1,1),new(0,0,0),"owned",date).ReadOnly});File.WriteAllText(Path.Combine(root,"initial-boundaries.json"),JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(rows));
