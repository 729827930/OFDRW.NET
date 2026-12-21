using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class ImageReplacementTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Image replacement isolates declarations sharing a payload and preserves source geometry and parts",Isolation),
        ("Image replacement uses raw scoped resource part not shadowed numeric ID",Scopes),
        ("Image replacement validates full PNG JPEG snapshots and keeps accepted changes after refusal",Inputs),
        ("Image replacement rejects signature permissions alias and ambiguous multimedia fields",Unsafe),
        ("Image replacement charges failed operations decode attempts input and output limits",Budgets),
        ("Chinese shared-image documents remain readable converted rotated and merged",Documents)
    ];
    static void Yes(bool b){if(!b)throw new Exception("Image replacement assertion failed");}
    static void Refuse(Action a){try{a();}catch(Exception e)when(e is ArgumentException or InvalidDataException or NotSupportedException or KeyNotFoundException or IOException){return;}throw new Exception("Expected image replacement refusal");}
    static byte[] Png()=>PngEncoder.EncodeRgba(2,2,[20,160,70,255,240,70,10,180,50,70,220,0,80,20,160,255]);
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);s.Position=0;return OfdReader.Open(s);}
    static OfdReader Source()
    {
        var d=new FixedDocumentBuilder(new("image-replacement231",Title:"中文图片资源更新",CreationDate:new(2026,11,5)),new(0,0,80,60));var font=d.AddEmbeddedFont("OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));var image=d.AddRgbImage(2,2,[240,20,50,240,20,50,240,20,50,240,20,50]);var other=d.AddRgbImage(2,2,[20,20,20,20,20,20,20,20,20,20,20,20]);
        var template=d.AddTemplate();template.AddImage(image,new(5,5,10,10));for(var i=0;i<2;i++){var p=d.AddPage().UseTemplate(template.Id);p.AddText("中文表单",new(20,5,50,10),font,4,y:5);p.AddImage(image,new(10,20,20,20));p.AddImage(other,new(45,20,20,20));}
        using var source=Open(d.BuildPackage());var decl=new OfdImageReplacementEditor(source).GetDeclarations().ToArray();return Mutate(source,(path,x)=>{if(path==decl[1].ResourcePart){var row=x.Descendants(OfdXml.Namespace+"MultiMedia").Single(e=>e.RequireAttribute("ID")==decl[1].Id.ToString());row.Element(OfdXml.Namespace+"MediaFile")!.Value="/"+decl[0].DataPath;}});
    }
    static OfdReader Mutate(OfdReader source,Action<string,XDocument> change,Dictionary<string,byte[]>? extra=null)
    {var p=new OfdPackageBuilder();foreach(var n in source.Parts){var data=source.ReadPart(n);if(n.EndsWith(".xml",StringComparison.Ordinal)){var x=source.ReadXmlPart(n);change(n,x);data=OfdXml.Serialize(x);}p.AddPart(n,data);}if(extra!=null)foreach(var f in extra)p.AddPart(f.Key,f.Value);return Open(p);}
    static void Bind(OfdImageReplacementEditor e,ImageResourceDeclaration d,byte[] bytes)=>e.Replace(d.ResourcePart,d.Id,d.DataPath,bytes);
    static void Isolation()
    {
        using var s=Source();var e=new OfdImageReplacementEditor(s);var d=e.GetDeclarations();Yes(d.Count==2&&d[0].DataPath==d[1].DataPath);var png=Png();Bind(e,d[0],png);using var r=Open(e.Build());
        foreach(var n in s.Parts)if(n!=d[0].ResourcePart)Yes(s.ReadPart(n).SequenceEqual(r.ReadPart(n)));var after=new OfdImageReplacementEditor(r).GetDeclarations();Yes(after[0].Id==d[0].Id&&after[0].DataPath!=after[1].DataPath&&after[1].DataPath==d[1].DataPath);Yes(r.ReadPart(after[0].DataPath).SequenceEqual(png));Yes(r.GetDocument().MaxUnitId==s.GetDocument().MaxUnitId);Yes(e.Changes.Single().Width==2);
        Yes(PageRasterizer.Render(r,1,160,120).Length==160*120*3);Yes(PdfExporter.Build(r).Length>1000);Yes(string.Concat(r.GetPageText(1))=="中文表单");
    }
    static void Scopes()
    {
        using var s=Source();var d=new OfdImageReplacementEditor(s).GetDeclarations()[0];var local=ResourceDocument.Create(media:[new(d.Id,"Image","/"+d.DataPath,"PNG")],baseLocation:".");
        using var shadow=Mutate(s,(n,x)=>{if(n==s.GetPagePath(1))x.Root!.Element(OfdXml.Namespace+"Content")!.AddBeforeSelf(OfdXml.Element("PageRes","/local.xml"));},new(){["local.xml"]=OfdXml.Serialize(local.ToXml())});
        var e=new OfdImageReplacementEditor(shadow);var selected=e.GetDeclarations().Single(x=>x.ResourcePart=="local.xml");Bind(e,selected,Png());using var r=Open(e.Build());Yes(r.GetPageResources(1).Get(d.Id).DataPath!=r.GetPageResources(2).Get(d.Id).DataPath);Yes(s.ReadPart(d.ResourcePart).SequenceEqual(r.ReadPart(d.ResourcePart)));_=PdfExporter.Build(r);
    }
    static void Inputs()
    {
        using var s=Source();var e=new OfdImageReplacementEditor(s);var d=e.GetDeclarations();var bytes=Png();var saved=(byte[])bytes.Clone();Bind(e,d[0],bytes);bytes[0]=0;Refuse(()=>Bind(e,d[0],saved));Refuse(()=>e.Replace(d[1].ResourcePart,d[1].Id,"wrong.png",saved));Refuse(()=>Bind(e,d[1],saved[..^1]));Refuse(()=>Bind(e,d[1],"GIF89a"u8.ToArray()));using(var r=Open(e.Build()))Yes(r.ReadPart(e.Changes[0].DataPath).SequenceEqual(saved));
        var jpg=Ofdrw.Imaging.JpegEncoder.EncodeRgb(2,1,[20,160,70,200,70,10]);Bind(e,d[1],jpg);using var final=Open(e.Build());Yes(e.Changes[1].Format=="JPEG"&&final.ReadPart(e.Changes[1].DataPath).SequenceEqual(jpg));_=PdfExporter.Build(final);
    }
    static void Unsafe()
    {
        using var s=Source();var d=new OfdImageReplacementEditor(s).GetDeclarations()[0];
        using(var signed=Mutate(s,(n,x)=>{if(n=="OFD.xml")x.Root!.Elements().Single().Add(OfdXml.Element("Signatures","never-follow"));}))Refuse(()=>new OfdImageReplacementEditor(signed));
        using(var alias=Mutate(s,(n,x)=>{if(n==s.GetDocumentPath())x.Root!.Add(OfdXml.Element("Attachments","/alias-attachments.xml"));},new(){["alias-attachments.xml"]=OfdXml.Serialize(AttachmentList.ToXml([new("alias","资源.xml","/"+d.ResourcePart)]))}))Refuse(()=>Bind(new(alias),d,Png()));
        using(var restricted=Mutate(s,(n,x)=>{if(n==s.GetDocumentPath())x.Root!.Add(OfdXml.Element("Permissions",OfdXml.Element("Edit",false)));}))Refuse(()=>new OfdImageReplacementEditor(restricted));
        // A hidden/missing declaration reserves its payload path too: replacement must not repair it.
        var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Png())).ToLowerInvariant();var collision=PackagePath.Directory(s.GetDocumentPath())+"/Res/OfdrwNet-Image-"+hash+".png";
        using(var missing=Mutate(s,(n,x)=>{if(n==d.ResourcePart)x.Root!.Element(OfdXml.Namespace+"MultiMedias")!.Add(OfdXml.Element("MultiMedia",new XAttribute("ID",900001),new XAttribute("Type","Image"),new XAttribute("Format","PNG"),OfdXml.Element("MediaFile","/"+collision)));}))
        {var editor=new OfdImageReplacementEditor(missing);Bind(editor,d,Png());using var result=Open(editor.Build());Yes(editor.Changes[0].DataPath!=collision&&!result.Parts.Contains(collision));}
        foreach(var mode in new[]{0,1,2}){using var bad=Mutate(s,(n,x)=>{if(n==d.ResourcePart){var row=x.Descendants(OfdXml.Namespace+"MultiMedia").First();if(mode==0)row.Add(new XElement(row.Element(OfdXml.Namespace+"MediaFile")!));if(mode==1)row.SetAttributeValue("Type","Video");if(mode==2)row.SetAttributeValue("Unexpected","x");}});Refuse(()=>Bind(new(bad),d,Png()));}
    }
    static void Budgets()
    {
        using var s=Source();var d=new OfdImageReplacementEditor(s).GetDeclarations()[0];
        var op=new OfdImageReplacementEditor(s,new(MaxOperations:1));Refuse(()=>op.Replace(d.ResourcePart,d.Id,"wrong",Png()));Refuse(()=>Bind(op,d,Png()));
        var decode=new OfdImageReplacementEditor(s,new(MaxDecodeAttempts:1));Refuse(()=>Bind(decode,d,Png()[..^1]));Refuse(()=>Bind(decode,d,Png()));
        foreach(var l in new[]{new ImageReplacementLimits(MaxImageBytes:1),new ImageReplacementLimits(MaxPixels:1),new ImageReplacementLimits(MaxParts:s.Parts.Count),new ImageReplacementLimits(MaxPackageBytes:s.Parts.Sum(s.GetPartLength))})Refuse(()=>Bind(new(s,l),d,Png()));
        Refuse(()=>new OfdImageReplacementEditor(s,new(MaxInputWork:1)));Refuse(()=>new OfdImageReplacementEditor(s,new(MaxPixels:0)));
        var limited=new OfdImageReplacementEditor(s,new(MaxChanges:1));var ds=limited.GetDeclarations();Bind(limited,ds[0],Png());Refuse(()=>Bind(limited,ds[1],Png()));using var r=Open(limited.Build());Yes(limited.Changes.Count==1&&r.Parts.Count==s.Parts.Count+1);
    }
    static void Documents()
    {
        var dir=Path.Combine(ThirdTests.AssetDirectory,"image-replacement");Directory.CreateDirectory(dir);using var s=Source();var raw=new OfdPackageBuilder();foreach(var p in s.Parts)raw.AddPart(p,s.ReadPart(p));raw.Write(Path.Combine(dir,"source.ofd"),true);var e=new OfdImageReplacementEditor(s);var d=e.GetDeclarations()[0];var png=Png();Bind(e,d,png);var updated=e.Build();updated.Write(Path.Combine(dir,"updated.ofd"),true);File.WriteAllBytes(Path.Combine(dir,"replacement.png"),png);File.WriteAllText(Path.Combine(dir,"binding.json"),JsonSerializer.Serialize(new{d.ResourcePart,Image=d.Id.Value,d.DataPath,Change=e.Changes[0]}));using var r=Open(updated);File.WriteAllBytes(Path.Combine(dir,"updated.pdf"),PdfExporter.Build(r));var edited=new OfdEditor(r,modificationDate:new(2026,11,5)).RotatePage(1,90).Build();edited.Write(Path.Combine(dir,"edited.ofd"),true);using var er=Open(edited);var merged=OfdMerger.Build([new(er,Pages:[1]),new(r,Pages:[2])]);merged.Write(Path.Combine(dir,"merged.ofd"),true);using var mr=Open(merged);File.WriteAllBytes(Path.Combine(dir,"merged.pdf"),PdfExporter.Build(mr));
    }
}
