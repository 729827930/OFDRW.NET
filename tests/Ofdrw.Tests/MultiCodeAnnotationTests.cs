using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Writer;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class MultiCodeAnnotationTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Multi-code text annotations preserve ordered independent baselines IDs and detached XML",Core),
        ("Multi-code annotations reject mixed styles flags malformed later codes and count character budgets",Refusals),
        ("Reader validates every multi-code line including hidden missing glyph and overflow",ReaderGuards),
        ("Multi-code annotations retain quarter-turn and uniform page fit geometry through grouped wrappers",Transforms),
        ("Multi-code annotations preserve move crop duplicate merge identity and existing single-code update refusal",Lifecycle),
        ("Chinese multi-line Watermark source control PDF native SVG editing and merge are emitted",Fixtures)];
    static readonly DateOnly Date=new(2026,11,5);
    static void Yes(bool b){if(!b)throw new Exception("Multi-code annotation assertion failed");}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or OverflowException){return;}throw new Exception("Expected refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static OfdPackageBuilder Copy(OfdReader r)=>Mutate(r,(_,_)=>{});
    static OfdPackageBuilder Mutate(OfdReader r,Action<string,XDocument> edit){var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);edit(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return b;}
    static TextAnnotation Line(string text="中文测试",double y=7)=>TextAnnotation.Create(new(1),new(2),new(4),new(new(5,10,40,40),new(3),text,4,1,y,new(20,60,100,180),"owned",Date,ReadOnly:false),Enumerable.Repeat(4d,text.Length-1).ToArray());
    static MultiCodeTextAnnotation Parse(XElement x)=>MultiCodeTextAnnotation.Parse(x,_=>new ColorSpaceDefinition());
    static void Core()
    {
        var a=MultiCodeTextAnnotation.Create([Line(),Line("中文表单",14),Line("中文",21)]);Eq(10,a.TextCharacterCount);Eq(2,a.DefinitionIds.Count);Eq(3,a.Codes.Count);Eq(14d,a.Codes[1].Text.Y);var raw=a.ToXml();var parsed=Parse(raw);Yes(XNode.DeepEquals(raw,parsed.ToXml()));raw.Descendants(OfdXml.Namespace+"TextCode").Last().Value="changed";Eq("中文",a.Codes[2].Text.Text);Eq(3,a.DrawingObject.ToXml().Elements(OfdXml.Namespace+"TextCode").Count());
        Yes(MultiCodeTextAnnotation.ParseAppearance(Line().ToXml(),_=>new ColorSpaceDefinition())is TextAnnotation);Yes(a.Codes is System.Collections.ObjectModel.ReadOnlyCollection<TextAnnotation>);Eq(10,GroupedAnnotation.Wrap(a,[new(5),new(6)]).TextCharacterCount);Eq(Date.AddDays(1),a.WithLastModificationDate(Date.AddDays(1)).Metadata.LastModificationDate);
    }
    static void Refusals()
    {
        Refuse(()=>MultiCodeTextAnnotation.Create([Line()]));Refuse(()=>MultiCodeTextAnnotation.Create(Enumerable.Repeat(Line(),33)));Refuse(()=>MultiCodeTextAnnotation.Create([Line(),null!]));
        var different=TextAnnotation.Create(new(1),new(2),new(4),Line().Text with{Size=5},[4,4,4]);Refuse(()=>MultiCodeTextAnnotation.Create([Line(),different]));
        var many=Enumerable.Repeat(Line(new string('中',256)),17).ToArray();Refuse(()=>MultiCodeTextAnnotation.Create(many));var allowed=MultiCodeTextAnnotation.Create(many.Take(16));Eq(4096,allowed.TextCharacterCount);Eq(4096,Parse(allowed.ToXml()).TextCharacterCount);
        var raw=MultiCodeTextAnnotation.Create([Line(),Line("中文",14)]).ToXml();
        foreach(var mode in new[]{"missing","negative","dy","mark","blank","later-mixed","flag","duplicate-style","extra-object","codes"})
        {var x=new XElement(raw);var g=x.RequireElement("Appearance").RequireElement("TextObject");var c=g.Elements(OfdXml.Namespace+"TextCode").Last();switch(mode){case"missing":c.Attribute("X")!.Remove();break;case"negative":c.SetAttributeValue("DeltaX","-1");break;case"dy":c.SetAttributeValue("DeltaY","0");break;case"mark":c.Value="中\u0301";break;case"blank":c.Value=" ";break;case"later-mixed":c.SetAttributeValue("Size","5");break;case"flag":x.SetAttributeValue("NoZoom",true);break;case"duplicate-style":g.Add(new XElement(g.RequireElement("FillColor")));break;case"extra-object":x.RequireElement("Appearance").Add(new XElement(g));break;case"codes":for(var i=0;i<31;i++)g.Add(new XElement(c));break;}Refuse(()=>Parse(x));}
    }
    internal static OfdPackageBuilder Source()
    {
        var d=new FixedDocumentBuilder(new("multi-code241",Title:"中文多行批注",CreationDate:Date),new(0,0,80,60));var f=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        d.AddPage().AddText("中文表单",new(5,2,70,12),f,4,y:8);d.AddPage().AddText("中文测试",new(5,2,70,12),f,4,y:8);
        using var raw=Open(d.BuildPackage());var editor=new OfdAnnotationEditor(raw,Date);for(var page=1;page<=2;page++)editor.AddText(page,new(new(10,15,40,40),f,"中文测试",4,1,7,new(20,60,100,180),"owned",Date,"多行",ReadOnly:false));
        using var single=Open(editor.Build());using var multi=Open(Mutate(single,(_,x)=>{if(x.Root!.Name.LocalName!="PageAnnot")return;foreach(var g in x.Descendants(OfdXml.Namespace+"TextObject")){var code=g.RequireElement("TextCode");var second=new XElement(code);second.Value="中文表单";second.SetAttributeValue("X","5");second.SetAttributeValue("Y","14");g.Add(second);var third=new XElement(code);third.Value="中文";third.SetAttributeValue("X","2");third.SetAttributeValue("Y","21");third.SetAttributeValue("DeltaX","4");g.Add(third);}}));
        var grouped=new OfdAnnotationEditor(multi,Date);grouped.WrapInPageBlocks(2,multi.GetPageAnnotationAppearances(2).Single().Id,2);return grouped.Build();
    }
    static void ReaderGuards()
    {
        using var r=Open(Source());foreach(var change in new[]{"overflow","glyph","hidden","short"}){using var bad=Open(Mutate(r,(_,x)=>{if(x.Root!.Name.LocalName!="PageAnnot")return;var g=x.Descendants(OfdXml.Namespace+"TextObject").First();var c=g.Elements(OfdXml.Namespace+"TextCode").Last();if(change=="overflow")c.SetAttributeValue("X","39");if(change is"glyph"or"hidden"){c.Value="鿿鿿";if(change=="hidden")x.Root.Elements().First().SetAttributeValue("Visible",false);}if(change=="short")c.SetAttributeValue("DeltaX","");}));Refuse(()=>bad.GetAnnotationAppearances());}
    }
    static OfdPackageBuilder BodyControl(OfdReader r)
    {
        var next=r.GetDocument().MaxUnitId;var paths=Enumerable.Range(1,r.GetPageCount()).ToDictionary(n=>r.GetPagePath(n));return Mutate(r,(p,x)=>{if(p==r.GetDocumentPath()){x.Root!.Element(OfdXml.Namespace+"Annotations")?.Remove();x.Root.RequireElement("CommonData").RequireElement("MaxUnitID").Value=(next+100).ToString();}if(paths.TryGetValue(p,out var page))foreach(var a in r.GetPageAnnotationAppearances(page)){var g=a.DrawingObject.ToXml();g.SetAttributeValue("ID",++next);x.Root!.RequireElement("Content").Add(OfdXml.Element("Layer",new XAttribute("ID",++next),new XAttribute("Type","Body"),g));}});
    }
    static void Transforms()
    {
        using var r=Open(Source());using var control=Open(BodyControl(r));foreach(var scale in new[]{.5,2d})foreach(var turn in new[]{0,90,180,270}){
            var e=new OfdEditor(r,modificationDate:Date).FitPage(2,new(0,0,80*scale,60*scale));var c=new OfdEditor(control,modificationDate:Date).FitPage(2,new(0,0,80*scale,60*scale));if(turn!=0){e.RotatePage(2,turn);c.RotatePage(2,turn);}using var after=Open(e.Build());using var body=Open(c.Build());var m=(MultiCodeTextAnnotation)GroupedAnnotation.Unwrap(after.GetPageAnnotationAppearances(2).Single());Yes(m.Viewport is null);Eq(3,m.Codes.Count);Eq(4*scale,m.Codes[2].Text.Size);Eq(21*scale,m.Codes[2].Text.Y);Eq(4*scale,m.Codes[2].Advances[0]);Yes(PageRasterizer.Render(after,2,160,120).SequenceEqual(PageRasterizer.Render(body,2,160,120)));_=PdfExporter.Build(after,flattenAnnotations:true);
        }
    }
    static void Lifecycle()
    {
        using var r=Open(Source());var note=r.GetPageAnnotationAppearances(1).Single();var e=new OfdAnnotationEditor(r,Date.AddDays(1));Refuse(()=>e.UpdateText(1,note.Id,Line().Text));e.Move(1,note.Id,2);using var moved=Open(e.Build());Eq(0,moved.GetPageAnnotationAppearances(1).Count);Eq(2,moved.GetPageAnnotationAppearances(2).Count);Eq(20,moved.GetPageAnnotationAppearances(2).Sum(a=>a.TextCharacterCount));
        using var edit=Open(new OfdEditor(r,modificationDate:Date).CropPage(1,new(15,20,30,25)).FitPage(1,new(0,0,60,50)).DuplicatePage(1,3).Build());Yes(edit.GetPageAnnotationAppearances(1).Single().Viewport is not null);using var body=Open(BodyControl(r));using var croppedControl=Open(new OfdEditor(body,modificationDate:Date).CropPage(1,new(15,20,30,25)).FitPage(1,new(0,0,60,50)).DuplicatePage(1,3).Build());Yes(PageRasterizer.Render(edit,1,160,120).SequenceEqual(PageRasterizer.Render(croppedControl,1,160,120)));using var merged=Open(OfdMerger.Build([new(edit),new(r)]));Eq(5,merged.GetPageCount());var notes=merged.GetAnnotationAppearances().SelectMany(p=>p.Annotations).ToArray();Eq(50,notes.Sum(a=>a.TextCharacterCount));Yes(notes.SelectMany(a=>a.DefinitionIds).Distinct().Count()==notes.Sum(a=>a.DefinitionIds.Count));_=PdfExporter.Build(merged,flattenAnnotations:true);Refuse(()=>PdfExporter.Build(r));
    }
    static void Fixtures()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"multi-code-annotations");Directory.CreateDirectory(dir);using var r=Open(Source());Copy(r).Write(Path.Combine(dir,"source.ofd"),true);BodyControl(r).Write(Path.Combine(dir,"control.ofd"),true);
        var edit=new OfdEditor(r,modificationDate:Date).FitPage(1,new(0,0,160,120)).RotatePage(2,90).Build();edit.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(edit);var merged=OfdMerger.Build([new(er),new(r)]);merged.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(merged);
        File.WriteAllBytes(Path.Combine(dir,"source.pdf"),PdfExporter.Build(r,flattenAnnotations:true));File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr,flattenAnnotations:true));File.WriteAllBytes(Path.Combine(dir,"preview.png"),PngEncoder.EncodeRgb(160,120,PageRasterizer.Render(r,1,160,120)));File.WriteAllBytes(Path.Combine(dir,"source.svg"),SvgPageExporter.Build(r,1,new(FlattenAnnotations:true)));
    }
}
