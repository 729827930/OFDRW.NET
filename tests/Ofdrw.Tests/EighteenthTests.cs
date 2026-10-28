using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Packaging;

internal static class EighteenthTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("annotation index page IDs metadata defaults dates and immutable snapshots",Metadata),
        ("annotation edits preserve all body font image template bytes and allocate above observed IDs",Preserve),
        ("annotation update move append remove repeated builds and reopen preserve order",Operations),
        ("annotation visible overlap alpha and nonzero page origin draw after body",Render),
        ("annotation document color scope ignores page shadowing and rejects non RGB8 spaces",ColorScope),
        ("annotation malformed indices aliases namespaces paths flags shapes and IDs reject",Malformed),
        ("annotation readonly signature unsupported base and explicit PDF flatten consent reject",Unsupported),
        ("annotation overflow failed updates output budgets and protected files remain atomic",Atomic),
        ("annotation added resources generated XML and legacy inputs respect strict budgets",OutputLimits),
        ("annotation tiny path refusal metadata identity and moved modification date regressions",Regression),
        ("annotation real CJK template image two-page source and edited fixtures are usable",Fixture)
    ];
    private static readonly DateOnly Date=new(2026,10,28);
    private static RectangleAnnotation Rect(string? remark="中文注释 metadata",bool visible=true,bool readOnly=false)=>new(new(12,35,28,12),new(240,100,20,160),"OFDRW.NET contributors",Date,remark,visible,readOnly);
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    private static OfdReader Source()
    {
        var d=new FixedDocumentBuilder(new("ca3bcba7a7be4adc86af5835dd53fc173",Title:"Owned OFD Path annotations",Author:"OFDRW.NET contributors",CreationDate:new(2020,1,2)),new(0,0,100,80));
        var font=d.AddEmbeddedFont("OFL Layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var image=d.AddRgbImage(2,1,[255,0,0,0,255,0]);var t=d.AddTemplate("Header");t.AddText("OFDRW.NET",new(8,1,80,8),font,3,x:1,y:5);
        d.AddPage().UseTemplate(t.Id).AddText("中文测试",new(10,12,80,15),font,6,x:2,y:9).AddPath(PathData.Parse("M 0 0 L 60 0 L 60 15 L 0 15 C"),new(10,35,60,15),stroke:false,fill:true,fillColor:new(30,100,200)).AddImage(image,new(60,60,20,10));
        d.AddPage(new(20,30,100,80)).UseTemplate(t.Id).AddText("测试中文",new(30,42,80,15),font,6,x:2,y:9).AddImage(image,new(80,90,20,10));return Open(d.BuildPackage());
    }
    private static OfdReader Annotated(bool readOnly=false){using var source=Source();var editor=new OfdAnnotationEditor(source,Date);editor.AddRectangle(1,Rect(readOnly:readOnly));return Open(editor.Build());}
    private static OfdReader Mutate(OfdReader r,Action<string,XDocument> action)
    {var b=new OfdPackageBuilder();var xml=r.GetDefinitionParts().Concat(r.GetAnnotations().Select(p=>p.PartPath)).Append(r.GetDocument().Annotations is{}loc?PackagePath.Resolve(PackagePath.Directory(r.GetDocumentPath()),loc):"OFD.xml").Append("OFD.xml").ToHashSet();foreach(var p in r.Parts){if(xml.Contains(p)){var x=r.ReadXmlPart(p);action(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    private static void Metadata()
    {
        using var r=Annotated();var a=r.GetAnnotations().Single().Annotations.Single();Equal("中文注释 metadata",a.Rectangle.Remark!);Equal(r.GetDocument().Pages[0].Id,r.GetAnnotations()[0].PageId);var x=a.ToXml();x.SetAttributeValue("Creator","mutated");Equal("OFDRW.NET contributors",a.Rectangle.Creator);
        var xml=a.ToXml();xml.Attribute("ReadOnly")!.Remove();xml.Attribute("Visible")!.Remove();xml.SetAttributeValue("LastModDate","2026-1-2");var parsed=PathAnnotation.Parse(xml,r.GetResources().GetColorSpace);Equal(true,parsed.Rectangle.ReadOnly);Equal(true,parsed.Rectangle.Visible);Equal(new DateOnly(2026,1,2),parsed.Rectangle.LastModificationDate);Throws<FormatException>(()=>PathAnnotation.Parse(xml,r.GetResources().GetColorSpace,options:OfdParsingOptions.Strict));
    }
    private static void Preserve()
    {
        using var original=Source();using var source=Mutate(original,(p,x)=>{if(p==original.GetDocumentPath())x.Root!.RequireElement("CommonData").RequireElement("MaxUnitID").Value="1";});var max=source.GetDefinitionIds().Max(i=>i.Value);var editor=new OfdAnnotationEditor(source,Date);var id=editor.AddRectangle(1,Rect());using var output=Open(editor.Build());Equal(true,id.Value>max);Equal(true,output.GetDocument().MaxUnitId>id.Value);
        foreach(var p in source.Parts.Where(p=>p!="OFD.xml"&&p!=source.GetDocumentPath()))Equal(true,source.ReadPart(p).SequenceEqual(output.ReadPart(p)));Equal(string.Join(',',source.GetDocument().Pages.Select(p=>p.Id)),string.Join(',',output.GetDocument().Pages.Select(p=>p.Id)));Equal(source.Root.Documents[0].Info.CreationDate,output.Root.Documents[0].Info.CreationDate);Equal(Date,output.Root.Documents[0].Info.ModificationDate!.Value);Equal(false,source.Root.Documents[0].Info.DocId==output.Root.Documents[0].Info.DocId);
    }
    private static void Operations()
    {
        using var r=Source();var e=new OfdAnnotationEditor(r,Date);var a=e.AddRectangle(1,Rect());var b=e.AddRectangle(1,Rect("second"));var c=e.AddRectangle(2,Rect("destination")with{Boundary=new(30,65,20,10)});e.UpdateRectangle(1,a,Rect("updated")).Move(1,a,2);using var o=Open(e.Build());Equal(b,o.GetAnnotations().Single(p=>p.PageId==r.GetDocument().Pages[0].Id).Annotations.Single().Id);Equal(c+","+a,string.Join(',',o.GetAnnotations().Single(p=>p.PageId==r.GetDocument().Pages[1].Id).Annotations.Select(x=>x.Id)));e.Move(2,a,2);using var s1=new MemoryStream();using var s2=new MemoryStream();e.Build().Write(s1);e.Build().Write(s2);Equal(true,s1.ToArray().SequenceEqual(s2.ToArray()));var again=new OfdAnnotationEditor(o,Date);again.Remove(1,b).Remove(2,a).Remove(2,c);Throws<KeyNotFoundException>(()=>again.Remove(2,c));using var empty=Open(again.Build());Equal(0,empty.GetAnnotations().Count);Equal(true,empty.GetDocument().Annotations==null);_=Ofdrw.Converter.PdfExporter.Build(empty);
    }
    private static void Render()
    {
        using var r=Source();var e=new OfdAnnotationEditor(r,Date);e.AddRectangle(1,Rect()with{Color=new(255,0,0)});e.AddRectangle(1,Rect()with{Boundary=new(20,38,10,5),Color=new(0,255,0)});e.AddRectangle(1,Rect(visible:false)with{Color=new(0,0,0)});e.AddRectangle(2,Rect()with{Boundary=new(30,65,20,10),Color=new(0,70,220)});using var o=Open(e.Build());var rgb=PageRasterizer.Render(o,1,100,80);Equal("255,0,0",string.Join(',',rgb.Skip((36*100+13)*3).Take(3)));Equal("0,255,0",string.Join(',',rgb.Skip((40*100+22)*3).Take(3)));var p2=PageRasterizer.Render(o,2,100,80);Equal("0,70,220",string.Join(',',p2.Skip((36*100+11)*3).Take(3)));Equal(r.GetPage(1).Objects.Count+2,o.GetDrawingSequence(1).Where(l=>!l.IsTemplate).Sum(l=>l.Layer.Objects.Count));
    }
    private static void ColorScope()
    {
        using var r=Annotated();var colorId=r.GetAnnotations()[0].Annotations[0].ToXml().Descendants(OfdXml.Namespace+"FillColor").Single().RequireAttribute("ColorSpace");var b=new OfdPackageBuilder();foreach(var path in r.Parts){if(path==r.GetPagePath(1)){var x=r.ReadXmlPart(path);x.Root!.AddFirst(OfdXml.Element("PageRes","/page-shadow.xml"));b.AddXml(path,x);}else b.AddPart(path,r.ReadPart(path));}b.AddXml("page-shadow.xml",OfdXml.Document(OfdXml.Element("Res",new XAttribute("BaseLoc","."),OfdXml.Element("ColorSpaces",new ColorSpaceDefinition(DeviceColorSpace.GRAY).ToXml(OfdId.Parse(colorId))))));using var shadow=Open(b);Equal(new Rgba(240,100,20,160),shadow.GetAnnotations()[0].Annotations[0].Rectangle.Color);_=PageRasterizer.Render(shadow,1,100,80);
        var wire=r.GetAnnotations()[0].Annotations[0].ToXml().Descendants(OfdXml.Namespace+"PathObject").Single();Equal("160",wire.RequireAttribute("Alpha"));Equal("255",wire.RequireElement("FillColor").RequireAttribute("Alpha"));var annotationPart=r.GetAnnotations()[0].PartPath;
        using var both=Mutate(r,(p,x)=>{if(p==annotationPart){var path=x.Root!.Descendants(OfdXml.Namespace+"PathObject").Single();path.SetAttributeValue("Alpha",128);path.RequireElement("FillColor").SetAttributeValue("Alpha",128);}});Equal((byte)64,both.GetAnnotations()[0].Annotations[0].Rectangle.Color.Alpha);
        using var legacyColor=Mutate(r,(p,x)=>{if(p==annotationPart){var path=x.Root!.Descendants(OfdXml.Namespace+"PathObject").Single();path.Attribute("Alpha")!.Remove();path.RequireElement("FillColor").SetAttributeValue("Alpha",160);}});Equal((byte)160,legacyColor.GetAnnotations()[0].Annotations[0].Rectangle.Color.Alpha);
        using var bad=Mutate(r,(p,x)=>{if(p.Contains("RGB"))x.Root!.Descendants(OfdXml.Namespace+"ColorSpace").Single().SetAttributeValue("BitsPerComponent",16);});Throws<NotSupportedException>(()=>bad.GetAnnotations());
    }
    private static void Malformed()
    {
        using var r=Annotated();var part=r.GetAnnotations()[0].PartPath;var index=PackagePath.Resolve(PackagePath.Directory(r.GetDocumentPath()),r.GetDocument().Annotations!);
        Action<string,XDocument>[] actions=
        [
            (p,x)=>{if(p==index)x.Root!.Element(OfdXml.Namespace+"Page")!.SetAttributeValue("PageID",9999);},
            (p,x)=>{if(p==r.GetDocumentPath())x.Root!.Add(new XElement(x.Root.RequireElement("Pages")));},
            (p,x)=>{if(p==index)x.Root!.Add(new XElement(x.Root.Elements().Single()));},
            (p,x)=>{if(p==index)x.Root!.Descendants(OfdXml.Namespace+"FileLoc").Single().Value="../../../../escape.xml";},
            (p,x)=>{if(p==index)x.Root!.Descendants(OfdXml.Namespace+"FileLoc").Single().Value="/"+r.GetPagePath(1);},
            (p,x)=>{if(p==index)x.Root!.Descendants(OfdXml.Namespace+"FileLoc").Single().Value="missing.xml";},
            (p,x)=>{if(p==part)x.Root!.Elements().Single().SetAttributeValue("Print",false);},
            (p,x)=>{if(p==part)x.Root!.Elements().Single().SetAttributeValue("NoZoom",true);},
            (p,x)=>{if(p==part)x.Root!.Elements().Single().SetAttributeValue("NoRotate",true);},
            (p,x)=>{if(p==part)x.Root!.Elements().Single().SetAttributeValue("Type","Highlight");},
            (p,x)=>{if(p==part)x.Root!.Elements().Single().SetAttributeValue("Subtype","Text");},
            (p,x)=>{if(p==part)x.Root!.Descendants(OfdXml.Namespace+"Appearance").Single().Add(OfdXml.Element("TextObject"));},
            (p,x)=>{if(p==part)x.Root!.Descendants(OfdXml.Namespace+"PathObject").Single().SetAttributeValue("Stroke",true);},
            (p,x)=>{if(p==part)x.Root!.Descendants(OfdXml.Namespace+"AbbreviatedData").Single().Value="M 0 0 L 1 1 C";},
            (p,x)=>{if(p==part)x.Root!.Elements().Single().SetAttributeValue("ID",r.GetDocument().Pages[0].Id);},
            (p,x)=>{if(p==part)x.Root!.Elements().Single().Name=XNamespace.Get("urn:foreign")+"Annot";}
        ];
        foreach(var action in actions){using var bad=Mutate(r,action);Throws<Exception>(()=>bad.GetAnnotations());}
    }
    private static void Unsupported()
    {
        using var r=Annotated(true);var id=r.GetAnnotations()[0].Annotations[0].Id;var e=new OfdAnnotationEditor(r,Date);Throws<NotSupportedException>(()=>e.UpdateRectangle(1,id,Rect()));Throws<NotSupportedException>(()=>e.Move(1,id,2));Throws<NotSupportedException>(()=>e.Remove(1,id));using var edited=Open(new OfdEditor(r).Build());Equal(true,edited.GetAnnotations()[0].Annotations[0].Rectangle.ReadOnly);using var merged=Open(OfdMerger.Build([new(r)]));Equal(true,merged.GetAnnotations()[0].Annotations[0].Rectangle.ReadOnly);Throws<NotSupportedException>(()=>Ofdrw.Converter.PdfExporter.Build(r));Equal(true,Ofdrw.Converter.PdfExporter.Build(r,flattenAnnotations:true).Length>1000);
        using var signed=Mutate(r,(p,x)=>{if(p=="OFD.xml")x.Root!.RequireElement("DocBody").Add(OfdXml.Element("Signatures","Signs/Signatures.xml"));});Throws<NotSupportedException>(()=>new OfdAnnotationEditor(signed,Date));Throws<NotSupportedException>(()=>Ofdrw.Converter.PdfExporter.Build(signed,flattenAnnotations:true));Throws<NotSupportedException>(()=>PageRasterizer.Render(signed,1,100,80));Throws<NotSupportedException>(()=>PolygonRasterizer.Render(signed,1,100,80));
    }
    private static void Atomic()
    {
        using var r=Source();using var max=Mutate(r,(p,x)=>{if(p==r.GetDocumentPath())x.Root!.RequireElement("CommonData").RequireElement("MaxUnitID").Value=uint.MaxValue.ToString();});var overflow=new OfdAnnotationEditor(max,Date);Throws<OverflowException>(()=>overflow.AddRectangle(1,Rect()));using var untouched=Open(overflow.Build());Equal(0,untouched.GetAnnotations().Count);
        var editor=new OfdAnnotationEditor(r,Date);var id=editor.AddRectangle(1,Rect());Throws<ArgumentOutOfRangeException>(()=>editor.UpdateRectangle(1,id,Rect()with{Boundary=new(0,0,0,2)}));Throws<System.Xml.XmlException>(()=>editor.UpdateRectangle(1,id,Rect("\0")));Throws<ArgumentOutOfRangeException>(()=>editor.Move(1,id,100));using var output=Open(editor.Build());Equal("中文注释 metadata",output.GetAnnotations()[0].Annotations[0].Rectangle.Remark!);Throws<InvalidDataException>(()=>new OfdAnnotationEditor(r,Date,new(MaxTotalBytes:10)).Build());
        var path=Path.Combine(ThirdTests.AssetDirectory,"annotation-protected.ofd");File.WriteAllText(path,"protected");Throws<IOException>(()=>editor.Write(path));Equal("protected",File.ReadAllText(path));
    }
    private static void Fixture()
    {
        using var r=Source();var source=new OfdPackageBuilder();foreach(var p in r.Parts)source.AddPart(p,r.ReadPart(p));source.Write(Path.Combine(ThirdTests.AssetDirectory,"annotation-source.ofd"),overwrite:true);
        var e=new OfdAnnotationEditor(r,Date);e.AddRectangle(1,Rect("第一条 中文注释"));e.AddRectangle(1,Rect("第二条 rectangle order")with{Boundary=new(24,39,25,12),Color=new(60,210,80,160)});e.AddRectangle(2,Rect("非零页面原点")with{Boundary=new(32,65,30,13),Color=new(70,60,240,160)});e.Build().Write(Path.Combine(ThirdTests.AssetDirectory,"annotation-edited.ofd"),overwrite:true);
    }
    private static void OutputLimits()
    {
        using var r=Source();var count=r.GetResources().Resources.Count;var editor=new OfdAnnotationEditor(r,Date,new(MaxResources:count));Throws<InvalidDataException>(()=>editor.AddRectangle(1,Rect()));using var unchanged=Open(editor.Build());Equal(0,unchanged.GetAnnotations().Count);
        var sourceNodes=r.GetDefinitionParts().Append("OFD.xml").Sum(p=>r.ReadXmlPart(p).Root!.DescendantsAndSelf().Count());var constrained=new OfdAnnotationEditor(r,Date,new(MaxNodes:sourceNodes+128));for(var i=0;i<32;i++)constrained.AddRectangle(1,Rect());Throws<InvalidDataException>(()=>constrained.Build());
        var builder=new OfdPackageBuilder();foreach(var p in r.Parts){if(r.GetDefinitionParts().Append("OFD.xml").Contains(p)){var x=r.ReadXmlPart(p);foreach(var e in x.Root!.DescendantsAndSelf())e.Name=XNamespace.Get(OfdParsingOptions.LegacyNamespace)+e.Name.LocalName;x.Root.DescendantsAndSelf().Attributes().Where(a=>a.IsNamespaceDeclaration).Remove();builder.AddXml(p,x);}else builder.AddPart(p,r.ReadPart(p));}using var stream=new MemoryStream();builder.Write(stream);stream.Position=0;using var legacy=OfdReader.Open(stream,parsing:new(){AllowLegacyNamespace=true});Throws<NotSupportedException>(()=>new OfdAnnotationEditor(legacy,Date));
    }
    private static void Regression()
    {
        using var r=Source();var e=new OfdAnnotationEditor(r,Date);Throws<InvalidDataException>(()=>e.AddRectangle(1,Rect()with{Boundary=new(0,0,double.Epsilon,double.Epsilon)}));using var empty=Open(e.Build());Equal(0,empty.GetAnnotations().Count);var id=e.AddRectangle(1,Rect()with{LastModificationDate=new(2020,1,2)});e.Move(1,id,2);using var moved=Open(e.Build());Equal(Date,moved.GetAnnotations()[0].Annotations[0].Rectangle.LastModificationDate);
        using var other=Mutate(r,(p,x)=>{if(p=="OFD.xml")x.Root!.RequireElement("DocBody").RequireElement("DocInfo").RequireElement("Title").Value="Different preserved title";});var a=new OfdAnnotationEditor(r,Date);var b=new OfdAnnotationEditor(other,Date);a.AddRectangle(1,Rect());b.AddRectangle(1,Rect());using var aa=Open(a.Build());using var bb=Open(b.Build());Equal(false,aa.Root.Documents[0].Info.DocId==bb.Root.Documents[0].Info.DocId);
        var reverse=new OfdAnnotationEditor(r,Date);var id2=reverse.AddRectangle(2,Rect());reverse.AddRectangle(1,Rect());using var reversed=Open(reverse.Build());var reopened=new OfdAnnotationEditor(reversed,Date).UpdateRectangle(2,id2,Rect("new"));using var reordered=Open(reopened.Build());Equal(r.GetDocument().Pages[1].Id,reordered.GetAnnotations()[0].PageId);
    }
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
