using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Converter;

internal static class AttachmentMergeTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Explicit attachment merge namespaces preserve colliding IDs metadata and opaque payloads",Collision),
        ("Attachment merge identities scope repeated readers documents empty selections and generated-looking IDs",Scopes),
        ("Attachment merge metadata-only entries aliased payloads and maximum Unicode IDs remain bounded",Metadata),
        ("Attachment merge retains count byte node source and unsupported-action refusals without input mutation",Refusals),
        ("Chinese dossier attachment merge preserves pages PDF embedding and edit round trips",Documents)
    ];
    static void Yes(bool value){if(!value)throw new Exception("Attachment merge assertion failed");}
    static void Same(byte[] a,byte[] b)=>Yes(a.AsSpan().SequenceEqual(b));
    static void Reject(Action f){try{f();}catch(Exception e)when(e is InvalidDataException or NotSupportedException or ArgumentException){return;}throw new Exception("Expected attachment merge refusal");}
    static byte[] Bytes(OfdPackageBuilder b){using var m=new MemoryStream();b.Write(m);return m.ToArray();}
    static OfdReader Open(OfdPackageBuilder b)=>OfdReader.Open(new MemoryStream(Bytes(b),false));
    static OfdPackageBuilder Body(string text="中文表单")
    {
        var d=new FixedDocumentBuilder(new("attachment219",Title:"中文附件合并"));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));
        d.AddPage(new(0,0,60,40)).AddText(text,new(5,5,50,15),font,4);return d.BuildPackage();
    }
    static OfdPackageBuilder Source(string text,byte[] payload,string id="1")
    {using var r=Open(Body(text));return new OfdAttachmentEditor(r).Add(new(id,"../中文附件.txt",Format:"text/plain",CreationDate:"2026-11-05",Visible:false,Usage:"invoice"),payload).Build();}
    static OfdPackageBuilder Change(OfdReader r,Action<string,XDocument> edit)
    {var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(p.EndsWith(".xml",StringComparison.Ordinal)){var x=r.ReadXmlPart(p);edit(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}return b;}
    static void Collision()
    {
        var pa=Source("中文表单1","original ID=1 中文一\0"u8.ToArray());var pb=Source("中文表单2","original ID=1 中文二\0"u8.ToArray());var beforeA=Bytes(pa);var beforeB=Bytes(pb);
        using var a=Open(pa);using var b=Open(pb);Reject(()=>OfdMerger.Build([new(a),new(b)]));
        var result=OfdMerger.BuildWithAttachmentNamespaces([new(a),new(b)]);using var merged=Open(result.Package);
        Yes(result.Attachments.SequenceEqual(new[]{new MergedAttachmentIdentity(0,0,"1","attachment-1-1"),new(1,0,"1","attachment-2-1")}));
        for(var i=0;i<2;i++){var input=i==0?a:b;var row=merged.GetAttachments()[i];Yes(row.Metadata with{Id="1",FileLocation=input.GetAttachments()[0].Metadata.FileLocation}==input.GetAttachments()[0].Metadata);Same(input.ReadAttachment("1"),merged.ReadAttachment(row.Metadata.Id));}
        Same(beforeA,Bytes(pa));Same(beforeB,Bytes(pb));Same(Bytes(result.Package),Bytes(OfdMerger.BuildWithAttachmentNamespaces([new(a),new(b)]).Package));
        Yes(result.Attachments is System.Collections.ObjectModel.ReadOnlyCollection<MergedAttachmentIdentity>);
        using var plain=Open(Body());Same(Bytes(OfdMerger.Build([new(plain)])),Bytes(OfdMerger.BuildWithAttachmentNamespaces([new(plain)]).Package));
        Reject(()=>OfdMerger.BuildWithAttachmentNamespaces([new(a),new(b)],limits:new(MaxParts:1)));
    }
    static void Scopes()
    {
        using var a=Open(Source("中文表单1",[1],"attachment-2-1"));using var b=Open(Source("中文表单2",[2],"attachment-1-1"));
        var r=OfdMerger.BuildWithAttachmentNamespaces([new(a,Pages:[]),new(b),new(a),new(b)]);using var merged=Open(r.Package);Yes(merged.GetPageCount()==3&&r.Attachments.Count==2);Yes(r.Attachments[0].SourceIndex==1&&r.Attachments[1].SourceIndex==2);Same([2],merged.ReadAttachment("attachment-2-1"));Same([1],merged.ReadAttachment("attachment-3-1"));
        // Two document bodies can alias the same package parts yet retain separate identity scopes.
        var multi=Change(a,(p,x)=>{if(p=="OFD.xml"){var body=new XElement(x.Root!.Elements().Single());body.Element(OfdXml.Namespace+"DocInfo")!.Element(OfdXml.Namespace+"DocID")!.Value="other-body";x.Root.Add(body);}});
        using var m=Open(multi);var two=OfdMerger.BuildWithAttachmentNamespaces([new(m,1),new(m,0),new(m,1)]);using var mr=Open(two.Package);Yes(two.Attachments.Count==2&&two.Attachments[0].DocumentIndex==1&&two.Attachments[1].DocumentIndex==0&&mr.GetPageCount()==3);Same(mr.ReadAttachment("attachment-1-1"),mr.ReadAttachment("attachment-2-1"));
    }
    static void Metadata()
    {
        using var a=Open(Source("中文表单",[1,2,3],new string('界',128)));var changed=Change(a,(p,x)=>{if(x.Root!.Name.LocalName=="Attachments"){var original=x.Root.Elements().Single();var alias=new XElement(original);alias.SetAttributeValue("ID","alias");x.Root.Add(alias,new OfdAttachment("metadata","资料说明").ToXml());}});
        using var r=Open(changed);var merged=OfdMerger.BuildWithAttachmentNamespaces([new(r)]);using var output=Open(merged.Package);Yes(merged.Attachments.Count==3&&merged.Attachments[0].OriginalId.Length==128);Yes(output.GetAttachments()[0].PartPath==output.GetAttachments()[1].PartPath&&output.GetAttachments()[2].PartPath==null);
        Reject(()=>output.ReadAttachment("attachment-1-3"));Same([1,2,3],output.ReadAttachment("attachment-1-2"));
        using var extended=Open(Change(r,(p,x)=>{if(p=="OFD.xml")x.Root!.Descendants(OfdXml.Namespace+"DocInfo").Single().Add(OfdXml.Element("Subject","明确来源"));}));
        Reject(()=>OfdMerger.BuildWithAttachmentNamespaces([new(extended)]));var explicitInfo=OfdMerger.BuildWithAttachmentNamespaces([new(extended)],extended.Root.Documents[0].Info);using var er=Open(explicitInfo.Package);Yes(er.Root.Documents[0].Info.Subject=="明确来源"&&er.Root.Documents[0].Info.DocId!=extended.Root.Documents[0].Info.DocId);
    }
    static void Refusals()
    {
        using var a=Open(Source("中文表单",[1]));
        foreach(var limits in new[]{new MergeLimits(MaxSources:1),new(MaxPages:1),new(MaxBinaryBytes:1),new(MaxTotalBytes:100),new(MaxNodes:1)})Reject(()=>OfdMerger.BuildWithAttachmentNamespaces([new(a),new(a)],limits:limits));
        var many=Change(a,(p,x)=>{if(x.Root!.Name.LocalName=="Attachments"){var sample=new XElement(x.Root.Elements().Single());x.Root.RemoveNodes();for(var i=0;i<65;i++){var copy=new XElement(sample);copy.SetAttributeValue("ID",i);x.Root.Add(copy);}}});using var m=Open(many);using var n=Open(many);Reject(()=>OfdMerger.BuildWithAttachmentNamespaces([new(m),new(n)]));
        using var signed=Open(Change(a,(p,x)=>{if(p=="OFD.xml")x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","NEVER-OPEN.xml"));}));Reject(()=>OfdMerger.BuildWithAttachmentNamespaces([new(signed)]));
        using var externalAction=Open(Change(a,(p,x)=>{var owner=x.Descendants(OfdXml.Namespace+"TextObject").FirstOrDefault();owner?.Add(OfdXml.Element("Actions",OfdXml.Element("Action",new XAttribute("Event","CLICK"),OfdXml.Element("GotoA",new XAttribute("AttachID","1")))));}));Reject(()=>OfdMerger.BuildWithAttachmentNamespaces([new(externalAction)]));
        Same([1],a.ReadAttachment("1"));Yes(OfdMerger.BuildWithAttachmentNamespaces([new(a)]).Attachments.Count==1);
    }
    static void Documents()
    {
        var path=Path.Combine(ThirdTests.AssetDirectory,"attachment-merge");Directory.CreateDirectory(path);
        var pa=Source("中文表单1","中文附件一\n"u8.ToArray());var pb=Source("中文表单2","中文附件二\n"u8.ToArray());pa.Write(Path.Combine(path,"a.ofd"),overwrite:true);pb.Write(Path.Combine(path,"b.ofd"),overwrite:true);
        using var a=Open(pa);using var b=Open(pb);var merged=OfdMerger.BuildWithAttachmentNamespaces([new(a),new(b),new(a)]);merged.Package.Write(Path.Combine(path,"merged.ofd"),overwrite:true);using var r=Open(merged.Package);
        for(var page=1;page<=3;page++)Same(PageRasterizer.Render(page==2?b:a,1,120,80),PageRasterizer.Render(r,page,120,80));
        File.WriteAllBytes(Path.Combine(path,"merged.pdf"),PdfExporter.Build(r,embedAttachments:true));Reject(()=>PdfExporter.Build(r));
        var edit=new OfdEditor(r,modificationDate:new(2026,11,5)).DuplicatePage(2,4).Build();edit.Write(Path.Combine(path,"edited.ofd"),overwrite:true);using var e=Open(edit);Yes(e.GetPageCount()==4&&e.GetAttachments().Count==2);foreach(var row in merged.Attachments)Same(r.ReadAttachment(row.OutputId),e.ReadAttachment(row.OutputId));
        File.WriteAllText(Path.Combine(path,"merge.json"),"{\"namespaceAttachments\":true,\"selections\":[{\"source\":1},{\"source\":2},{\"source\":1}]}\n");
    }
}
