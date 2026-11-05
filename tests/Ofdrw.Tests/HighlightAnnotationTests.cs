using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class HighlightAnnotationTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Highlight annotation retains type spelling metadata raw alpha and immutable precise Path appearance",Parse),
        ("Highlight rectangle opacity matches independent two-alpha integer arithmetic without prequantization",Opacity),
        ("Highlight rejects hidden unknown flags mixed appearances and unsupported paints before output",Refusals),
        ("Highlight parse budgets and reader failed-scope cache retain existing definition admission",Budgets),
        ("Highlight grouping lifecycle preserves kind and rejects cross-kind rectangle update",Lifecycle),
        ("Highlight Chinese pages match explicit body Path controls and survive all rotated merged occurrences",Pipeline)
    ];
    static readonly DateOnly Date=new(2026,11,5);
    static readonly Box[] Boxes=[new(10,20,40,12),new(10,40,40,16)];
    static readonly string[] Data=["M 0 0 L 40 0 L 40 12 L 0 12 C","M 2 2 L 34 2 Q 38 2 38 7 B 38 13 20 14 2 12 C"];
    static PathData Rect(double w,double h)=>PathData.Parse($"M 0 0 L {OfdXml.Number(w)} 0 L {OfdXml.Number(w)} {OfdXml.Number(h)} L 0 {OfdXml.Number(h)} C");
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Highlight pixels differ");}
    static void Refuse(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded highlight refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static GraphicStyle Style(int i)=>new(LineWidth:0,Alpha:i==0?(byte)128:(byte)201,FillColor:i==0?new([253,120,30],alpha:128):new([210,180,40],alpha:173));
    static OfdPackageBuilder Base(bool bodyControl=false)
    {
        var d=new FixedDocumentBuilder(new("highlight199",CreationDate:Date),new(0,0,80,70));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate("中文表头");t.AddText("中文表单",new(5,3,65,12),font,5,y:8);
        for(var page=0;page<2;page++)
        {var p=d.AddPage().UseTemplate(t.Id);for(var i=0;i<2;i++)p.AddPath(Rect(Boxes[i].Width,Boxes[i].Height),Boxes[i],false,true,fillColor:page==0?new(0,0,0):new(30,60,90));if(bodyControl)for(var i=0;i<2;i++)p.AddPath(PathData.Parse(Data[i]),Boxes[i],false,true,style:Style(i));}
        return d.BuildPackage();
    }
    static OfdPackageBuilder Mutate(OfdReader r,Action<string,XDocument> edit)
    {var b=new OfdPackageBuilder();foreach(var n in r.Parts){if(n.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(n);edit(n,x);b.AddXml(n,x);}else b.AddPart(n,r.ReadPart(n));}return b;}
    static OfdPackageBuilder Source()
    {
        using var b=Open(Base());var e=new OfdAnnotationEditor(b,Date);for(var page=1;page<=2;page++)for(var i=0;i<2;i++)e.AddRectangle(page,new(Boxes[i],new(1,2,3),"owned",Date,"highlight"+i,ReadOnly:false));using var ordinary=Open(e.Build());
        return Mutate(ordinary,(name,x)=>{if(x.Root!.Name!=OfdXml.Namespace+"PageAnnot")return;foreach(var a in x.Root.Elements()){var i=int.Parse(a.RequireElement("Remark").Value[^1..]);a.SetAttributeValue("Type",i==0?"Highlight":"hIgHlIgHt");var p=a.RequireElement("Appearance").RequireElement("PathObject");var id=OfdId.Parse(p.RequireAttribute("ID"));p.ReplaceWith(new PathObject(id,new(0,0,Boxes[i].Width,Boxes[i].Height),PathData.Parse(Data[i]),false,true,Style:Style(i)).ToXml());}});
    }
    static void Parse()
    {
        using var r=Open(Source());var notes=r.GetPageAnnotationAppearances(1);Eq(2,notes.Count);for(var i=0;i<2;i++)
        {var h=notes[i] as HighlightAnnotation??throw new Exception("Wrong highlight kind");Eq("Highlight",h.AnnotationType);Eq(i==0?"Highlight":"hIgHlIgHt",h.ToXml().RequireAttribute("Type"));Eq(Data[i],h.DrawingObject.ToXml().RequireElement("AbbreviatedData").Value);Eq(i==0?(byte)128:(byte)173,h.DrawingObject.Style.FillColor!.Alpha);Eq(i==0?(byte)128:(byte)201,h.DrawingObject.Style.Alpha!.Value);var copy=h.ToXml();copy.SetAttributeValue("Type","Stamp");copy.RequireElement("Remark").Value="changed";Eq("highlight"+i,h.Metadata.Remark);Eq("Highlight",h.AnnotationType);Eq(h.CommandCount,PathData.Parse(Data[i]).Commands.Count);}
        Refuse(()=>r.GetAnnotations());using var old=Open(Base());var e=new OfdAnnotationEditor(old,Date);e.AddRectangle(1,new(new(1,1,5,5),new(1,2,3),"owned",Date));using var legacy=Open(e.Build());Eq(1,legacy.GetAnnotations().Single().Annotations.Count);
    }
    static void Opacity()
    {using var r=Open(Source());var image=PageRasterizer.Render(r,1,160,140);var at=(45*160+25)*3;var fg=new[]{253,120,30};for(var k=0;k<3;k++)Eq((byte)((fg[k]*128*128+32512)/65025),image[at+k]);Eq((byte)64,image[at]);Eq((byte)63,(byte)((253*64+127)/255));}
    static void Refusals()
    {
        using var original=Open(Source());foreach(var failure in new[]{"blend","flags","mixed","paint","type","image"})
        {using var bad=Open(Mutate(original,(name,x)=>{if(x.Root!.Name!=OfdXml.Namespace+"PageAnnot")return;var a=x.Root.Elements().First();a.SetAttributeValue("Visible",false);var p=a.RequireElement("Appearance").RequireElement("PathObject");switch(failure){case"blend":a.SetAttributeValue("BlendMode","Multiply");break;case"flags":a.SetAttributeValue("NoZoom",true);break;case"mixed":p.AddAfterSelf(new XElement(p));break;case"paint":p.RequireElement("FillColor").Add(OfdXml.Element("Pattern"));break;case"type":a.SetAttributeValue("Type","Stamp");break;case"image":p.Name=OfdXml.Namespace+"ImageObject";break;}}));using var stream=new MemoryStream();stream.Write([7,8]);stream.Position=1;Refuse(()=>PdfExporter.Write(bad,stream,flattenAnnotations:true));Eq(1L,stream.Position);Same([7,8],stream.ToArray());}
        using var valid=Open(Source());Refuse(()=>PdfExporter.Build(valid));Refuse(()=>SvgPageExporter.Build(valid,1));
    }
    static void Budgets()
    {
        using var original=Open(Source());var raw=original.GetPageAnnotationAppearances(1).First().ToXml();raw.RequireElement("Remark").Value=new string('x',256*1024);Refuse(()=>HighlightAnnotation.Parse(raw,_=>new()));
        using var invalid=Open(Mutate(original,(name,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot")x.Root.Elements().First().SetAttributeValue("NoRotate",true);}));Refuse(()=>invalid.GetAnnotationAppearances());var before=invalid.AnnotationUsage;Refuse(()=>invalid.GetAnnotationAppearances());Eq(before,invalid.AnnotationUsage);Eq(1,before.FailedScopes);
        var e=new OfdAnnotationEditor(original,Date,new(MaxAnnotations:4,MaxAnnotationsPerPage:2));Refuse(()=>e.Move(1,original.GetPageAnnotationAppearances(1).First().Id,2));Eq(2,original.GetPageAnnotationAppearances(1).Count);
    }
    static void Lifecycle()
    {
        using var r=Open(Source());var a=r.GetPageAnnotationAppearances(1).First();var edit=new OfdAnnotationEditor(r,Date);Refuse(()=>edit.UpdateRectangle(1,a.Id,new(Boxes[0],new(0,0,0),"owned",Date)));edit.WrapInPageBlocks(1,a.Id,3).Move(1,a.Id,2);using var moved=Open(edit.Build());var h=moved.GetPageAnnotationAppearances(2).Last();Eq("Highlight",h.AnnotationType);Eq(3,((GroupedAnnotation)h).Structure.Blocks);Eq(true,GroupedAnnotation.Unwrap(h)is HighlightAnnotation);Eq(5,h.DefinitionIds.Count);
        var e=new OfdAnnotationEditor(moved,Date);e.UnwrapPageBlocks(2,h.Id).Remove(2,h.Id);using var removed=Open(e.Build());Eq(2,removed.GetPageAnnotationAppearances(2).Count);
    }
    static void Pipeline()
    {
        var source=Source();var control=Base(true);using var a=Open(source);using var b=Open(control);for(var p=1;p<=2;p++)Same(PageRasterizer.Render(a,p,160,140),PageRasterizer.Render(b,p,160,140));_=PdfExporter.Build(a,flattenAnnotations:true);_=SvgPageExporter.Build(a,1,new(FlattenAnnotations:true));
        using var e=Open(new OfdEditor(a,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build());using var m=Open(OfdMerger.Build([new(e),new(a)]));Eq(5,m.GetPageCount());for(var p=1;p<=5;p++){var r=p<=3?e:a;var n=p<=3?p:p-3;Eq(true,m.GetPageAnnotationAppearances(p).All(x=>x.AnnotationType=="Highlight"));var box=r.GetPageBox(n);Same(PageRasterizer.Render(r,n,(int)(box.Width*2),(int)(box.Height*2)),PageRasterizer.Render(m,p,(int)(box.Width*2),(int)(box.Height*2)));}_=PdfExporter.Build(m,flattenAnnotations:true);
        Directory.CreateDirectory(ThirdTests.AssetDirectory);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"highlight.ofd"),Bytes(source));File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"highlight-control.ofd"),Bytes(control));
    }
}
