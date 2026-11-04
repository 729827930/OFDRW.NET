using System.Text;
using System.Buffers.Binary;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class JpegAnnotationTests
{
    internal static readonly(string Name,Action Run)[] Cases=[
        ("JPEG annotation authoring snapshots deduplicates and retains sequential progressive encoded bytes",Author),
        ("JPEG annotation resource declarations and warmed path aliases validate independently",Aliases),
        ("Hidden malformed unsupported and oversized JPEG annotations reject before output mutation",Refusals),
        ("JPEG annotation decode failures consume bounded work without publishing assets or identities",FailedWork),
        ("JPEG annotations retain quarter frames clipping opacity and grouping through edit merge",Composition),
        ("Chinese JPEG annotation workflow retains body text PNG navigation and attachment payloads",Workflow)
    ];
    static readonly DateOnly Date=new(2026,11,4);
    static ImageAnnotationDefinition Def()=>new(new(12,20,32,24),165,"owned",Date,"JPEG picture, not a digital seal",ReadOnly:false,Viewport:new(16,24,24,16),Rotation:90);
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p){using var s=new MemoryStream(Bytes(p));return OfdReader.Open(s);}
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}, actual {b}");}
    static void Same(byte[] a,byte[] b)=>Eq(true,a.SequenceEqual(b));
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static OfdReader Source()
    {
        var d=new FixedDocumentBuilder(new("jpeg-annotation186",Title:"中文图片批注",CreationDate:Date),new(10,20,100,80));var f=d.AddEmbeddedFont("Owned OFL CJK",File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf")));d.AddPage().AddText("中文表单",new(20,60,70,12),f,4,y:6);d.AddPage().AddText("中文测试",new(20,60,70,12),f,4,y:6);return Open(d.BuildPackage());
    }
    static ImageAnnotation Note(OfdReader r,int page=1)=>r.GetPageAnnotationAppearances(page).Select(GroupedAnnotation.Unwrap).OfType<ImageAnnotation>().First();
    static OfdReader Annotated(byte[] bytes){using var r=Source();var e=new OfdAnnotationEditor(r,Date);e.AddImage(1,Def(),bytes);return Open(e.Build());}
    static OfdReader Mutate(OfdReader r,Action<string,XDocument> action,Dictionary<string,byte[]>? extra=null)
    {
        var xml=r.GetDefinitionParts().Concat(r.GetAnnotationAppearances().Select(v=>v.PartPath)).Append("OFD.xml").ToHashSet();var b=new OfdPackageBuilder();foreach(var p in r.Parts){if(extra?.TryGetValue(p,out var data)==true)b.AddPart(p,data);else if(xml.Contains(p)){var x=r.ReadXmlPart(p);action(p,x);b.AddXml(p,x);}else b.AddPart(p,r.ReadPart(p));}if(extra!=null)foreach(var p in extra.Where(p=>!r.Parts.Contains(p.Key)))b.AddPart(p.Key,p.Value);return Open(b);
    }
    static void Author()
    {
        using var r=Source();var e=new OfdAnnotationEditor(r,Date);foreach(var progressive in new[]{false,true}){var bytes=JpegFixture.Create(progressive,width:16,height:8,components:3);var saved=bytes.ToArray();var id=e.AddImage(1,Def(),bytes);bytes[0]=0;e.AddImage(2,Def(),saved);using var output=Open(e.Build());var n=Note(output);var resource=output.GetResources().Get(n.ResourceId);Eq("JPEG",resource.Descriptor.ToXml().RequireAttribute("Format"));Same(JpegFixture.Create(width:16,height:8,components:3),output.ReadPart(resource.DataPath!));var last=output.GetPageAnnotationAppearances(1).Select(GroupedAnnotation.Unwrap).OfType<ImageAnnotation>().Last();Eq(id,last.Id);Same(saved,output.GetResources().ReadImageData(last.ResourceId));Eq(16,output.GetAnnotationImageInfo(last.ResourceId).Width);Eq(last.ResourceId,output.GetPageAnnotationAppearances(2).Select(GroupedAnnotation.Unwrap).OfType<ImageAnnotation>().Last().ResourceId);}
        using var final=Open(e.Build());Eq(2,final.GetResources().Resources.Count(v=>v.Descriptor.Kind==ResourceKind.MultiMedia));var one=Note(final);var update=new OfdAnnotationEditor(final,Date).UpdateImage(1,one.Id,one.Image with{Alpha=255});using var retained=Open(update.Build());Eq(one.ResourceId,Note(retained).ResourceId);update.UpdateImage(1,one.Id,one.Image,TwentySecondTests.Pattern());using var png=Open(update.Build());Eq("PNG",png.GetResources().GetMedia(Note(png).ResourceId).Format);
    }
    static void Aliases()
    {
        using var source=Annotated(JpegFixture.Create());var n=Note(source);var resource=source.GetResources().Get(n.ResourceId);using var r=Mutate(source,(p,x)=>{if(p==resource.DescriptorPath){var list=x.Root!.RequireElement("MultiMedias");var original=list.Elements().Single();foreach(var (id,format)in new[]{(9000,"JPG"),(9001,"PNG"),(9002,"GIF")}){var alias=new XElement(original);alias.SetAttributeValue("ID",id);alias.SetAttributeValue("Format",format);list.Add(alias);}}});Eq(8,r.GetAnnotationImageInfo(n.ResourceId).Width);Eq(8,r.GetAnnotationImageInfo(new(9000)).Height);Refuse<InvalidDataException>(()=>r.GetAnnotationImageInfo(new(9001)));Refuse<NotSupportedException>(()=>r.GetAnnotationImageInfo(new(9002)));using var wrong=Mutate(source,(p,x)=>{if(p==resource.DescriptorPath)x.Descendants(OfdXml.Namespace+"MultiMedia").Single().SetAttributeValue("Format","PNG");});Refuse<InvalidDataException>(()=>wrong.GetAnnotationAppearances());
        using var huge=Mutate(source,(p,x)=>{if(p==resource.DescriptorPath)x.Descendants(OfdXml.Namespace+"MultiMedia").Single().SetAttributeValue("Format",new string('x',1024*1024));});_=huge.GetResources().GetMedia(n.ResourceId);var allocated=GC.GetAllocatedBytesForCurrentThread();for(var i=0;i<32;i++)Refuse<NotSupportedException>(()=>huge.GetAnnotationImageInfo(n.ResourceId));var used=GC.GetAllocatedBytesForCurrentThread()-allocated;Console.WriteLine("Format rejection allocation (32 references): "+used);Eq(true,used<1024*1024);
        using var unnamed=Mutate(source,(p,x)=>{if(p==resource.DescriptorPath)x.Descendants(OfdXml.Namespace+"MultiMedia").Single().Attribute("Format")!.Remove();});Eq(8,unnamed.GetAnnotationImageInfo(n.ResourceId).Width);
    }
    static void Refusals()
    {
        using var source=Source();var e=new OfdAnnotationEditor(source,Date);var before=Bytes(e.Build());foreach(var data in new[]{JpegFixture.Create()[..^2],LargeHeader(65535),LargeHeader(2048,3),JpegFixture.Create(components:4)}){var attempt=new OfdAnnotationEditor(source,Date);try{attempt.AddImage(1,Def(),data);throw new Exception("Expected unsupported JPEG refusal");}catch(Exception ex)when(ex is InvalidDataException or NotSupportedException){}Same(before,Bytes(attempt.Build()));}
        using var good=Annotated(JpegFixture.Create());var note=Note(good);var path=good.GetResources().Get(note.ResourceId).DataPath!;using var bad=Mutate(good,(p,x)=>{if(x.Root!.Name==OfdXml.Namespace+"PageAnnot")foreach(var a in x.Root.Elements())a.SetAttributeValue("Visible",false);},new(){[path]=JpegFixture.Create()[..^2]});Refuse<InvalidDataException>(()=>bad.GetAnnotationAppearances());using var output=new MemoryStream();output.Write([1,2]);output.Position=1;Refuse<InvalidDataException>(()=>PdfExporter.Write(bad,output,flattenAnnotations:true));Eq(1L,output.Position);Same([1,2],output.ToArray());
        var limited=new OfdAnnotationEditor(source,Date,new(MaxBinaryBytes:source.Parts.Where(p=>p!="OFD.xml"&&!source.GetDefinitionParts().Contains(p)).Sum(source.GetPartLength)+JpegFixture.Create().Length-1));Refuse<InvalidDataException>(()=>limited.AddImage(1,Def(),JpegFixture.Create()));Refuse<NotSupportedException>(()=>PdfExporter.Build(good));
    }
    static byte[] LargeHeader(int size,int components=1)
    {var bytes=JpegFixture.Create(components:components);var at=Array.FindIndex(bytes,v=>v==192)-1;BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(at+5),(ushort)size);BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(at+7),(ushort)size);return bytes;}
    static void FailedWork()
    {
        using var source=Source();var e=new OfdAnnotationEditor(source,Date);var before=Bytes(e.Build());Refuse<InvalidDataException>(()=>e.AddImage(1,Def(),JpegFixture.Create()[..^2]));Refuse<InvalidDataException>(()=>e.AddImage(1,Def(),JpegFixture.Create()));Same(before,Bytes(e.Build()));e.AddImage(1,Def(),TwentySecondTests.Pattern());using var png=Open(e.Build());Eq("PNG",png.GetResources().GetMedia(Note(png).ResourceId).Format);
        using var good=Annotated(JpegFixture.Create());var n=Note(good);var resource=good.GetResources().Get(n.ResourceId);using var reader=Mutate(good,(p,x)=>{if(p==resource.DescriptorPath){var list=x.Root!.RequireElement("MultiMedias");var original=list.Elements().Single();foreach(var (id,path)in new[]{(9000,"/bad.jpg"),(9001,"/good.jpg")}){var alias=new XElement(original);alias.SetAttributeValue("ID",id);alias.RequireElement("MediaFile").Value=path;list.Add(alias);}}},new(){["bad.jpg"]=JpegFixture.Create()[..^2],["good.jpg"]=JpegFixture.Create()});var cached=reader.GetAnnotationImageInfo(n.ResourceId);Refuse<InvalidDataException>(()=>reader.GetAnnotationImageInfo(new(9000)));Refuse<InvalidDataException>(()=>reader.GetAnnotationImageInfo(new(9001)));Eq(cached,reader.GetAnnotationImageInfo(n.ResourceId));
    }
    static void Composition()
    {
        using var source=Annotated(JpegFixture.Create(progressive:true,width:16,height:8));var e=new OfdAnnotationEditor(source,Date);e.WrapInPageBlocks(1,Note(source).Id,3);using var grouped=Open(e.Build());using var rot=Open(new OfdEditor(grouped,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build());Eq(3,rot.GetPageCount());Eq(180,Note(rot).Image.Rotation);Eq(3,((GroupedAnnotation)rot.GetPageAnnotationAppearances(1).Single()).Structure.Blocks);using var merged=Open(OfdMerger.Build([new(rot,Pages:[1,3]),new(source,Pages:[1])]));Eq(3,merged.GetPageCount());foreach(var n in merged.GetAnnotationAppearances().SelectMany(v=>v.Annotations).Select(GroupedAnnotation.Unwrap).OfType<ImageAnnotation>())Same(JpegFixture.Create(progressive:true,width:16,height:8),merged.GetResources().ReadImageData(n.ResourceId));_=PdfExporter.Build(merged,flattenAnnotations:true);_=PageRasterizer.Render(merged,1,160,200);
    }
    static void Workflow()
    {
        var dir=ThirdTests.AssetDirectory;Directory.CreateDirectory(dir);using var source=Source();var body=new OfdPackageBuilder();foreach(var p in source.Parts)body.AddPart(p,source.ReadPart(p));body.Write(Path.Combine(dir,"jpeg-annotation-source.ofd"),overwrite:true);var e=new OfdAnnotationEditor(source,Date);e.AddImage(1,Def(),JpegFixture.Create(width:16,height:8,components:3));e.AddImage(2,Def()with{Alpha=255,Rotation=270},JpegFixture.Create(progressive:true,width:8,height:16));e.AddImage(1,Def()with{Boundary=new(60,25,12,18),Viewport=null,Rotation=0},TwentySecondTests.Pattern());e.WrapInPageBlocks(1,NoteFrom(e.Build()),2);var pack=e.Build();pack.Write(Path.Combine(dir,"jpeg-annotations.ofd"),overwrite:true);using var notes=Open(pack);using var data=Open(new OfdAttachmentEditor(notes).Add(new("owned-data","中文.txt"),Encoding.UTF8.GetBytes("owned payload")).Build());var first=data.GetDocument().Pages[0].Id;using var nav=Open(new OfdNavigationEditor(data).Set(new([new("图片",new(first))])).Build());using var final=Open(new OfdEditor(nav,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build());var b=new OfdPackageBuilder();foreach(var part in final.Parts)b.AddPart(part,final.ReadPart(part));b.Write(Path.Combine(dir,"jpeg-annotations-edited.ofd"),overwrite:true);File.WriteAllBytes(Path.Combine(dir,"jpeg-annotations.pdf"),PdfExporter.Build(notes,flattenAnnotations:true));File.WriteAllBytes(Path.Combine(dir,"jpeg-annotations-edited.pdf"),PdfExporter.Build(final,flattenAnnotations:true,embedAttachments:true));File.WriteAllBytes(Path.Combine(dir,"annotation-sequential.jpg"),JpegFixture.Create(width:16,height:8,components:3));File.WriteAllBytes(Path.Combine(dir,"annotation-progressive.jpg"),JpegFixture.Create(progressive:true,width:8,height:16));Eq("中文表单",string.Concat(final.GetPageTextWithTemplates(1)));Eq("图片",final.GetNavigation().Bookmarks.Single().Name);Eq(1,final.GetAttachments().Count);
    }
    static OfdId NoteFrom(OfdPackageBuilder p){using var r=Open(p);return Note(r).Id;}
}
