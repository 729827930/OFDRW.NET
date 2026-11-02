using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class HundredTwentiethTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Attachment lifecycle preserves navigation links passive XML and raw unrelated parts",Lifecycle),
        ("Attachment pointer precedes custom XML and empty rebuild preserves known structure",Order),
        ("Attachment editing refuses business XML data or schema aliases of active document",Aliases),
        ("Combined attachment editing refuses duplicate unknown unsafe signed and external semantics",Malformed),
        ("Combined attachment work part and identity limits fail without losing accepted state",Budgets),
        ("Combined attachments export and explicit custom tag clearing retain navigation through page edits",Composition)
    ];
    static readonly byte[] Data=Encoding.UTF8.GetBytes("<invoice xmlns='urn:owned'>中文业务</invoice>\n"),Schema=Encoding.UTF8.GetBytes("<schema xmlns='http://www.w3.org/2001/XMLSchema'/>\n");
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Raw byte mismatch");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static void Reject(Action a){try{a();}catch(Exception e)when(e is IOException or InvalidDataException or ArgumentException or NotSupportedException or FormatException or System.Xml.XmlException or KeyNotFoundException){return;}throw new Exception("Expected refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static OfdReader Source()
    {
        var d=new FixedDocumentBuilder(new("combined120",Title:"中文表单"),new(0,0,120,90));var f=d.AddEmbeddedFont("Owned",SyntheticFont.Create());var a=d.AddPage();var b=d.AddPage().AddText("B",new(10,10,80,20),f,4,y:8);
        d.Navigation=new([new("章",new(b.Id,DestinationKind.XYZ,10,15,1.5))],[new("目录",new(Bookmark:"章"),[new("返回",new(new(a.Id)))])]);
        a.AddBlock(g=>g.AddText("A中",new(10,10,80,20),f,4,y:8).SetLastObjectLink(new(Bookmark:"章")));
        using var plain=Open(d.BuildPackage());return Open(new OfdCustomTagsEditor(plain).Build([new CustomTagContent("urn:invoice",Data,"urn:owned",Schema)]));
    }
    static OfdPackageBuilder Mutate(OfdReader r,Action<XDocument> edit,Dictionary<string,byte[]>? extras=null)
    {
        var b=new OfdPackageBuilder();foreach(var n in r.Parts)
        {var bytes=r.ReadPart(n);if(n==r.GetDocumentPath()){var x=r.ReadXmlPart(n);edit(x);bytes=OfdXml.Serialize(x);}b.AddPart(n,bytes);}
        if(extras!=null)foreach(var(k,v)in extras)b.AddPart(k,v);return b;
    }
    static void Preserved(OfdReader before,OfdReader after)
    {
        foreach(var p in before.Parts.Where(n=>n!=before.GetDocumentPath()))Exact(before.ReadPart(p),after.ReadPart(p));
        var a=before.ReadXmlPart(before.GetDocumentPath());var b=after.ReadXmlPart(after.GetDocumentPath());a.Root!.Elements(OfdXml.Namespace+"Attachments").Remove();b.Root!.Elements(OfdXml.Namespace+"Attachments").Remove();Eq(a.ToString(SaveOptions.DisableFormatting),b.ToString(SaveOptions.DisableFormatting));
        after.ValidateAllLinks();Eq(before.GetNavigation().Bookmarks[0],after.GetNavigation().Bookmarks[0]);Eq("目录",after.GetNavigation().Outlines[0].Title);Eq(1,after.GetPageLinks(1).Count);Exact(Data,after.ReadCustomTag(1));Exact(Schema,after.ReadCustomTag(1,schema:true));
    }
    static void Lifecycle()
    {
        using var s=Source();var payload=Encoding.UTF8.GetBytes("中文附件\n");using var added=Open(new OfdAttachmentEditor(s).Add(new("opaque/一","../中文.xml",CreationDate:"2026-11-02",Usage:"report"),payload).Add(new("empty","../中文.xml"),[]).Build());Preserved(s,added);Eq("opaque/一,empty",string.Join(',',added.GetAttachments().Select(x=>x.Metadata.Id)));Exact(payload,added.ReadAttachment("opaque/一"));Exact([],added.ReadAttachment("empty"));
        using var replaced=Open(new OfdAttachmentEditor(added).Replace(new("opaque/一","new.bin"),[0,255,7]).UpdateMetadata(new("opaque/一","重命名",Visible:false,Usage:"none")).Build());Preserved(added,replaced);Exact([0,255,7],replaced.ReadAttachment("opaque/一"));Eq(false,replaced.GetAttachments()[0].Metadata.Visible);
        using var removed=Open(new OfdAttachmentEditor(replaced).Remove("opaque/一").Remove("empty").Build());Preserved(replaced,removed);Eq(0,removed.GetAttachments().Count);Eq(null,removed.GetDocument().Attachments); // Retired opaque payload parts remain; no redaction.
    }
    static void Order()
    {
        using var s=Source();using var noOp=Open(new OfdAttachmentEditor(s).Build());Preserved(s,noOp);
        using var r=Open(new OfdAttachmentEditor(s).Add(new("a","same"),[1]).Add(new("b","same"),[1]).Build());Preserved(s,r);var names=r.ReadXmlPart(r.GetDocumentPath()).Root!.Elements().Select(e=>e.Name.LocalName).ToArray();Eq(true,Array.IndexOf(names,"Attachments")<Array.IndexOf(names,"CustomTags"));Eq(2,r.GetAttachments().Count);Eq(s.GetDocument().MaxUnitId,r.GetDocument().MaxUnitId);
    }
    static void Aliases()
    {
        using var s=Source();foreach(var schema in new[]{false,true})
        {
            var pointer="/Doc_0/Alias/CustomTags.xml";var tag=new OfdCustomTag("urn:alias",schema?s.GetCustomTags()[0].Metadata.FileLocation:"/"+s.GetDocumentPath(),schemaLocation:schema?"/"+s.GetDocumentPath():null);
            // Keep the original data's absolute path when only schema aliases Document.xml.
            if(schema)tag=new("urn:alias","/"+s.GetCustomTags()[0].PartPath,schemaLocation:"/"+s.GetDocumentPath());
            var index=OfdXml.Serialize(new OfdCustomTags([tag]).ToXml());using var alias=Open(Mutate(s,x=>x.Root!.Element(OfdXml.Namespace+"CustomTags")!.Value=pointer,new(){[pointer[1..]]=index}));Refuse<NotSupportedException>(()=>new OfdAttachmentEditor(alias));
        }
    }
    static void Malformed()
    {
        using var s=Source();
        foreach(var name in new[]{"CommonData","Pages","Outlines","Bookmarks","CustomTags"})
            Reject(()=>{using var bad=Open(Mutate(s,x=>x.Root!.Add(new XElement(x.Root.Element(OfdXml.Namespace+name)!))));_=new OfdAttachmentEditor(bad);});
        Reject(()=>{using var bad=Open(Mutate(s,x=>x.Root!.Add(OfdXml.Element("UnknownExtension"))));_=new OfdAttachmentEditor(bad);});
        Reject(()=>{using var bad=Open(Mutate(s,x=>x.Root!.Element(OfdXml.Namespace+"CustomTags")!.Value="https://example.invalid/no-fetch"));_=new OfdAttachmentEditor(bad);});
        Reject(()=>{using var bad=Open(Mutate(s,x=>x.Descendants(OfdXml.Namespace+"Dest").First().SetAttributeValue("PageID",999999)));_=new OfdAttachmentEditor(bad);});
        var signed=new OfdPackageBuilder();foreach(var n in s.Parts){var bytes=s.ReadPart(n);if(n=="OFD.xml"){var x=s.ReadXmlPart(n);x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","must-not-follow.xml"));bytes=OfdXml.Serialize(x);}signed.AddPart(n,bytes);}using var r=Open(signed);Refuse<NotSupportedException>(()=>new OfdAttachmentEditor(r));
    }
    static void Budgets()
    {
        using var s=Source();var e=new OfdAttachmentEditor(s);e.Add(new("a","n"),[1]);Refuse<InvalidDataException>(()=>e.Add(new("a","duplicate"),[2]));using(var good=Open(e.Build())){Exact([1],good.ReadAttachment("a"));Preserved(s,good);}
        var parts=new OfdAttachmentEditor(s,new(MaxParts:s.Parts.Count+1));Refuse<InvalidDataException>(()=>parts.Add(new("b","n"),[1]));using var empty=Open(parts.Build());Preserved(s,empty);Eq(0,empty.GetAttachments().Count);
        var one=new OfdAttachmentEditor(s,new(MaxOperations:1));one.Add(new("a","n"),[]);Refuse<InvalidDataException>(()=>one.Build());
    }
    static void Composition()
    {
        using var s=Source();using var attached=Open(new OfdAttachmentEditor(s).Add(new("a","note"),[1,2,3]).Build());_=PdfExporter.BuildWithOptions(attached,new(EmbedAttachments:true,EmbedCustomTags:true));
        // General page rebinding of passive business XML remains unsupported; callers must explicitly clear declarations first.
        Refuse<NotSupportedException>(()=>new OfdEditor(attached).Reorder([2,1]).Build());
        using var cleared=Open(new OfdCustomTagsEditor(attached).Build([]));using var edited=Open(new OfdEditor(cleared).Reorder([2,1]).RotatePage(1,90).Build());edited.ValidateAllLinks();Exact([1,2,3],edited.ReadAttachment("a"));Eq(0,edited.GetCustomTags().Count);
        var d=new FixedDocumentBuilder(new("blank120"));d.AddPage();using var blank=Open(d.BuildPackage());using var merged=Open(OfdMerger.Build([new(edited),new(blank)]));Eq(3,merged.GetPageCount());merged.ValidateAllLinks();Exact([1,2,3],merged.ReadAttachment("a"));
    }
}
