using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class AnnotationContextTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("Annotation edits retain document navigation attachment metadata and unchanged body parts",Preserve),
        ("Annotation update move group remove lifecycle preserves existing navigation and attachments",Lifecycle),
        ("Annotation editing refuses opaque attachment aliases of every rewritten or removed original part",Aliases),
        ("Malformed hidden attachments navigation and output budgets refuse before publishing edits",Refusals),
        ("Annotation editing preserves context through rotation duplication and navigation-free merges",Composition),
        ("Owned Chinese context annotation workflow emits actual OFD PDF and native fixtures",Workflow)
    ];
    static readonly DateOnly Date=new(2026,11,4);
    static RectangleAnnotation Rect()=>new(new(15,25,12,10),new(80,30,150,130),"owned",Date,ReadOnly:false);
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream(Bytes(p));return OfdReader.Open(s);}
    static void Eq<T>(T x,T y){if(!Equals(x,y))throw new Exception($"Expected {x}, actual {y}");}
    static void Same(byte[] a,byte[] b)=>Eq(true,a.SequenceEqual(b));
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Plain()
    {
        var d=new FixedDocumentBuilder(new("annotation-context187",Title:"中文表单",CreationDate:Date),new(10,20,100,80));var f=d.AddEmbeddedFont("Owned OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate("中文模板");t.AddText("中文测试",new(20,75,70,12),f,3,y:6);var p=d.AddPage();p.UseTemplate(t.Id).AddText("中文表单",new(20,55,70,12),f,4,y:6);d.AddPage().UseTemplate(t.Id).AddText("中文测试",new(20,55,70,12),f,4,y:6);return Open(d.BuildPackage());
    }
    static OfdReader Context(bool annotations=false)
    {
        using var plain=Plain();var e=new OfdAnnotationEditor(plain,Date);if(annotations)e.AddRectangle(1,Rect());using var notes=Open(e.Build());using var attached=Open(new OfdAttachmentEditor(notes).Add(new("payload","中文.txt",Format:"TXT",CreationDate:"2020-01-02",Visible:false),Encoding.UTF8.GetBytes("owned payload")).Build());var page=attached.GetDocument().Pages[0].Id;return Open(new OfdNavigationEditor(attached).Set(new([new("开始",new(page,DestinationKind.XYZ,30,40,1.25)),new("横向",new(page,DestinationKind.FitH,Top:50)),new("纵向",new(page,DestinationKind.FitV,Left:40)),new("范围",new(page,DestinationKind.FitR,20,30){Right=50,Bottom=60}),new("结束",new(attached.GetDocument().Pages[1].Id))],[new("目录",children:[new("开始",new(Bookmark:"开始")),new("范围",new(Bookmark:"范围"))],expanded:false)])).Build());
    }
    static string AttachmentIndex(OfdReader r)=>PackagePath.Resolve(PackagePath.Directory(r.GetDocumentPath()),r.GetDocument().Attachments!);
    static void Check(OfdReader source,OfdReader output,bool unchangedIds=true)
    {
        if(unchangedIds)Eq(true,source.GetNavigation().ToElements().Zip(output.GetNavigation().ToElements()).All(v=>XNode.DeepEquals(v.First,v.Second)));
        Eq(5,output.GetNavigation().Bookmarks.Count);Eq(false,output.GetNavigation().Outlines.Single().Expanded);Eq(source.GetAttachments().Single().Metadata with{FileLocation=null},output.GetAttachments().Single().Metadata with{FileLocation=null});Same(Encoding.UTF8.GetBytes("owned payload"),output.ReadAttachment("payload"));if(unchangedIds){Eq(source.GetAttachments().Single().Metadata,output.GetAttachments().Single().Metadata);Same(source.ReadPart(AttachmentIndex(source)),output.ReadPart(AttachmentIndex(output)));}
    }
    static OfdReader Mutate(OfdReader r,Action<string,XDocument> edit)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);edit(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    static void Preserve()
    {
        using var r=Context();var e=new OfdAnnotationEditor(r,Date);e.AddRectangle(1,Rect());e.AddImage(2,new(new(30,30,24,16),165,"owned",Date,ReadOnly:false,Rotation:90),JpegFixture.Create());e.AddText(1,new(new(35,25,50,14),new(1),"中文测试",4,2,7,new(20,100,40),"owned",Date,ReadOnly:false));using var output=Open(e.Build());Check(r,output);foreach(var p in r.Parts.Where(p=>p!="OFD.xml"&&p!=r.GetDocumentPath()))Same(r.ReadPart(p),output.ReadPart(p));Eq(3,output.GetAnnotationAppearances().Sum(v=>v.Annotations.Count));_=PageRasterizer.Render(output,1,200,160);_=PdfExporter.Build(output,flattenAnnotations:true,embedAttachments:true);
    }
    static void Lifecycle()
    {
        using var r=Context(true);var id=r.GetPageAnnotationAppearances(1).Single().Id;var e=new OfdAnnotationEditor(r,Date);e.WrapInPageBlocks(1,id,3).UpdateRectangle(1,id,Rect()with{Remark="updated"}).Move(1,id,2);using var moved=Open(e.Build());Check(r,moved);Eq(3,((GroupedAnnotation)moved.GetPageAnnotationAppearances(2).Single()).Structure.Blocks);e.Remove(2,id);using var empty=Open(e.Build());Check(r,empty);Eq(0,empty.GetAnnotationAppearances().Count);Eq(r.GetDocument().Pages[0].Id,empty.GetDocument().Pages[0].Id);
    }
    static void Aliases()
    {
        using var r=Context(true);var index=AttachmentIndex(r);var annotations=PackagePath.Resolve(PackagePath.Directory(r.GetDocumentPath()),r.GetDocument().Annotations!);var page=r.GetAnnotationAppearances().Single().PartPath;
        foreach(var payload in new[]{"OFD.xml",r.GetDocumentPath(),annotations,page}){using var alias=Mutate(r,(p,x)=>{if(p==index)x.Descendants(OfdXml.Namespace+"FileLoc").Single().Value="/"+payload;});Refuse<NotSupportedException>(()=>new OfdAnnotationEditor(alias,Date));}
        using var self=Mutate(r,(p,x)=>{if(p==index)x.Descendants(OfdXml.Namespace+"FileLoc").Single().Value="/"+index;});var selfEditor=new OfdAnnotationEditor(self,Date);selfEditor.AddRectangle(2,Rect());using var selfOutput=Open(selfEditor.Build());Same(self.ReadPart(index),selfOutput.ReadAttachment("payload"));
        using var sharedIndex=Mutate(r,(p,x)=>{if(p==r.GetDocumentPath())x.Root!.RequireElement("Attachments").Value="/"+annotations;});Refuse<InvalidDataException>(()=>new OfdAnnotationEditor(sharedIndex,Date));
        var font=r.GetResources().Get(new(1)).DataPath!;using var safe=Mutate(r,(p,x)=>{if(p==index)x.Descendants(OfdXml.Namespace+"FileLoc").Single().Value="/"+font;});var e=new OfdAnnotationEditor(safe,Date);e.AddRectangle(2,Rect());using var output=Open(e.Build());Same(r.ReadPart(font),output.ReadAttachment("payload"));
    }
    static void Refusals()
    {
        using var r=Context();using var badNav=Mutate(r,(p,x)=>{if(p==r.GetDocumentPath())x.Descendants(OfdXml.Namespace+"Dest").First().SetAttributeValue("PageID",999999);});Refuse<InvalidDataException>(()=>new OfdAnnotationEditor(badNav,Date));var index=AttachmentIndex(r);using var missing=Mutate(r,(p,x)=>{if(p==index)x.Descendants(OfdXml.Namespace+"FileLoc").Single().Value="/missing.bin";});Refuse<FileNotFoundException>(()=>new OfdAnnotationEditor(missing,Date));using var duplicate=Mutate(r,(p,x)=>{if(p==r.GetDocumentPath())x.Root!.Add(new XElement(x.Root.RequireElement("Attachments")));});Refuse<InvalidDataException>(()=>new OfdAnnotationEditor(duplicate,Date));
        var binary=r.Parts.Where(p=>p!="OFD.xml"&&!r.GetDefinitionParts().Contains(p)&&p!=index).Sum(r.GetPartLength);var limited=new OfdAnnotationEditor(r,Date,new(MaxBinaryBytes:binary));var before=Bytes(limited.Build());Refuse<InvalidDataException>(()=>limited.AddImage(1,new(new(20,30,10,10),255,"owned",Date),JpegFixture.Create()));Same(before,Bytes(limited.Build()));
        using var baseline=Open(new OfdAnnotationEditor(r,Date).Build());var nodeParts=baseline.GetDefinitionParts().Append("OFD.xml").Append(AttachmentIndex(baseline));var maxNodes=nodeParts.Sum(p=>XmlSnapshot.Measure(baseline.ReadXmlPart(p),1000000,16*1024*1024).Nodes);var nodeLimited=new OfdAnnotationEditor(r,Date,new(MaxNodes:maxNodes));var unchanged=Bytes(nodeLimited.Build());Refuse<InvalidDataException>(()=>nodeLimited.AddImage(1,new(new(20,30,10,10),255,"owned",Date),JpegFixture.Create()));Same(unchanged,Bytes(nodeLimited.Build()));
        Refuse<NotSupportedException>(()=>PdfExporter.Build(r));using var linked=Open(new OfdLinkEditor(r).Set(1,r.GetPage(1).Layers[0].Objects[0].Id!.Value,new(new(r.GetDocument().Pages[0].Id))).Build());Refuse<NotSupportedException>(()=>new OfdAnnotationEditor(linked,Date));
    }
    static void Composition()
    {
        using var source=Context(true);var e=new OfdAnnotationEditor(source,Date);e.AddImage(2,new(new(30,30,24,16),165,"owned",Date,ReadOnly:false),JpegFixture.Create(progressive:true));using var edited=Open(e.Build());using var r=Open(new OfdEditor(edited,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build());Check(source,r,false);Eq(3,r.GetPageCount());using var plain=Plain();using var merged=Open(OfdMerger.Build([new(r),new(plain,Pages:[2])]));Eq(4,merged.GetPageCount());Eq(5,merged.GetNavigation().Bookmarks.Count);Same(Encoding.UTF8.GetBytes("owned payload"),merged.ReadAttachment("payload"));_=PdfExporter.Build(merged,flattenAnnotations:true,embedAttachments:true);
    }
    static void Workflow()
    {
        var a=ThirdTests.AssetDirectory;Directory.CreateDirectory(a);using var r=Context(true);var original=new OfdPackageBuilder();foreach(var p in r.Parts)original.AddPart(p,r.ReadPart(p));original.Write(Path.Combine(a,"annotation-context-source.ofd"),overwrite:true);var id=r.GetPageAnnotationAppearances(1).Single().Id;var e=new OfdAnnotationEditor(r,Date);e.UpdateRectangle(1,id,Rect()with{Remark="中文修改"}).WrapInPageBlocks(1,id,2);e.AddText(1,new(new(35,25,50,14),new(1),"中文测试",4,2,7,new(20,100,40),"owned",Date));e.AddImage(2,new(new(30,30,24,16),165,"owned",Date,Rotation:270),JpegFixture.Create(progressive:true));var pck=e.Build();pck.Write(Path.Combine(a,"annotation-context.ofd"),overwrite:true);using var notes=Open(pck);Check(r,notes);File.WriteAllBytes(Path.Combine(a,"annotation-context.pdf"),PdfExporter.Build(notes,flattenAnnotations:true,embedAttachments:true));File.WriteAllBytes(Path.Combine(a,"annotation-context.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(notes,1,200,160)));
    }
}
