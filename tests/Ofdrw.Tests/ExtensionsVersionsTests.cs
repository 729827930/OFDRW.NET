using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class ExtensionsVersionsTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Document Extensions are bounded passive metadata and never interpreted",Read),
        ("Document model round-trip preserves the extension subtree infoset",Preservation),
        ("OFD Version is bounded ASCII digits and dots without empty segments",Versions),
        ("Extensions limits malformed containers and duplicate pointers refuse",Limits),
        ("Rendering and conversion tolerate extensions while document rewrites refuse",Transforms),
        ("Chinese extension and version samples keep OFD PDF SVG and native output unchanged",Samples)
    ];
    static byte[] Font()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"));
    static DateOnly Date=new(2026,11,14);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Yes(bool value){if(!value)throw new Exception("Extensions/Versions assertion failed");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or System.Xml.XmlException){return;}throw new Exception("Expected bounded extension/version refusal");}
    static OfdPackageBuilder Base()
    {
        var document=new FixedDocumentBuilder(new("extensions261",Title:"中文扩展",CreationDate:Date),new(0,0,100,80));
        var font=document.AddEmbeddedFont("OFL",Font());var page=document.AddPage();page.AddText("中文表单",new(5,5,90,20),font,4,y:5);
        return document.BuildPackage();
    }
    static OfdReader Open(OfdPackageBuilder builder){var stream=new MemoryStream();builder.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    static OfdReader BaseReader()=>Open(Base());
    static XElement Container(params XElement[] children)=>OfdXml.Element("Extensions",children.Cast<object>().ToArray());
    static XElement Extension(XNamespace ns,string name,string text,params XElement[] children)=>new(ns+name,children,text);
    static OfdReader Mutate(OfdReader source,Action<XDocument>? rootEdit=null,Action<XDocument>? documentEdit=null)
    {
        var documentPath=source.GetDocumentPath();var builder=new OfdPackageBuilder();
        foreach(var part in source.Parts)
        {
            if(part=="OFD.xml"&&rootEdit is not null){var xml=source.ReadXmlPart(part);rootEdit(xml);builder.AddXml(part,xml);}
            else if(part==documentPath){var xml=source.ReadXmlPart(part);documentEdit?.Invoke(xml);builder.AddXml(part,xml);}
            else builder.AddPart(part,source.ReadPart(part));
        }
        return Open(builder);
    }
    static OfdReader WithExtensions(XElement? container=null,string? version=null)
    {
        using var source=BaseReader();
        return Mutate(source,version is null?null:xml=>xml.Root!.SetAttributeValue("Version",version),container is null?null:xml=>xml.Root!.Add(container));
    }
    static XNamespace Vendor=>XNamespace.Get("urn:ofdrw:extension:261");
    static XElement SampleContainer()=>Container(
        Extension(Vendor,"Vendor",string.Empty,new XElement(Vendor+"Note","DO-NOT-INTERPRET"),new XElement(Vendor+"Payload",new XAttribute("Code","A1"),"中文扩展")),
        new XElement(XNamespace.Get("urn:other:261")+"Other",new XAttribute("Flag","true"),"第二扩展"));
    static void Read()
    {
        using var reader=WithExtensions(SampleContainer());var extensions=reader.GetDocumentExtensions();if(extensions is null)throw new Exception(reader.ReadXmlPart(reader.GetDocumentPath()).ToString());
        Yes(extensions is not null);Eq(2,extensions!.RootCount);Eq(4,extensions.Elements);Eq(2,extensions.Attributes);Eq(24,extensions.TextCharacters);Eq("Vendor,Other",string.Join(',',extensions.Roots.Select(r=>r.Name)));
        Eq("Vendor",extensions.Roots[0].Name);Eq(Vendor.NamespaceName,extensions.Roots[0].Namespace);Eq("Other",extensions.Roots[1].Name);
        Eq("1.2",reader.Root.Version);_=reader.GetPageText(1);_=PageRasterizer.Render(reader,1,200,160);
        var pdf=Encoding.Latin1.GetString(PdfExporter.BuildWithOptions(reader,new PdfExportOptions{OmitDocumentExtensions=true}));Yes(!pdf.Contains("DO-NOT-INTERPRET",StringComparison.Ordinal));
        var svg=Encoding.UTF8.GetString(SvgPageExporter.Build(reader,1,new SvgPageOptions{OmitDocumentExtensions=true}));Yes(!svg.Contains("DO-NOT-INTERPRET",StringComparison.Ordinal));
        Refuse(()=>PdfExporter.Build(reader));Refuse(()=>SvgPageExporter.Build(reader,1));Refuse(()=>HtmlExporter.Build(reader));
        Eq(true,HtmlExporter.Build(reader,new HtmlExportOptions{OmitDocumentExtensions=true}).Length>1000);
    }
    static void Preservation()
    {
        using var reader=WithExtensions(SampleContainer());var before=reader.ReadPart(reader.GetDocumentPath());
        var original=reader.GetDocumentExtensions()!.ToXml().ToString(SaveOptions.DisableFormatting);
        var model=OfdDocument.Parse(reader.ReadXmlPart(reader.GetDocumentPath()));Yes(model.Extensions is not null);
        var clone=model.ToXml();
        var builder=new OfdPackageBuilder();var documentPath=reader.GetDocumentPath();
        foreach(var part in reader.Parts)if(part==documentPath)builder.AddXml(part,clone);else builder.AddPart(part,reader.ReadPart(part));
        using var reopened=Open(builder);var preserved=reopened.GetDocumentExtensions()!.ToXml().ToString(SaveOptions.DisableFormatting);
        Eq(original,preserved);Eq(true,before.SequenceEqual(reopened.ReadPart(documentPath)));Eq("1.2",reopened.Root.Version);
    }
    static void Versions()
    {
        foreach(var version in new[]{"1.0","1.1","1.2","2.0","1.0.0"}){using var reader=WithExtensions(version:version);Eq(version,reader.Root.Version);}
        foreach(var version in new[]{"-1.0","1.0.","1..0","abc","1.0 beta","１.０","1.2.3.4.5.6.7.8.9.0","1.0\n"})
            Refuse(()=>{using var reader=WithExtensions(version:version);_=reader.Root.Version;});
        using var baseMissing=BaseReader();Refuse(()=>{using var missing=Mutate(baseMissing,xml=>xml.Root!.Attribute("Version")!.Remove());_=missing.Root.Version;});
    }
    static void Limits()
    {
        var many=Container(Enumerable.Range(0,257).Select(i=>new XElement(Vendor+("E"+i),new XAttribute("ID",i))).ToArray());Refuse(()=>{using var r=WithExtensions(many);_=r.GetDocumentExtensions();});
        var deep=new XElement(Vendor+"Root");var current=deep;for(var i=0;i<17;i++){var next=new XElement(Vendor+("N"+i));current.Add(next);current=next;}Refuse(()=>{using var r=WithExtensions(Container(deep));_=r.GetDocumentExtensions();});
        Refuse(()=>{using var r=WithExtensions(Container(new XElement(Vendor+"Text",new string('字',65537))));_=r.GetDocumentExtensions();});
        Refuse(()=>{using var r=WithExtensions(OfdXml.Element("Extensions",new XAttribute("Unexpected","1"),new XElement(Vendor+"Root")));_=r.GetDocumentExtensions();});
        Refuse(()=>{using var r=WithExtensions(OfdXml.Element("Extensions",new XComment("comment"),new XElement(Vendor+"Root")));_=r.GetDocumentExtensions();});
        Refuse(()=>{using var r=WithExtensions(OfdXml.Element("Extensions","direct text",new XElement(Vendor+"Root")));_=r.GetDocumentExtensions();});
        Refuse(()=>{using var r=WithExtensions(Container());_=r.GetDocumentExtensions();});
        using(var source=WithExtensions(SampleContainer(),version:"1.2")){using var duplicated=Mutate(source,documentEdit:xml=>xml.Root!.Add(SampleContainer()));Refuse(()=>_=duplicated.GetDocumentExtensions());}
    }
    static void Transforms()
    {
        using var reader=WithExtensions(SampleContainer(),version:"1.1");var text=string.Concat(reader.GetPageText(1));
        var pdf=PdfExporter.BuildWithOptions(reader,new PdfExportOptions{OmitDocumentExtensions=true});var svg=SvgPageExporter.Build(reader,1,new SvgPageOptions{OmitDocumentExtensions=true});
        _=PageRasterizer.Render(reader,1,200,160);
        Refuse(()=>new OfdEditor(reader).Build());
        Refuse(()=>OfdMerger.Build([new(reader)]));
        Refuse(()=>new OfdNavigationEditor(reader));
        using var baseReader=BaseReader();Eq(text,string.Concat(baseReader.GetPageText(1)));Eq(1,reader.Root.Documents.Count);
        Eq(true,pdf.Length>1000&&svg.Length>1000);
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"extensions-versions");Directory.CreateDirectory(folder);
        using var reader=WithExtensions(SampleContainer(),version:"1.1");
        var builder=new OfdPackageBuilder();foreach(var part in reader.Parts)builder.AddPart(part,reader.ReadPart(part));
        builder.Write(Path.Combine(folder,"source.ofd"),true);
        File.WriteAllBytes(Path.Combine(folder,"source.pdf"),PdfExporter.BuildWithOptions(reader,new PdfExportOptions{OmitDocumentExtensions=true}));
        File.WriteAllBytes(Path.Combine(folder,"page-1.svg"),SvgPageExporter.Build(reader,1,new SvgPageOptions{PixelsPerMillimeter=2,OmitDocumentExtensions=true}));
        File.WriteAllBytes(Path.Combine(folder,"page-1.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(reader,1,200,160)));
        var extensions=reader.GetDocumentExtensions()!;
        File.WriteAllText(Path.Combine(folder,"extensions.json"),JsonSerializer.Serialize(new{Version=reader.Root.Version,Roots=extensions.Roots,Infoset=extensions.ToXml().ToString(SaveOptions.DisableFormatting)}));
    }
}
