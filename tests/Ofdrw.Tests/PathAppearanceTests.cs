using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class PathAppearanceTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Solid Path annotations retain polygon polyline quadratic cubic wire snapshots and legacy rectangle API",Parse),
        ("Solid Path annotation unknown styles geometry clips flags and command budgets refuse",Malformed),
        ("Solid Path annotation quarter turns map every vertex and control point while preserving colors and pen",Transforms),
        ("Solid Path annotation Chinese template source equals independent body path controls in Native",Pipeline),
        ("Solid Path annotation move removal grouped wrappers editing merge and crop retain semantics",Editing),
        ("Solid Path annotation unsupported hidden geometry and failed streams do not publish output",Failure),
        ("Solid Path annotation tiny stroke bounds and collapsed half widths refuse without rounding away ink",TinyPen),
        ("Solid Path annotation long fill data routes consistently with and without unused pen properties",LongFill),
        ("Solid Path annotation fractional local coordinates survive translation and unflipped axes exactly",Fractional),
        ("Solid Path annotation legacy classifier rejects long Boundary before unbounded splitting",BoundaryLexical)
    ];
    static readonly DateOnly Date=new(2026,11,4);
    static readonly string[] Data=["M 4 4 L 28 4 Q 30 14 26 22 L 6 22 C","M 4 6 B 8 2 26 2 30 12 Q 22 22 6 20 L 4 6","M 17 4 L 30 14 L 17 24 L 4 14 C"];
    static Box Box(int i)=>new(20+(i==1?40:0),24+(i==2?36:0),34,28);
    static GraphicStyle Style(int i)=>new(LineWidth:i==0?null:1,Alpha:165,FillColor:i==1?null:new OfdColor([220,80,20],alpha:128),StrokeColor:i==0?null:new OfdColor([20,80,220],alpha:210)){Cap=i==1?"Round":"Butt",Join=i==1?"Round":"Miter",MiterLimit=2};
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static void Same(byte[] a,byte[] b)=>Eq(true,a.SequenceEqual(b));
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException){return;}throw new Exception("Expected bounded refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static FixedDocumentBuilder Builder()=>new(new("path-appearance192",Title:"中文路径批注",CreationDate:Date),new(10,20,100,80));
    static OfdPackageBuilder Base(bool body=false)
    {var d=Builder();var f=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate("表头");t.AddText("中文表单",new(20,88,75,10),f,4,y:6);for(var page=0;page<2;page++){var p=d.AddPage().UseTemplate(t.Id);if(body)for(var i=0;i<3;i++)p.AddPath(PathData.Parse(Data[i]),Box(i),stroke:i!=0,fill:i!=1,style:Style(i));}return d.BuildPackage();}
    static OfdPackageBuilder Source()
    {
        using var r=Open(Base());var e=new OfdAnnotationEditor(r,Date);for(var page=1;page<=2;page++)for(var i=0;i<3;i++)e.AddRectangle(page,new(Box(i),new(220,80,20,165),"owned",Date,"shape"+i,ReadOnly:false));using var source=Open(e.Build());return Mutate(source,(p,x)=>{if(x.Root!.Name!=OfdXml.Namespace+"PageAnnot")return;foreach(var note in x.Root.Elements()){var i=int.Parse(note.RequireElement("Remark").Value[^1..]);var shape=note.RequireElement("Appearance").RequireElement("PathObject");var id=OfdId.Parse(shape.RequireAttribute("ID"));shape.ReplaceWith(new PathObject(id,new(0,0,34,28),PathData.Parse(Data[i]),Stroke:i!=0,Fill:i!=1,Style:Style(i)).ToXml());}});
    }
    static OfdPackageBuilder Mutate(OfdReader r,Action<string,XDocument> change)
    {var xml=r.GetDefinitionParts().Concat(r.GetAnnotationAppearances().Select(x=>x.PartPath)).Append("OFD.xml").ToHashSet();var p=new OfdPackageBuilder();foreach(var n in r.Parts){if(xml.Contains(n)){var x=r.ReadXmlPart(n);change(n,x);p.AddXml(n,x);}else p.AddPart(n,r.ReadPart(n));}return p;}
    // Raw source creation cannot call the missing old appearance reader a second time.
    static OfdReader SourceReader()=>Open(Source());
    static void Parse()
    {using var r=SourceReader();var notes=r.GetPageAnnotationAppearances(1);Eq(3,notes.Count);for(var i=0;i<3;i++){Eq("PathAppearanceAnnotation",notes[i].GetType().Name);Eq(Data[i],notes[i].DrawingObject.ToXml().RequireElement("AbbreviatedData").Value);var a=notes[i].ToXml();a.RequireElement("Remark").Value="caller mutation";Eq("shape"+i,notes[i].Metadata.Remark);}Refuse(()=>r.GetAnnotations());using var blank=Open(Base());var e=new OfdAnnotationEditor(blank,Date);e.AddRectangle(1,new(new(20,24,30,20),new(0,0,0),"owned",Date));using var rect=Open(e.Build());Eq(1,rect.GetAnnotations().Single().Annotations.Count);}
    static void Malformed()
    {
        using var source=SourceReader();
        foreach(var patch in new Action<XElement>[]{n=>n.SetAttributeValue("Type","Stamp"),n=>n.SetAttributeValue("NoRotate",true),n=>n.SetAttributeValue("Print",false),n=>n.RequireElement("Appearance").RequireElement("PathObject").SetAttributeValue("CTM","1 0 0 1 0 0"),n=>n.RequireElement("Appearance").RequireElement("PathObject").SetAttributeValue("DashPattern","1 2"),n=>n.RequireElement("Appearance").RequireElement("PathObject").SetAttributeValue("Rule","EvenOdd"),n=>n.RequireElement("Appearance").RequireElement("PathObject").RequireElement("AbbreviatedData").Value="M 4 4 A 2 2 0 0 1 8 8 C",n=>n.RequireElement("Appearance").RequireElement("PathObject").RequireElement("AbbreviatedData").Value="M -1 4 L 2 2 C",n=>n.RequireElement("Appearance").RequireElement("PathObject").RequireElement("AbbreviatedData").Value="M 4 4 "+string.Concat(Enumerable.Repeat("L 5 5 ",300))+"C"})
        {using var bad=Open(Mutate(source,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot")patch(x.Root.Elements().First());}));Refuse(()=>bad.GetAnnotationAppearances());}
        using var badStroke=Open(Mutate(source,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot"){var v=x.Root.Elements().Skip(1).First().RequireElement("Appearance").RequireElement("PathObject");v.SetAttributeValue("LineWidth",100);}}));Refuse(()=>badStroke.GetAnnotationAppearances());
    }
    static void Transforms()
    {using var source=SourceReader();var original=source.GetPageAnnotationAppearances(1);foreach(var angle in new[]{90,180,270}){using var edited=Open(new OfdEditor(source,modificationDate:Date).RotatePage(1,angle).Build());var notes=edited.GetPageAnnotationAppearances(1);for(var i=0;i<3;i++){Eq(original[i].Metadata.Creator,notes[i].Metadata.Creator);var x=PathData.Parse(notes[i].DrawingObject.ToXml().RequireElement("AbbreviatedData").Value);var y=PathData.Parse(Data[i]);Eq(y.Commands.Count,x.Commands.Count);for(var j=0;j<x.Commands.Count;j++){Eq(y.Commands[j].Operator,x.Commands[j].Operator);for(var c=0;c<x.Commands[j].Operands.Count;c+=2){var px=y.Commands[j].Operands[c];var py=y.Commands[j].Operands[c+1];var expected=angle switch{90=>(28-py,px),180=>(34-px,28-py),_=>(py,34-px)};Eq(expected.Item1,x.Commands[j].Operands[c]);Eq(expected.Item2,x.Commands[j].Operands[c+1]);}}}}}
    static void Save(OfdPackageBuilder p,string n)=>File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,n),Bytes(p));
    static void Pipeline()
    {Directory.CreateDirectory(ThirdTests.AssetDirectory);var s=Source();var c=Base(true);using var a=Open(s);using var b=Open(c);for(var page=1;page<=2;page++)Same(PageRasterizer.Render(a,page,200,160),PageRasterizer.Render(b,page,200,160));_=PdfExporter.Build(a,flattenAnnotations:true);_=SvgPageExporter.Build(a,1,new(FlattenAnnotations:true));Save(s,"path-appearances.ofd");Save(c,"path-appearance-control.ofd");}
    static void Editing()
    {using var source=SourceReader();var first=source.GetPageAnnotationAppearances(1).First();var e=new OfdAnnotationEditor(source,Date);e.WrapInPageBlocks(1,first.Id,2).Move(1,first.Id,2);using var grouped=Open(e.Build());Eq(4,grouped.GetPageAnnotationAppearances(2).Count);var edit=new OfdEditor(grouped,modificationDate:Date).RotatePage(2,90).DuplicatePage(2,3).Build();using var a=Open(edit);using var merged=Open(OfdMerger.Build([new(a),new(source)]));Eq(5,merged.GetPageCount());_=PdfExporter.Build(merged,flattenAnnotations:true);var crop=new OfdEditor(source,modificationDate:Date).CropPage(1,new(15,22,90,74)).Build();using var c=Open(crop);_=PageRasterizer.Render(c,1,180,148);Refuse(()=>new OfdAnnotationEditor(source,Date).UpdateRectangle(1,first.Id,new(new(20,24,34,28),new(0,0,0),"owned",Date)));Save(edit,"path-appearance-edited.ofd");}
    static void TinyPen()
    {
        using var source=SourceReader();var accepted=new List<string>();foreach(var width in new[]{1e-28,double.Epsilon}){using var bad=Open(Mutate(source,(p,x)=>{if(x.Root!.Name!=OfdXml.Namespace+"PageAnnot")return;var a=x.Root.Elements().First().RequireElement("Appearance");a.SetAttributeValue("Boundary","20 24 20 20");var v=a.RequireElement("PathObject");v.SetAttributeValue("Boundary","0 0 20 20");v.SetAttributeValue("Stroke",true);v.SetAttributeValue("Fill",false);v.SetAttributeValue("LineWidth",width);v.SetAttributeValue("Cap","Butt");v.SetAttributeValue("Join","Round");v.Element(OfdXml.Namespace+"FillColor")?.Remove();v.Add(OfdXml.Element("StrokeColor",new XAttribute("Value","20 80 220")));v.RequireElement("AbbreviatedData").Value="M 20 5 L 20 15";}));try{_=bad.GetAnnotationAppearances();accepted.Add(width.ToString("R",System.Globalization.CultureInfo.InvariantCulture));}catch(Exception e)when(e is InvalidDataException or NotSupportedException){}}if(accepted.Count!=0)throw new Exception("Accepted out-of-frame/collapsed pen: "+string.Join(",",accepted));
    }
    static void LongFill()
    {
        using var source=SourceReader();var data="M 4 4 "+string.Concat(Enumerable.Range(0,150).Select(i=>i%2==0?"L 28 22 ":"L 6 22 "))+"C";Eq(true,data.Length>1024&&data.Length<8192);foreach(var extra in new[]{false,true}){using var valid=Open(Mutate(source,(p,x)=>{if(x.Root!.Name!=OfdXml.Namespace+"PageAnnot")return;var v=x.Root.Elements().First().RequireElement("Appearance").RequireElement("PathObject");foreach(var n in new[]{"Cap","Join","MiterLimit","LineWidth"})v.Attribute(n)?.Remove();if(extra)v.SetAttributeValue("Cap","Butt");v.RequireElement("AbbreviatedData").Value=data;}));Eq(data,valid.GetPageAnnotationAppearances(1).First().DrawingObject.ToXml().RequireElement("AbbreviatedData").Value);}
    }
    static void Fractional()
    {
        using var source=SourceReader();using var r=Open(Mutate(source,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot")x.Root.Elements().First().RequireElement("Appearance").RequireElement("PathObject").RequireElement("AbbreviatedData").Value="M 0.1 4 L 28 4 L 26 22 L 6 22 C";}));var a=r.GetPageAnnotationAppearances(1).First();var translated=a.ReframePage(a.Id,a.GraphicId,new(20.5,24.5,34,28),null,true,new(1,0,0,1,.5,.5));var actual=PathData.Parse(translated.DrawingObject.ToXml().RequireElement("AbbreviatedData").Value).Commands[0].Operands[0];Eq(BitConverter.DoubleToInt64Bits(.1),BitConverter.DoubleToInt64Bits(actual));var rotated=a.ReframePage(a.Id,a.GraphicId,new(58,30,28,34),null,true,new(0,1,-1,0,110,10));Eq(BitConverter.DoubleToInt64Bits(.1),BitConverter.DoubleToInt64Bits(PathData.Parse(rotated.DrawingObject.ToXml().RequireElement("AbbreviatedData").Value).Commands[0].Operands[1]));Refuse(()=>a.ReframePage(a.Id,a.GraphicId,new(66,68,34,28),null,true,new(-1,0,0,-1,120,120)));
    }
    static void BoundaryLexical()
    {
        using var r=SourceReader();var raw=r.GetPageAnnotationAppearances(1).First().ToXml();var appearance=raw.RequireElement("Appearance");var p=appearance.RequireElement("PathObject");foreach(var name in new[]{"LineWidth","Cap","Join","MiterLimit"})p.Attribute(name)?.Remove();p.RequireElement("AbbreviatedData").Value="M 0 0 L 34 0 L 34 28 L 0 28 C";appearance.SetAttributeValue("Boundary",new string(' ',1024*1024)+"20 24 34 28");var before=GC.GetAllocatedBytesForCurrentThread();for(var i=0;i<32;i++)Refuse(()=>PathAnnotation.ParseAppearance(raw,_=>new ColorSpaceDefinition()));var used=GC.GetAllocatedBytesForCurrentThread()-before;Console.WriteLine("Boundary classifier allocation32="+used);Eq(true,used<1024*1024);
    }
    static void Failure()
    {using var s=SourceReader();using var bad=Open(Mutate(s,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot"){var n=x.Root.Elements().First();n.SetAttributeValue("Visible",false);n.RequireElement("Appearance").RequireElement("PathObject").SetAttributeValue("CTM","1 0 0 1 0 0");}}));foreach(var write in new Action<Stream>[]{m=>PdfExporter.Write(bad,m,flattenAnnotations:true),m=>SvgPageExporter.Write(bad,1,m,new(FlattenAnnotations:true))}){using var m=new MemoryStream();m.Write([5,9]);m.Position=1;Refuse(()=>write(m));Eq(1L,m.Position);Same([5,9],m.ToArray());}}
}
