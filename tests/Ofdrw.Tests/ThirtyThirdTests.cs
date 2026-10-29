using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Writer;
using Ofdrw.Graphics;
using Ofdrw.Converter;
using Ofdrw.Tool;

internal static class ThirtyThirdTests
{
    public static readonly (string Name,Action Run)[] Cases =
    [
        ("typed PageBlock preserves immutable ordered tree and existing DFS leaf projection",Model),
        ("PageBlock standard IDs and explicit anonymous read compatibility remain separate",Ids),
        ("PageBlock unknown group properties refuse even when empty and failures are cached",Properties),
        ("PageBlock budgets count comments PI all XML nodes and programmatic depth before cloning",Bounds),
        ("writer nested PageBlock callback rejects depth overflow without publishing partial group",WriterBounds),
        ("PageBlock adds no coordinate resource or layer style scope and emits no PDF group",Equivalent),
        ("page edits keep PageBlock hierarchy while rebinding nested leaves and group IDs",Editing),
        ("PageBlock physical aliases share quotas and template empty-container fanout refuses",Budgets),
        ("plain and composed PageBlock output repetition validates aggregate before return",OutputBudgets),
        ("real nested CJK image composite annotation link navigation attachment fixture",Fixtures)
    ];
    private static readonly DateOnly Date = new(2026,10,29);
    private static OfdReader Open(OfdPackageBuilder b,OfdParsingOptions? parsing=null){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s,parsing:parsing);}
    private static OfdPackageBuilder Mutate(OfdReader r,Action<string,XDocument> action)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(r.GetDefinitionParts().Contains(p)||p=="OFD.xml"){var x=r.ReadXmlPart(p);action(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return b;}
    private static readonly PathData Rect=PathData.Parse("M 0 0 L 20 0 L 20 10 L 0 10 C");
    private static OfdReader Basis(bool cjk=false)
    {
        var d=new FixedDocumentBuilder(new("c82aec4d88f6431b85a269f49acc3301",Title:"PageBlock 中文",CreationDate:Date),new(0,0,100,80));
        OfdId? font=cjk?d.AddEmbeddedFont("OFL Layout CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"))):null;
        var image=d.AddRgbImage(2,1,[240,30,20,20,80,220]);var vector=d.AddComposite(20,10,b=>b.AddPath(Rect,new(0,0,20,10),stroke:false,fill:true,fillColor:new(50,150,70)));
        var t=d.AddTemplate("Nested transparent group",new(0,0,100,80));t.AddBlock(b=>b.AddBlock(c=>c.AddPath(Rect,new(60,10,20,10),stroke:false,fill:true,fillColor:new(20,90,180))));
        var p=d.AddPage(new(0,0,100,80)).UseTemplate(t.Id);p.AddBlock(b=>
        {
            b.AddPath(Rect,new(10,10,20,10),stroke:false,fill:true,fillColor:new(220,30,40));
            b.AddBlock(c=>{c.AddImage(image,new(10,30,20,10));if(font is{}f)c.AddText("中文测试",new(10,45,40,10),f,4,x:1,y:6);c.AddComposite(vector,new(40,30,20,10));});
            b.AddBlock(_=>{});
        });
        d.AddPage(new(0,0,100,80)).AddBlock(b=>b.AddPath(Rect,new(40,60,20,10),stroke:false,fill:true,fillColor:new(50,150,70)));
        return Open(d.BuildPackage());
    }
    private static void Model()
    {
        using var r=Basis();var p=r.GetPage(1);Equal(3,p.Structure.Blocks);Equal(3,p.Objects.Count);var b=p.Layers.Single().Entries!.Single().Block!;
        Equal(3,b.Entries.Count);Equal("PathObject",b.Entries[0].Kind);Equal(2,b.Entries[1].Block!.Entries.Count);Equal(0,b.Entries[2].Block!.Entries.Count);
        Equal(true,p.Objects.SequenceEqual(b.Objects));var xml=b.ToXml();xml.RemoveNodes();Equal(3,b.Entries.Count);Equal(3,PageBlock.Parse(b.ToXml()).Objects.Count());
        var (layerId,layerType,drawParameter,objects)=p.Layers[0];Equal(p.Layers[0].Id,layerId);Equal(p.Layers[0].Type,layerType);Equal(p.Layers[0].DrawParameter,drawParameter);Equal(true,ReferenceEquals(p.Layers[0].Objects,objects));
    }
    private static void Ids()
    {
        var anon=OfdXml.Element("PageBlock");Throws<InvalidDataException>(()=>PageBlock.Parse(anon));using var r=Basis();var b=Mutate(r,(_,x)=>x.Descendants(OfdXml.Namespace+"PageBlock").Attributes("ID").Remove());
        using(var compatible=Open(b)){Equal(3,compatible.GetPage(1).Structure.Blocks);Equal(null,compatible.GetPage(1).Layers[0].Entries![0].Block!.Id);}
        using(var strict=Open(b,OfdParsingOptions.Strict))Throws<InvalidDataException>(()=>strict.GetPage(1));
        Throws<InvalidDataException>(()=>PageBlock.Create(new(1),[OfdXml.Element("PageBlock",new XAttribute("ID",1))]));
    }
    private static void Properties()
    {
        foreach(var name in new[]{"Boundary","CTM","DrawParam","Visible","Alpha"})
        {
            var e=OfdXml.Element("PageBlock",new XAttribute("ID",4),new XAttribute(name,"0"));Throws<NotSupportedException>(()=>PageBlock.Parse(e));using var r=Basis();using var changed=Open(Mutate(r,(path,x)=>{if(path==r.GetPagePath(1))x.Descendants(OfdXml.Namespace+"PageBlock").Last().SetAttributeValue(name,"0");}));
            Throws<NotSupportedException>(()=>changed.GetPage(1));var usage=changed.PageStructureUsage;Throws<NotSupportedException>(()=>changed.GetPage(1));Equal(usage,changed.PageStructureUsage);
        }
        using var ordinary=Basis();
        using(var parent=Open(Mutate(ordinary,(path,x)=>{if(path==ordinary.GetPagePath(1))x.Descendants(OfdXml.Namespace+"Layer").Single().SetAttributeValue("CTM","1 0 0 1 2 0");})))Throws<NotSupportedException>(()=>parent.GetPage(1));
        using(var duplicate=Open(Mutate(ordinary,(path,x)=>{if(path==ordinary.GetPagePath(1))x.Root!.Add(new XElement(x.Root.RequireElement("Content")));})))Throws<InvalidDataException>(()=>duplicate.GetPage(1));
    }
    private static void Bounds()
    {
        foreach(var node in new XNode[]{new XComment(new string('x',9*1024*1024)),new XProcessingInstruction("owned",new string('x',9*1024*1024))})
            Throws<InvalidDataException>(()=>PageBlock.Parse(OfdXml.Element("PageBlock",new XAttribute("ID",1),node)));
        var comments=OfdXml.Element("PageBlock",new XAttribute("ID",1));for(var i=0;i<PageBlockTree.MaxXmlNodes;i++)comments.Add(new XComment(""));Throws<InvalidDataException>(()=>PageBlock.Parse(comments));
        var deep=OfdXml.Element("PageBlock",new XAttribute("ID",1));var cursor=deep;for(var i=2;i<=9;i++){var next=OfdXml.Element("PageBlock",new XAttribute("ID",i));cursor.Add(next);cursor=next;}Throws<InvalidDataException>(()=>PageBlock.Parse(deep));
        var doc=OfdXml.Document(OfdXml.Element("Page"));doc.AddFirst(new XComment(new string('x',9*1024*1024)));Throws<InvalidDataException>(()=>OfdPage.Parse(doc));
        var declared=new XDocument(new XDeclaration("1.0",new string('x',9*1024*1024),null),OfdXml.Element("Page"));Throws<InvalidDataException>(()=>OfdPage.Parse(declared));
    }
    private static void WriterBounds()
    {
        var d=new FixedDocumentBuilder();var p=d.AddPage();void Deep(FixedBlockBuilder b,int n){if(n>0)b.AddBlock(c=>Deep(c,n-1));}
        Throws<InvalidDataException>(()=>p.AddBlock(b=>Deep(b,8)));using var r=Open(d.BuildPackage());Equal(0,r.GetPage(1).Structure.Blocks);
    }
    private static OfdPackageBuilder Flat(OfdReader r)=>Mutate(r,(_,x)=>{foreach(var group in x.Descendants(OfdXml.Namespace+"PageBlock").Reverse().ToArray())group.ReplaceWith(group.Elements().ToArray());});
    private static void Equivalent()
    {
        using var a=Basis(true);using var b=Open(Flat(a));for(var p=1;p<=2;p++){Equal(true,PageRasterizer.Render(a,p,300,240).SequenceEqual(PageRasterizer.Render(b,p,300,240)));Equal(string.Concat(a.GetPageTextWithTemplates(p)),string.Concat(b.GetPageTextWithTemplates(p)));}Equal(true,PdfExporter.Build(a).SequenceEqual(PdfExporter.Build(b)));
    }
    private static void Editing()
    {
        using var a=Basis(true);var id=a.GetPage(1).Objects.Single(o=>o.Kind=="TextObject").Id!.Value;
        using var b=Open(new OfdEditor(a,modificationDate:Date).ReplaceTextCodes(1,id,["测试中文"]).TransformObject(1,id,new(1,0,0,1,2,0)).RotatePage(1,90).DuplicatePage(1,2).Build());
        Equal(5,b.GetPage(1).Structure.Blocks);Equal(5,b.GetPage(2).Structure.Blocks);Equal("测试中文",string.Concat(b.GetPageText(1)));Equal(true,b.GetPage(1).ToXml().Descendants().Attributes("ID").Select(v=>v.Value).Distinct().Count()==b.GetPage(1).ToXml().Descendants().Attributes("ID").Count());
        using var merged=Open(OfdMerger.Build([new(a),new(a)]));Equal(4,merged.GetPageCount());Equal(3,merged.GetPage(1).Structure.Blocks);Equal(3,merged.GetPage(3).Structure.Blocks);
    }
    private static void Budgets()
    {
        var d=new FixedDocumentBuilder();var t=d.AddTemplate("Empty groups");for(var n=0;n<1024;n++)t.AddBlock(_=>{});var p=d.AddPage();for(var n=0;n<98;n++)p.UseTemplate(t.Id);using var r=Open(d.BuildPackage());Throws<InvalidDataException>(()=>r.GetDrawingSequence(1));var failed=r.PageStructureUsage;Throws<InvalidDataException>(()=>r.GetDrawingSequence(1));Equal(failed,r.PageStructureUsage);
        using var source=Basis();var scene=source.GetDrawingSequence(1);var usage=source.PageStructureUsage;Equal(true,ReferenceEquals(scene,source.GetDrawingSequence(1)));Equal(usage,source.PageStructureUsage);
        var many=new FixedDocumentBuilder();for(var n=0;n<17;n++){var page=many.AddPage();for(var i=0;i<1024;i++)page.AddBlock(_=>{});}using var aggregate=Open(many.BuildPackage());for(var n=1;n<=16;n++)_=aggregate.GetPage(n);Throws<InvalidDataException>(()=>aggregate.GetPage(17));var after=aggregate.PageStructureUsage;Throws<InvalidDataException>(()=>aggregate.GetPage(17));Equal(after,aggregate.PageStructureUsage);
    }
    private static void Fixtures()
    {
        using var a=Basis(true);var annotations=new OfdAnnotationEditor(a,Date);annotations.AddRectangle(1,new(new(70,60,10,5),new(150,30,90),"OFDRW.NET",Date,ReadOnly:false));using var note=Open(annotations.Build());
        using var data=Open(new OfdAttachmentEditor(note).Add(new("block-data","中文.txt"),Encoding.UTF8.GetBytes("PageBlock owned payload")).Add(new("block-empty","empty.bin"),[]).Build());
        using var nav=Open(new OfdNavigationEditor(data).Set(new([new("Block end",new(data.GetDocument().Pages[1].Id))],[new("块目录",new(Bookmark:"Block end"))])).Build());
        var id=nav.GetPage(1).Objects.First().Id!.Value;using var final=Open(new OfdLinkEditor(nav).Set(1,id,new(Bookmark:"Block end")).Build());
        var folder=ThirdTests.AssetDirectory;Directory.CreateDirectory(folder);new OfdLinkEditor(final).Build().Write(Path.Combine(folder,"block-source.ofd"),overwrite:true);PdfExporter.Write(final,Path.Combine(folder,"block-source.pdf"),flattenAnnotations:true,embedAttachments:true);
        Flat(final).Write(Path.Combine(folder,"block-flat.ofd"),overwrite:true);using var flat=Open(Flat(final));PdfExporter.Write(flat,Path.Combine(folder,"block-flat.pdf"),flattenAnnotations:true,embedAttachments:true);
    }
    private static void OutputBudgets()
    {
        var d=new FixedDocumentBuilder();var page=d.AddPage();for(var i=0;i<1024;i++)page.AddBlock(_=>{});using var source=Open(d.BuildPackage());
        using(var valid=Open(OfdMerger.Build([new(source,Pages:Enumerable.Repeat(1,16).ToArray())])))Equal(16,valid.GetPageCount());
        Throws<InvalidDataException>(()=>OfdMerger.Build([new(source,Pages:Enumerable.Repeat(1,17).ToArray())]));
        var editor=new OfdEditor(source,modificationDate:Date);for(var i=0;i<16;i++)editor.DuplicatePage(1,1);editor.RotatePage(1,90);Throws<InvalidDataException>(()=>editor.Build());
    }
    private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
}
