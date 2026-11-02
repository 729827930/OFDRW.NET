using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class HundredTwentyThirdTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Navigation replacement on passive business XML preserves raw parts links attachments and identity",Replace),
        ("Navigation insertion precedes custom XML without attachments and clear preserves exact body PDF",Clear),
        ("Navigation edits refuse rewritten document aliases in business data or schema",Aliases),
        ("Navigation edits refuse duplicate unknown signed malformed and external custom XML declarations",Malformed),
        ("Navigation failed targets and referenced bookmark clearing preserve accepted state and work bound",Failures),
        ("Navigation with passive XML still refuses page rebinding until explicit custom tag clear",Composition)
    ];
    static readonly byte[] Data=Encoding.UTF8.GetBytes("<invoice xmlns='urn:owned'>中文业务 123</invoice>\n"),Schema=Encoding.UTF8.GetBytes("<schema xmlns='http://www.w3.org/2001/XMLSchema'/>\n");
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Raw bytes differ");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    static OfdReader Source(bool linked=true,bool attachments=true)
    {
        var d=new FixedDocumentBuilder(new("navigation123",Title:"中文业务表单"),new(0,0,120,90));var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var a=d.AddPage();var b=d.AddPage().AddText("B",new(10,10,80,20),f,4,y:8);
        a.AddBlock(g=>{g.AddText("A中",new(10,10,80,20),f,4,y:8);if(linked)g.SetLastObjectLink(new(Bookmark:"章"));});
        if(linked)d.Navigation=new([new("章",new(b.Id))],[new("原目录",new(Bookmark:"章"))]);
        using var p=Open(d.BuildPackage());using var t=Open(new OfdCustomTagsEditor(p).Build([new CustomTagContent("urn:invoice",Data,"urn:owned",Schema)]));
        return Open(attachments?new OfdAttachmentEditor(t).Add(new("opaque/一","../中文.txt"),[0,255,3]).Build():new OfdCustomTagsEditor(p).Build([new CustomTagContent("urn:invoice",Data,"urn:owned",Schema)]));
    }
    static OfdNavigation Definition(OfdReader r)=>new([new("章",new(r.GetDocument().Pages[0].Id,DestinationKind.XYZ,20,30,1.5))],[new("修改目录",new(Bookmark:"章"),[new("末页",new(new(r.GetDocument().Pages[1].Id)))])]);
    static OfdPackageBuilder Mutate(OfdReader r,Action<XDocument> edit,Dictionary<string,byte[]>? extras=null)
    {
        var b=new OfdPackageBuilder();foreach(var n in r.Parts){var bytes=r.ReadPart(n);if(n==r.GetDocumentPath()){var x=r.ReadXmlPart(n);edit(x);bytes=OfdXml.Serialize(x);}b.AddPart(n,bytes);}if(extras!=null)foreach(var(k,v)in extras)b.AddPart(k,v);return b;
    }
    static void Preserved(OfdReader a,OfdReader b)
    {
        Eq(string.Join('|',a.Parts),string.Join('|',b.Parts));foreach(var p in a.Parts.Where(n=>n!=a.GetDocumentPath()))Exact(a.ReadPart(p),b.ReadPart(p));
        var x=a.ReadXmlPart(a.GetDocumentPath());var y=b.ReadXmlPart(b.GetDocumentPath());foreach(var v in new[]{x,y}){v.Root!.Elements(OfdXml.Namespace+"Outlines").Remove();v.Root.Elements(OfdXml.Namespace+"Bookmarks").Remove();}Eq(x.ToString(SaveOptions.DisableFormatting),y.ToString(SaveOptions.DisableFormatting));
        Exact(Data,b.ReadCustomTag(1));Exact(Schema,b.ReadCustomTag(1,schema:true));Eq(a.GetDocument().MaxUnitId,b.GetDocument().MaxUnitId);b.ValidateAllLinks();
    }
    static void Replace()
    {
        using var s=Source();var e=new OfdNavigationEditor(s).Set(Definition(s));using var r=Open(e.Build());Preserved(s,r);Eq("修改目录",r.GetNavigation().Outlines[0].Title);Eq(s.GetDocument().Pages[0].Id,r.GetNavigation().Bookmarks[0].Destination.PageId);Exact([0,255,3],r.ReadAttachment("opaque/一"));Eq(1,r.GetPageLinks(1).Count);
        using var repeated=Open(new OfdNavigationEditor(r).Set(Definition(r)).Build());Preserved(r,repeated);Exact(PdfExporter.BuildWithOptions(r,new(EmbedAttachments:true,EmbedCustomTags:true)),PdfExporter.BuildWithOptions(repeated,new(EmbedAttachments:true,EmbedCustomTags:true)));
    }
    static void Clear()
    {
        using var s=Source(linked:false,attachments:false);using var r=Open(new OfdNavigationEditor(s).Set(Definition(s)).Build());Preserved(s,r);var names=r.ReadXmlPart(r.GetDocumentPath()).Root!.Elements().Select(e=>e.Name.LocalName).ToList();Eq(true,names.IndexOf("Outlines")<names.IndexOf("CustomTags"));Eq(true,names.IndexOf("Bookmarks")<names.IndexOf("CustomTags"));
        using var cleared=Open(new OfdNavigationEditor(r).Clear().Build());Preserved(s,cleared);Eq(false,cleared.GetNavigation().HasContent);Exact(PdfExporter.BuildWithOptions(s,new(EmbedCustomTags:true)),PdfExporter.BuildWithOptions(cleared,new(EmbedCustomTags:true)));
    }
    static void Aliases()
    {
        using var s=Source();foreach(var schema in new[]{false,true})
        {
            var tag=new OfdCustomTag("urn:alias",schema?"/"+s.GetCustomTags()[0].PartPath:"/"+s.GetDocumentPath(),schemaLocation:schema?"/"+s.GetDocumentPath():null);var index=OfdXml.Serialize(new OfdCustomTags([tag]).ToXml());
            using var bad=Open(Mutate(s,x=>x.Root!.Element(OfdXml.Namespace+"CustomTags")!.Value="/alias.xml",new(){["alias.xml"]=index}));Refuse<NotSupportedException>(()=>new OfdNavigationEditor(bad));
            var pageTag=new OfdCustomTag("urn:alias",schema?"/"+s.GetCustomTags()[0].PartPath:"/"+s.GetPagePath(1),schemaLocation:schema?"/"+s.GetPagePath(1):null);
            using var pageAlias=Open(Mutate(s,x=>x.Root!.Element(OfdXml.Namespace+"CustomTags")!.Value="/alias.xml",new(){["alias.xml"]=OfdXml.Serialize(new OfdCustomTags([pageTag]).ToXml())}));
            using(var safe=Open(new OfdNavigationEditor(pageAlias).Set(Definition(pageAlias)).Build()))Exact(pageAlias.ReadPart(pageAlias.GetPagePath(1)),safe.ReadCustomTag(1,schema:schema));
            Refuse<NotSupportedException>(()=>new OfdLinkEditor(pageAlias).Remove(1,pageAlias.GetPage(1).Objects.Single().Id!.Value));
        }
        var d=new FixedDocumentBuilder(new("alias-template"),new(0,0,120,90));var t=d.AddTemplate();var p=d.AddPage().UseTemplate(t.Id);t.AddPath(PathData.Parse("M 0 0 L 5 0 L 5 5 C"),new(10,10,5,5),stroke:false,fill:true);using var plain=Open(d.BuildPackage());using var basis=Open(new OfdLinkEditor(plain).SetTemplate(t.Id,plain.GetTemplate(t.Id).Objects.Single().Id!.Value,new(new(p.Id))).Build());
        foreach(var schema in new[]{false,true})
        {
            var tag=new OfdCustomTag("urn:template",schema?"/data.xml":"/"+basis.GetTemplatePath(t.Id),schemaLocation:schema?"/"+basis.GetTemplatePath(t.Id):null);using var alias=Open(Mutate(basis,x=>x.Root!.Add(OfdXml.Element("CustomTags","/alias.xml")),new(){["alias.xml"]=OfdXml.Serialize(new OfdCustomTags([tag]).ToXml()),["data.xml"]=Data}));
            Refuse<NotSupportedException>(()=>new OfdLinkEditor(alias).RemoveTemplate(t.Id,alias.GetTemplate(t.Id).Objects.Single().Id!.Value));
        }
    }
    static void Malformed()
    {
        using var s=Source();foreach(var name in new[]{"CommonData","Pages","Outlines","Bookmarks","Attachments","CustomTags"}){using var bad=Open(Mutate(s,x=>x.Root!.Add(new XElement(x.Root.Element(OfdXml.Namespace+name)!))));Refuse<InvalidDataException>(()=>new OfdNavigationEditor(bad));}
        foreach(var name in new[]{"Permissions","VPreferences"}){using var bad=Open(Mutate(s,x=>x.Root!.Add(OfdXml.Element(name),OfdXml.Element(name))));Refuse<InvalidDataException>(()=>new OfdNavigationEditor(bad));}
        using(var bad=Open(Mutate(s,x=>x.Root!.Add(OfdXml.Element("UnknownExtension")))))Refuse<NotSupportedException>(()=>new OfdNavigationEditor(bad));
        using(var bad=Open(Mutate(s,x=>x.Root!.Element(OfdXml.Namespace+"CustomTags")!.Value="https://example.invalid/no-fetch")))Refuse<InvalidDataException>(()=>new OfdNavigationEditor(bad));
        var b=new OfdPackageBuilder();foreach(var n in s.Parts){var data=s.ReadPart(n);if(n=="OFD.xml"){var x=s.ReadXmlPart(n);x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","must-not-follow"));data=OfdXml.Serialize(x);}b.AddPart(n,data);}using var signed=Open(b);Refuse<NotSupportedException>(()=>new OfdNavigationEditor(signed));
    }
    static void Failures()
    {
        using var s=Source();var e=new OfdNavigationEditor(s).Set(Definition(s));Refuse<InvalidDataException>(()=>e.Set(new([new("bad",new(new(999999)))])));using(var good=Open(e.Build()))Preserved(s,good);
        Refuse<InvalidDataException>(()=>new OfdNavigationEditor(s).Clear().Build());using(var unchanged=Open(new OfdNavigationEditor(s).Build()))Preserved(s,unchanged);
        var id=s.GetPage(1).Objects.Single().Id!.Value;using var unlinked=Open(new OfdLinkEditor(s).Remove(1,id).Build());using var cleared=Open(new OfdNavigationEditor(unlinked).Clear().Build());Eq(false,cleared.GetNavigation().HasContent);Exact(Data,cleared.ReadCustomTag(1));Exact(Schema,cleared.ReadCustomTag(1,schema:true));Exact([0,255,3],cleared.ReadAttachment("opaque/一"));
        var limited=new OfdNavigationEditor(s);for(var i=0;i<1024;i++)limited.Set(Definition(s));Refuse<InvalidDataException>(()=>limited.Build());
    }
    static void Composition()
    {
        using var s=Source();using var r=Open(new OfdNavigationEditor(s).Set(Definition(s)).Build());Refuse<NotSupportedException>(()=>new OfdEditor(r).Reorder([2,1]).Build());
        using var cleared=Open(new OfdCustomTagsEditor(r).Build([]));using var edited=Open(new OfdEditor(cleared).Reorder([2,1]).RotatePage(1,90).Build());edited.ValidateAllLinks();Eq("修改目录",edited.GetNavigation().Outlines[0].Title);Exact([0,255,3],edited.ReadAttachment("opaque/一"));
    }
}
