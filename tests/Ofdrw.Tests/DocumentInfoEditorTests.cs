using System.Xml.Linq;
using System.Xml;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Packaging;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class DocumentInfoEditorTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Raw DocInfo patches preserve dates identity companions and unsupported missing fonts",Preservation),
        ("DocInfo text and keyword absent empty duplicate whitespace CR Unicode states remain distinct",Values),
        ("DocInfo edits preserve raw resource page and template scopes and exact rendered body",Rendering),
        ("DocInfo edits refuse rewritten root aliases across opaque companion resource and annotation roles",Aliases),
        ("DocInfo malformed unknown duplicate signed restricted structures refuse",Malformed),
        ("DocInfo failures preserve accepted proposals and consume operation and input work quotas",Failures),
        ("DocInfo outputs compose with font binding navigation attachment and page edits",Composition),
        ("Atomic DocInfo patches validate final aggregate independent of property order",AtomicPatch)
    ];
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; got {b}");}
    static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Bytes differ");}
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);s.Position=0;return OfdReader.Open(s);}
    static OfdReader Mutate(OfdReader r,string part,Action<XDocument> f,Dictionary<string,byte[]>? extras=null)
    {var b=new OfdPackageBuilder();foreach(var n in r.Parts){var data=r.ReadPart(n);if(n==part){var x=r.ReadXmlPart(n);f(x);data=OfdXml.Serialize(x);}b.AddPart(n,data);}if(extras!=null)foreach(var(n,v)in extras)b.AddPart(n,v);return Open(b);}
    static OfdReader Source(bool embedded=false)
    {
        var info=new DocumentInfo("metadata-owned",Title:"Original",Author:"old author",Creator:"old creator",CreatorVersion:"1",CreationDate:new(2023,7,12)){Subject="old subject",Keywords=["one","  ","one"],CustomData=[new("same","一"),new("same","二")]};
        var d=new FixedDocumentBuilder(info,new(0,0,120,90));var font=embedded?d.AddEmbeddedFont("Caller",SyntheticFont.Create()):d.AddFont("Caller");
        var a=d.AddPage().AddText("A中",new(10,10,70,12),font,4,y:8);var last=d.AddPage().AddText("B",new(10,10,70,12),font,4,y:8);
        using var plain=Open(d.BuildPackage());using var linked=Open(new OfdLinkEditor(plain).Set(1,plain.GetPage(1).Objects.Single().Id!.Value,new(new(last.Id))).Build());
        using var tagged=Open(new OfdCustomTagsEditor(linked).Build([new CustomTagContent("urn:metadata","<data>中文</data>"u8.ToArray())]));
        using var attached=Open(new OfdAttachmentEditor(tagged).Add(new("opaque","保留.txt"),[0,255,2]).Build());
        return Mutate(attached,"OFD.xml",x=>x.Descendants(OfdXml.Namespace+"CreationDate").Single().Value="2023-7-12");
    }
    static void UnchangedParts(OfdReader a,OfdReader b)
    {Eq(string.Join('|',a.Parts),string.Join('|',b.Parts));foreach(var p in a.Parts.Where(p=>p!="OFD.xml"))Same(a.ReadPart(p),b.ReadPart(p));Eq(a.Root.Documents[0].Info.DocId,b.Root.Documents[0].Info.DocId);Eq("2023-7-12",b.ReadXmlPart("OFD.xml").Descendants(OfdXml.Namespace+"CreationDate").Single().Value);}
    static void Preservation()
    {
        using var s=Source();var e=new OfdDocumentInfoEditor(s).SetText(DocumentInfoTextField.Title,"修改中文 & <title>").SetText(DocumentInfoTextField.Author,null);
        using var r=Open(e.Build());UnchangedParts(s,r);Eq("修改中文 & <title>",r.Root.Documents[0].Info.Title);Eq<string?>(null,r.Root.Documents[0].Info.Author);Eq("old subject",r.Root.Documents[0].Info.Subject);Eq("一",r.Root.Documents[0].Info.GetCustomDataValue("same"));Same([0,255,2],r.ReadAttachment("opaque"));
        Refuse<NotSupportedException>(()=>PdfExporter.BuildWithOptions(r,new(EmbedCustomTags:true,EmbedAttachments:true)));Eq(1,r.GetPageLinks(1).Count);
        using var unchanged=Open(new OfdDocumentInfoEditor(s).Build());foreach(var p in s.Parts)Same(s.ReadPart(p),unchanged.ReadPart(p));
    }
    static void Values()
    {
        using var s=Source();var e=new OfdDocumentInfoEditor(s).SetText(DocumentInfoTextField.Title,"").SetText(DocumentInfoTextField.Abstract,"中文\r\n😀").SetKeywords(["重复","", "  ","重复","\r"]);
        using(var r=Open(e.Build())){Eq("",r.Root.Documents[0].Info.Title);Eq("中文\r\n😀",r.Root.Documents[0].Info.Abstract);Eq("重复||  |重复|\r",string.Join('|',r.Root.Documents[0].Info.Keywords!));UnchangedParts(s,r);}
        var supplied=new[]{"first"};e.SetKeywords(supplied);supplied[0]="mutated";Eq("first",e.Info.Keywords![0]);
        e.SetKeywords([]);using(var r=Open(e.Build()))Eq(0,r.Root.Documents[0].Info.Keywords!.Count);
        e.SetKeywords(null).SetText(DocumentInfoTextField.Title,null);using(var r=Open(e.Build())){Eq<IReadOnlyList<string>?>(null,r.Root.Documents[0].Info.Keywords);Eq<string?>(null,r.Root.Documents[0].Info.Title);}
    }
    static void Rendering()
    {
        using var s=Source(true);using var r=Open(new OfdDocumentInfoEditor(s).SetText(DocumentInfoTextField.Subject,"新主题").SetKeywords(["甲","甲"]).Build());UnchangedParts(s,r);
        Same(PageRasterizer.Render(s,1,240,180),PageRasterizer.Render(r,1,240,180));Eq(string.Join('|',s.GetPageText(1)),string.Join('|',r.GetPageText(1)));Eq(true,PdfExporter.BuildWithOptions(r,new(EmbedCustomTags:true,EmbedAttachments:true)).Length>1000);
    }
    static void Aliases()
    {
        using var s=Source();var dp=s.GetDocumentPath();
        using(var a=Mutate(s,dp,x=>x.Root!.Element(OfdXml.Namespace+"CustomTags")!.Value="/alias.xml",new(){["alias.xml"]=OfdXml.Serialize(new OfdCustomTags([new OfdCustomTag("urn:alias","/OFD.xml")]).ToXml())}))Refuse<NotSupportedException>(()=>new OfdDocumentInfoEditor(a));
        var attachmentIndex=PackagePath.Resolve(PackagePath.Directory(dp),s.GetDocument().Attachments!);
        using(var a=Mutate(s,attachmentIndex,x=>x.Descendants(OfdXml.Namespace+"FileLoc").Single().Value="/OFD.xml"))Refuse<NotSupportedException>(()=>new OfdDocumentInfoEditor(a));
        var rp=s.GetResourcePaths().First(p=>s.ReadXmlPart(p).Descendants(OfdXml.Namespace+"Font").Any());
        foreach(var name in new[]{"FontFile","Profile"})
        {
            using var a=Mutate(s,rp,x=>{if(name=="FontFile")x.Descendants(OfdXml.Namespace+"Font").Single().Add(OfdXml.Element(name,"/OFD.xml"));else x.Root!.Add(OfdXml.Element("ColorSpaces",OfdXml.Element("ColorSpace",new XAttribute("ID",9999),new XAttribute("Type","RGB"),new XAttribute(name,"/OFD.xml"))));});
            Refuse<NotSupportedException>(()=>new OfdDocumentInfoEditor(a));
        }
        using(var a=Mutate(s,dp,x=>x.Root!.Add(OfdXml.Element("Annotations","/OFD.xml"))))Refuse<NotSupportedException>(()=>new OfdDocumentInfoEditor(a));
        var ann=OfdXml.Document(OfdXml.Element("Annotations",OfdXml.Element("Page",new XAttribute("PageID",s.GetDocument().Pages[0].Id),OfdXml.Element("FileLoc","/OFD.xml"))));
        using(var a=Mutate(s,dp,x=>x.Root!.Add(OfdXml.Element("Annotations","/ann.xml")),new(){["ann.xml"]=OfdXml.Serialize(ann)}))Refuse<NotSupportedException>(()=>new OfdDocumentInfoEditor(a));
    }
    static void Malformed()
    {
        using var s=Source();foreach(var name in new[]{"Title","Author","DocID","CreationDate"}){using var a=Mutate(s,"OFD.xml",x=>x.Descendants(OfdXml.Namespace+"DocInfo").Single().Add(new XElement(x.Descendants(OfdXml.Namespace+name).Single())));Refuse<InvalidDataException>(()=>new OfdDocumentInfoEditor(a));}
        foreach(var name in new[]{"Cover","Unknown"}){using var a=Mutate(s,"OFD.xml",x=>x.Descendants(OfdXml.Namespace+"DocInfo").Single().Add(OfdXml.Element(name,"/OFD.xml")));Refuse<NotSupportedException>(()=>new OfdDocumentInfoEditor(a));}
        using(var a=Mutate(s,"OFD.xml",x=>x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","must-not-follow"))))Refuse<NotSupportedException>(()=>new OfdDocumentInfoEditor(a));
        using(var a=Mutate(s,"OFD.xml",x=>x.Descendants(OfdXml.Namespace+"Title").Single().Add(OfdXml.Element("Nested","x"))))Refuse<NotSupportedException>(()=>new OfdDocumentInfoEditor(a));
        using var multiple=Mutate(s,"OFD.xml",x=>{var body=x.Root!.Elements().Single();x.Root.Add(new XElement(body));});
        Refuse<NotSupportedException>(()=>new OfdDocumentInfoEditor(multiple));
        using var restricted=Mutate(s,s.GetDocumentPath(),x=>{var permission=new OfdPermissions(edit:false).ToXml();x.Root!.RequireElement("CommonData").AddAfterSelf(permission);});
        Refuse<NotSupportedException>(()=>new OfdDocumentInfoEditor(restricted));
    }
    static void Failures()
    {
        using var s=Source();var e=new OfdDocumentInfoEditor(s).SetText(DocumentInfoTextField.Title,"accepted");Refuse<XmlException>(()=>e.SetText(DocumentInfoTextField.Title,"\0"));Refuse<InvalidDataException>(()=>e.SetText(DocumentInfoTextField.Author,new string('x',4097)));using(var r=Open(e.Build()))Eq("accepted",r.Root.Documents[0].Info.Title);
        var op=new OfdDocumentInfoEditor(s,new(MaxOperations:2));for(var n=0;n<2;n++)Refuse<ArgumentOutOfRangeException>(()=>op.SetText((DocumentInfoTextField)999,"x"));Refuse<InvalidDataException>(()=>op.Build());
        var rootLength=(int)s.GetPartLength("OFD.xml");Refuse<InvalidDataException>(()=>new OfdDocumentInfoEditor(s,new(MaxRootBytes:rootLength-1)));
        var tight=new OfdDocumentInfoEditor(s,new(MaxRootBytes:rootLength));Refuse<InvalidDataException>(()=>tight.SetText(DocumentInfoTextField.Title,new string('中',4096)));Eq("Original",tight.Info.Title);
        Refuse<ArgumentOutOfRangeException>(()=>new OfdDocumentInfoEditor(s,new(MaxOperations:257)));
        var work=new OfdDocumentInfoEditor(s,new(MaxInputWork:50000));var attempts=0;var limited=false;
        for(var n=0;n<32;n++)try{work.SetText(DocumentInfoTextField.Title,new string('x',4095)+"\0");}catch(XmlException){attempts++;}catch(InvalidDataException){limited=true;break;}
        Eq(true,limited&&attempts>0&&attempts<32);Eq("Original",work.Info.Title);
    }
    static void Composition()
    {
        using var s=Source();using var changed=Open(new OfdDocumentInfoEditor(s).SetText(DocumentInfoTextField.Title,"中文组合").Build());
        var fonts=new OfdFontEmbeddingEditor(changed);foreach(var f in fonts.GetDeclarations())fonts.Embed(f.ResourcePart,f.Id,f.FontName,SyntheticFont.Create());using var embedded=Open(fonts.Build());
        using var cleared=Open(new OfdCustomTagsEditor(embedded).Build([]));using var edited=Open(new OfdEditor(cleared,modificationDate:new(2026,11,3)).Reorder([2,1]).Build());Eq("中文组合",edited.Root.Documents[0].Info.Title);Eq(2,edited.GetPageCount());Same([0,255,2],edited.ReadAttachment("opaque"));
    }
    static void AtomicPatch()
    {
        using var s=Source();using var large=Open(new OfdDocumentInfoEditor(s).SetText(DocumentInfoTextField.Abstract,new string('a',16384)).SetKeywords(Enumerable.Repeat(new string('k',4000),4).ToArray()).Build());
        var title=new string('t',4096);var one=new Dictionary<DocumentInfoTextField,string?>{{DocumentInfoTextField.Title,title},{DocumentInfoTextField.Abstract,null}};var two=one.Reverse().ToDictionary();
        using var a=Open(new OfdDocumentInfoEditor(large).Patch(one).Build());using var b=Open(new OfdDocumentInfoEditor(large).Patch(two).Build());Same(a.ReadPart("OFD.xml"),b.ReadPart("OFD.xml"));Eq(title,a.Root.Documents[0].Info.Title);Eq<string?>(null,a.Root.Documents[0].Info.Abstract);
        var e=new OfdDocumentInfoEditor(s);Refuse<InvalidDataException>(()=>e.Patch(new Dictionary<DocumentInfoTextField,string?>{{DocumentInfoTextField.Title,"must-not-commit"},{DocumentInfoTextField.Abstract,new string('x',16385)}}));Eq("Original",e.Info.Title);
    }
}
