using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class UriActionTests
{
    internal static readonly(string,Action)[] Cases=[
        ("CLICK URI links read as bounded external links without blocking page loading",Parse),
        ("CLICK URI links emit PDF URI annotations with optional Base and no Dest",Pdf),
        ("CLICK URI resources render and SVG requires explicit object-link omission",Consumers),
        ("CLICK URI page rotation duplicate crop and merge retain external links",Editing),
        ("CLICK URI templates expose per-instance external links",TemplateLinks),
        ("CLICK URI unsupported schemes controls combined actions owners and budgets refuse atomically",Refusals),
        ("Chinese URI object link samples emit actual OFD PDF SVG and native controls",Samples)
    ];
    static readonly DateOnly Date=new(2026,11,10);
    static void Eq<T>(T expected,T actual){if(!Equals(expected,actual))throw new Exception($"Expected {expected}; actual {actual}");}
    static void Refuse(Action action){try{action();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or KeyNotFoundException or OverflowException){return;}throw new Exception("Expected bounded URI-link refusal");}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static FixedDocumentBuilder Builder()=>new(new("uri-actions256",Title:"中文外部链接",CreationDate:Date),new(0,0,100,80));
    static Box Host(int index)=>new(6+index*23,18,20,12);
    static PathData Rect()=>PathData.Parse("M 0 0 L 20 0 L 20 12 L 0 12 C");
    static OfdPackageBuilder Base(bool template=false)
    {
        var document=Builder();var font=document.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        var header=document.AddTemplate("表头");header.AddText("中文表单",new(4,3,92,8),font,4,y:5);
        if(template)
        {
            var linked=document.AddTemplate("linked");
            linked.AddPath(Rect(),new(0,0,20,12),true,false,new(20,80,220));
            for(var page=0;page<2;page++)document.AddPage().UseTemplate(header.Id).UseTemplate(linked.Id);
        }
        else
        {
            for(var page=0;page<2;page++)
            {
                var target=document.AddPage().UseTemplate(header.Id);
                for(var index=0;index<4;index++)target.AddPath(Rect(),Host(index),true,false,new(20,80,220));
            }
        }
        return document.BuildPackage();
    }
    static XElement Action(string uri,string? baseUri=null,XElement? region=null)
        =>OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event","CLICK"),region,
            OfdXml.Element("URI",new XAttribute("URI",uri),baseUri is null?null:new XAttribute("Base",baseUri))));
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
    static OfdReader Document(params (string Uri,string? Base)[] links)
    {
        using var baseline=Open(Base());var page=baseline.GetPagePath(1);
        return Open(Mutate(baseline,(path,x)=>{if(path!=page)return;var hosts=x.Root!.Descendants(OfdXml.Namespace+"PathObject").ToArray();for(var i=0;i<links.Length&&i<hosts.Length;i++)hosts[i].Add(Action(links[i].Uri,links[i].Base));}));
    }
    static void Parse()
    {
        using var document=Document(("https://example.com/a",null),("https://example.com/b","https://example.com/base/"),("mailto:editor@example.com",null),("relative/path.html",null));
        _=document.GetPage(1);
        var links=document.GetPageExternalLinks(1);Eq(4,links.Count);
        Eq("https://example.com/a",links[0].Uri);Eq(null,links[0].Base);
        Eq("https://example.com/base/",links[1].Base);Eq("mailto:editor@example.com",links[2].Uri);Eq("relative/path.html",links[3].Uri);
        Eq(0,document.GetPageLinks(1).Count);Eq(0,document.GetPage(1).Links.Count);Eq(4,document.GetPage(1).ExternalLinks.Count);
        Eq(true,links[0].HitTest(new Point(links[0].Boundary.X+1,links[0].Boundary.Y+1)));
        Eq(false,links[0].HitTest(new Point(links[0].Boundary.X-1,links[0].Boundary.Y-1)));
        Eq(0,document.GetPageExternalLinks(2).Count);document.ValidateAllLinks();
        Eq((2,0,4),document.ExternalObjectLinkUsage);
    }
    static void Pdf()
    {
        using var document=Document(("https://example.com/a",null),("https://example.com/b","https://example.com/base/"),("mailto:editor@example.com",null));
        var pdf=PdfExporter.Build(document);var raw=Encoding.Latin1.GetString(pdf);
        Eq(3,Count(raw,"/S /URI"));Eq(3,Count(raw,"/Subtype /Link"));Eq(0,Count(raw,"/Dest"));
        Eq(true,raw.Contains("/URI (https://example.com/a)",StringComparison.Ordinal));
        Eq(true,raw.Contains("/Base (https://example.com/base/)",StringComparison.Ordinal));
        Eq(true,raw.Contains("/Annots [",StringComparison.Ordinal));
    }
    static void Consumers()
    {
        using var document=Document(("https://example.com/a",null),("https://example.com/b",null));
        _=PageRasterizer.Render(document,1,200,160);
        _=PdfExporter.Build(document);
        Refuse(()=>SvgPageExporter.Build(document,1));
        var svg=Encoding.UTF8.GetString(SvgPageExporter.Build(document,1,new SvgPageOptions{PixelsPerMillimeter=2,OmitObjectLinks=true}));
        Eq(false,svg.Contains("<a ",StringComparison.Ordinal));
        Eq(true,SvgPageExporter.Build(document,1,new SvgPageOptions{PixelsPerMillimeter=2,OmitObjectLinks=true}).Length>1000);
    }
    static void Editing()
    {
        using var document=Document(("https://example.com/a",null),("https://example.com/b",null));
        var objectId=document.GetPageExternalLinks(1)[0].ObjectId;
        var page2=document.GetDocument().Pages[1].Id;
        Refuse(()=>new OfdLinkEditor(document).Set(1,objectId,new(new OfdDestination(page2))));
        Refuse(()=>new OfdLinkEditor(document).Remove(1,objectId));
        using var rotated=Open(new OfdEditor(document,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build());
        Eq(2,rotated.GetPageExternalLinks(1).Count);Eq(2,rotated.GetPageExternalLinks(3).Count);_=PdfExporter.Build(rotated);_=PageRasterizer.Render(rotated,1,160,200);
        using var cropped=Open(new OfdEditor(document,modificationDate:Date).CropPage(1,new(5,5,90,70)).Build());Eq(2,cropped.GetPageExternalLinks(1).Count);
        using var merged=Open(OfdMerger.Build([new(rotated),new(document)]));Eq(5,merged.GetPageCount());
        var total=0;for(var page=1;page<=5;page++)total+=merged.GetPageExternalLinks(page).Count;Eq(6,total);
        Eq(6,Count(Encoding.Latin1.GetString(PdfExporter.Build(merged)),"/S /URI"));
    }
    static void TemplateLinks()
    {
        using var baseline=Open(Base(template:true));var templatePath=baseline.GetDocument().Templates.Select(t=>baseline.GetTemplatePath(t.Id)).First(p=>baseline.ReadXmlPart(p).Root!.Descendants(OfdXml.Namespace+"PathObject").Any());
        using var document=Open(Mutate(baseline,(path,x)=>{if(path!=templatePath)return;x.Root!.Descendants(OfdXml.Namespace+"PathObject").First().Add(Action("https://example.com/template"));}));
        foreach(var page in new[]{1,2})
        {
            var links=document.GetPageExternalLinks(page);Eq(1,links.Count);Eq(true,links[0].IsTemplate);Eq("https://example.com/template",links[0].Uri);
        }
        Eq(2,Count(Encoding.Latin1.GetString(PdfExporter.Build(document)),"/S /URI"));
    }
    static void Refusals()
    {
        using var valid=Document(("https://example.com/a",null));
        var page=valid.GetPagePath(1);
        void Bad(Action<XElement> edit)
        {
            using var bad=Open(Mutate(valid,(path,x)=>{if(path!=page)return;edit(x.Root!.Descendants(OfdXml.Namespace+"PathObject").First());}));
            Refuse(()=>_=bad.GetPage(1));
        }
        void BadActions(XElement actions)
        {
            using var bad=Open(Mutate(valid,(path,x)=>{if(path!=page)return;var host=x.Root!.Descendants(OfdXml.Namespace+"PathObject").First();host.Elements(OfdXml.Namespace+"Actions").Remove();host.Add(actions);}));
            Refuse(()=>_=bad.GetPage(1));
        }
        foreach(var uri in new[]{"javascript:alert(1)","data:text/plain,x","file:///C:/x","//evil.example/x","","\tbad","https://example.com/"+new string('a',4097)})
            BadActions(Action(uri));
        BadActions(OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event","AUTO"),OfdXml.Element("URI",new XAttribute("URI","https://example.com/a")))));
        BadActions(OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event","CLICK"),OfdXml.Element("GotoA",new XAttribute("AttachID",1)))));
        BadActions(OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event","CLICK"),OfdXml.Element("URI",new XAttribute("URI","https://example.com/a")),OfdXml.Element("Goto",new XElement(OfdXml.Namespace+"Dest",new XAttribute("Type","Fit"),new XAttribute("PageID",valid.GetDocument().Pages[0].Id))))));
        BadActions(OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event","CLICK"),OfdXml.Element("URI",new XAttribute("URI","https://example.com/a"))),OfdXml.Element("Action",new XAttribute("Event","CLICK"),OfdXml.Element("URI",new XAttribute("URI","https://example.com/b")))));
        Bad(host=>host.SetAttributeValue("Visible",false));
        Bad(host=>{host.Elements(OfdXml.Namespace+"Actions").Single().Add(Action("https://example.com/b"));});
        using var nested=Open(Mutate(valid,(path,x)=>{if(path!=page)return;var host=x.Root!.Descendants(OfdXml.Namespace+"PathObject").First();var actions=host.Elements(OfdXml.Namespace+"Actions").Single();actions.Remove();host.Parent!.Add(actions);}));
        Refuse(()=>_=nested.GetPage(1));
        Bad(host=>{var region=new OfdLinkRegion(new(18,8,8,6)).ToXml();host.Elements(OfdXml.Namespace+"Actions").Single().Elements(OfdXml.Namespace+"Action").Single().AddFirst(region);});
        using var duplicate=Open(Mutate(valid,(path,x)=>{if(path!=page)return;var hosts=x.Root!.Descendants(OfdXml.Namespace+"PathObject").ToArray();hosts[1].Add(Action("https://example.com/duplicate"));hosts[1].SetAttributeValue("ID",hosts[0].RequireAttribute("ID"));}));
        Refuse(()=>_=duplicate.GetPage(1));
    }
    static void Samples()
    {
        var directory=Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR");if(directory==null)return;
        var folder=Path.Combine(directory,"uri-actions");Directory.CreateDirectory(folder);
        using var document=Document(("https://example.com/docs/a",null),("https://example.com/docs/b","https://example.com/docs/"),("mailto:owner@example.com",null));
        File.WriteAllBytes(Path.Combine(folder,"source.ofd"),Bytes(Mutate(document,(p,x)=>{})));
        File.WriteAllBytes(Path.Combine(folder,"flat.pdf"),PdfExporter.Build(document));
        File.WriteAllBytes(Path.Combine(folder,"omitted.svg"),SvgPageExporter.Build(document,1,new SvgPageOptions{PixelsPerMillimeter=2,OmitObjectLinks=true}));
        File.WriteAllBytes(Path.Combine(folder,"page-1.png"),PngEncoder.EncodeRgb(200,160,PageRasterizer.Render(document,1,200,160)));
        var regionDoc=Document(("https://example.com/region",null));
        using var region=Open(Mutate(regionDoc,(path,x)=>{if(path!=regionDoc.GetPagePath(1))return;var host=x.Root!.Descendants(OfdXml.Namespace+"PathObject").First();host.Elements(OfdXml.Namespace+"Actions").Single().Elements(OfdXml.Namespace+"Action").Single().AddFirst(new OfdLinkRegion(new(2,2,8,6)).ToXml());}));
        Eq(true,region.GetPageExternalLinks(1)[0].HasExplicitRegion);
        File.WriteAllBytes(Path.Combine(folder,"region.ofd"),Bytes(Mutate(region,(p,x)=>{})));
    }
    static int Count(string source,string value)
    {
        var count=0;var index=0;while((index=source.IndexOf(value,index,StringComparison.Ordinal))>=0){count++;index+=value.Length;}return count;
    }
}
