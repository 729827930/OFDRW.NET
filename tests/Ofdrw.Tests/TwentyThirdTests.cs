using System.Xml.Linq;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class TwentyThirdTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("plain text Watermark core retains scalar gaps RGB alpha metadata and millimetre quarter frames",Model),
        ("mixed Path PNG text annotations retain order and body text extraction contract",Mixed),
        ("text authoring uses actual embedded cmap hmtx and immutable scalar gaps",Measure),
        ("text update move remove ReadOnly and kind checks preserve body and resource bytes",Edit),
        ("page quarter turns preserve original text baselines gaps size color and font bytes",Rotate),
        ("text source physical viewports survive overlay and contained crop without clamping bounds",Clip),
        ("annotation font scope ignores PageRes shadows and cross input merge rebinds both fonts",Merge),
        ("hidden text rejects missing corrupt or name only fonts and malformed cached aliases",Malformed),
        ("plain text admits bounded multiple codes and rejects unsupported XML shaping glyph mapping and excessive scalar gaps",Unsupported),
        ("annotation specific font count budget is enforced even after general body cache warmup",FontBudget),
        ("text fit output resource part node and cumulative input work failures are atomic",Atomic),
        ("merge and composition refuse repeated annotation output beyond fresh reader budgets",OutputClosure),
        ("owned mixed CJK English text annotation fixtures generate actual multipage OFD PDF and PNG",Fixtures)
    ];
    private static readonly DateOnly Date=new(2026,10,28);
    private static TextAnnotationDefinition Def(string text="中文测试 OFD")=>new(new(12,20,70,18),new(1),text,5,2,10,new(90,40,180,160),"OFDRW.NET contributors",new(2020,2,3),"literal text is not Remark",ReadOnly:false);
    private static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream(Bytes(b));return OfdReader.Open(s);}
    private static OfdReader Source(bool body=false,string font="Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")
    {var d=new FixedDocumentBuilder(new("3121f98d390f4f779744560186dbe66e",Title:"Owned plain text annotation controls",CreationDate:new(2020,1,2)),new(0,0,100,80));var f=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,font)));var p=d.AddPage();if(body)p.AddText("OFDRW.NET",new(5,5,80,12),f,4,x:2,y:7);d.AddPage(new(20,30,100,80));return Open(d.BuildPackage());}
    private static OfdReader Annotated(bool body=false){using var s=Source(body);var e=new OfdAnnotationEditor(s,Date);e.AddText(1,Def());return Open(e.Build());}
    private static TextAnnotation Note(OfdReader r,int page=1)=>r.GetPageAnnotationAppearances(page).OfType<TextAnnotation>().Single();
    private static OfdReader Mutate(OfdReader r,Action<string,XDocument> action,Dictionary<string,byte[]>? extra=null)
    {var b=new OfdPackageBuilder();var xml=r.GetDefinitionParts().Concat(r.GetAnnotationAppearances().Select(p=>p.PartPath)).Append("OFD.xml").ToHashSet();if(r.GetDocument().Annotations is{}idx)xml.Add(PackagePath.Resolve(PackagePath.Directory(r.GetDocumentPath()),idx));foreach(var p in r.Parts){if(extra?.TryGetValue(p,out var data)==true)b.AddPart(p,data);else if(xml.Contains(p)){var x=r.ReadXmlPart(p);action(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}if(extra!=null)foreach(var p in extra.Where(p=>!r.Parts.Contains(p.Key)))b.AddPart(p.Key,p.Value);return Open(b);}
    private static void Model()
    {
        foreach(var angle in new[]{0,90,180,270}){var d=Def()with{Rotation=angle,Boundary=angle%180==0?new(12,20,70,18):new(12,20,18,70),Viewport=new(14,22,10,12)};var a=TextAnnotation.Create(new(100),new(101),new(102),d,Enumerable.Repeat(5d,d.Text.EnumerateRunes().Count()-1).ToArray());var parsed=TextAnnotation.Parse(a.ToXml(),_=>new());Equal(d,parsed.Text);Equal(5d,parsed.Advances[0]);var x=a.ToXml();x.Descendants(OfdXml.Namespace+"TextCode").Single().Value="mutated";Equal(d.Text,a.Text.Text);x=a.ToXml();x.Descendants(OfdXml.Namespace+"Clips").Single().SetAttributeValue("TransFlag",true);Throws<NotSupportedException>(()=>TextAnnotation.Parse(x,_=>new()));}
        Throws<NotSupportedException>(()=>(Def()with{Rotation=45}).Validate());Throws<ArgumentException>(()=>Def("   ").Validate());Throws<NotSupportedException>(()=>Def("a\nb").Validate());Throws<InvalidDataException>(()=>Def(new string('A',513)).Validate());
    }
    private static void Mixed()
    {
        using var s=Source(true);var e=new OfdAnnotationEditor(s,Date);e.AddRectangle(1,new(new(10,40,10,10),new(100,70,30),"author",Date,ReadOnly:false));e.AddImage(1,new(new(50,30,12,18),180,"author",Date,ReadOnly:false),TwentySecondTests.Pattern());e.AddText(1,Def());using var r=Open(e.Build());Equal("PathObject,ImageObject,TextObject",string.Join(',',r.GetPageAnnotationAppearances(1).Select(a=>a.DrawingObject.Kind)));Throws<NotSupportedException>(()=>r.GetAnnotations());Equal("OFDRW.NET",string.Concat(r.GetPageTextWithTemplates(1)));Equal("OFDRW.NET",string.Concat(r.ExtractText()));Equal(3,r.GetDrawingSequence(1).Count(l=>l.IsAnnotation));Equal(Def().Text,Note(r).Text.Text);
    }
    private static void Measure()
    {
        using var s=Source();var layout=s.MeasureAnnotationText(Def());var actual=s.GetFontMetrics(new(1)).Measure(Def().Text,5);Equal(actual.Glyphs.Count-1,layout.Count);for(var i=0;i<layout.Count;i++)Equal(actual.Glyphs[i].Advance,layout[i]);Throws<NotSupportedException>(()=>((IList<double>)layout)[0]=0);using var r=Annotated();Equal(string.Join(' ',layout),string.Join(' ',Note(r).Advances));
    }
    private static void Edit()
    {
        using var s=Annotated(true);var n=Note(s);var e=new OfdAnnotationEditor(s,Date);e.UpdateText(1,n.Id,n.Text with{Text="测试中文 NET",Size=4,Color=new(20,100,40,255)}).Move(1,n.Id,2);using var r=Open(e.Build());var next=Note(r,2);Equal(n.GraphicId,next.GraphicId);Equal(n.Text.Font,next.Text.Font);Equal(Date,next.Metadata.LastModificationDate);Equal("测试中文 NET",next.Text.Text);foreach(var p in s.GetDefinitionParts().Where(p=>p!=s.GetDocumentPath()))Exact(s.ReadPart(p),r.ReadPart(p));e.Remove(2,n.Id);using var removed=Open(e.Build());Equal(0,removed.GetAnnotationAppearances().Count);
        using var locked=Open(new OfdAnnotationEditor(s,Date).UpdateText(1,n.Id,n.Text with{ReadOnly=true}).Build());var editor=new OfdAnnotationEditor(locked,Date);Throws<NotSupportedException>(()=>editor.Remove(1,n.Id));Throws<NotSupportedException>(()=>editor.Move(1,n.Id,2));Throws<NotSupportedException>(()=>editor.UpdateText(1,n.Id,n.Text));Throws<NotSupportedException>(()=>new OfdAnnotationEditor(s,Date).UpdateRectangle(1,n.Id,new(new(1,1,3,3),new(0,0,0),"author",Date)));Throws<NotSupportedException>(()=>new OfdAnnotationEditor(s,Date).UpdateImage(1,n.Id,new(new(1,1,3,3),255,"author",Date)));
    }
    private static void Rotate()
    {
        using var s=Annotated();var old=Note(s);var code=old.ToXml().Descendants(OfdXml.Namespace+"TextCode").Single().ToString();
        foreach(var angle in new[]{90,180,270}){using var r=Open(new OfdEditor(s,modificationDate:Date).RotatePage(1,angle).Build());var n=Note(r);Equal(angle,n.Text.Rotation);Equal(old.Text.X,n.Text.X);Equal(old.Text.Y,n.Text.Y);Equal(old.Text.Size,n.Text.Size);Equal(code,n.ToXml().Descendants(OfdXml.Namespace+"TextCode").Single().ToString());Exact(s.GetResources().ReadFontData(old.Text.Font),r.GetResources().ReadFontData(n.Text.Font));var w=angle==180?400:320;var h=angle==180?320:400;Equal(true,PageRasterizer.Render(r,1,w,h).Any(v=>v<240));Equal(true,PdfExporter.Build(r,flattenAnnotations:true).Length>2000);}
    }
    private static void Clip()
    {
        using var s=Annotated();using var blank=Source();var e=new OfdEditor(blank,modificationDate:Date);Throws<NotSupportedException>(()=>e.OverlayPage(1,s,1,dx:-15));using var r=Open(e.OverlayPage(1,s,1,dx:-15,annotationLayers:true).Build());Equal(new Box(-15,0,100,80),Note(r).Viewport!.Value);Equal(new Box(-3,20,70,18),Note(r).Boundary);using var cropped=Open(new OfdEditor(r,modificationDate:Date).CropPage(1,new(0,0,60,60)).Build());Equal(new Box(-3,20,70,18),Note(cropped).Boundary);Equal(true,PdfExporter.Build(cropped,flattenAnnotations:true).Length>2000);
    }
    private static void Merge()
    {
        using var s=Annotated();var font=s.GetResources().Get(new(1));var shadow=OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("Fonts",OfdXml.Element("Font",new XAttribute("ID",1),new XAttribute("FontName","page name only"))))));using var a=Mutate(s,(p,x)=>{if(p==s.GetPagePath(1))x.Root!.AddFirst(OfdXml.Element("PageRes","/shadow.xml"));},new(){["shadow.xml"]=shadow});Equal(Def().Text,Note(a).Text.Text);
        using var source2=Source(font:"Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf");var editor=new OfdAnnotationEditor(source2,Date);editor.AddText(1,Def("中文测试"));using var b=Open(editor.Build());using var result=Open(OfdMerger.Build([new(a,Pages:[1,1]),new(b,Pages:[1])]));Equal(3,result.GetPageCount());var fonts=result.GetAnnotationAppearances().SelectMany(p=>p.Annotations).OfType<TextAnnotation>().Select(n=>n.Text.Font).ToArray();Equal(true,fonts[0]!=fonts[2]);Exact(a.GetResources().ReadFontData(new(1)),result.GetResources().ReadFontData(fonts[0]));Exact(b.GetResources().ReadFontData(new(1)),result.GetResources().ReadFontData(fonts[2]));Equal(true,PdfExporter.Build(result,flattenAnnotations:true).Length>2000);
    }
    private static void Malformed()
    {
        using var s=Annotated();var font=s.GetResources().Get(new(1));using var corrupt=Mutate(s,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot")x.Root.Elements().First().SetAttributeValue("Visible",false);},new(){[font.DataPath!]=[0,1,2]});Throws<InvalidDataException>(()=>corrupt.GetAnnotationAppearances());
        using var nameonly=Mutate(s,(p,x)=>{if(p==font.DescriptorPath)x.Descendants(OfdXml.Namespace+"FontFile").Remove();});Throws<NotSupportedException>(()=>nameonly.GetAnnotationAppearances());
        using var badalias=Mutate(s,(p,x)=>{if(p==font.DescriptorPath)x.Descendants(OfdXml.Namespace+"FontFile").Single().SetAttributeValue("unexpected","yes");});_=badalias.GetFontMetrics(new(1));Throws<NotSupportedException>(()=>badalias.GetAnnotationAppearances());
        var missing=Enumerable.Range(0x3400,0x9fff-0x3400+1).First(c=>s.GetFontMetrics(new(1)).GetGlyphId(c)==0);using var missingglyph=Mutate(s,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot"){x.Root.Elements().First().SetAttributeValue("Visible",false);var t=x.Descendants(OfdXml.Namespace+"TextObject").Single();t.SetAttributeValue("Alpha",0);var code=t.RequireElement("TextCode");code.Value=char.ConvertFromUtf32(missing);code.Attribute("DeltaX")?.Remove();}});Throws<NotSupportedException>(()=>missingglyph.GetAnnotationAppearances());
    }
    private static void Unsupported()
    {
        using var s=Annotated();foreach(var edit in new Action<XElement>[] {t=>t.SetAttributeValue("HScale",1),t=>t.RequireElement("TextCode").SetAttributeValue("DeltaY","0"),t=>t.Add(OfdXml.Element("CGTransform")),t=>t.RequireElement("TextCode").SetAttributeValue("DeltaX","g 999999 1"),t=>t.RequireElement("TextCode").SetAttributeValue("DeltaX","1"),t=>t.RequireElement("TextCode").Add(OfdXml.Element("nested")),t=>t.SetAttributeValue("Font",99999)})
        {using var r=Mutate(s,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot")edit(x.Descendants(OfdXml.Namespace+"TextObject").Single());});ThrowsAny(()=>r.GetAnnotationAppearances());}
        // Multiple explicit TextCodes are supported since241; do not silently drop the second code.
        using var multi=Mutate(s,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot"){var t=x.Descendants(OfdXml.Namespace+"TextObject").Single();t.Add(new XElement(t.RequireElement("TextCode")));}});
        var appearance=(MultiCodeTextAnnotation)multi.GetPageAnnotationAppearances(1).Single();Equal(2,appearance.Codes.Count);Equal(appearance.Codes[0].Text,appearance.Codes[1].Text);Equal(2,appearance.ToXml().Descendants(OfdXml.Namespace+"TextCode").Count());
        Throws<NotSupportedException>(()=>s.MeasureAnnotationText(Def("a\u0301")));Throws<NotSupportedException>(()=>s.MeasureAnnotationText(Def("مرحبا")));
    }
    private static void FontBudget()
    {
        using var s=Annotated();var original=s.GetResources().Get(new(1));var cs=OfdId.Parse(Note(s).ToXml().Descendants(OfdXml.Namespace+"FillColor").Single().RequireAttribute("ColorSpace"));var extra=new Dictionary<string,byte[]>();for(var i=1;i<=9;i++)extra["alias-"+i+".otf"]=s.ReadPart(original.DataPath!);
        using var r=Mutate(s,(p,x)=>{if(p==original.DescriptorPath){var fonts=x.Root!.RequireElement("Fonts");for(var i=1;i<=9;i++)fonts.Add(OfdXml.Element("Font",new XAttribute("ID",5000+i),new XAttribute("FontName","copy"),OfdXml.Element("FontFile","/alias-"+i+".otf")));}if(x.Root!.Name==OfdXml.Namespace+"PageAnnot"){x.Root.RemoveNodes();for(var i=1;i<=9;i++)x.Root.Add(TextAnnotation.Create(new((uint)(6000+i*2)),new((uint)(6001+i*2)),cs,Def("中")with{Font=new((uint)(5000+i)),Visible=false},[]).ToXml());}},extra);for(var i=1;i<=9;i++)_=r.GetFontMetrics(new((uint)(5000+i)));Throws<InvalidDataException>(()=>r.GetAnnotationAppearances());
    }
    private static void Atomic()
    {
        using var s=Source();var e=new OfdAnnotationEditor(s,Date);var before=Bytes(e.Build());Throws<NotSupportedException>(()=>e.AddText(1,Def(new string('A',100))with{Size=20}));Exact(before,Bytes(e.Build()));var nodes=s.GetDefinitionParts().Append("OFD.xml").Sum(p=>s.ReadXmlPart(p).Root!.DescendantsAndSelf().Count());foreach(var limits in new[]{new MergeLimits(MaxResources:1),new MergeLimits(MaxParts:s.Parts.Count+2)}){var editor=new OfdAnnotationEditor(s,Date,limits);Throws<InvalidDataException>(()=>editor.AddText(1,Def()));}
        using var nodeSource=Source();var nodeEditor=new OfdAnnotationEditor(nodeSource,Date,new(MaxNodes:128));var added=0;while(true){var snapshot=Bytes(nodeEditor.Build());try{nodeEditor.AddText(1,Def());if(++added>50)throw new Exception("Expected node limit.");}catch(InvalidDataException){Exact(snapshot,Bytes(nodeEditor.Build()));break;}}Equal(true,added>0);
        using var workSource=Source();var work=new OfdAnnotationEditor(workSource,Date);var definition=Def("中"+new string(' ',511))with{Boundary=new(0,0,5000,10),Size=.25,X=1,Y=1};var id=work.AddText(1,definition);var succeeded=0;while(true){var snapshot=Bytes(work.Build());try{work.UpdateText(1,id,definition);succeeded++;if(succeeded>256)throw new Exception("Expected aggregate character work refusal.");}catch(InvalidDataException){Exact(snapshot,Bytes(work.Build()));break;}}Equal(255,succeeded);
    }
    private static void OutputClosure()
    {
        using var source=Source();var add=new OfdAnnotationEditor(source,Date);add.AddText(1,Def("中"+new string(' ',511))with{Boundary=new(0,0,5000,10),Size=.25,X=1,Y=1});using var r=Open(add.Build());Equal(512,Note(r).Text.Text.Length);
        Throws<InvalidDataException>(()=>OfdMerger.Build([new(r,Pages:Enumerable.Repeat(1,257).ToArray())]));
        var edit=new OfdEditor(r,modificationDate:Date);edit.InsertPages(2,r,numbers:Enumerable.Repeat(1,256).ToArray());Throws<InvalidDataException>(()=>edit.Build());
        var composed=new OfdEditor(r,modificationDate:Date).RotatePage(1,90);composed.InsertPages(2,r,numbers:Enumerable.Repeat(1,256).ToArray());Throws<InvalidDataException>(()=>composed.Build());
    }
    private static void Fixtures()
    {
        var dir=ThirdTests.AssetDirectory;using var source=OfdReader.Open(Path.Combine(dir,"image-annotation-source.ofd"));var e=new OfdAnnotationEditor(source,Date);e.AddText(1,Def()with{Boundary=new(10,56,48,20),Size=4,X=2,Y=9,Remark="中文文字水印 first"});e.AddText(2,Def("OFD 中文测试")with{Boundary=new(30,64,18,42),Size=4,X=2,Y=10,Rotation=90,Color=new(20,100,40,255),Remark="English and Han second"});var p=e.Build();p.Write(Path.Combine(dir,"text-annotation-source.ofd"),overwrite:true);using var r=Open(p);new OfdEditor(r,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).MovePage(3,1).CropPage(2,new(5,5,70,90)).Build().Write(Path.Combine(dir,"text-annotation-edited.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(dir,"text-annotation-source.pdf"),PdfExporter.Build(r,flattenAnnotations:true));File.WriteAllBytes(Path.Combine(dir,"text-annotation-source.png"),PngEncoder.EncodeRgb(400,320,PageRasterizer.Render(r,1,400,320)));
    }
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte buffers differ.");}
    private static void Equal<T>(T a,T b){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception($"Expected {a}, actual {b}.");}
    private static void Throws<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
    private static void ThrowsAny(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or FormatException or KeyNotFoundException){return;}throw new Exception("Expected strict malformed rejection.");}
}
