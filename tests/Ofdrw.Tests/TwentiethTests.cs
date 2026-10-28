using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Ofdrw.Packaging;

internal static class TwentiethTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("rectangle annotation world viewport roundtrips and preserves separate visibility and wire alpha",Viewport),
        ("annotation viewport rejects matrices nonrectangles duplicates and hidden malformed XML",Malformed),
        ("annotated quarter turns preserve metadata full bounds local clips and fresh identities",Rotations),
        ("annotated overlay requires tier consent and preserves front behind piece order",Overlay),
        ("annotation source physical application clips stay attached and empty intersections stay hidden",SourceClips),
        ("body text affine and color edits preserve independent rectangle metadata and read only semantics",BodyEdits),
        ("annotation transform validation rejects atomically before editor operation budget consumption",Atomic),
        ("composition budgets count repeated annotation metadata and combined body plus virtual layers",Budgets),
        ("reopened annotation composition supports further page merge and refuses general appearances and signatures",Reopen),
        ("owned CJK annotated rotation overlay and body edit fixtures are emitted",Fixture)
    ];
    private static readonly DateOnly Date=new(2026,10,28);
    private static OfdReader Source(string name="a")=>OfdReader.Open(Path.Combine(ThirdTests.AssetDirectory,"annotation-merge-"+name+".ofd"));
    private static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream(Bytes(b));return OfdReader.Open(s);}
    private static OfdReader Mutate(OfdReader r,string part,Action<XElement> mutation)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p==part){var x=r.ReadXmlPart(p);mutation(x.Root!);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    private static void Viewport()
    {
        var definition=new RectangleAnnotation(new(10,20,30,40),new(90,80,70,160),"author",Date,"remark",true,false,new(15,25,10,12),false);var a=PathAnnotation.Create(new(1),new(2),new(3),definition);var xml=a.ToXml();var p=xml.RequireElement("Appearance").RequireElement("PathObject");p.SetAttributeValue("Alpha",128);p.RequireElement("FillColor").SetAttributeValue("Alpha",128);a=PathAnnotation.Parse(xml,_=>new());Equal((byte)64,a.Rectangle.Color.Alpha);Equal(definition.Viewport,a.Rectangle.Viewport);Equal(false,a.Rectangle.AppearanceVisible);Equal(true,a.Rectangle.Visible);
        var mapped=a.Reframe(new(4),new(5),new(100,200,40,30),new(105,205,12,10),false);var parsed=PathAnnotation.Parse(mapped.ToXml(),_=>new());Equal(mapped.Rectangle,parsed.Rectangle);Equal("128",mapped.ToXml().Descendants(OfdXml.Namespace+"PathObject").Single().RequireAttribute("Alpha"));Equal("128",mapped.ToXml().Descendants(OfdXml.Namespace+"FillColor").Single().RequireAttribute("Alpha"));Equal(new OfdId(1),a.Id);Equal(new Box(10,20,30,40),a.Rectangle.Boundary);
    }
    private static void Malformed()
    {
        var a=PathAnnotation.Create(new(1),new(2),new(3),new(new(10,20,30,40),new(1,2,3),"author",Date,Viewport:new(15,25,10,12),AppearanceVisible:false));
        Action<XElement>[] changes=[x=>x.Descendants(OfdXml.Namespace+"Area").Single().SetAttributeValue("CTM","1 0 0 1 1 1"),x=>x.Descendants(OfdXml.Namespace+"Clips").Single().Add(new XElement(x.Descendants(OfdXml.Namespace+"Clip").Single())),x=>x.Descendants(OfdXml.Namespace+"Clips").Single().Descendants(OfdXml.Namespace+"AbbreviatedData").Single().Value="M 0 0 L 10 1 L 10 12 L 0 12 C",x=>x.Descendants(OfdXml.Namespace+"Area").Single().Add(OfdXml.Element("Text")),x=>x.Descendants(OfdXml.Namespace+"Clips").Single().SetAttributeValue("TransFlag","invalid")];
        foreach(var change in changes){var xml=a.ToXml();change(xml);Throws<Exception>(()=>PathAnnotation.Parse(xml,_=>new()));}
        Throws<InvalidDataException>(()=>PathAnnotation.Create(new(1),new(2),new(3),a.Rectangle with{Viewport=new(15,25,1e-16,1)}));
    }
    private static void Rotations()
    {
        using var a=Source();foreach(var degrees in new[]{90,180,270})
        {
            using var r=Open(new OfdEditor(a,modificationDate:Date).RotatePage(1,degrees).RotatePage(2,degrees).Build());var ids=r.GetDefinitionIds();foreach(var page in r.GetAnnotations())foreach(var note in page.Annotations){Equal(true,ids.Add(note.Id));Equal(true,ids.Add(note.GraphicId));}Equal(ids.Max(i=>i.Value),r.GetDocument().MaxUnitId);
            for(var page=1;page<=2;page++){var b=a.GetPageBox(page);var matrix=degrees switch{90=>new AffineMatrix(0,1,-1,0,b.X+b.Y+b.Height,b.Y-b.X),180=>new(-1,0,0,-1,2*b.X+b.Width,2*b.Y+b.Height),_=>new(0,-1,1,0,b.X-b.Y,b.Y+b.X+b.Width)};var notes=a.GetPageAnnotations(page);var actual=r.GetPageAnnotations(page);Equal(notes.Count,actual.Count);for(var i=0;i<notes.Count;i++){var n=notes[i].Rectangle;var expected=Map(n.Boundary,matrix);Equal(n with{Boundary=expected,Viewport=Map(b,matrix)},actual[i].Rectangle);}}
        }
        using var restored=Open(new OfdEditor(a).RotatePage(1,90).RotatePage(1,270).Build());Equal(a.GetPageAnnotations(1)[0].Rectangle with{Viewport=a.GetPageBox(1)},restored.GetPageAnnotations(1)[0].Rectangle);
    }
    private static Box Map(Box b,AffineMatrix m){var p=new[]{new Point(b.X,b.Y),new Point(b.X+b.Width,b.Y),new Point(b.X,b.Y+b.Height),new Point(b.X+b.Width,b.Y+b.Height)}.Select(m.Transform).ToArray();var x=p.Min(v=>v.X);var y=p.Min(v=>v.Y);return new(x,y,p.Max(v=>v.X)-x,p.Max(v=>v.Y)-y);}
    private static void Overlay()
    {
        using var a=Source();using var b=Source("b");var e=new OfdEditor(a,modificationDate:Date);var before=Bytes(e.Build());Throws<NotSupportedException>(()=>e.OverlayPage(1,b,1));Equal(true,before.SequenceEqual(Bytes(e.Build())));
        foreach(var behind in new[]{false,true}){using var r=Open(new OfdEditor(a).OverlayPage(1,b,1,dx:5,dy:3,behind:behind,annotationLayers:true).Build());var expected=(behind?b.GetPageAnnotations(1).Concat(a.GetPageAnnotations(1)):a.GetPageAnnotations(1).Concat(b.GetPageAnnotations(1))).Select(n=>n.Rectangle.Remark);Equal(string.Join('|',expected),string.Join('|',r.GetPageAnnotations(1).Select(n=>n.Rectangle.Remark)));var scene=r.GetDrawingSequence(1);var first=scene.ToList().FindIndex(s=>s.IsAnnotation);Equal(true,scene.Skip(first).All(s=>s.IsAnnotation));var moved=r.GetPageAnnotations(1).Single(n=>n.Rectangle.Remark!.StartsWith("B-")&&n.Rectangle.Remark.Contains("第一条"));Equal(new Box(17,38,28,12),moved.Rectangle.Boundary);Equal(new Box(5,3,100,80),moved.Rectangle.Viewport!.Value);}
        var mixed=new OfdEditor(a).OverlayPage(1,b,1,annotationLayers:true);Throws<NotSupportedException>(()=>mixed.ReplaceText(1,a.GetPage(1).Objects[0].Id!.Value,"中文"));
    }
    private static void SourceClips()
    {
        using var a=Source();using var clipped=Mutate(a,a.GetPagePath(1),root=>root.AddFirst(OfdXml.Element("Area",OfdXml.Element("PhysicalBox",a.GetPageBox(1)),OfdXml.Element("ApplicationBox",new Box(20,40,15,5)))));using var r=Open(new OfdEditor(clipped).RotatePage(1,90).Build());Equal(new Box(35,20,5,15),r.GetPageAnnotations(1)[0].Rectangle.Viewport!.Value);Equal(new Box(33,12,12,28),r.GetPageAnnotations(1)[0].Rectangle.Boundary);
        using var disjoint=Mutate(a,a.GetPagePath(1),root=>root.AddFirst(OfdXml.Element("Area",OfdXml.Element("PhysicalBox",a.GetPageBox(1)),OfdXml.Element("ApplicationBox",new Box(200,200,10,10)))));using var hidden=Open(new OfdEditor(disjoint).RotatePage(1,90).Build());Equal(false,hidden.GetPageAnnotations(1)[0].Rectangle.AppearanceVisible);Equal(true,hidden.GetPageAnnotations(1)[0].Rectangle.Visible);Equal(a.GetPageAnnotations(1)[0].Rectangle.Color,hidden.GetPageAnnotations(1)[0].Rectangle.Color);
    }
    private static void BodyEdits()
    {
        using var a=Source();var text=a.GetPage(1).Objects.First(o=>o.Kind=="TextObject").Id!.Value;var path=a.GetPage(1).Objects.First(o=>o.Kind=="PathObject").Id!.Value;
        using var r=Open(new OfdEditor(a,modificationDate:Date).ReplaceText(1,text,"中文").TransformObject(1,path,new(1,0,0,1,2,1)).SetObjectAppearance(1,path,new(FillColor:new(10,20,30),Alpha:150)).RotatePage(1,90).Build());Equal(true,r.GetPageText(1).Contains("中文"));Equal(false,r.GetPageText(1).Contains("中文测试"));Equal(true,r.GetPageAnnotations(1)[0].Rectangle.ReadOnly);Equal(new DateOnly(2020,2,3),r.GetPageAnnotations(1)[0].Rectangle.LastModificationDate);Throws<NotSupportedException>(()=>new OfdAnnotationEditor(r,Date).Remove(1,r.GetPageAnnotations(1)[0].Id));
    }
    private static void Atomic()
    {
        using var a=Source();using var wide=Mutate(a,a.GetPagePath(1),root=>root.AddFirst(OfdXml.Element("Area",OfdXml.Element("PhysicalBox","0 0 5000 5000"))));using var edge=Mutate(wide,wide.GetAnnotations()[0].PartPath,root=>root.Elements().First().RequireElement("Appearance").SetAttributeValue("Boundary","-4900 0 28 12"));var editor=new OfdEditor(edge,modificationDate:Date,limits:new(MaxOperations:1));var before=Bytes(editor.Build());Throws<ArgumentOutOfRangeException>(()=>editor.RotatePage(1,270));Equal(true,before.SequenceEqual(Bytes(editor.Build())));editor.SetMetadata(editor.Metadata with{Title="still available"});Equal("still available",editor.Metadata.Title!);
    }
    private static void Budgets()
    {
        using var a=Source();var e=new OfdEditor(a,limits:new(Merge:new(MaxAnnotationsPerPage:3)));Throws<InvalidDataException>(()=>e.OverlayPage(1,a,1,annotationLayers:true));using var unchanged=Open(e.Build());Equal(2,unchanged.GetPageAnnotations(1).Count);
        var d=new FixedDocumentBuilder(defaultPageBox:new(0,0,100,80));d.AddPage();using var empty=Open(d.BuildPackage());using var layered=Mutate(empty,empty.GetPagePath(1),root=>root.RequireElement("Content").Add(Enumerable.Range(0,2048).Select(i=>OfdXml.Element("Layer",new XAttribute("ID",10000+i)))));var annotator=new OfdAnnotationEditor(layered,Date);annotator.AddRectangle(1,new(new(10,20,10,10),new(1,2,3),"author",Date));using var layers=Open(annotator.Build());Throws<InvalidDataException>(()=>new OfdEditor(layers).OverlayPage(1,layers,1,annotationLayers:true).Build());
        Throws<InvalidDataException>(()=>new OfdEditor(a,limits:new(MaxOperationWork:1)).RotatePage(1,90));
    }
    private static void Reopen()
    {
        using var a=Source();using var rotated=Open(new OfdEditor(a).RotatePage(1,90).Build());using var again=Open(OfdMerger.Build([new(rotated,Pages:[1,1,2])]));Equal(rotated.GetPageAnnotations(1)[0].Rectangle,again.GetPageAnnotations(2)[0].Rectangle);
        using var bad=Mutate(a,a.GetAnnotations()[0].PartPath,root=>root.Elements().First().SetAttributeValue("Type","Link"));Throws<NotSupportedException>(()=>new OfdEditor(bad).RotatePage(2,90));using var signed=Mutate(a,"OFD.xml",root=>root.RequireElement("DocBody").Add(OfdXml.Element("Signatures","missing.xml")));Throws<NotSupportedException>(()=>new OfdEditor(signed));
    }
    private static void Fixture()
    {
        using var a=Source();using var b=Source("b");var text=a.GetPage(1).Objects.First(o=>o.Kind=="TextObject").Id!.Value;var path=a.GetPage(1).Objects.First(o=>o.Kind=="PathObject").Id!.Value;
        var editor=new OfdEditor(a,modificationDate:Date).ReplaceText(1,text,"中文").TransformObject(1,path,new(1,0,0,1,2,1)).SetObjectAppearance(1,path,new(FillColor:new(10,20,30),Alpha:150)).RotatePage(1,90).OverlayPage(1,b,2,dx:-20,dy:-30,annotationLayers:true).RotatePage(2,270);var first=Bytes(editor.Build());Equal(true,first.SequenceEqual(Bytes(editor.Build())));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"annotation-composed.ofd"),first);
    }
    private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
