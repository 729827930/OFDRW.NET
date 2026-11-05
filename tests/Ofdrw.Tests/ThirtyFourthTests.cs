using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class ThirtyFourthTests
{
    public static readonly (string Name,Action Run)[] Cases=
    [
        ("vector Content PageBlocks preserve typed tree ordered leaves and raw writer hierarchy",Vector),
        ("vector groups add no frame and remain byte exact to independent structural splice",VectorEquivalent),
        ("vector group and nested-vector boundaries enforce IDs depth leaf and node budgets",VectorBounds),
        ("resource and composite node budgets charge comments PI before cloning and cache failure",NodeBudget),
        ("single primitive annotation groups preserve hierarchy identity and exactly one translation",Annotations),
        ("grouped annotation update move unwrap and remove retain independent primitive identity",Lifecycle),
        ("grouped annotation rejects mixed leaves hidden state extensions and ID collisions",Malformed),
        ("grouped annotation whole-page rotation duplicates and merge rebind every group ID",Pages),
        ("canonical annotation scope aliases and malformed-group failures reuse finite validation",Aliases),
        ("grouped vector and annotation real CJK PNG attachment navigation fixture",Fixtures)
    ];
    private static readonly DateOnly Date=new(2026,10,29);
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 20 0 L 20 10 L 0 10 C");
    private static OfdReader Open(OfdPackageBuilder b,ResourceLimits? resources=null,CompositeLimits? composites=null)
    {using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s,resourceLimits:resources,compositeLimits:composites);}
    private static OfdPackageBuilder Copy(OfdReader r,Action<string,XDocument>? edit=null)
    {var result=new OfdPackageBuilder();var definitions=r.GetDefinitionParts().Append("OFD.xml").Concat(r.GetAnnotationAppearances().Select(p=>p.PartPath)).ToHashSet();foreach(var p in r.Parts){if(definitions.Contains(p)){var x=r.ReadXmlPart(p);edit?.Invoke(p,x);result.AddXml(p,x);}else result.AddPart(p,r.ReadPart(p));}return result;}
    private static OfdReader Basis(bool cjk=false)
    {
        var d=new FixedDocumentBuilder(new("5f50cdb8849440e4b6b3e5bd7da93401",Title:"Grouped content 中文",CreationDate:Date),new(0,0,120,90));
        OfdId? font=cjk?d.AddEmbeddedFont("OFL Layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        var image=d.AddRgbImage(2,1,[230,30,40,30,100,220]);
        var unit=d.AddComposite(50,35,c=>c.AddBlock(b=>
        {
            b.AddPath(Rect,new(2,3,20,10),stroke:false,fill:true,fillColor:new(20,130,70));
            b.AddBlock(n=>{n.AddImage(image,new(2,17,20,8));if(font is{}f)n.AddText("中文测试",new(25,2,24,12),f,4,x:1,y:8);});b.AddBlock(_=>{});
        }));
        d.AddPage().AddComposite(unit,new(10,10,50,35));d.AddPage().AddComposite(unit,new(20,15,60,70),new(Transform:new(0,1,-1,0,40,0)));return Open(d.BuildPackage());
    }
    private static OfdId Unit(OfdReader r)=>r.GetResources().Resources.Single(v=>v.Descriptor.Kind==ResourceKind.CompositeGraphicUnit).Descriptor.Id;
    private static void Vector()
    {
        using var r=Basis(true);var u=r.GetComposite(Unit(r));Equal(3,u.Objects.Count);Equal(1,u.Entries.Count);Equal(3,u.Entries[0].Block!.Entries.Count);Equal(3,u.ToXml().Descendants(OfdXml.Namespace+"PageBlock").Count());var copy=u.ToXml();copy.RequireElement("Content").RemoveNodes();Equal(3,u.Objects.Count);Equal("中文测试",string.Concat(r.GetPageTextWithTemplates(1)));
    }
    private static OfdPackageBuilder Flat(OfdReader r)=>Copy(r,(_,x)=>{foreach(var group in x.Descendants(OfdXml.Namespace+"PageBlock").Reverse().ToArray())group.ReplaceWith(group.Elements().ToArray());});
    private static void VectorEquivalent()
    {using var a=Basis(true);using var b=Open(Flat(a));Equal(true,PdfExporter.Build(a).SequenceEqual(PdfExporter.Build(b)));for(var p=1;p<=2;p++)Equal(true,PageRasterizer.Render(a,p,360,270).SequenceEqual(PageRasterizer.Render(b,p,360,270)));}
    private static void VectorBounds()
    {
        using var r=Basis();var xml=r.GetComposite(Unit(r)).ToXml();var group=xml.Descendants(OfdXml.Namespace+"PageBlock").First();group.SetAttributeValue("CTM","1 0 0 1 2 3");Throws<NotSupportedException>(()=>CompositeGraphicUnit.Parse(xml));
        xml=r.GetComposite(Unit(r)).ToXml();xml.Descendants(OfdXml.Namespace+"PageBlock").First().Attribute("ID")!.Remove();Throws<InvalidDataException>(()=>CompositeGraphicUnit.Parse(xml));
        var d=new FixedDocumentBuilder();var first=d.AddComposite(20,10,b=>b.AddPath(Rect,new(0,0,20,10)));
        var nested=d.AddComposite(20,10,b=>b.AddBlock(c=>c.AddComposite(first,new(0,0,20,10))));d.AddPage().AddComposite(nested,new(0,0,20,10));using var nestedReader=Open(d.BuildPackage());nestedReader.ValidateAllComposites();Equal(1,nestedReader.GetRenderableSequence(1).Sum(s=>s.Layer.Objects.Count));
        Throws<InvalidDataException>(()=>d.AddComposite(20,10,b=>{for(var n=0;n<65;n++)b.AddBlock(_=>{});}));
    }
    private static OfdPackageBuilder Commented(OfdReader r,int count,int chars=0)=>Copy(r,(_,x)=>{var u=x.Descendants(OfdXml.Namespace+"CompositeGraphicUnit").FirstOrDefault();if(u==null)return;var leaf=u.Descendants(OfdXml.Namespace+"PathObject").First();for(var n=0;n<count;n++)leaf.Add(new XComment(chars==0?"":new string('x',chars)));});
    private static void NodeBudget()
    {
        using var r=Basis();using var annotated=Open(Commented(r,1000));var u=annotated.GetComposite(Unit(annotated));Equal(u.ToXml().DescendantNodesAndSelf().Count(),u.Cost.Nodes);
        using(var constrained=Open(Commented(r,1000),resources:new(MaxXmlNodes:10))){Throws<InvalidDataException>(()=>constrained.GetResources());var input=constrained.ResourceInputWorkBytes;Throws<InvalidDataException>(()=>constrained.GetResources());Equal(input,constrained.ResourceInputWorkBytes);Equal(1,constrained.ResourceCachedFailures);}
        using(var expanded=Open(Commented(r,1000),composites:new(MaxExpandedNodes:200)))Throws<InvalidDataException>(()=>expanded.GetRenderableSequence(1));
        using(var large=Open(Commented(r,1,300000)))Throws<InvalidDataException>(()=>large.GetComposite(Unit(large)));
        // The vector resource itself consumes MaxResources; a new annotation
        // color space cannot disappear from the tool's admission accounting.
        var constrainedEditor=new OfdAnnotationEditor(r,Date,new(MaxResources:2));
        Throws<InvalidDataException>(()=>constrainedEditor.AddRectangle(1,new(new(65,10,20,10),new(170,30,90),"OFDRW.NET",Date)));
        using var unchanged=Open(constrainedEditor.Build());Equal(2,unchanged.GetResources().Resources.Count);
    }
    private static OfdReader Notes(bool cjk=false)
    {
        using var a=Basis(cjk);var e=new OfdAnnotationEditor(a,Date);var rectangle=e.AddRectangle(1,new(new(65,10,20,10),new(170,30,90),"OFDRW.NET",Date,ReadOnly:false));e.WrapInPageBlocks(1,rectangle,3);
        var image=e.AddImage(1,new(new(65,30,20,10),255,"OFDRW.NET",Date,ReadOnly:false),PngEncoder.EncodeRgb(2,1,[230,30,40,30,100,220]));e.WrapInPageBlocks(1,image,2);
        if(cjk){var font=a.GetResources().Resources.Single(v=>v.Descriptor.Kind==ResourceKind.Font).Descriptor.Id;var text=e.AddText(2,new(new(10,65,40,12),font,"中文测试",4,1,8,new(20,40,80),"OFDRW.NET",Date,ReadOnly:false));e.WrapInPageBlocks(2,text,2);}return Open(e.Build());
    }
    private static void Annotations()
    {
        using var a=Notes(true);var notes=a.GetAnnotationAppearances().SelectMany(p=>p.Annotations).Cast<GroupedAnnotation>().ToArray();Equal(3,notes.Length);Equal(3,notes[0].Structure.Blocks);Equal(5,notes[0].DefinitionIds.Count);Equal(new Box(65,10,20,10),notes[0].DrawingObject.Boundary!.Value);Throws<NotSupportedException>(()=>a.GetAnnotations());
        using var b=Open(Flat(a));Equal(true,PdfExporter.Build(a,flattenAnnotations:true).SequenceEqual(PdfExporter.Build(b,flattenAnnotations:true)));for(var p=1;p<=2;p++)Equal(true,PageRasterizer.Render(a,p,360,270).SequenceEqual(PageRasterizer.Render(b,p,360,270)));
    }
    private static void Lifecycle()
    {
        using var a=Notes(true);var first=(GroupedAnnotation)a.GetPageAnnotationAppearances(1)[0];var editor=new OfdAnnotationEditor(a,Date);editor.UpdateRectangle(1,first.Id,((PathAnnotation)first.Primitive).Rectangle with{Color=new(30,160,90)});editor.Move(1,first.Id,2);using var moved=Open(editor.Build());var group=(GroupedAnnotation)moved.GetPageAnnotationAppearances(2).Last();Equal(true,first.DefinitionIds.SequenceEqual(group.DefinitionIds));Equal(3,group.Structure.Blocks);
        var flat=new OfdAnnotationEditor(moved,Date).UnwrapPageBlocks(2,first.Id);using var unwrapped=Open(flat.Build());Equal(true,unwrapped.GetPageAnnotationAppearances(2).Last()is PathAnnotation);flat.Remove(2,first.Id);using var removed=Open(flat.Build());Equal(1,removed.GetPageAnnotationAppearances(2).Count);
    }
    private static void Malformed()
    {
        using var a=Notes();var path=a.GetAnnotationAppearances()[0].PartPath;
        foreach(var kind in new[]{"CTM","Alpha","collision","extra","mixed"})
        {
            using var bad=Open(Copy(a,(part,x)=>{if(part!=path)return;var note=x.Root!.Elements().First();var block=note.Descendants(OfdXml.Namespace+"PageBlock").First();if(kind=="collision")block.SetAttributeValue("ID",note.RequireAttribute("ID"));else if(kind is "extra" or "mixed"){var leaf=note.Descendants(OfdXml.Namespace+"PathObject").First();var extra=new XElement(leaf);extra.SetAttributeValue("ID",999999);if(kind=="mixed")extra.Name=OfdXml.Namespace+"TextObject";block.Add(extra);}else block.SetAttributeValue(kind,"0");}));
            if(kind=="extra"){var supported=(GroupedAnnotation)bad.GetAnnotationAppearances()[0].Annotations[0];Equal(2,supported.DrawingObjectCount);Equal(6,supported.DefinitionIds.Count);Equal(3,supported.Structure.Blocks);continue;}
            ThrowsAny(()=>bad.GetAnnotationAppearances());var usage=bad.AnnotationUsage;ThrowsAny(()=>bad.GetAnnotationAppearances());Equal(usage,bad.AnnotationUsage);
        }
    }
    private static void Pages()
    {
        using var a=Notes(true);using var b=Open(new OfdEditor(a,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,2).Build());Equal(3,b.GetPageCount());Equal(3,((GroupedAnnotation)b.GetPageAnnotationAppearances(1)[0]).Structure.Blocks);var ids=b.GetAnnotationAppearances().SelectMany(p=>p.Annotations).SelectMany(n=>n.DefinitionIds).ToArray();Equal(ids.Length,ids.Distinct().Count());
        using var merged=Open(OfdMerger.Build([new(a),new(a)]));Equal(4,merged.GetPageCount());Equal(6,merged.GetAnnotationAppearances().Sum(p=>p.Annotations.Count));
    }
    private static void Aliases()
    {
        using var a=Notes();var b=Copy(a,(path,x)=>{if(path=="OFD.xml")for(var i=1;i<32;i++)x.Root!.Add(new XElement(x.Root.Elements().First()));});using var aliases=Open(b);var first=aliases.GetAnnotationAppearances();var usage=aliases.AnnotationUsage;for(var i=1;i<32;i++)Equal(true,ReferenceEquals(first,aliases.GetAnnotationAppearances(i)));Equal(usage,aliases.AnnotationUsage);
    }
    private static void Fixtures()
    {
        using var notes=Notes(true);using var attached=Open(new OfdAttachmentEditor(notes).Add(new("grouped-data","中文.txt"),Encoding.UTF8.GetBytes("Grouped content owned payload")).Add(new("grouped-empty","empty.bin"),[]).Build());
        using var nav=Open(new OfdNavigationEditor(attached).Set(new([new("Grouped End",new(attached.GetDocument().Pages[1].Id))],[new("分组目标",new(Bookmark:"Grouped End"))])).Build());
        var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);Copy(nav).Write(Path.Combine(folder,"grouped-source.ofd"),overwrite:true);PdfExporter.Write(nav,Path.Combine(folder,"grouped-source.pdf"),flattenAnnotations:true,embedAttachments:true);Flat(nav).Write(Path.Combine(folder,"grouped-flat.ofd"),overwrite:true);
    }
    private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    private static void ThrowsAny(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException){return;}throw new Exception("Expected explicit grouped-input refusal.");}
}
