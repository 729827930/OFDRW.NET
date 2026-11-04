using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.IO.Compression;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class SvgContextTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("SVG requires separate explicit consent for navigation attachments and annotation flattening",Consent),
        ("SVG omitted-context metadata records counts without payload names IDs bytes or active links",Metadata),
        ("SVG context-free default bytes and original options constructor JSON and deconstruction remain compatible",Compatibility),
        ("SVG omission validates navigation hidden attachment locations and rejects unrelated unsupported semantics",Refusals),
        ("SVG omitted standalone attachment content is not decompressed and output failures preserve caller data",ContentAndAtomic),
        ("Chinese SVG context workflow retains exact page paint through templates annotation and edited page scopes",Workflow)
    ];
    static readonly DateOnly Date=new(2026,11,4);static readonly XNamespace S="http://www.w3.org/2000/svg";
    static SvgPageOptions Options()=>new(PixelsPerMillimeter:2,FlattenAnnotations:true){OmitNavigation=true,OmitAttachments=true};
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream(Bytes(p));return OfdReader.Open(s);}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    static void Same(byte[] a,byte[] b)=>Eq(true,a.SequenceEqual(b));
    static void Refuse<T>(Action f)where T:Exception{try{f();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Plain()
    {
        var d=new FixedDocumentBuilder(new("svg-context189",Title:"中文表单",CreationDate:Date),new(10,20,100,80));var font=d.AddEmbeddedFont("Owned OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate("中文模板");t.AddText("中文测试",new(20,75,60,10),font,3,y:5);d.AddPage().UseTemplate(t.Id).AddText("中文表单",new(20,40,60,10),font,4,y:6);d.AddPage().UseTemplate(t.Id).AddText("中文测试",new(20,40,60,10),font,4,y:6);return Open(d.BuildPackage());
    }
    static OfdReader Source()
    {
        using var plain=Plain();var e=new OfdAnnotationEditor(plain,Date);e.AddRectangle(1,new(new(30,55,15,10),new(60,120,30,140),"owned",Date));using var notes=Open(e.Build());using var data=Open(new OfdAttachmentEditor(notes).Add(new("private-id189","private-payload189.dat",Visible:false),Encoding.UTF8.GetBytes("omitted payload189 secret")).Build());var pages=data.GetDocument().Pages;return Open(new OfdNavigationEditor(data).Set(new([new("PrivateBookmark189",new(pages[0].Id,DestinationKind.XYZ,30,40)),new("PrivateEnd189",new(pages[1].Id))],[new("PrivateOutline189",children:[new("PrivateChild189",new(Bookmark:"PrivateBookmark189"))],expanded:false)])).Build());
    }
    static OfdReader Mutate(OfdReader r,Action<string,XDocument> change)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);change(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return Open(b);}
    static OfdReader Strip(OfdReader r)=>Mutate(r,(p,x)=>{if(p==r.GetDocumentPath())foreach(var n in new[]{"Bookmarks","Outlines","Attachments"})x.Root!.Elements(OfdXml.Namespace+n).Remove();});
    static void PaintEqual(byte[] actual,byte[] control)
    {
        var x=XElement.Parse(Encoding.UTF8.GetString(actual));var y=XElement.Parse(Encoding.UTF8.GetString(control));var a=JsonNode.Parse(x.Element(S+"metadata")!.Value)!.AsObject();var b=JsonNode.Parse(y.Element(S+"metadata")!.Value)!.AsObject();a.Remove("OmittedDocumentContext");Eq(true,JsonNode.DeepEquals(a,b));x.Element(S+"metadata")!.Remove();y.Element(S+"metadata")!.Remove();Eq(true,XNode.DeepEquals(x,y));
    }
    static void Consent()
    {
        using var r=Source();Refuse<NotSupportedException>(()=>SvgPageExporter.Build(r,1));Refuse<NotSupportedException>(()=>SvgPageExporter.Build(r,1,new(FlattenAnnotations:true){OmitNavigation=true}));Refuse<NotSupportedException>(()=>SvgPageExporter.Build(r,1,new(FlattenAnnotations:true){OmitAttachments=true}));Refuse<NotSupportedException>(()=>SvgPageExporter.Build(r,1,new(){OmitNavigation=true,OmitAttachments=true}));using var plain=Strip(r);PaintEqual(SvgPageExporter.Build(r,1,Options()),SvgPageExporter.Build(plain,1,new(PixelsPerMillimeter:2,FlattenAnnotations:true)));
    }
    static void Metadata()
    {
        ScopedAndSeparate();
        using var r=Source();var raw=SvgPageExporter.Build(r,1,Options());var text=Encoding.UTF8.GetString(raw);foreach(var secret in new[]{"PrivateBookmark189","PrivateOutline189","private-id189","private-payload189.dat","omitted payload189 secret"})Eq(false,text.Contains(secret,StringComparison.Ordinal));var root=XElement.Parse(text);Eq(0,root.Descendants(S+"a").Count());var m=JsonNode.Parse(root.Element(S+"metadata")!.Value)!["OmittedDocumentContext"]!;Eq(true,m["NavigationOmitted"]!.GetValue<bool>());Eq(2,m["BookmarkCount"]!.GetValue<int>());Eq(2,m["OutlineNodeCount"]!.GetValue<int>());Eq(true,m["AttachmentsOmitted"]!.GetValue<bool>());Eq(1,m["AttachmentEntries"]!.GetValue<int>());Eq(1,m["PayloadReferences"]!.GetValue<int>());
    }
    static void ScopedAndSeparate()
    {
        using var r=Source();using var navOnly=Mutate(r,(p,x)=>{if(p==r.GetDocumentPath())x.Root!.Elements(OfdXml.Namespace+"Attachments").Remove();});_=SvgPageExporter.Build(navOnly,1,Options()with{OmitAttachments=false});using var attachmentOnly=Mutate(r,(p,x)=>{if(p==r.GetDocumentPath()){x.Root!.Elements(OfdXml.Namespace+"Bookmarks").Remove();x.Root!.Elements(OfdXml.Namespace+"Outlines").Remove();}});_=SvgPageExporter.Build(attachmentOnly,1,Options()with{OmitNavigation=false});
        var index=PackagePath.Resolve(PackagePath.Directory(r.GetDocumentPath()),r.GetDocument().Attachments!);using var alias=Mutate(r,(p,x)=>{if(p=="OFD.xml"){var body=new XElement(x.Root!.RequireElement("DocBody"));body.RequireElement("DocInfo").RequireElement("DocID").Value="second-svg189";x.Root!.Add(body);}if(p==r.GetDocumentPath())x.Root!.RequireElement("Attachments").Value=index[(PackagePath.Directory(r.GetDocumentPath()).Length+1)..];if(p==index){var f=x.Descendants(OfdXml.Namespace+"FileLoc").Single();f.Value=r.GetAttachments().Single().PartPath![(PackagePath.Directory(index).Length+1)..];}});var raw=SvgPageExporter.Build(alias,1,Options()with{DocumentIndex=1});var meta=JsonNode.Parse(XElement.Parse(Encoding.UTF8.GetString(raw)).Element(S+"metadata")!.Value)!;Eq(1,meta["DocumentIndex"]!.GetValue<int>());Eq(1,meta["OmittedDocumentContext"]!["AttachmentEntries"]!.GetValue<int>());
    }
    static void Compatibility()
    {
        using var r=Plain();var options=new SvgPageOptions(0,2,false,16*1024*1024);var(d,ppm,flatten,max)=options;Eq(0,d);Eq(2d,ppm);Eq(false,flatten);Eq(16*1024*1024,max);var json=JsonSerializer.Serialize(options);Eq(false,json.Contains("OmitNavigation",StringComparison.Ordinal));Eq(false,json.Contains("OmitAttachments",StringComparison.Ordinal));Same(SvgPageExporter.Build(r,1,options),SvgPageExporter.Build(r,1,options with{OmitNavigation=true,OmitAttachments=true}));
    }
    static void Refusals()
    {
        using var r=Source();using var badNav=Mutate(r,(p,x)=>{if(p==r.GetDocumentPath())x.Descendants(OfdXml.Namespace+"Dest").First().SetAttributeValue("PageID",999999);});Refuse<InvalidDataException>(()=>SvgPageExporter.Build(badNav,1,Options()));var index=PackagePath.Resolve(PackagePath.Directory(r.GetDocumentPath()),r.GetDocument().Attachments!);using var missing=Mutate(r,(p,x)=>{if(p==index)x.Descendants(OfdXml.Namespace+"FileLoc").Single().Value="/missing.bin";});Refuse<FileNotFoundException>(()=>SvgPageExporter.Build(missing,1,Options()));using var tags=Mutate(r,(p,x)=>{if(p==r.GetDocumentPath())x.Root!.Add(OfdXml.Element("CustomTags","/never-read.xml"));});Refuse<NotSupportedException>(()=>SvgPageExporter.Build(tags,1,Options()));using var signed=Mutate(r,(p,x)=>{if(p=="OFD.xml")x.Root!.RequireElement("DocBody").Add(OfdXml.Element("Signatures","never-read"));});Refuse<NotSupportedException>(()=>SvgPageExporter.Build(signed,1,Options()));using var linked=Open(new OfdLinkEditor(r).Set(1,r.GetPage(1).Objects.First().Id!.Value,new(new(r.GetDocument().Pages[0].Id))).Build());Refuse<NotSupportedException>(()=>SvgPageExporter.Build(linked,1,Options()));
    }
    static void ContentAndAtomic()
    {
        using var r=Source();var name=r.GetAttachments().Single().PartPath!;var raw=Bytes(Copy(r));for(var i=0;i<raw.Length-46;i++)if(raw.AsSpan(i,4).SequenceEqual(new byte[]{80,75,1,2})&&raw.AsSpan(i+46,Encoding.UTF8.GetByteCount(name)).SequenceEqual(Encoding.UTF8.GetBytes(name))){raw[i+16]^=1;break;}using var s=new MemoryStream(raw);using var corrupt=OfdReader.Open(s);_=SvgPageExporter.Build(corrupt,1,Options());Refuse<InvalidDataException>(()=>corrupt.ReadAttachment("private-id189"));using var output=new MemoryStream();output.Write([7,8]);output.Position=1;Refuse<InvalidDataException>(()=>SvgPageExporter.Write(r,1,output,Options()with{MaxOutputBytes=1}));Eq(1L,output.Position);Same([7,8],output.ToArray());
    }
    static OfdPackageBuilder Copy(OfdReader r){var b=new OfdPackageBuilder();foreach(var p in r.Parts)b.AddPart(p,r.ReadPart(p));return b;}
    static void Workflow()
    {
        var a=ThirdTests.AssetDirectory;Directory.CreateDirectory(a);using var r=Source();Copy(r).Write(Path.Combine(a,"svg-context.ofd"),overwrite:true);using var control=Strip(r);Copy(control).Write(Path.Combine(a,"svg-context-control.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(a,"svg-context.svg"),SvgPageExporter.Build(r,1,Options()));using var edited=Open(new OfdEditor(r,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build());Copy(edited).Write(Path.Combine(a,"svg-context-edited.ofd"),overwrite:true);using var stripped=Strip(edited);for(var page=1;page<=3;page++)PaintEqual(SvgPageExporter.Build(edited,page,Options()),SvgPageExporter.Build(stripped,page,new(PixelsPerMillimeter:2,FlattenAnnotations:true)));File.WriteAllBytes(Path.Combine(a,"svg-context.pdf"),PdfExporter.Build(r,flattenAnnotations:true,embedAttachments:true));
    }
}
