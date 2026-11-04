using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Converter;
using Ofdrw.Graphics;
using Ofdrw.Imaging;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class RasterAnnotationTests
{
    internal static readonly(string,Action)[] Cases=[
        ("Raster annotations preserve supported encoded BMP GIF TIFF bytes and distinct source assets",Author),
        ("Raster annotation aliases validate declared codecs before warmed cache and bound unknown names",Aliases),
        ("Raster annotation failures share bounded nonPNG work while cached dimensions and PNG remain available",Work),
        ("Hidden malformed raster annotations and failed updates cannot publish state or semantic outputs",Refusals),
        ("Raster annotation frames alpha groups templates and edited merges match independent PNG appearances",Composition),
        ("Chinese raster annotations preserve navigation attachment payload and independent image references",Workflow)
    ];
    record Input(string Name,string Format,byte[] Bytes,byte[] Png);
    static readonly DateOnly Date=new(2026,11,4);
    static string Fixture(string n)=>Path.Combine(AppContext.BaseDirectory,"Fixtures",n);
    static IEnumerable<Input> Inputs()
    {
        yield return new("rgb565.bmp","BMP",BmpBitfieldTests.Bmp(2),PngEncoder.EncodeRgba(129,3,BmpBitfieldTests.Expected(2)));
        yield return new("palette.bmp","BMP",BmpIndexedTests.Bmp(4,w:7,h:5),PngEncoder.EncodeRgba(7,5,BmpDecoder.Decode(BmpIndexedTests.Bmp(4,w:7,h:5)).Rgba));
        yield return new("transparent.gif","GIF",File.ReadAllBytes(Fixture("Gif/transparent89.gif")),File.ReadAllBytes(Fixture("Gif/transparent89.png")));
        yield return new("deflate.tif","TIFF",File.ReadAllBytes(Fixture("DeflateTiff/ii-c8-p2-pred1.tif")),File.ReadAllBytes(Fixture("DeflateTiff/ii-c8-p2-pred1.png")));
    }
    static void Eq<T>(T a,T b){if(!Equals(a,b))throw new Exception($"Expected {a}; actual {b}");}
    static void Same(byte[] a,byte[] b)=>Eq(true,a.SequenceEqual(b));
    static void Refuse<T>(Action a)where T:Exception{try{a();}catch(T){return;}throw new Exception("Expected "+typeof(T).Name);}
    static byte[] Bytes(OfdPackageBuilder p){using var s=new MemoryStream();p.Write(s);return s.ToArray();}
    static OfdReader Open(OfdPackageBuilder p)=>OfdReader.Open(new MemoryStream(Bytes(p),false));
    static OfdReader Source()
    {var d=new FixedDocumentBuilder(new("raster-annotation191",Title:"中文图片批注",CreationDate:Date),new(10,20,100,80));var f=d.AddEmbeddedFont("Owned CJK",File.ReadAllBytes(Fixture("LayoutFont/OfdrwLayoutCJK-Regular.otf")));var t=d.AddTemplate("中文表头");t.AddText("中文表单",new(20,60,70,12),f,4,y:6);d.AddPage().UseTemplate(t.Id);d.AddPage().UseTemplate(t.Id);return Open(d.BuildPackage());}
    static ImageAnnotationDefinition Def(int i=0)=>new(new(12+i*20,24,18,24),165,"owned",Date,"Raster picture, not a digital seal",ReadOnly:false,Viewport:new(15,25,75,25),Rotation:(i%4)*90);
    static ImageAnnotation First(OfdReader r)=>r.GetPageAnnotationAppearances(1).Select(GroupedAnnotation.Unwrap).OfType<ImageAnnotation>().First();
    static OfdReader Annotated(Input x){using var s=Source();var e=new OfdAnnotationEditor(s,Date);e.AddImage(1,Def(),x.Bytes);return Open(e.Build());}
    static OfdReader Mutate(OfdReader r,Action<string,XDocument> change,Dictionary<string,byte[]>? extra=null)
    {var xml=r.GetDefinitionParts().Concat(r.GetAnnotationAppearances().Select(x=>x.PartPath)).Append("OFD.xml").ToHashSet();var p=new OfdPackageBuilder();foreach(var n in r.Parts){if(extra?.TryGetValue(n,out var bytes)==true)p.AddPart(n,bytes);else if(xml.Contains(n)){var x=r.ReadXmlPart(n);change(n,x);p.AddXml(n,x);}else p.AddPart(n,r.ReadPart(n));}if(extra!=null)foreach(var pair in extra.Where(x=>!r.Parts.Contains(x.Key)))p.AddPart(pair.Key,pair.Value);return Open(p);}
    static void Author()
    {
        using var s=Source();var e=new OfdAnnotationEditor(s,Date);foreach(var x in Inputs()){var b=x.Bytes.ToArray();var id=e.AddImage(1,Def(),b);Array.Fill(b,(byte)0);e.AddImage(2,Def(),x.Bytes);using var output=Open(e.Build());var a=output.GetPageAnnotationAppearances(1).Select(GroupedAnnotation.Unwrap).OfType<ImageAnnotation>().Last();Eq(id,a.Id);Same(x.Bytes,output.GetResources().ReadImageData(a.ResourceId));Eq(x.Format,output.GetResources().GetMedia(a.ResourceId).Format);Eq(a.ResourceId,output.GetPageAnnotationAppearances(2).Select(GroupedAnnotation.Unwrap).OfType<ImageAnnotation>().Last().ResourceId);var info=output.GetAnnotationImageInfo(a.ResourceId);var png=Ofdrw.Imaging.PngImage.Decode(x.Png);Eq(png.Width,info.Width);Eq(png.Height,info.Height);}
        using var final=Open(e.Build());Eq(4,final.GetResources().Resources.Count(x=>x.Descriptor.Kind==ResourceKind.MultiMedia));var first=First(final);var update=new OfdAnnotationEditor(final,Date).UpdateImage(1,first.Id,first.Image with{Alpha=255});using(var retained=Open(update.Build()))Eq(first.ResourceId,First(retained).ResourceId);update.UpdateImage(1,first.Id,first.Image,Inputs().Last().Bytes);using var replaced=Open(update.Build());Eq("TIFF",replaced.GetResources().GetMedia(First(replaced).ResourceId).Format);
    }
    static void Aliases()
    {
        foreach(var x in Inputs())
        {
            using var s=Annotated(x);var n=First(s);var resource=s.GetResources().Get(n.ResourceId);using var r=Mutate(s,(p,z)=>{if(p==resource.DescriptorPath){var list=z.Root!.RequireElement("MultiMedias");var original=list.Elements().Single();foreach(var(id,format)in new[]{(9000,x.Format=="TIFF"?"tif":x.Format.ToLowerInvariant()),(9001,"JPEG"),(9002,(string?)null)}){var v=new XElement(original);v.SetAttributeValue("ID",id);v.SetAttributeValue("Format",format);list.Add(v);}}});var info=r.GetAnnotationImageInfo(n.ResourceId);Eq(info,r.GetAnnotationImageInfo(new(9000)));Eq(info,r.GetAnnotationImageInfo(new(9002)));Refuse<InvalidDataException>(()=>r.GetAnnotationImageInfo(new(9001)));
            using var huge=Mutate(s,(p,z)=>{if(p==resource.DescriptorPath)z.Descendants(OfdXml.Namespace+"MultiMedia").Single().SetAttributeValue("Format",new string('x',1024*1024));});_=huge.GetResources().GetMedia(n.ResourceId);var before=GC.GetAllocatedBytesForCurrentThread();for(var i=0;i<32;i++)Refuse<NotSupportedException>(()=>huge.GetAnnotationImageInfo(n.ResourceId));Eq(true,GC.GetAllocatedBytesForCurrentThread()-before<1024*1024);
        }
    }
    static void Work()
    {
        var bmp=Inputs().First();var tif=Inputs().Last();using var s=Source();var e=new OfdAnnotationEditor(s,Date);var before=Bytes(e.Build());Refuse<InvalidDataException>(()=>e.AddImage(1,Def(),tif.Bytes[..^1]));Refuse<InvalidDataException>(()=>e.AddImage(1,Def(),bmp.Bytes));Refuse<InvalidDataException>(()=>e.AddImage(1,Def(),JpegFixture.Create()));Same(before,Bytes(e.Build()));e.AddImage(1,Def(),bmp.Png);using(var good=Open(e.Build()))Eq("PNG",good.GetResources().GetMedia(First(good).ResourceId).Format);
        using var valid=Annotated(bmp);var n=First(valid);var res=valid.GetResources().Get(n.ResourceId);using var reader=Mutate(valid,(p,z)=>{if(p==res.DescriptorPath){var list=z.Root!.RequireElement("MultiMedias");var original=list.Elements().Single();foreach(var(id,path,format)in new[]{(9000,"/bad.tif","TIFF"),(9001,"/good.gif","GIF")}){var v=new XElement(original);v.SetAttributeValue("ID",id);v.SetAttributeValue("Format",format);v.RequireElement("MediaFile").Value=path;list.Add(v);}}},new(){["bad.tif"]=tif.Bytes[..^1],["good.gif"]=Inputs().First(x=>x.Format=="GIF").Bytes});var cache=reader.GetAnnotationImageInfo(n.ResourceId);Refuse<InvalidDataException>(()=>reader.GetAnnotationImageInfo(new(9000)));Refuse<InvalidDataException>(()=>reader.GetAnnotationImageInfo(new(9001)));Eq(cache,reader.GetAnnotationImageInfo(n.ResourceId));
    }
    static void Refusals()
    {
        foreach(var x in Inputs())
        {
            using var s=Annotated(x);var n=First(s);var path=s.GetResources().Get(n.ResourceId).DataPath!;using var hidden=Mutate(s,(p,z)=>{if(z.Root!.Name==OfdXml.Namespace+"PageAnnot")foreach(var v in z.Root.Elements())v.SetAttributeValue("Visible",false);},new(){[path]=x.Bytes[..^1]});Refuse<InvalidDataException>(()=>hidden.GetAnnotationAppearances());using var m=new MemoryStream();m.Write([7,9]);m.Position=1;Refuse<InvalidDataException>(()=>PdfExporter.Write(hidden,m,flattenAnnotations:true));Eq(1L,m.Position);Same([7,9],m.ToArray());var e=new OfdAnnotationEditor(s,Date);var before=Bytes(e.Build());Refuse<InvalidDataException>(()=>e.UpdateImage(1,n.Id,n.Image,x.Bytes[..^1]));Same(before,Bytes(e.Build()));
        }
        using var source=Source();var binary=source.Parts.Where(n=>n!="OFD.xml"&&!source.GetDefinitionParts().Contains(n)).Sum(source.GetPartLength);var limit=new OfdAnnotationEditor(source,Date,new(MaxBinaryBytes:binary+Inputs().First().Bytes.Length-1));Refuse<InvalidDataException>(()=>limit.AddImage(1,Def(),Inputs().First().Bytes));
    }
    static OfdPackageBuilder Mixed(bool png=false)
    {using var s=Source();var e=new OfdAnnotationEditor(s,Date);var i=0;foreach(var x in Inputs()){var id=e.AddImage(1,Def(i),png?x.Png:x.Bytes);e.AddImage(2,Def(i)with{Rotation=(i+1)%4*90,Alpha=255},png?x.Png:x.Bytes);if(i==0)e.WrapInPageBlocks(1,id,2);i++;}return e.Build();}
    static void SvgAppearance(OfdReader a,OfdReader b,int page)
    {
        XNamespace svg="http://www.w3.org/2000/svg";var x=XDocument.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(a,page,new(FlattenAnnotations:true))));var y=XDocument.Parse(Encoding.UTF8.GetString(SvgPageExporter.Build(b,page,new(FlattenAnnotations:true))));var xm=x.Root!.Element(svg+"metadata")!;var ym=y.Root!.Element(svg+"metadata")!;var xx=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(xm.Value)!;var yy=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(ym.Value)!;Eq(string.Join(",",xx.Keys),string.Join(",",yy.Keys));
        foreach(var key in xx.Keys.Where(k=>k!="DocInfoXML"))Eq(xx[key].GetRawText(),yy[key].GetRawText());var di=XElement.Parse(xx["DocInfoXML"].GetString()!);var dj=XElement.Parse(yy["DocInfoXML"].GetString()!);Eq(a.Root.Documents[0].Info.DocId,di.RequireElement("DocID").Value);Eq(b.Root.Documents[0].Info.DocId,dj.RequireElement("DocID").Value);di.RequireElement("DocID").Remove();dj.RequireElement("DocID").Remove();Eq(true,XNode.DeepEquals(di,dj));xm.Remove();ym.Remove();Eq(true,XNode.DeepEquals(x,y));
    }
    static void Composition()
    {
        var bytes=Mixed();var plain=Mixed(true);using var a=Open(bytes);using var b=Open(plain);for(var i=1;i<=2;i++){Same(PageRasterizer.Render(a,i,200,160),PageRasterizer.Render(b,i,200,160));SvgAppearance(a,b,i);}_=PdfExporter.Build(a,flattenAnnotations:true);_=PdfExporter.Build(b,flattenAnnotations:true);using var edit=Open(new OfdEditor(a,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build());Eq(3,edit.GetPageCount());Eq(2,((GroupedAnnotation)edit.GetPageAnnotationAppearances(1).First()).Structure.Blocks);using var m=Open(OfdMerger.Build([new(edit),new(a)]));Eq(5,m.GetPageCount());_=PdfExporter.Build(m,flattenAnnotations:true);
    }
    static void Save(OfdPackageBuilder p,string n){File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,n),Bytes(p));}
    static void Workflow()
    {
        Directory.CreateDirectory(ThirdTests.AssetDirectory);using(var s=Source()){var b=new OfdPackageBuilder();foreach(var n in s.Parts)b.AddPart(n,s.ReadPart(n));Save(b,"raster-annotation-source.ofd");}var mixed=Mixed();Save(mixed,"raster-annotations.ofd");Save(Mixed(true),"raster-annotation-control.ofd");using var r=Open(mixed);using var data=Open(new OfdAttachmentEditor(r).Add(new("owned-data191","中文.txt"),Encoding.UTF8.GetBytes("owned payload191")).Build());var target=data.GetDocument().Pages[0].Id;var nav=new OfdNavigationEditor(data).Set(new([new("图片191",new(target))])).Build();Save(nav,"raster-annotation-context.ofd");using var c=Open(nav);var edited=new OfdEditor(c,modificationDate:Date).RotatePage(1,90).DuplicatePage(1,3).Build();Save(edited,"raster-annotation-edited.ofd");using var e=Open(edited);Eq("图片191",e.GetNavigation().Bookmarks.Single().Name);Eq(1,e.GetAttachments().Count);Same(Encoding.UTF8.GetBytes("owned payload191"),e.ReadAttachment("owned-data191"));foreach(var x in Inputs()){File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"annotation-"+x.Name),x.Bytes);File.WriteAllBytes(Path.Combine(ThirdTests.AssetDirectory,"annotation-"+x.Name+"-reference.png"),x.Png);}
    }
}
