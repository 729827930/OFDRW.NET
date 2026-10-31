using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;
using Ofdrw.Converter;

internal static class SeventhTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("merge rebinds colliding font image template object and page IDs into one document",Collisions),
        ("merge preserves ordered selections repeated pages and caller reader ownership",Selections),
        ("merge separates host and template page-resource overlays with colliding IDs",ScopedResources),
        ("merge materializes distinct implicit color spaces and Relative parent overlays",Defaults),
        ("merge refuses signed and unported semantic content before stream output",Unsupported),
        ("merge rejects missing cyclic mistyped and root-escaping resource references",BadReferences),
        ("merge validates resource XML before filtered catalog projections",ResourceXml),
        ("merge has deterministic bytes and globally valid MaxUnitID",Deterministic),
        ("merge bounds sources pages templates resources nodes parts and bytes",Limits),
        ("merge protects existing files and does not modify source packages",Files),
        ("reader applies caller remaining byte cap before part decompression",PartBudget)
        ,("merge materializes source document area on templates lacking their own area",TemplateArea)
        ,("managed ICC matrix curves change JPEG colors before native or PDF output",IccPixels)
        ,("JPEG ICC split ordering missing duplicate and profile bounds are checked",IccBounds)
        ,("PDF clip strokes preserve area transforms and font-independent pen width",StrokeClips)
    ];
    private static OfdReader Open(OfdPackageBuilder builder){using var m=new MemoryStream();builder.Write(m);m.Position=0;return OfdReader.Open(m);}
    private static OfdReader Open(FixedDocumentBuilder builder)=>Open(builder.BuildPackage());
    private static OfdReader Mutate(OfdReader source,string part,Action<XElement> mutate,Dictionary<string,byte[]>? extra=null)
    {
        var b=new OfdPackageBuilder();foreach(var path in source.Parts){if(path==part){var xml=source.ReadXmlPart(path);mutate(xml.Root!);b.AddXml(path,xml);}else b.AddPart(path,source.ReadPart(path));}
        foreach(var(path,data)in extra??[])b.AddPart(path,data);return Open(b);
    }
    private static FixedDocumentBuilder Document(bool other=false)
    {
        var d=new FixedDocumentBuilder(new DocumentInfo(other?"B":"A"),new Box(other?20:0,other?30:0,40,30));var f=d.AddEmbeddedFont("Same source name",SyntheticFont.Create(format4:!other));var image=d.AddRgbImage(1,1,other?[0,255,0]:[255,0,0]);
        var template=d.AddTemplate("Same template",new Box(0,0,40,30));template.AddText("A",new Box(2,2,20,8),f,5);
        var page=d.AddPage();page.UseTemplate(new OfdId(3));
        var x=other?20:0;var y=other?30:0;
        page.SetArea(new(new Box(x,y,40,30),new Box(x,y,40,30),new Box(x+1,y+1,38,28),new Box(x+.5,y+.5,39,29)))
            .AddText(other?"B":"A",new Box(x+2,y+10,30,10),f,6,horizontalScale:other?.75:1)
            .AddImage(image,new Box(x+2,y+22,10,5));return d;
    }
    private static void Collisions()
    {
        using var a=Open(Document());using var b=Open(Document(true));using var result=Open(OfdMerger.Build([new(a),new(b)]));Equal(1,result.Root.Documents.Count);Equal(2,result.GetPageCount());Equal(2,result.GetDocument().Templates.Count);
        for(var i=1;i<=2;i++){Equal(i==1?a.GetPageArea(1):b.GetPageArea(1),result.GetPageArea(i));Equal(i==1?"A":"B",string.Concat(result.GetPageText(i)));Equal("A"+(i==1?"A":"B"),string.Concat(result.GetPageTextWithTemplates(i)));var font=result.GetPage(i).TextObjects.Single().Font;Equal(i==1,result.GetPageResources(i).ReadFontData(font).SequenceEqual(a.GetPageResources(1).ReadFontData(new(1))));}
        Equal(b.GetPageArea(1),result.GetPageArea(2));var pdf=PdfExporter.Build(result);Equal(true,pdf.AsSpan().StartsWith("%PDF-"u8));
        var dir=ThirdTests.AssetDirectory;Document().Write(Path.Combine(dir,"merge-a.ofd"),overwrite:true);Document(true).Write(Path.Combine(dir,"merge-b.ofd"),overwrite:true);OfdMerger.Build([new(a),new(b)]).Write(Path.Combine(dir,"merged.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),pdf);
    }
    private static void Selections()
    {
        var d=Document();var f=new OfdId(1);d.AddPage().AddText("B",Box.A4,f,5);using var r=Open(d);using var merged=Open(OfdMerger.Build([new(r,Pages:[2,1,2])]));Equal("BAB",string.Concat(merged.ExtractText()));Equal(2,r.GetPageCount());
        Throws<ArgumentOutOfRangeException>(()=>OfdMerger.Build([new(r,Pages:[0])]));Throws<ArgumentOutOfRangeException>(()=>OfdMerger.Build([new(r,9)]));Throws<InvalidDataException>(()=>OfdMerger.Build([new(r,Pages:[])]));
    }
    private static void ScopedResources()
    {
        using var original=Open(Document());var xml=ResourceDocument.Create([new(new(1),"Overlay","Overlay","../Res/font-1.ttf")],baseLocation:".").ToXml();
        using var overlay=Mutate(original,"Doc_0/Pages/Page_0/Content.xml",root=>root.AddFirst(OfdXml.Element("PageRes","../../overlay.xml")),new(){["Doc_0/overlay.xml"]=OfdXml.Serialize(xml)});
        // Canonical resource path resolves relative to the descriptor, not the source page.
        using var valid=Mutate(overlay,"Doc_0/overlay.xml",root=>root.Element(OfdXml.Namespace+"Fonts")!.Element(OfdXml.Namespace+"Font")!.Element(OfdXml.Namespace+"FontFile")!.Value="Res/font-1.ttf");
        using var merged=Open(OfdMerger.Build([new(valid)]));var template=merged.GetDocument().Templates.Single();var tf=merged.GetTemplate(template.Id).TextObjects.Single().Font;var hf=merged.GetPage(1).TextObjects.Single().Font;
        Equal(true,tf!=hf);Equal("Same source name",merged.GetTemplateResources(template.Id).GetFont(tf).FontName);Equal("Overlay",merged.GetPageResources(1).GetFont(hf).FontName);Equal(true,PdfExporter.Build(merged).Length>100);
    }
    private static void Defaults()
    {
        var d=new FixedDocumentBuilder();var cs=d.AddColorSpace(new(DeviceColorSpace.GRAY));var parent=d.AddDrawingParameters(lineWidth:2);var child=d.AddDrawingParameters(relative:parent);d.AddPage().AddPath(PathData.Parse("M 0 0 L 10 0 L 10 10 L 0 10 C"),new Box(0,0,10,10),stroke:false,fill:true,style:new(DrawParameter:child));
        using var initial=Open(d);using var withColor=Mutate(initial,"Doc_0/PublicRes.xml",root=>root.Descendants(OfdXml.Namespace+"DrawParam").First().Add(OfdXml.Element("FillColor",new XAttribute("Value",128))));
        using var source=Mutate(withColor,"Doc_0/Document.xml",root=>root.Element(OfdXml.Namespace+"CommonData")!.Add(OfdXml.Element("DefaultCS",cs)));
        using var merged=Open(OfdMerger.Build([new(source),new(source)]));var scene=merged.GetDrawingSequence(1).Single();var style=scene.ResolveStyle(scene.Layer.Objects.Single());Equal(new Rgba(128,128,128),style.Fill);Equal(2d,style.LineWidth);
        var fill=merged.GetPageResources(1).Resources.Single(r=>r.Descriptor.Kind==ResourceKind.DrawParam&&r.Descriptor.ToXml().Element(OfdXml.Namespace+"FillColor")!=null).Descriptor.ToXml().Element(OfdXml.Namespace+"FillColor")!;Equal(true,fill.Attribute("ColorSpace")!=null);Equal(true,PdfExporter.Build(merged).Length>100);
    }
    private static void Unsupported()
    {
        using var source=Open(Document());
        foreach(var part in new[]{"OFD.xml","Doc_0/Document.xml","Doc_0/Pages/Page_0/Content.xml"})
        {
            using var bad=Mutate(source,part,root=>{if(part=="OFD.xml")root.Element(OfdXml.Namespace+"DocBody")!.Add(OfdXml.Element("Signatures","Signatures.xml"));else root.Add(part.EndsWith("Document.xml",StringComparison.Ordinal)?OfdXml.Element("Permissions",OfdXml.Element("Edit","false")):OfdXml.Element("Actions"));});
            using var output=new MemoryStream();output.Write([7]);Throws<NotSupportedException>(()=>OfdMerger.Write([new(bad)],output));Equal((byte)7,output.ToArray().Single());
        }
        var templatePath=source.GetTemplatePath(new(3));using var nested=Mutate(source,templatePath,r=>r.Add(OfdXml.Element("Template",new XAttribute("TemplateID",3))));Throws<NotSupportedException>(()=>OfdMerger.Build([new(nested)]));
    }
    private static void BadReferences()
    {
        using var source=Open(Document());
        using(var missing=Mutate(source,"Doc_0/Pages/Page_0/Content.xml",r=>r.Descendants(OfdXml.Namespace+"TextObject").Single().SetAttributeValue("Font",999)))Throws<KeyNotFoundException>(()=>OfdMerger.Build([new(missing)]));
        using(var wrong=Mutate(source,"Doc_0/Pages/Page_0/Content.xml",r=>r.Descendants(OfdXml.Namespace+"TextObject").Single().SetAttributeValue("Font",2)))Throws<InvalidDataException>(()=>OfdMerger.Build([new(wrong)]));
        using(var wrongCs=Mutate(source,"Doc_0/Document.xml",r=>r.Element(OfdXml.Namespace+"CommonData")!.Add(OfdXml.Element("DefaultCS",1))))Throws<InvalidDataException>(()=>OfdMerger.Build([new(wrongCs)]));
        using(var wrongTemplate=Mutate(source,"Doc_0/Pages/Page_0/Content.xml",r=>r.Element(OfdXml.Namespace+"Template")!.SetAttributeValue("TemplateID",999)))Throws<InvalidDataException>(()=>OfdMerger.Build([new(wrongTemplate)]));
        using(var escape=Mutate(source,"Doc_0/PublicRes.xml",r=>r.SetAttributeValue("BaseLoc","../../escape")))Throws<InvalidDataException>(()=>OfdMerger.Build([new(escape)]));
        var d=new FixedDocumentBuilder();var p=d.AddDrawingParameters();d.AddPage();using var raw=Open(d);using var cycle=Mutate(raw,"Doc_0/PublicRes.xml",r=>r.Descendants(OfdXml.Namespace+"DrawParam").Single().SetAttributeValue("Relative",p));Throws<InvalidDataException>(()=>OfdMerger.Build([new(cycle)]));
    }
    private static void ResourceXml()
    {
        using var source=Open(Document());using var unknown=Mutate(source,"Doc_0/PublicRes.xml",r=>r.Add(OfdXml.Element("FutureResources")));Throws<NotSupportedException>(()=>OfdMerger.Build([new(unknown)]));
        using var foreign=Mutate(source,"Doc_0/PublicRes.xml",r=>r.Add(new XElement(XName.Get("Fonts","urn:foreign"))));Throws<NotSupportedException>(()=>OfdMerger.Build([new(foreign)]));
        using var duplicate=Mutate(source,"Doc_0/Pages/Page_0/Content.xml",r=>r.Add(new XElement(r.Element(OfdXml.Namespace+"Content")!)));Throws<InvalidDataException>(()=>OfdMerger.Build([new(duplicate)]));
        foreach(var attribute in new[]{"ID","ResourceID","Boundary"})
        {
            using var missing=Mutate(source,"Doc_0/Pages/Page_0/Content.xml",r=>r.Descendants(OfdXml.Namespace+"ImageObject").Single().Attribute(attribute)!.Remove());Throws<InvalidDataException>(()=>OfdMerger.Build([new(missing)]));
        }
    }
    private static void Deterministic()
    {
        using var source=Open(Document());byte[] Bytes(){using var m=new MemoryStream();OfdMerger.Build([new(source),new(source)]).Write(m);return m.ToArray();}Equal(true,Bytes().SequenceEqual(Bytes()));using var merged=OfdReader.Open(new MemoryStream(Bytes()));
        var ids=merged.Parts.Where(p=>p.EndsWith(".xml",StringComparison.Ordinal)).SelectMany(p=>merged.ReadXmlPart(p).Descendants().Attributes("ID")).Select(a=>OfdId.Parse(a.Value).Value).ToArray();Equal(ids.Length,ids.Distinct().Count());Equal(ids.Max(),merged.GetDocument().MaxUnitId);
        var docId=merged.Root.Documents.Single().Info.DocId;Equal(32,docId.Length);Equal(true,Guid.TryParseExact(docId,"N",out _));Equal('8',docId[12]);Equal(true,"89ab".Contains(docId[16],StringComparison.Ordinal));
        Equal(true,merged.GetDocument().PublicResources.All(p=>p.StartsWith("/Doc_0/Resources/",StringComparison.Ordinal)));
        using var alternative=Mutate(source,"Doc_0/Pages/Page_0/Content.xml",r=>{r.DescendantsAndSelf().Attributes().Where(a=>a.IsNamespaceDeclaration).Remove();r.SetAttributeValue(XNamespace.Xmlns+"alternative",OfdXml.Namespace.NamespaceName);});
        using var canonical=Open(OfdMerger.Build([new(alternative)]));Equal("ofd",canonical.ReadXmlPart(canonical.GetPagePath(1)).Root!.GetPrefixOfNamespace(OfdXml.Namespace));
        Equal(2,merged.Parts.Count(p=>p.StartsWith("Doc_0/Res/",StringComparison.Ordinal))); // One font and one image despite two copies.
    }
    private static void Limits()
    {
        using var source=Open(Document());using var other=Open(Document(true));foreach(var limit in new[]{new MergeLimits(MaxSources:1),new(MaxPages:1),new(MaxTemplates:1),new(MaxResources:1),new(MaxNodes:1),new(MaxParts:1),new(MaxPartBytes:1),new(MaxTotalBytes:1),new(MaxBinaryBytes:1)})Throws<InvalidDataException>(()=>OfdMerger.Build([new(source),new(other)],limits:limit));
        Throws<ArgumentOutOfRangeException>(()=>OfdMerger.Build([new(source)],limits:new(MaxSources:0)));
    }
    private static void Files()
    {
        var path=Path.Combine(ThirdTests.AssetDirectory,"protected-merge.ofd");File.WriteAllBytes(path,[42]);using var source=Open(Document());var before=source.ReadPart("OFD.xml");Throws<IOException>(()=>OfdMerger.Write([new(source)],path));Equal((byte)42,File.ReadAllBytes(path).Single());Equal(true,before.SequenceEqual(source.ReadPart("OFD.xml")));
    }
    private static void PartBudget()
    {
        using var source=Open(Document());var data=source.ReadPart("Doc_0/Res/font-1.ttf");Equal(true,data.SequenceEqual(source.ReadPart("Doc_0/Res/font-1.ttf",data.Length)));Throws<InvalidDataException>(()=>source.ReadPart("Doc_0/Res/font-1.ttf",data.Length-1));Throws<ArgumentOutOfRangeException>(()=>source.ReadPart("OFD.xml",-1));
    }
    private static void TemplateArea()
    {
        using var source=Open(Document(true));using var document=Mutate(source,"Doc_0/Document.xml",r=>r.Element(OfdXml.Namespace+"CommonData")!.Element(OfdXml.Namespace+"PageArea")!.Add(OfdXml.Element("ApplicationBox","21 31 38 28"),OfdXml.Element("ContentBox","22 32 36 26"),OfdXml.Element("BleedBox","20.5 30.5 39 29")));
        using var absent=Mutate(document,source.GetTemplatePath(new(3)),r=>r.Element(OfdXml.Namespace+"Area")!.Remove());
        using var merged=Open(OfdMerger.Build([new(absent)]));Equal(document.GetDocument().DefaultArea,merged.GetTemplate(merged.GetDocument().Templates.Single().Id).Area);
    }
    private static void IccPixels()
    {
        var jpeg=IccFixture.Jpeg(IccFixture.Create());var decoded=Ofdrw.Imaging.JpegDecoder.Decode(jpeg);Equal(true,decoded.Info.Profile!=null);for(var i=0;i<decoded.Rgba.Length;i++)Equal(i%4==3?(byte)255:(byte)188,decoded.Rgba[i]);
        var writer=new FixedDocumentBuilder(defaultPageBox:new Box(0,0,8,8));var image=writer.AddEncodedImage(jpeg,"JPEG");writer.AddPage().AddImage(image,new Box(0,0,8,8));using var reader=Open(writer);Equal(true,Ofdrw.Graphics.PageRasterizer.Render(reader,1,8,8).All(v=>v==188));var pdf=System.Text.Encoding.Latin1.GetString(PdfExporter.Build(reader));Equal(false,pdf.Contains("/DCTDecode",StringComparison.Ordinal));Equal(true,pdf.Contains("/FlateDecode",StringComparison.Ordinal));
        File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"linear-icc.jpg"),jpeg);writer.Write(Path.Combine(ThirdTests.AssetDirectory,"linear-icc.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"linear-icc.pdf"),PdfExporter.Build(reader));
    }
    private static void IccBounds()
    {
        var profile=IccFixture.Create();Equal(true,Ofdrw.Imaging.JpegDecoder.Decode(IccFixture.Jpeg(profile,true)).Info.Profile!=null);
        Throws<InvalidDataException>(()=>Ofdrw.Imaging.JpegDecoder.Decode(IccFixture.Jpeg(profile,true,missing:true)));Throws<InvalidDataException>(()=>Ofdrw.Imaging.JpegDecoder.Decode(IccFixture.Jpeg(profile,true,duplicate:true)));
        var invalid=(byte[])profile.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(invalid.AsSpan(136),4);Throws<InvalidDataException>(()=>Ofdrw.Imaging.IccRgbProfile.Load(invalid));
        invalid=(byte[])profile.Clone();"CMYK"u8.CopyTo(invalid.AsSpan(16));Throws<NotSupportedException>(()=>Ofdrw.Imaging.IccRgbProfile.Load(invalid));
        invalid=(byte[])profile.Clone();"A2B0"u8.CopyTo(invalid.AsSpan(132));Throws<NotSupportedException>(()=>Ofdrw.Imaging.IccRgbProfile.Load(invalid));Throws<InvalidDataException>(()=>Ofdrw.Imaging.IccRgbProfile.Load(new byte[Ofdrw.Imaging.IccRgbProfile.MaxBytes+1]));
    }
    private static void StrokeClips()
    {
        foreach(var text in new[]{false,true})
        {
            var d=new FixedDocumentBuilder(defaultPageBox:new Box(0,0,40,30));var font=d.AddEmbeddedFont("Own",SyntheticFont.Create());var pen=d.AddDrawingParameters(lineWidth:1.5,cap:"Round",join:"Round");var shape=text?OfdXml.Element("Text",new XAttribute("Font",font),new XAttribute("Size",10),new XAttribute("HScale",.5),new XAttribute("Stroke","true"),new XAttribute("Fill","false"),OfdXml.Element("TextCode",new XAttribute("X",2),new XAttribute("Y",10),"A")):
                OfdXml.Element("Path",new XAttribute("Stroke","true"),new XAttribute("Fill","false"),OfdXml.Element("AbbreviatedData","M 2 5 L 15 5"));
            var clips=new ClipSet(OfdXml.Element("Clips",OfdXml.Element("Clip",OfdXml.Element("Area",new XAttribute("CTM","2 0 0 1 0 0"),new XAttribute("DrawParam",pen),shape))));
            d.AddPage().AddPath(PathData.Parse("M 0 0 L 40 0 L 40 30 L 0 30 C"),new Box(0,0,40,30),stroke:false,fill:true,fillColor:new(0,70,220),style:new(Clips:clips));using var r=Open(d);var bytes=PdfExporter.Build(r);Equal(true,bytes.Length>100);
            var stem=text?"stroke-text-clip":"stroke-path-clip";d.Write(Path.Combine(ThirdTests.AssetDirectory,stem+".ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,stem+".pdf"),bytes);
            using var merged=Open(OfdMerger.Build([new(r)]));Equal(true,PdfExporter.Build(merged).Length>100);
        }
    }
    private static void Equal<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, actual {actual}.");}
    private static void Throws<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
