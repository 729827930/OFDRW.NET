using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class HundredFifteenthTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Object removal selects original body Text Path Image and Composite without changing siblings",Kinds),
        ("Removing nested and last body leaves keeps empty PageBlock order and templates",Groups),
        ("Object deletion snapshots remain isolated after page duplication and reordering",Snapshots),
        ("Removal clears earlier object patches and rejects later edits or repeated removal atomically",Patches),
        ("Removed body objects stay removed through quarter turns crop and overlay",Composition),
        ("Removing a linked host removes only its actions while source closure remains mandatory",Links),
        ("Removal binds original ordinals across layer types while preserving drawing order",LayerOrder),
        ("Body deletion preserves annotation identity attachment bytes and caller source",DocumentData),
        ("Deletion cannot evade operation expansion resource signature or output preflight limits",Bounds)
    ];
    static readonly DateOnly Date=new(2026,11,2);
    static readonly PathData Rect=PathData.Parse("M 0 0 L 10 0 L 10 10 L 0 10 C");
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Expected exact bytes");}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or KeyNotFoundException){return;}throw new Exception("Expected bounded deletion refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static OfdReader Basis(bool grouped=false,bool template=false)
    {
        var d=new FixedDocumentBuilder(new("remove115",Title:"A中",CreationDate:Date),new(0,0,80,60));var font=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var image=d.AddRgbImage(2,1,[20,100,200,200,40,20]);var composite=d.AddComposite(10,10,b=>b.AddPath(Rect,new(0,0,10,10),false,true,fillColor:new(40,150,70)));
        var p=d.AddPage();if(template){var t=d.AddTemplate("keep",new(0,0,80,60));t.AddPath(Rect,new(60,40,10,10),false,true,fillColor:new(0,0,200));p.UseTemplate(t.Id);}
        void Content(FixedBlockBuilder b){b.AddText("A中",new(5,5,30,10),font,4,y:6);b.AddBlock(c=>{c.AddPath(Rect,new(5,25,10,10),false,true,fillColor:new(200,0,0));c.AddImage(image,new(25,25,10,10));c.AddComposite(composite,new(45,25,10,10));});b.AddBlock(_=>{});}
        if(grouped)p.AddBlock(Content);else p.AddText("A中",new(5,5,30,10),font,4,y:6).AddPath(Rect,new(5,25,10,10),false,true,fillColor:new(200,0,0)).AddImage(image,new(25,25,10,10)).AddComposite(composite,new(45,25,10,10));
        d.AddPage().AddText("B",new(5,5,30,10),font,4,y:6);return Open(d.BuildPackage());
    }
    static OfdId Id(OfdReader r,string kind)=>r.GetPage(1).Objects.Single(o=>o.Kind==kind).Id!.Value;
    static void Kinds()
    {
        using var r=Basis();foreach(var kind in new[]{"TextObject","PathObject","ImageObject","CompositeObject"})
        {using var edited=Open(new OfdEditor(r,modificationDate:Date).RemoveObject(1,Id(r,kind)).Build());var expected=r.GetPage(1).Objects.Where(o=>o.Kind!=kind).Select(o=>o.Kind);Eq(string.Join(',',expected),string.Join(',',edited.GetPage(1).Objects.Select(o=>o.Kind)));Eq(2,edited.GetPageCount());Eq(r.GetPageArea(1),edited.GetPageArea(1));Eq("B",string.Concat(edited.GetPageText(2)));Eq(true,PdfExporter.Build(edited).Length>100);}
    }
    static void Groups()
    {
        using var r=Basis(true,true);var edit=new OfdEditor(r,modificationDate:Date);foreach(var o in r.GetPage(1).Objects)edit.RemoveObject(1,o.Id!.Value);Reject(()=>edit.RemoveObject(1,r.GetTemplate(r.GetPage(1).Templates[0].Id).Objects[0].Id!.Value));using var empty=Open(edit.Build());Eq(1,empty.GetPage(1).Objects.Count);Eq(3,empty.GetPage(1).Structure.Blocks);Eq(false,empty.GetPage(1).HasTemplates);var pixels=PageRasterizer.Render(empty,1,80,60);Eq((byte)200,pixels[(45*80+65)*3+2]);Eq((byte)255,pixels[(30*80+10)*3]);
        using var partial=Open(new OfdEditor(r,modificationDate:Date).RemoveObject(1,Id(r,"ImageObject")).Build());Eq("PathObject,TextObject,PathObject,CompositeObject",string.Join(',',partial.GetPage(1).Objects.Select(o=>o.Kind)));Eq(3,partial.GetPage(1).Structure.Blocks);
    }
    static void Snapshots()
    {
        using var r=Basis(true);var text=Id(r,"TextObject");var image=Id(r,"ImageObject");var e=new OfdEditor(r,modificationDate:Date).RemoveObject(1,text).DuplicatePage(1,2).RemoveObject(2,image).MovePage(2,3);using var result=Open(e.Build());Eq(3,result.GetPageCount());Eq(3,result.GetPage(1).Objects.Count);Eq(2,result.GetPage(3).Objects.Count);Eq(true,result.GetPage(1).Objects.Any(o=>o.Kind=="ImageObject"));Eq(false,result.GetPage(3).Objects.Any(o=>o.Kind=="ImageObject"));Eq(4,r.GetPage(1).Objects.Count);
    }
    static void Patches()
    {
        using var r=Basis();var id=Id(r,"TextObject");var e=new OfdEditor(r,modificationDate:Date).ReplaceText(1,id,"A").TransformObject(1,id,new(1,0,0,1,1,0)).SetObjectAppearance(1,id,new(Alpha:128)).RemoveObject(1,id);var before=Bytes(e.Build());
        foreach(var action in new Action[]{()=>e.RemoveObject(1,id),()=>e.ReplaceText(1,id,"A"),()=>e.TransformObject(1,id,AffineMatrix.Identity),()=>e.SetObjectAppearance(1,id,new(Visible:false)),()=>e.RemoveObject(1,new(999999)),()=>e.RemoveObject(0,id)}){Reject(action);Same(before,Bytes(e.Build()));}
        using var result=Open(e.Build());Eq(0,result.GetPageText(1).Count);
    }
    static void Composition()
    {
        using var r=Basis(true);var id=Id(r,"ImageObject");using var before=Open(new OfdEditor(r,modificationDate:Date).RemoveObject(1,id).RotatePage(1,90).Build());using var after=Open(new OfdEditor(r,modificationDate:Date).RotatePage(1,90).RemoveObject(1,id).Build());Same(PageRasterizer.Render(before,1,60,80),PageRasterizer.Render(after,1,60,80));
        using var other=Basis();var e=new OfdEditor(r,modificationDate:Date).RemoveObject(1,id).OverlayPage(1,other,2).CropPage(1,new(0,0,70,55));Reject(()=>e.RemoveObject(1,Id(r,"PathObject")));using var over=Open(e.Build());Eq(0,over.GetPage(1).Objects.Count(o=>o.Kind=="ImageObject"));Eq("A中B",string.Concat(over.GetPageText(1)));
    }
    static void Links()
    {
        using var r=Basis();var id=Id(r,"PathObject");using var linked=Open(new OfdLinkEditor(r).Set(1,id,new(new(r.GetDocument().Pages[1].Id))).Build());using var gone=Open(new OfdEditor(linked,modificationDate:Date).RemoveObject(1,id).Build());Eq(0,gone.GetPageLinks(1).Count);Eq(3,gone.GetPage(1).Objects.Count);
        using var overlay=Open(new OfdEditor(linked,modificationDate:Date).RemoveObject(1,id).OverlayPage(1,r,2).Build());Eq(0,overlay.GetPageLinks(1).Count);
        using var templated=Basis(template:true);var t=templated.GetPage(1).Templates[0].Id;var tid=templated.GetTemplate(t).Objects[0].Id!.Value;using var templateLink=Open(new OfdLinkEditor(templated).SetTemplate(t,tid,new(new(templated.GetDocument().Pages[1].Id))).Build());var keepTemplate=new OfdEditor(templateLink,modificationDate:Date);foreach(var o in templateLink.GetPage(1).Objects)keepTemplate.RemoveObject(1,o.Id!.Value);Reject(()=>keepTemplate.OverlayPage(1,r,2));
        using var ownerAndTarget=Open(new OfdEditor(linked,modificationDate:Date).RemoveObject(1,id).RemovePages([2]).Build());Eq(1,ownerAndTarget.GetPageCount());Eq(0,ownerAndTarget.GetPageLinks(1).Count);
        using var badTarget=Mutate(linked,(p,x)=>{if(p==linked.GetPagePath(1))x.Descendants(OfdXml.Namespace+"Dest").Single().SetAttributeValue("PageID","999999");});Reject(()=>new OfdEditor(badTarget).RemoveObject(1,id));
    }
    static void LayerOrder()
    {
        using var r=Basis();using var layers=Mutate(r,(p,x)=>
        {
            if(p.EndsWith("Document.xml",StringComparison.Ordinal))x.Descendants(OfdXml.Namespace+"MaxUnitID").Single().Value="9003";
            if(p!=r.GetPagePath(1))return;var content=x.Root!.Element(OfdXml.Namespace+"Content")!;var objects=content.Elements().Single().Elements().ToArray();content.RemoveNodes();var types=new[]{"Foreground","Background","Body","Foreground"};for(var i=0;i<objects.Length;i++)content.Add(OfdXml.Element("Layer",new XAttribute("ID",9000+i),new XAttribute("Type",types[i]),objects[i]));
        });
        var image=Id(layers,"ImageObject");using var expected=Mutate(layers,(p,x)=>{if(p==layers.GetPagePath(1))x.Descendants(OfdXml.Namespace+"ImageObject").Single().Remove();});using var result=Open(new OfdEditor(layers,modificationDate:Date).RemoveObject(1,image).Build());Eq("PathObject,TextObject,CompositeObject",string.Join(',',result.GetPage(1).Objects.Select(o=>o.Kind)));Same(PageRasterizer.Render(expected,1,80,60),PageRasterizer.Render(result,1,80,60));
    }
    static void DocumentData()
    {
        using var r=Basis();var image=Id(r,"ImageObject");var bytes=r.GetPageResources(1).ReadImageData(r.GetPage(1).Objects.Single(o=>o.Kind=="ImageObject").ResourceId!.Value);var ann=new OfdAnnotationEditor(r,Date);ann.AddRectangle(1,new(new(60,5,10,10),new(20,30,40),"author",Date));using var annotated=Open(ann.Build());var att=new OfdAttachmentEditor(annotated).Add(new("data","note.txt"),"A中 retained"u8);using var attached=Open(att.Build());
        using var result=Open(new OfdEditor(attached,modificationDate:Date).RemoveObject(1,image).Build());Eq(1,result.GetPageAnnotations(1).Count);Same("A中 retained"u8.ToArray(),result.ReadAttachment("data"));Eq(true,result.Parts.Any(p=>p.EndsWith(".png",StringComparison.Ordinal)&&result.ReadPart(p).SequenceEqual(bytes)));Eq(4,attached.GetPage(1).Objects.Count);
    }
    static OfdReader Mutate(OfdReader r,Action<string,XDocument> change)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);change(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    static void Bounds()
    {
        using var r=Basis();var id=Id(r,"PathObject");var e=new OfdEditor(r,modificationDate:Date,limits:new(MaxOperations:1,MaxOperationWork:5)).RemoveObject(1,id);Reject(()=>e.RemoveObject(1,Id(r,"ImageObject")));using var first=Open(e.Build());Eq(3,first.GetPage(1).Objects.Count);
        Reject(()=>new OfdEditor(r,limits:new(MaxOperationWork:4)).RemoveObject(1,id));var expanded=new OfdEditor(r,limits:new(MaxExpandedObjects:1));foreach(var o in r.GetPage(1).Objects)expanded.RemoveObject(1,o.Id!.Value);Reject(()=>expanded.Build());
        using var bad=Mutate(r,(p,x)=>{if(p==r.GetPagePath(1))x.Descendants(OfdXml.Namespace+"ImageObject").Single().SetAttributeValue("ResourceID","999999");});var invalid=new OfdEditor(bad).RemoveObject(1,Id(bad,"ImageObject"));using var output=new MemoryStream();Reject(()=>invalid.Write(output));Eq(0L,output.Length);
        using var signed=Mutate(r,(p,x)=>{if(p=="OFD.xml")x.Root!.Element(OfdXml.Namespace+"DocBody")!.Add(OfdXml.Element("Signatures","must-not-follow.xml"));});Reject(()=>new OfdEditor(signed));
    }
}
