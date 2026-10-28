using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;using Ofdrw.Reader;using Ofdrw.Writer;using Ofdrw.Tool;using Ofdrw.Packaging;using Ofdrw.Converter;
class LinkProbe {
static string dir=""; static List<object> results=new();
static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
static OfdReader Mutate(OfdReader r,Action<string,XDocument> f){var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml")){var x=r.ReadXmlPart(p);f(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
static void Save(OfdReader r,string n){var b=new OfdPackageBuilder();foreach(var p in r.Parts)b.AddPart(p,r.ReadPart(p));using var s=File.Create(Path.Combine(dir,n+".ofd"));b.Write(s);}
static void Attempt(string name,Action f){try{f();results.Add(new{name,accepted=true});}catch(Exception e){results.Add(new{name,accepted=false,type=e.GetType().Name,message=e.Message});}}
static void Main(string[] args){dir=args[0];Directory.CreateDirectory(dir);var b=new FixedDocumentBuilder(new("owned-independent-links"),new(0,0,100,80));b.AddPage().AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 L 0 10 C"),new(10,10,20,20),stroke:false,fill:true,fillColor:new(10,40,80));b.AddPage(new(20,30,100,80));b.AddPage();using var plain=Open(b.BuildPackage());var id=plain.GetPage(1).Objects[0].Id!.Value;using var linked=Open(new OfdLinkEditor(plain).Set(1,id,new(new(plain.GetDocument().Pages[1].Id,DestinationKind.XYZ,40,50))).Build());Save(linked,"valid");
using var duplicate=Mutate(linked,(p,x)=>{if(p==linked.GetDocumentPath()){var pages=x.Root!.Element(OfdXml.Namespace+"Pages")!.Elements().ToArray();pages[2].SetAttributeValue("ID",pages[1].Attribute("ID")!.Value);}});Save(duplicate,"duplicate-target-page-id");Attempt("duplicate-pageid-reader",()=>{var link=duplicate.GetPageLinks(1).Single();results.Add(new{resolvedTarget=link.Destination.PageId.ToString(),sourcePageIds=duplicate.GetDocument().Pages.Select(p=>p.Id.ToString()).ToArray()});});Attempt("duplicate-pageid-link-editor",()=>{using var fresh=Open(new OfdLinkEditor(duplicate).Build());});Attempt("duplicate-pageid-merge",()=>{using var fresh=Open(OfdMerger.Build(new[]{new MergeSource(duplicate)}));Save(fresh,"duplicate-merged");});Attempt("duplicate-pageid-pdf",()=>File.WriteAllBytes(Path.Combine(dir,"duplicate.pdf"),PdfExporter.Build(duplicate)));
// Shared page/template role: same physical part is a host and a referenced template.
using var shared=Mutate(plain,(p,x)=>{if(p==plain.GetDocumentPath()){x.Root!.Element(OfdXml.Namespace+"CommonData")!.Add(OfdXml.Element("TemplatePage",new XAttribute("ID",900),new XAttribute("BaseLoc","/"+plain.GetPagePath(1))));}if(p==plain.GetPagePath(3))x.Root!.AddFirst(OfdXml.Element("Template",new XAttribute("TemplateID",900)));});Save(shared,"shared-page-template");Attempt("shared-page-template-set-build",()=>{using var fresh=Open(new OfdLinkEditor(shared).Set(1,id,new(new(shared.GetDocument().Pages[1].Id))).Build());Save(fresh,"shared-page-template-edited");});
File.WriteAllText(Path.Combine(dir,"preliminary.json"),JsonSerializer.Serialize(results,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(results));}}
