using System.Xml.Linq;
using System.Security.Cryptography;
using System.Buffers.Binary;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Graphics;
using Ofdrw.Packaging;
using Ofdrw.Converter;

internal static class TwentySecondTests
{
    public static readonly(string Name,Action Run)[] Cases=
    [
        ("image Watermark model maps asymmetric UV quarters and rejects transformed millimetre clips",Model),
        ("mixed annotation full APIs preserve order while Path only APIs reject without filtering",Mixed),
        ("image editor snapshots bytes deduplicates staged assets and preserves body and original resource bytes",Snapshot),
        ("image annotation geometry asset update move remove date and ReadOnly are explicit",Edit),
        ("image annotation quarter turns preserve actual nearest pixel colors alpha and orientation",Rotate),
        ("source physical viewport clips translated image annotations without clamping full bounds",Clip),
        ("image annotation document resources remain independent of page shadows and rebind across merge",Merge),
        ("hidden corrupt PNG and wrong declaration cache aliases reject on every annotation reference",Malformed),
        ("reader PNG image budgets apply before decode across distinct parts and hidden records",DecodeBudget),
        ("image producer metadata resource part node byte and coordinate failures leave no semantic output mutation",Atomic),
        ("shared PNG decoder compatibility and caller remaining pixel bounds retain original RGBA bytes",Decoder),
        ("owned CJK mixed image and rectangle annotation workflows emit actual OFD PDF PNG fixtures",Fixtures)
    ];
    private static readonly DateOnly Date=new(2026,10,28);
    internal static byte[] Pattern()=>PngEncoder.EncodeRgba(2,3,[255,0,0,255,0,255,0,128, 0,0,255,64,255,255,0,255, 255,0,255,0,0,255,255,192]);
    private static ImageAnnotationDefinition Def(string remark="owned PNG watermark")=>new(new(10,20,24,36),160,"OFDRW.NET contributors",new(2020,2,3),remark,ReadOnly:false);
    private static byte[] Bytes(OfdPackageBuilder b){using var s=new MemoryStream();b.Write(s);return s.ToArray();}
    private static OfdReader Open(OfdPackageBuilder b){using var s=new MemoryStream(Bytes(b));return OfdReader.Open(s);}
    private static OfdReader Blank(){var d=new FixedDocumentBuilder(new("0b24a6badfff433b9cc2f9fbed573621",Title:"Owned image annotation controls",CreationDate:new(2020,1,2)),new(0,0,100,80));d.AddPage();d.AddPage(new(20,30,100,80));return Open(d.BuildPackage());}
    private static OfdReader Images(bool mixed=false)
    {using var source=Blank();var e=new OfdAnnotationEditor(source,Date);if(mixed)e.AddRectangle(1,new(new(4,4,12,6),new(30,70,110,128),"author",Date,"rectangle",ReadOnly:false));e.AddImage(1,Def(),Pattern());e.AddImage(2,Def("page2")with{Boundary=new(30,50,24,36)},Pattern());return Open(e.Build());}
    private static OfdReader Mutate(OfdReader r,Action<string,XDocument> mutate,Dictionary<string,byte[]>? extra=null)
    {
        var b=new OfdPackageBuilder();var xml=r.GetDefinitionParts().Concat(r.GetAnnotationAppearances().Select(p=>p.PartPath)).Append("OFD.xml").ToHashSet();if(r.GetDocument().Annotations is{}idx)xml.Add(PackagePath.Resolve(PackagePath.Directory(r.GetDocumentPath()),idx));
        foreach(var p in r.Parts){if(extra?.TryGetValue(p,out var bytes)==true)b.AddPart(p,bytes);else if(xml.Contains(p)){var x=r.ReadXmlPart(p);mutate(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}if(extra!=null)foreach(var pair in extra.Where(v=>!r.Parts.Contains(v.Key)))b.AddPart(pair.Key,pair.Value);return Open(b);
    }
    private static ImageAnnotation Note(OfdReader r,int page=1)=>r.GetPageAnnotationAppearances(page).OfType<ImageAnnotation>().Single();
    private static void Model()
    {
        foreach(var rotation in new[]{0,90,180,270}){var a=ImageAnnotation.Create(new(100),new(101),new(102),Def()with{Rotation=rotation,Viewport=new(12,24,10,12)});var parsed=ImageAnnotation.Parse(a.ToXml());Equal(a.Image,parsed.Image);var copy=a.ToXml();copy.RequireElement("Appearance").SetAttributeValue("Boundary","0 0 1 1");Equal(new Box(10,20,24,36),a.Boundary);var bad=a.ToXml();bad.Descendants(OfdXml.Namespace+"Clips").Single().SetAttributeValue("TransFlag",true);Throws<NotSupportedException>(()=>ImageAnnotation.Parse(bad));}
        Throws<NotSupportedException>(()=>ImageAnnotation.Create(new(1),new(2),new(3),Def()with{Rotation=45}));Throws<InvalidDataException>(()=>ImageAnnotation.Create(new(1),new(2),new(3),Def()with{Boundary=new(10,20,1e-16,3)}));
    }
    private static void Mixed()
    {using var r=Images(true);var full=r.GetAnnotationAppearances();Equal(2,full.Count);Equal("Path,Watermark",string.Join(',',full[0].Annotations.Select(a=>a.AnnotationType)));Throws<NotSupportedException>(()=>r.GetAnnotations());Throws<NotSupportedException>(()=>r.GetPageAnnotations(1));Equal(2,r.GetPageAnnotationAppearances(1).Count);Equal(true,ReferenceEquals(full,r.GetAnnotationAppearances()));Equal(1,r.GetDrawingSequence(1).Count(s=>s.IsAnnotation&&s.Layer.Objects[0].Kind=="ImageObject"));}
    private static void Snapshot()
    {
        using var source=Blank();var e=new OfdAnnotationEditor(source,Date);var data=Pattern();var a=e.AddImage(1,Def("first"),data);e.AddImage(1,Def("second"),data);Array.Fill(data,(byte)0);using var r=Open(e.Build());var notes=r.GetPageAnnotationAppearances(1).Cast<ImageAnnotation>().ToArray();Equal(notes[0].ResourceId,notes[1].ResourceId);Equal(a,notes[0].Id);Equal(1,r.GetResources().Resources.Count(x=>x.Descriptor.Kind==ResourceKind.MultiMedia));Exact(Pattern(),r.GetResources().ReadImageData(notes[0].ResourceId));foreach(var p in source.Parts.Where(p=>p!="OFD.xml"&&p!=source.GetDocumentPath()))Exact(source.ReadPart(p),r.ReadPart(p));Equal(true,a.Value>source.GetDefinitionIds().Max(i=>i.Value));
    }
    private static void Edit()
    {
        using var r=Images();var n=Note(r);var e=new OfdAnnotationEditor(r,Date);e.UpdateImage(1,n.Id,n.Image with{Boundary=new(12,22,30,24),Rotation=90,Alpha=128,Remark="updated"}).Move(1,n.Id,2);using var moved=Open(e.Build());var current=moved.GetPageAnnotationAppearances(2).OfType<ImageAnnotation>().Single(a=>a.Id==n.Id);Equal(n.ResourceId,current.ResourceId);Equal(Date,current.Metadata.LastModificationDate);Equal(90,current.Image.Rotation);Equal("updated",current.Metadata.Remark!);e.Remove(2,n.Id);using var removed=Open(e.Build());Equal(1,removed.GetAnnotationAppearances().Sum(p=>p.Annotations.Count));
        using var locked=Open(new OfdAnnotationEditor(r,Date).UpdateImage(1,n.Id,n.Image with{ReadOnly=true}).Build());var editor=new OfdAnnotationEditor(locked,Date);Throws<NotSupportedException>(()=>editor.Remove(1,n.Id));Throws<NotSupportedException>(()=>editor.Move(1,n.Id,2));Throws<NotSupportedException>(()=>editor.UpdateImage(1,n.Id,n.Image));Throws<NotSupportedException>(()=>new OfdAnnotationEditor(r,Date).UpdateRectangle(1,n.Id,new(new(1,1,2,2),new(0,0,0),"author",Date)));
    }
    private static void Rotate()
    {
        using var r=Images();var source=PageRasterizer.Render(r,1,400,320);
        foreach(var degrees in new[]{90,180,270})
        {
            using var o=Open(new OfdEditor(r,modificationDate:Date).RotatePage(1,degrees).Build());Equal(degrees,Note(o).Image.Rotation);var w=degrees==180?400:320;var h=degrees==180?320:400;var output=PageRasterizer.Render(o,1,w,h);
            for(var y=0;y<320;y++)for(var x=0;x<400;x++){var xx=degrees==90?319-y:degrees==180?399-x:y;var yy=degrees==90?x:degrees==180?319-y:399-x;for(var c=0;c<3;c++)Equal(source[(y*400+x)*3+c],output[(yy*w+xx)*3+c]);}
        }
    }
    private static void Clip()
    {
        using var blank=Blank();var add=new OfdAnnotationEditor(blank,Date);add.AddImage(1,Def()with{Boundary=new(96,20,24,36)},Pattern());using var source=Open(add.Build());var e=new OfdEditor(blank,modificationDate:Date);Throws<NotSupportedException>(()=>e.OverlayPage(1,source,1,dx:-20));using var result=Open(e.OverlayPage(1,source,1,dx:-20,annotationLayers:true).Build());Equal(new Box(76,20,24,36),Note(result).Boundary);Equal(new Box(-20,0,100,80),Note(result).Viewport!.Value);var p=PageRasterizer.Render(result,1,400,320);Exact([255,255,255],p.AsSpan((100*400+340)*3,3).ToArray());Equal(true,p.AsSpan((100*400+310)*3,3).ToArray().Any(v=>v!=255));
    }
    private static void Merge()
    {
        using var a=Images(true);var media=Note(a).ResourceId;
        var descriptor=OfdXml.Element("MultiMedia",new XAttribute("ID",media),new XAttribute("Type","Image"),new XAttribute("Format","GIF"),OfdXml.Element("MediaFile","/unread.bin"));
        var shadowBytes=OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Res",OfdXml.Element("MultiMedias",descriptor))));
        using var shadow=Mutate(a,(p,x)=>{if(p==a.GetPagePath(1))x.Root!.AddFirst(OfdXml.Element("PageRes","/shadow.xml"));},new(){["shadow.xml"]=shadowBytes,["unread.bin"]=[1,2,3]});Equal(2,shadow.GetAnnotationImageInfo(media).Width);
        using var b=Images();using var output=Open(OfdMerger.Build([new(shadow,Pages:[2,1,1]),new(b)]));Equal(5,output.GetPageCount());Equal(7,output.GetAnnotationAppearances().Sum(p=>p.Annotations.Count));var ids=output.GetDefinitionIds();foreach(var note in output.GetAnnotationAppearances().SelectMany(p=>p.Annotations)){Equal(true,ids.Add(note.Id));Equal(true,ids.Add(note.GraphicId));if(note is ImageAnnotation i)Exact(Pattern(),output.GetResources().ReadImageData(i.ResourceId));}Equal(ids.Max(i=>i.Value),output.GetDocument().MaxUnitId);
    }
    private static void Malformed()
    {
        using var r=Images();var note=Note(r);var info=r.GetAnnotationImageInfo(note.ResourceId);var corrupt=Pattern();var at=8;while(System.Text.Encoding.ASCII.GetString(corrupt,at+4,4)!="IDAT")at+=12+(int)BinaryPrimitives.ReadUInt32BigEndian(corrupt.AsSpan(at));var count=(int)BinaryPrimitives.ReadUInt32BigEndian(corrupt.AsSpan(at));corrupt[at+8]=0;FixCrc(corrupt,at,count);
        using var hidden=Mutate(r,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot")foreach(var a in x.Root.Elements()){a.SetAttributeValue("Visible",false);a.RequireElement("Appearance").RequireElement("ImageObject").SetAttributeValue("Alpha",0);}},new(){[info.PartPath]=corrupt});Throws<InvalidDataException>(()=>hidden.GetAnnotationAppearances());Throws<InvalidDataException>(()=>OfdMerger.Build([new(hidden,Pages:[2])]));
        var res=r.GetResources().Get(note.ResourceId).DescriptorPath;using var bad=Mutate(r,(p,x)=>{if(p==res){var copy=new XElement(x.Root!.RequireElement("MultiMedias").Elements().Single());copy.SetAttributeValue("ID",9000);copy.SetAttributeValue("Format","GIF");x.Root!.RequireElement("MultiMedias").Add(copy);}if(p==r.GetAnnotationAppearances()[1].PartPath)x.Root!.Descendants(OfdXml.Namespace+"ImageObject").Single().SetAttributeValue("ResourceID",9000);});Throws<NotSupportedException>(()=>bad.GetAnnotationAppearances());
    }
    private static void DecodeBudget()
    {
        var large=PngEncoder.EncodeRgb(2048,2048,new byte[2048*2048*3]);using var r=Images();var n=Note(r);var path=r.GetResources().Get(n.ResourceId).DescriptorPath;var extra=new Dictionary<string,byte[]>{["big1.png"]=large,["big2.png"]=large,["tiny3.png"]=Pattern()};using var input=Mutate(r,(p,x)=>{if(p==path){var list=x.Root!.RequireElement("MultiMedias");list.RemoveNodes();for(var i=1;i<=3;i++)list.Add(OfdXml.Element("MultiMedia",new XAttribute("ID",10000+i),new XAttribute("Type","Image"),new XAttribute("Format","PNG"),OfdXml.Element("MediaFile",i<3?"/big"+i+".png":"/tiny3.png")));}if(p==r.GetAnnotationAppearances()[0].PartPath){x.Root!.RemoveNodes();for(var i=1;i<=3;i++)x.Root.Add(ImageAnnotation.Create(new((uint)(11000+i*2)),new((uint)(11001+i*2)),new((uint)(10000+i)),Def()with{Visible=false}).ToXml());}if(p==r.GetAnnotationAppearances()[1].PartPath)x.Root!.RemoveNodes();},extra);Throws<InvalidDataException>(()=>input.GetAnnotationAppearances());
    }
    private static void Atomic()
    {
        using var source=Blank();var sourceNodes=source.GetDefinitionParts().Append("OFD.xml").Sum(p=>source.ReadXmlPart(p).Root!.DescendantsAndSelf().Count());foreach(var limit in new[]{new MergeLimits(MaxResources:1,MaxAnnotations:1),new MergeLimits(MaxParts:source.Parts.Count+3),new MergeLimits(MaxNodes:sourceNodes+1),new MergeLimits(MaxBinaryBytes:1),new MergeLimits(MaxTotalBytes:source.Parts.Sum(source.GetPartLength)+Pattern().Length-1)})
        {var e=new OfdAnnotationEditor(source,Date,limit);if(limit.MaxAnnotations==1){e.AddImage(1,Def(),Pattern());using var one=Open(e.Build());Throws<InvalidDataException>(()=>e.AddImage(1,Def("second"),Pattern()));Equal(1,one.GetAnnotationAppearances()[0].Annotations.Count);}else{Throws<InvalidDataException>(()=>e.AddImage(1,Def(),Pattern()));}}
        var editor=new OfdAnnotationEditor(source,Date);var before=Bytes(editor.Build());Throws<NotSupportedException>(()=>editor.AddImage(1,Def()with{Rotation=45},Pattern()));Throws<NotSupportedException>(()=>editor.AddImage(1,Def(),[1,2,3]));Exact(before,Bytes(editor.Build()));var id=editor.AddImage(1,Def(),Pattern());using var image=Open(editor.Build());Equal(id,Note(image).Id);Throws<NotSupportedException>(()=>PdfExporter.Build(image));Equal(true,PdfExporter.Build(image,flattenAnnotations:true).Length>1000);
    }
    private static void Decoder()
    {var p=Pattern();var a=Ofdrw.Graphics.PngImage.Decode(p);var b=Ofdrw.Imaging.PngImage.Decode(p);Exact(a.Rgba,b.Rgba);Equal(2,b.Width);Equal(3,b.Height);Throws<InvalidDataException>(()=>Ofdrw.Imaging.PngImage.Decode(p,5));Throws<ArgumentOutOfRangeException>(()=>Ofdrw.Imaging.PngImage.Decode(p,0));}
    private static void Fixtures()
    {
        var dir=ThirdTests.AssetDirectory;File.WriteAllBytes(Path.Combine(dir,"annotation-corners.png"),Pattern());using var source=OfdReader.Open(Path.Combine(dir,"annotation-edited.ofd"));var e=new OfdAnnotationEditor(source,Date);e.AddImage(1,Def("图片水印 first")with{Boundary=new(54,16,24,36)},Pattern());e.AddImage(2,Def("图片水印 second")with{Boundary=new(72,62,24,36),Rotation=90},Pattern());var p=e.Build();p.Write(Path.Combine(dir,"image-annotation-source.ofd"),overwrite:true);using var r=Open(p);new OfdEditor(r,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).MovePage(3,1).CropPage(2,new(5,5,70,90)).Build().Write(Path.Combine(dir,"image-annotation-edited.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(dir,"image-annotation-source.pdf"),PdfExporter.Build(r,flattenAnnotations:true));
    }
    private static void FixCrc(byte[] b,int at,int length){uint crc=uint.MaxValue;foreach(var value in b.AsSpan(at+4,length+4)){crc^=value;for(var bit=0;bit<8;bit++)crc=(crc>>1)^((crc&1)==0?0:0xedb88320u);}BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(at+8+length),~crc);}
    private static void Exact(byte[] a,byte[] b){if(!a.SequenceEqual(b))throw new Exception("Byte buffers differ.");}
    private static void Equal<T>(T e,T a){if(!EqualityComparer<T>.Default.Equals(e,a))throw new Exception($"Expected {e}, actual {a}.");}
    private static void Throws<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
}
