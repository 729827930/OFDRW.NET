using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;
using Ofdrw.Graphics;

internal static class FontEmbeddingTests
{
    internal static readonly (string,Action)[] Cases=[
        ("Explicit font embedding enables real PDF and native drawing without changing body IDs positions or companion bytes",BodyAndCompanions),
        ("Font binding selects exact public document page and template resource identities despite shadowed IDs",ScopedBindings),
        ("Font binding failures retain accepted state and caller font mutation cannot change stored bytes",FailureStateAndCallerSnapshot),
        ("Font resource rewrites reject attachment business schema annotation and hidden binary payload aliases",ResourceAliases),
        ("Font embedding refuses raw duplicate file references and unsupported font children before projection",MalformedResources),
        ("Font admission checks rights flags unsupported appearances standalone format and notdef while allowing CFF1",FontAdmission),
        ("Font binding quotas count failed calls before copy and enforce aggregate output and parts",BudgetsAndFailedWork),
        ("Partial font binding preserves other missing declarations and never replaces existing FontFile",PartialAndExisting),
        ("New font payload names avoid existing missing binary references without implicitly repairing other declarations",MissingPayloadCollision),
        ("Embedded named-font documents compose with page rotation merge and sibling order editing",Composition)
    ];
    private static readonly DateOnly Date=new(2026,11,3);
    private static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    private static void Same(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Bytes differ");}
    private static void Refuse<T>(Action action)where T:Exception{try{action();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    private static OfdReader Open(OfdPackageBuilder package){using var stream=new MemoryStream();package.Write(stream);stream.Position=0;return OfdReader.Open(stream);}
    private static OfdReader Source(bool companions=false)
    {
        var d=new FixedDocumentBuilder(new("font-embedding-unit",Title:"中文字体"),new(0,0,120,90));
        var f=d.AddFont("Caller CJK");var second=d.AddFont("Caller second");var image=d.AddRgbImage(1,1,[10,140,70]);
        var t=d.AddTemplate();t.AddText("A",new(5,5,20,10),f,4,y:6);
        var p=d.AddPage().UseTemplate(t.Id);var last=d.AddPage().AddText("B",new(10,15,20,10),second,4,y:6);
        p.AddBlock(b=>{b.AddText("A中",new(10,20,60,10),f,4,y:6);b.AddText("B",new(10,35,20,10),second,4,y:6);b.AddImage(image,new(80,20,10,10));});
        using var plain=Open(d.BuildPackage());if(!companions)return Open(d.BuildPackage());
        var ann=new OfdAnnotationEditor(plain,Date);ann.AddRectangle(1,new(new(90,60,15,10),new(100,70,30),"owned",Date));
        using var annotated=Open(ann.Build());using var nav=Open(new OfdNavigationEditor(annotated).Set(new([new("last",new(last.Id))],[new("末页",new(Bookmark:"last"))])).Build());
        using var linked=Open(new OfdLinkEditor(nav).Set(1,nav.GetPage(1).TextObjects.First().Id,new(Bookmark:"last")).Build());
        using var attached=Open(new OfdAttachmentEditor(linked).Add(new("proof","保留.txt"),[0,255,3]).Build());
        return Open(new OfdCustomTagsEditor(attached).Build([new CustomTagContent("urn:font-proof",Encoding.UTF8.GetBytes("<data>中文</data>"))]));
    }
    private static OfdReader Mutate(OfdReader source,Action<string,XDocument> change,Dictionary<string,byte[]>? extra=null)
    {
        var p=new OfdPackageBuilder();foreach(var n in source.Parts)
        {var b=source.ReadPart(n);if(n.EndsWith(".xml",StringComparison.Ordinal)){using var s=new MemoryStream(b);var x=OfdXml.Load(s);change(n,x);b=OfdXml.Serialize(x);}p.AddPart(n,b);}
        if(extra!=null)foreach(var e in extra)p.AddPart(e.Key,e.Value);return Open(p);
    }
    private static string FontPart(OfdReader source)=>source.GetResourcePaths().Single(p=>source.ReadXmlPart(p).Root!.Element(OfdXml.Namespace+"Fonts")?.Elements(OfdXml.Namespace+"Font").Any()==true);
    private static FontEmbeddingDeclaration[] Missing(OfdFontEmbeddingEditor e)=>e.GetDeclarations().Where(f=>f.DataPath==null).ToArray();
    private static void BindAll(OfdFontEmbeddingEditor e,byte[] font)
    {foreach(var f in Missing(e))e.Embed(f.ResourcePart,f.Id,f.FontName,font);}
    private static void Unrelated(OfdReader a,OfdReader b,HashSet<string> changed)
    {foreach(var n in a.Parts)if(!changed.Contains(n))Same(a.ReadPart(n),b.ReadPart(n));Eq(a.GetDocument().MaxUnitId,b.GetDocument().MaxUnitId);Eq(a.GetDocument().Pages[0].Id,b.GetDocument().Pages[0].Id);}
    private static void BodyAndCompanions()
    {
        using var s=Source(true);Refuse<NotSupportedException>(()=>PdfExporter.Build(s,flattenAnnotations:true));Refuse<NotSupportedException>(()=>PageRasterizer.Render(s,1,240,180));
        var e=new OfdFontEmbeddingEditor(s);var before=e.GetDeclarations();BindAll(e,SyntheticFont.Create());using var r=Open(e.Build());
        Eq(2,e.Changes.Count);Eq(1,e.Changes.Select(c=>c.DataPath).Distinct().Count());Unrelated(s,r,e.Changes.Select(c=>c.ResourcePart).ToHashSet());
        Same(SyntheticFont.Create(),r.ReadPart(e.Changes[0].DataPath));Eq(string.Concat(s.GetPageText(1)),string.Concat(r.GetPageText(1)));
        Eq(true,PdfExporter.BuildWithOptions(r,new(FlattenAnnotations:true,EmbedAttachments:true,EmbedCustomTags:true)).Length>1000);
        Eq(240*180*3,PageRasterizer.Render(r,1,240,180).Length);Same([0,255,3],r.ReadAttachment("proof"));Eq(1,r.GetPageAnnotationAppearances(1).Count);Eq(1,r.GetPageLinks(1).Count);
        Eq(2,new OfdFontEmbeddingEditor(r).GetDeclarations().Count(f=>f.DataPath!=null));Eq(true,before.All(f=>f.DataPath==null));
    }
    private static void ScopedBindings()
    {
        using var source=Source();var original=FontPart(source);
        static byte[] Res(string name)=>OfdXml.Serialize(ResourceDocument.Create([new(new(1),name)],baseLocation:".").ToXml());
        using var s=Mutate(source,(n,x)=>
        {
            if(n==source.GetDocumentPath())x.Root!.Element(OfdXml.Namespace+"CommonData")!.AddFirst(OfdXml.Element("PublicRes","/public-fonts.xml"));
            if(n==source.GetPagePath(1))x.Root!.Element(OfdXml.Namespace+"Content")!.AddBeforeSelf(OfdXml.Element("PageRes","/page-fonts.xml"));
            if(n==source.GetTemplatePath(source.GetDocument().Templates.Single().Id))x.Root!.Element(OfdXml.Namespace+"Content")!.AddBeforeSelf(OfdXml.Element("PageRes","/template-fonts.xml"));
        },new(){["public-fonts.xml"]=Res("Public"),["page-fonts.xml"]=Res("Page"),["template-fonts.xml"]=Res("Template")});
        var e=new OfdFontEmbeddingEditor(s);e.Embed("public-fonts.xml",new(1),"Public",SyntheticFont.Create());using(var partial=Open(e.Build()))
        {Same(s.ReadPart(original),partial.ReadPart(original));Eq(null,partial.GetPageResources(1).Get(new(1)).DataPath);Refuse<NotSupportedException>(()=>PdfExporter.Build(partial));}
        foreach(var f in Missing(e))e.Embed(f.ResourcePart,f.Id,f.FontName,SyntheticFont.Create());
        using var r=Open(e.Build());Eq(5,e.Changes.Count);Eq(1,e.Changes.Select(v=>v.DataPath).Distinct().Count());
        Eq("Page",r.GetPageResources(1).GetFont(new(1)).FontName);Eq("Caller CJK",r.GetResources().GetFont(new(1)).FontName);Eq(true,PdfExporter.Build(r).Length>1000);
    }
    private static void FailureStateAndCallerSnapshot()
    {
        using var s=Source();var e=new OfdFontEmbeddingEditor(s);var f=Missing(e);var bytes=SyntheticFont.Create();var copy=(byte[])bytes.Clone();
        e.Embed(f[0].ResourcePart,f[0].Id,f[0].FontName,bytes);Array.Fill(bytes,(byte)0);using var first=Open(e.Build());
        Refuse<ArgumentException>(()=>e.Embed(f[1].ResourcePart,f[1].Id,"wrong",copy));
        Refuse<InvalidDataException>(()=>e.Embed(f[0].ResourcePart,f[0].Id,f[0].FontName,copy));
        Refuse<KeyNotFoundException>(()=>e.Embed("missing.xml",new(1),"Caller CJK",copy));
        Refuse<ArgumentException>(()=>e.Embed("/"+f[1].ResourcePart,f[1].Id,f[1].FontName,copy));
        Refuse<InvalidDataException>(()=>e.Embed(f[1].ResourcePart,f[1].Id,f[1].FontName,[1,2,3]));
        using var repeated=Open(e.Build());foreach(var n in first.Parts)Same(first.ReadPart(n),repeated.ReadPart(n));Same(copy,repeated.ReadPart(e.Changes.Single().DataPath));
    }
    private static void ResourceAliases()
    {
        using var source=Source();var part=FontPart(source);
        foreach(var role in new[]{"attachment","business","schema","font","image","icc","annotation"})
        {
            var extra=new Dictionary<string,byte[]>();
            if(role=="attachment")extra["alias-attachments.xml"]=OfdXml.Serialize(AttachmentList.ToXml([new("alias","资源.xml","/"+part)]));
            if(role is"business"or"schema")extra["alias-tags.xml"]=OfdXml.Serialize(new OfdCustomTags([new OfdCustomTag("urn:alias",role=="business"?"/"+part:"/data.xml",schemaLocation:role=="schema"?"/"+part:null)]).ToXml());
            if(role=="schema")extra["data.xml"]=Encoding.UTF8.GetBytes("<data/>");
            if(role=="annotation")extra["alias-annots.xml"]=OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Annotations",OfdXml.Element("Page",new XAttribute("PageID",source.GetDocument().Pages[0].Id),OfdXml.Element("FileLoc","/"+part)))));
            if(role is"font"or"image"or"icc")
            {
                var row=role switch
                {"font"=>OfdXml.Element("Fonts",OfdXml.Element("Font",new XAttribute("ID",900001),new XAttribute("FontName","unused"),OfdXml.Element("FontFile","/"+part))),
                 "image"=>OfdXml.Element("MultiMedias",OfdXml.Element("MultiMedia",new XAttribute("ID",900001),new XAttribute("Type","Image"),OfdXml.Element("MediaFile","/"+part))),
                 _=>OfdXml.Element("ColorSpaces",OfdXml.Element("ColorSpace",new XAttribute("ID",900001),new XAttribute("Type","RGB"),new XAttribute("Profile","/"+part)))};
                extra["alias-res.xml"]=OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Res",row)));
            }
            using var bad=Mutate(source,(n,x)=>
            {
                if(n!=source.GetDocumentPath())return;
                if(role=="attachment")x.Root!.Add(OfdXml.Element("Attachments","/alias-attachments.xml"));
                else if(role is"business"or"schema")x.Root!.Add(OfdXml.Element("CustomTags","/alias-tags.xml"));
                else if(role=="annotation")x.Root!.Add(OfdXml.Element("Annotations","/alias-annots.xml"));
                else {x.Root!.Element(OfdXml.Namespace+"CommonData")!.AddFirst(OfdXml.Element("PublicRes","/alias-res.xml"));x.Root.Element(OfdXml.Namespace+"CommonData")!.Element(OfdXml.Namespace+"MaxUnitID")!.Value="900001";}
            },extra);
            var e=new OfdFontEmbeddingEditor(bad);Refuse<NotSupportedException>(()=>e.Embed(part,new(1),"Caller CJK",SyntheticFont.Create()));
        }
    }
    private static void MalformedResources()
    {
        using var source=Source();var p=FontPart(source);
        using(var bad=Mutate(source,(n,x)=>{if(n==p)x.Descendants(OfdXml.Namespace+"Font").First().Add(OfdXml.Element("FontFile","/one.ttf"),OfdXml.Element("FontFile","/two.ttf"));}))Refuse<InvalidDataException>(()=>new OfdFontEmbeddingEditor(bad));
        using(var bad=Mutate(source,(n,x)=>{if(n==p)x.Descendants(OfdXml.Namespace+"Font").First().Add(OfdXml.Element("Opaque","unsupported"));}))Refuse<NotSupportedException>(()=>new OfdFontEmbeddingEditor(bad).Embed(p,new(1),"Caller CJK",SyntheticFont.Create()));
        using(var bad=Mutate(source,(n,x)=>{if(n==p)x.Descendants(OfdXml.Namespace+"Font").First().SetAttributeValue("FontFile","/not-a-standard-attribute.ttf");}))Refuse<NotSupportedException>(()=>new OfdFontEmbeddingEditor(bad).Embed(p,new(1),"Caller CJK",SyntheticFont.Create()));
        using(var signed=Mutate(source,(n,x)=>{if(n=="OFD.xml")x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","must-not-follow"));}))Refuse<NotSupportedException>(()=>new OfdFontEmbeddingEditor(signed));
        using(var restricted=Mutate(source,(n,x)=>{if(n==source.GetDocumentPath())x.Root!.Element(OfdXml.Namespace+"Pages")!.AddBeforeSelf(OfdXml.Element("Permissions",OfdXml.Element("Edit",false)));}))Refuse<NotSupportedException>(()=>new OfdFontEmbeddingEditor(restricted));
    }
    private static void FontAdmission()
    {
        using var source=Source();var part=FontPart(source);
        foreach(var flags in new ushort[]{2,0x200})Refuse<NotSupportedException>(()=>new OfdFontEmbeddingEditor(source).Embed(part,new(1),"Caller CJK",SyntheticFont.Create(embeddingFlags:flags)));
        foreach(var tag in new[]{"gvar","CFF2","COLR","SVG "})
        {
            var b=SyntheticFont.Create();for(var i=0;i<System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(4));i++)if(Encoding.ASCII.GetString(b,12+i*16,4)=="post")Encoding.ASCII.GetBytes(tag).CopyTo(b,12+i*16);
            Refuse<NotSupportedException>(()=>new OfdFontEmbeddingEditor(source).Embed(part,new(1),"Caller CJK",b));
        }
        var broken=SyntheticFont.Create();SyntheticFont.Put32(broken,SyntheticFont.TableOffset(broken,"loca"),uint.MaxValue);Refuse<InvalidDataException>(()=>new OfdFontEmbeddingEditor(source).Embed(part,new(1),"Caller CJK",broken));
        var collection=new byte[16];"ttcf"u8.CopyTo(collection);Refuse<NotSupportedException>(()=>new OfdFontEmbeddingEditor(source).Embed(part,new(1),"Caller CJK",collection));
        var cff=FourthTests.CjkBytes;var e=new OfdFontEmbeddingEditor(source);BindAll(e,cff);using var r=Open(e.Build());Eq("CFF1",e.Changes[0].OutlineKind);Eq(true,PdfExporter.Build(r).Length>1000);
        var noSubset=new OfdFontEmbeddingEditor(source);noSubset.Embed(part,new(1),"Caller CJK",SyntheticFont.Create(embeddingFlags:0x100));using var exact=Open(noSubset.Build());Same(SyntheticFont.Create(embeddingFlags:0x100),exact.ReadPart(noSubset.Changes[0].DataPath));
    }
    private static void BudgetsAndFailedWork()
    {
        using var s=Source();var part=FontPart(s);var b=SyntheticFont.Create();var other=SyntheticFont.Create(trailingMetrics:true);
        var low=new OfdFontEmbeddingEditor(s,new(MaxTotalFontBytes:b.Length+other.Length-1));low.Embed(part,new(1),"Caller CJK",b);
        Refuse<InvalidDataException>(()=>low.Embed(part,new(2),"Caller second",other));using(var r=Open(low.Build()))Eq(1,low.Changes.Count);
        var size=s.Parts.Sum(s.GetPartLength);var package=new OfdFontEmbeddingEditor(s,new(MaxPackageBytes:size+b.Length/2));Refuse<InvalidDataException>(()=>package.Embed(part,new(1),"Caller CJK",b));Eq(0,package.Changes.Count);
        var parts=new OfdFontEmbeddingEditor(s,new(MaxParts:s.Parts.Count));Refuse<InvalidDataException>(()=>parts.Embed(part,new(1),"Caller CJK",b));Eq(0,parts.Changes.Count);
        var operations=new OfdFontEmbeddingEditor(s,new(MaxOperations:2));for(var i=0;i<2;i++)Refuse<ArgumentException>(()=>operations.Embed(part,new(1),"wrong",b));Refuse<InvalidDataException>(()=>operations.Build());
        var work=new OfdFontEmbeddingEditor(s,new(MaxInputWork:50000));var bad=new byte[4096];var refused=0;var limited=false;
        for(var i=0;i<128;i++)try{work.Embed(part,new(1),"Caller CJK",bad);}catch(Exception e)when(e is InvalidDataException or NotSupportedException){if(e.Message.Contains("input-work",StringComparison.Ordinal)){limited=true;break;}refused++;}
        Eq(true,limited);Eq(true,refused>0&&refused<128);Eq(0,work.Changes.Count);
        var resBytes=s.GetResourcePaths().Sum(s.GetPartLength);
        var exactOldCost=size+resBytes+3L*b.Length+2*s.GetPartLength(part);
        var edge=new OfdFontEmbeddingEditor(s,new(MaxInputWork:exactOldCost));
        Refuse<InvalidDataException>(()=>edge.Embed(part,new(1),"Caller CJK",b));Eq(0,edge.Changes.Count);
        Refuse<ArgumentOutOfRangeException>(()=>new OfdFontEmbeddingEditor(s,new(MaxBindings:33)));
    }
    private static void PartialAndExisting()
    {
        using var source=Source();var e=new OfdFontEmbeddingEditor(source);var p=FontPart(source);e.Embed(p,new(1),"Caller CJK",SyntheticFont.Create());using var partial=Open(e.Build());
        Eq(1,new OfdFontEmbeddingEditor(partial).GetDeclarations().Count(f=>f.DataPath==null));Refuse<NotSupportedException>(()=>PdfExporter.Build(partial));
        Refuse<NotSupportedException>(()=>new OfdFontEmbeddingEditor(partial).Embed(p,new(1),"Caller CJK",SyntheticFont.Create()));
        var follow=new OfdFontEmbeddingEditor(partial);follow.Embed(p,new(2),"Caller second",SyntheticFont.Create());using var complete=Open(follow.Build());Eq(true,PdfExporter.Build(complete).Length>1000);
    }
    private static void Composition()
    {
        using var s=Source(true);var e=new OfdFontEmbeddingEditor(s);BindAll(e,SyntheticFont.Create());using var embedded=Open(e.Build());
        using var cleared=Open(new OfdCustomTagsEditor(embedded).Build([]));using var rotated=Open(new OfdEditor(cleared,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build());Eq(3,rotated.GetPageCount());rotated.ValidateAllLinks();Eq(true,PdfExporter.BuildWithOptions(rotated,new(FlattenAnnotations:true,EmbedAttachments:true)).Length>1000);
        var order=new OfdObjectOrderEditor(embedded);var group=order.GetContainers(1).Single(c=>c.Kind=="PageBlock");using var ordered=Open(order.Reorder(1,group.Id,group.Children.Reverse().ToArray()).Build());Same([0,255,3],ordered.ReadAttachment("proof"));
        using var merged=Open(OfdMerger.Build([new(cleared),new(cleared,Pages:[2])]));Eq(3,merged.GetPageCount());Eq(true,PdfExporter.BuildWithOptions(merged,new(FlattenAnnotations:true,EmbedAttachments:true)).Length>1000);
    }
    private static void MissingPayloadCollision()
    {
        using var source=Source();var part=FontPart(source);var font=SyntheticFont.Create();
        var missing="Doc_0/Res/OfdrwNet-Font-"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(font)).ToLowerInvariant()+".ttf";
        using var s=Mutate(source,(n,x)=>{if(n==part)x.Descendants(OfdXml.Namespace+"Font").Single(e=>e.RequireAttribute("ID")=="2").Add(OfdXml.Element("FontFile","/"+missing));});
        var e=new OfdFontEmbeddingEditor(s);e.Embed(part,new(1),"Caller CJK",font);using var r=Open(e.Build());
        Eq(true,e.Changes.Single().DataPath!=missing);Eq(false,r.Parts.Contains(missing));
        Eq(missing,r.GetResources().Get(new(2)).DataPath);Refuse<FileNotFoundException>(()=>r.GetResources().ReadFontData(new(2)));
        Same(font,r.GetResources().ReadFontData(new(1)));
    }
}
