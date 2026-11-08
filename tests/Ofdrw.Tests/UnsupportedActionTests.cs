using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class UnsupportedActionTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Unsupported non-Goto actions are reported without blocking page loading",Read),
        ("Unsupported actions do not reach PDF URI/Dest output or default SVG links",Consumers),
        ("Merge page composition and link editing refuse unsupported actions explicitly",CopyingRefused),
        ("Unsupported action structural malformations and templates stay bounded",StructuralAndTemplate),
        ("Chinese unsupported-action samples emit OFD PDF static SVG and native controls",Samples)
    ];
    static readonly DateOnly Date=new(2026,11,11);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or KeyNotFoundException or OverflowException){return;}throw new Exception("Expected bounded unsupported-action refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static FixedDocumentBuilder Builder()=>new(new("unsupported-actions257",Title:"中文不支持动作",CreationDate:Date),new(0,0,100,80));
    static Box Host(int index)=>new(6+index*23,18,20,12);
    static PathData Rect()=>PathData.Parse("M 0 0 L 20 0 L 20 12 L 0 12 C");
    static OfdPackageBuilder Base()
    {
        var document=Builder();var font=document.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var header=document.AddTemplate("表头");header.AddText("中文表单",new(4,3,92,8),font,4,y:5);
        var linked=document.AddTemplate("linked");linked.AddPath(Rect(),new(0,0,20,12),true,false,new(20,80,220));
        for(var page=0;page<2;page++){var target=document.AddPage().UseTemplate(header.Id).UseTemplate(linked.Id);for(var index=0;index<4;index++)target.AddPath(Rect(),Host(index),true,false,new(20,80,220));}
        return document.BuildPackage();
    }
    static XElement Kind(string kind)=>kind switch
    {
        "GotoA"=>OfdXml.Element("GotoA",new XAttribute("AttachID",1)),
        "Sound"=>OfdXml.Element("Sound",new XAttribute("ResourceID",1)),
        "Movie"=>OfdXml.Element("Movie",new XAttribute("ResourceID",1)),
        "PO"=>OfdXml.Element("PO",new XAttribute("PageID",1)),
        "DO"=>OfdXml.Element("DO",new XAttribute("PageID",1)),
        "Custom"=>OfdXml.Element("CustomAction",new XAttribute("Value","x")),
        _=>throw new ArgumentOutOfRangeException(nameof(kind))
    };
    static XElement Unsupported(string kind)=>OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event","CLICK"),Kind(kind)));
    static XElement Automatic(string eventName)=>OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event",eventName)));
    static XElement Uri(string value)=>OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event","CLICK"),OfdXml.Element("URI",new XAttribute("URI",value))));
    static OfdPackageBuilder Mutate(OfdReader reader,Action<string,XDocument> change)
    {
        var xml=reader.GetDefinitionParts().Concat(reader.GetAnnotationAppearances().Select(x=>x.PartPath)).Append("OFD.xml").ToHashSet(StringComparer.Ordinal);
        var result=new OfdPackageBuilder();
        foreach(var name in reader.Parts)
        {
            if(!xml.Contains(name)){result.AddPart(name,reader.ReadPart(name));continue;}
            var document=reader.ReadXmlPart(name);change(name,document);result.AddXml(name,document);
        }
        return result;
    }
    static OfdReader Document()
    {
        using var baseline=Open(Base());var first=baseline.GetPagePath(1);var second=baseline.GetPagePath(2);
        return Open(Mutate(baseline,(path,x)=>{
            if(path==first){var hosts=x.Root!.Descendants(OfdXml.Namespace+"PathObject").ToArray();hosts[0].Add(Unsupported("GotoA"));hosts[1].Add(Unsupported("Sound"));hosts[2].Add(Unsupported("Movie"));hosts[3].Add(Automatic("PO"));}
            if(path==second){var hosts=x.Root!.Descendants(OfdXml.Namespace+"PathObject").ToArray();hosts[0].Add(Unsupported("PO"));hosts[1].Add(Unsupported("DO"));hosts[2].Add(Unsupported("Custom"));hosts[3].Add(Uri("https://example.com/ok"));}
        }));
    }
    static void Read()
    {
        using var document=Document();
        var first=document.GetPage(1);Eq(4,first.UnsupportedActions.Count);Eq(0,first.Links.Count);Eq(0,first.ExternalLinks.Count);
        var kinds=document.GetPageUnsupportedActions(1).Select(a=>a.Kind).Order(StringComparer.Ordinal).ToArray();Eq("Event:PO,GotoA,Movie,Sound",string.Join(',',kinds));
        Eq("PathObject",document.GetPageUnsupportedActions(1)[0].OwnerKind);
        var second=document.GetPageUnsupportedActions(2);Eq(3,second.Count);Eq("DO,PO,Unknown(CustomAction)",string.Join(',',second.Select(a=>a.Kind).Order(StringComparer.Ordinal)));
        Eq(1,document.GetPageExternalLinks(2).Count);Eq(0,document.GetPageLinks(2).Count);
        document.ValidateAllLinks();var usage=document.UnsupportedActionUsage;_=document.GetPageUnsupportedActions(1);Eq(usage,document.UnsupportedActionUsage);
        Eq(true,usage.ResolvedActions>=4);
    }
    static void Consumers()
    {
        using var document=Document();
        _=PageRasterizer.Render(document,1,200,160);
        var pdf=Encoding.Latin1.GetString(PdfExporter.Build(document));
        Eq(1,Count(pdf,"/S /URI"));Eq(0,Count(pdf,"/Dest"));
        foreach(var token in new[]{"GotoA","/Sound","/Movie","/PO ","/DO "})Eq(false,pdf.Contains(token,StringComparison.Ordinal));
        var svg=Encoding.UTF8.GetString(SvgPageExporter.Build(document,1));Eq(false,svg.Contains("<a ",StringComparison.Ordinal));Eq(true,svg.Length>1000);
        Refuse(()=>SvgPageExporter.Build(document,2));
        Eq(true,SvgPageExporter.Build(document,2,new SvgPageOptions{PixelsPerMillimeter=2,OmitObjectLinks=true}).Length>1000);
        Eq(true,HtmlExporter.Build(document,new HtmlExportOptions(PageIndexes:[0])).Length>1000);
    }
    static void CopyingRefused()
    {
        using var document=Document();
        Refuse(()=>OfdMerger.Build([new(document)]));
        Refuse(()=>new OfdEditor(document,modificationDate:Date).RotatePage(1,90).Build());
        Refuse(()=>new OfdLinkEditor(document));
        using var plain=Open(Base());_=new OfdLinkEditor(plain); // control: no unsupported actions still constructs
    }
    static void StructuralAndTemplate()
    {
        using var valid=Document();var page=valid.GetPagePath(1);
        void Bad(Action<XElement> edit)
        {
            using var bad=Open(Mutate(valid,(path,x)=>{if(path!=page)return;edit(x.Root!.Descendants(OfdXml.Namespace+"PathObject").First());}));
            Refuse(()=>_=bad.GetPage(1));
        }
        Bad(host=>host.Add(Unsupported("Sound")));
        Bad(host=>{var actions=host.Elements(OfdXml.Namespace+"Actions").Single();actions.Add(Unsupported("Movie").Elements().Single());});
        Bad(host=>host.SetAttributeValue("Visible",false));
        Bad(host=>{var actions=host.Elements(OfdXml.Namespace+"Actions").Single();actions.Remove();host.Parent!.Add(actions);});
        Bad(host=>{var action=host.Elements(OfdXml.Namespace+"Actions").Single().Elements().Single();action.Add(new XElement(XName.Get("CustomAction","urn:foreign")));});
        Bad(host=>host.Elements(OfdXml.Namespace+"Actions").Single().Elements().Single().Attribute("Event")!.Remove());
        using var baseline=Open(Base());var templatePath=baseline.GetDocument().Templates.Select(t=>baseline.GetTemplatePath(t.Id)).First(p=>baseline.ReadXmlPart(p).Root!.Descendants(OfdXml.Namespace+"PathObject").Any());
        using var templateDoc=Open(Mutate(baseline,(path,x)=>{if(path!=templatePath)return;x.Root!.Descendants(OfdXml.Namespace+"PathObject").First().Add(Unsupported("GotoA"));}));
        foreach(var number in new[]{1,2}){var actions=templateDoc.GetPageUnsupportedActions(number);Eq(1,actions.Count);Eq(true,actions[0].IsTemplate);Eq("GotoA",actions[0].Kind);}
        Eq(true,PdfExporter.Build(templateDoc).Length>1000);Refuse(()=>OfdMerger.Build([new(templateDoc)]));
        _=PageRasterizer.Render(templateDoc,1,200,160);
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"unsupported-actions");Directory.CreateDirectory(folder);
        using var document=Document();
        File.WriteAllBytes(Path.Combine(folder,"source.ofd"),Bytes(Mutate(document,(p,x)=>{})));
        File.WriteAllBytes(Path.Combine(folder,"flat.pdf"),PdfExporter.Build(document));
        File.WriteAllBytes(Path.Combine(folder,"page-1.svg"),SvgPageExporter.Build(document,1,new SvgPageOptions{PixelsPerMillimeter=2}));
        File.WriteAllBytes(Path.Combine(folder,"page-1.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(document,1,200,160)));
    }
    static int Count(string source,string value)
    {
        var count=0;var index=0;while((index=source.IndexOf(value,index,StringComparison.Ordinal))>=0){count++;index+=value.Length;}return count;
    }
}
