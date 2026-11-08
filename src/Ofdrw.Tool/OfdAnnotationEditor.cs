using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

/// <summary>Dedicated unsigned single-document rectangle/selected raster/plain text Watermark annotation editor. Body, font and image bytes/IDs remain intact.
/// Existing document navigation and independent attachment parts are preserved; payload aliases of rewritten/deleted parts refuse.
/// Removing annotations is not redaction; unreferenced original resources may remain in the package.</summary>
public sealed class OfdAnnotationEditor
{
    private readonly OfdReader reader;
    private readonly DateOnly modificationDate;
    private readonly MergeLimits limits;
    private readonly Dictionary<OfdId,List<AnnotationAppearance>> pages=[];
    private readonly Dictionary<OfdId,string> pagePaths=[];
    private readonly List<OfdId> indexOrder=[];
    private readonly HashSet<string> originalAnnotationParts=new(StringComparer.Ordinal);
    private readonly HashSet<string> reserved;
    private readonly string indexPath,rgbPath;
    private uint maximum;
    private OfdId? rgbId;
    private readonly int inputResources;
    private readonly HashSet<string> definitionParts;
    private sealed record ImageAsset(OfdId Id,string Path,byte[] Data,int Width,int Height,string Format);
    private readonly Dictionary<string,ImageAsset> imageAssets=new(StringComparer.Ordinal);
    private string? imageResourcePath;
    private readonly long inputBytes,inputBinaryBytes,inputImagePixels,inputDefinitionNodes;
    private long imageInputWork,imageDecodeWork;
    private long work;
    public OfdAnnotationEditor(OfdReader reader,DateOnly modificationDate,MergeLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;this.modificationDate=modificationDate;this.limits=limits??new();
        if(this.limits.MaxParts is <=0 or >10000||this.limits.MaxTotalBytes is <=0 or >128*1024*1024||this.limits.MaxPartBytes is <=0 or >64*1024*1024||this.limits.MaxPages<=0||this.limits.MaxTemplates<=0||this.limits.MaxNodes<=0||this.limits.MaxResources<=0||this.limits.MaxBinaryBytes<=0||this.limits.MaxAnnotations is <1 or >4096||this.limits.MaxAnnotationsPerPage is <1 or >256||this.limits.MaxAnnotationCharacters is <1 or >1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        if(reader.Root.Documents.Count!=1)throw new NotSupportedException("Annotation editing currently requires exactly one document body.");
        OfdMerger.ValidateAnnotationBase(reader,this.limits);
        _=reader.GetNavigation();var attachments=reader.GetAttachments();var document=reader.GetDocument();
        definitionParts=reader.GetDefinitionParts().ToHashSet(StringComparer.Ordinal);
        // An unchanged attachment index is XML, not opaque binary: retain its canonical namespace and charge its nodes.
        if(document.Attachments is{}attachmentPointer)definitionParts.Add(PackagePath.Resolve(PackagePath.Directory(reader.GetDocumentPath()),attachmentPointer.Trim()));
        void Canonical(string path){using var bytes=new MemoryStream(reader.ReadPart(path),false);if(OfdXml.Load(bytes).Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Annotation editing currently requires canonical 2016 XML parts; legacy namespace rewriting is not supported.");}
        foreach(var path in definitionParts.Append("OFD.xml"))Canonical(path);
        inputResources=definitionParts.SelectMany(p=>reader.ReadXmlPart(p).Root!.DescendantsAndSelf()).Count(e=>e.Attribute("ID")!=null&&e.Name.Namespace==OfdXml.Namespace&&e.Name.LocalName is "Font" or "MultiMedia" or "DrawParam" or "ColorSpace" or "CompositeGraphicUnit");
        maximum=document.MaxUnitId;foreach(var id in reader.GetDefinitionIds())maximum=Math.Max(maximum,id.Value);
        reserved=reader.Parts.ToHashSet(StringComparer.Ordinal);var directory=PackagePath.Directory(reader.GetDocumentPath());var prefix=directory.Length==0?"":directory+"/";
        indexPath=document.Annotations is{}pointer?PackagePath.Resolve(directory,pointer.Trim()):Reserve(prefix+"Annots/OfdrwNet-Annotations.xml");
        if(document.Annotations!=null)originalAnnotationParts.Add(indexPath);
        rgbPath=Reserve(prefix+"Annots/OfdrwNet-RGB.xml");
        foreach(var page in reader.GetAnnotationAppearances())
        {
            Canonical(page.PartPath);
            pages.Add(page.PageId,page.Annotations.ToList());indexOrder.Add(page.PageId);pagePaths.Add(page.PageId,page.PartPath);originalAnnotationParts.Add(page.PartPath);
            foreach(var annotation in page.Annotations)foreach(var id in annotation.DefinitionIds)maximum=Math.Max(maximum,id.Value);
        }
        if(document.Annotations!=null)Canonical(indexPath);
        if(attachments.Any(a=>a.PartPath is{}path&&(path=="OFD.xml"||path==reader.GetDocumentPath()||originalAnnotationParts.Contains(path))))
            throw new NotSupportedException("Annotation editing cannot preserve an attachment payload aliased to a rewritten or removed document/annotation part.");
        if(pages.Values.Sum(p=>p.Count)>this.limits.MaxAnnotations||pages.Values.Any(p=>p.Count>this.limits.MaxAnnotationsPerPage)||pages.Values.SelectMany(p=>p).Sum(a=>(long)a.Metadata.Creator.Length+(a.Metadata.Remark?.Length??0))>this.limits.MaxAnnotationCharacters)throw new InvalidDataException("Input annotation count/metadata budget exceeded.");
        inputDefinitionNodes=definitionParts.Append("OFD.xml").Sum(p=>
        {var xml=reader.ReadXmlPart(p);if(p==reader.GetDocumentPath())xml.Root!.Elements(OfdXml.Namespace+"Annotations").Remove();return (long)XmlSnapshot.Measure(xml,1000000,16*1024*1024).Nodes;});
        inputBytes=reader.Parts.Sum(reader.GetPartLength);
        inputBinaryBytes=reader.Parts.Where(p=>p!="OFD.xml"&&!definitionParts.Contains(p)&&!originalAnnotationParts.Contains(p)).Sum(reader.GetPartLength);
        inputImagePixels=pages.Values.SelectMany(p=>p).Select(GroupedAnnotation.Unwrap).OfType<ImageAnnotation>().Select(a=>reader.GetAnnotationImageInfo(a.ResourceId)).DistinctBy(i=>i.PartPath).Sum(i=>(long)i.Width*i.Height);

    }
    private string Reserve(string basis)
    {basis=PackagePath.Resolve("",basis);var path=basis;for(var i=1;!reserved.Add(path);i++)path=basis+"-"+i.ToString(System.Globalization.CultureInfo.InvariantCulture);return path;}
    private OfdId Page(int number)
    {var all=reader.GetDocument().Pages;if(number<1||number>all.Count)throw new ArgumentOutOfRangeException(nameof(number));return all[number-1].Id;}
    private (List<AnnotationAppearance> List,int Index,AnnotationAppearance Item) Find(int pageNumber,OfdId id)
    {id.Validate();var key=Page(pageNumber);if(!pages.TryGetValue(key,out var list))throw new KeyNotFoundException("Page has no annotations.");var index=list.FindIndex(a=>a.Id==id);if(index<0)throw new KeyNotFoundException("Annotation does not belong to the selected page.");var a=list[index];if(a.Metadata.ReadOnly)throw new NotSupportedException("ReadOnly annotation cannot be updated, moved or removed.");return(list,index,a);}
    private void Charge(){work+=1+pages.Values.Sum(p=>p.Count);if(work>4*1024*1024)throw new InvalidDataException("Annotation edit operation budget exceeded.");}
    private static AnnotationAppearance PreserveGroups(AnnotationAppearance? old,AnnotationAppearance replacement)=>old is GroupedAnnotation group?group.ReplacePrimitive(replacement):replacement;
    // Includes XDocument/root nodes, pointer text nodes and a possibly new ModDate.
    // This is conservative when ModDate already existed, and precedes state publication.
    private long OutputNodes(long notes,int active,bool newRgb,int assets)=>inputDefinitionNodes+notes+(active>0?4+5L*active:0)+(newRgb?6:0)+(assets>0?5+3L*assets:0)+2;
    /// <summary>Wrap one existing supported primitive or path collection in transparent ID-bearing groups; no visual state is added.</summary>
    public OfdAnnotationEditor WrapInPageBlocks(int pageNumber,OfdId id,int depth)
    {
        if(depth is <1 or >8)throw new ArgumentOutOfRangeException(nameof(depth));var found=Find(pageNumber,id);var next=maximum;var ids=Enumerable.Range(0,depth).Select(_=>new OfdId(checked(++next))).ToArray();
        var replacement=GroupedAnnotation.Wrap(found.Item,ids);var nodes=pages.Values.SelectMany(v=>v).Where(a=>!ReferenceEquals(a,found.Item)).Sum(a=>(long)CompositeGraphicUnit.Measure(a.ToXml()).Nodes)+CompositeGraphicUnit.Measure(replacement.ToXml()).Nodes;
        if(OutputNodes(nodes,pages.Values.Count(v=>v.Count>0),rgbId!=null,imageAssets.Count)>limits.MaxNodes)throw new InvalidDataException("Grouped annotation output node budget exceeded before mutation.");Charge();found.List[found.Index]=replacement;maximum=next;return this;
    }
    /// <summary>Explicitly remove structural wrappers; unused IDs/resources may remain. Not redaction.</summary>
    public OfdAnnotationEditor UnwrapPageBlocks(int pageNumber,OfdId id)
    {var found=Find(pageNumber,id);if(found.Item is not GroupedAnnotation group||group.Structure.Blocks==0)throw new NotSupportedException("Annotation has no supported PageBlock wrappers.");Charge();found.List[found.Index]=group.Primitive;return this;}
    private void Budget(OfdId page,AnnotationMetadata? replacement=null,AnnotationAppearance? removed=null,bool adds=false,bool needsRgb=true,int newImages=0)
    {
        if((long)inputResources+imageAssets.Count+newImages+(rgbId!=null||needsRgb?1:0)>limits.MaxResources)throw new InvalidDataException("New annotation resource exceeds output resource budget.");
        var count=pages.Values.Sum(p=>p.Count)+(adds?1:0);if(count>limits.MaxAnnotations||(pages.TryGetValue(page,out var list)?list.Count:0)+(adds?1:0)>limits.MaxAnnotationsPerPage)throw new InvalidDataException("Annotation count limit exceeded.");
        long chars=pages.Values.SelectMany(x=>x).Sum(a=>(long)a.Metadata.Creator.Length+(a.Metadata.Remark?.Length??0));if(removed!=null)chars-=removed.Metadata.Creator.Length+(removed.Metadata.Remark?.Length??0);if(replacement!=null)chars+=replacement.Creator.Length+(replacement.Remark?.Length??0);if(chars>limits.MaxAnnotationCharacters)throw new InvalidDataException("Annotation metadata budget exceeded.");
    }
    public OfdId AddRectangle(int pageNumber,RectangleAnnotation rectangle)
    {
        ArgumentNullException.ThrowIfNull(rectangle);rectangle.Validate();var page=Page(pageNumber);Budget(page,new(rectangle.Creator,rectangle.LastModificationDate,rectangle.Remark,rectangle.Visible,rectangle.ReadOnly),adds:true);Charge();
        var next=maximum;var cs=rgbId??new OfdId(checked(++next));var id=new OfdId(checked(++next));var graphic=new OfdId(checked(++next));var annotation=PathAnnotation.Create(id,graphic,cs,rectangle);
        if(!pages.TryGetValue(page,out var list)){list=[];pages.Add(page,list);indexOrder.Add(page);pagePaths.Add(page,Reserve(PackagePath.Directory(indexPath)+"/OfdrwNet-Page-"+page+".xml"));}list.Add(annotation);maximum=next;rgbId=cs;return id;
    }
    public OfdAnnotationEditor UpdateRectangle(int pageNumber,OfdId id,RectangleAnnotation rectangle)
    {
        ArgumentNullException.ThrowIfNull(rectangle);rectangle.Validate();var found=Find(pageNumber,id);if(GroupedAnnotation.Unwrap(found.Item) is not PathAnnotation)throw new NotSupportedException("UpdateRectangle requires a rectangle primitive.");Budget(Page(pageNumber),new(rectangle.Creator,rectangle.LastModificationDate,rectangle.Remark,rectangle.Visible,rectangle.ReadOnly),found.Item);Charge();var next=maximum;var cs=rgbId??new OfdId(checked(++next));var annotation=PathAnnotation.Create(id,found.Item.GraphicId,cs,rectangle);found.List[found.Index]=PreserveGroups(found.Item,annotation);maximum=next;rgbId=cs;return this;
    }
    /// <summary>Add one plain text line using an existing embedded document font; actual cmap/metrics/outlines validate fit before mutation.</summary>
    public OfdId AddText(int pageNumber,TextAnnotationDefinition definition)=>EditText(pageNumber,null,definition).Id;
    /// <summary>Replace the complete text appearance, preserving annotation and graphic IDs. Does not reflow text or change its kind.</summary>
    public OfdAnnotationEditor UpdateText(int pageNumber,OfdId id,TextAnnotationDefinition definition)
    {_=EditText(pageNumber,id,definition);return this;}
    /// <summary>Add2..32 explicitly positioned same-style text codes as one appearance. No automatic reflow or shaping.</summary>
    public OfdId AddTextCodes(int pageNumber,IReadOnlyList<TextAnnotationDefinition> codes)=>EditTextCodes(pageNumber,null,codes).Id;
    /// <summary>Update an existing multi-code appearance, preserving its annotation/graphic IDs and transparent groups.</summary>
    public OfdAnnotationEditor UpdateTextCodes(int pageNumber,OfdId id,IReadOnlyList<TextAnnotationDefinition> codes)
    {_=EditTextCodes(pageNumber,id,codes);return this;}
    private TextAnnotation EditText(int pageNumber,OfdId? id,TextAnnotationDefinition definition)
    {ArgumentNullException.ThrowIfNull(definition);return (TextAnnotation)EditTextCore(pageNumber,id,[definition]);}
    private AnnotationAppearance EditTextCodes(int pageNumber,OfdId? id,IReadOnlyList<TextAnnotationDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);var codes=definitions.Take(33).ToArray();
        if(codes.Length is <2 or >32||codes.Any(c=>c is null))throw new ArgumentException("Expected2..32 nonnull text code definitions.");
        return EditTextCore(pageNumber,id,codes);
    }
    private AnnotationAppearance EditTextCore(int pageNumber,OfdId? id,TextAnnotationDefinition[] codes)
    {
        foreach(var code in codes)code.Validate();
        if(codes.Sum(c=>(long)c.Text.Length)>4096)throw new InvalidDataException("Multi-code annotation text exceeds4096 UTF16 units.");
        var definition=codes[0];var shared=definition with{Text="",X=0,Y=0};
        if(codes.Any(c=>(c with{Text="",X=0,Y=0})!=shared))throw new NotSupportedException("Text codes require identical frame, style, font and metadata.");
        var page=Page(pageNumber);var found=id is{}old?Find(pageNumber,old):default;
        if(id!=null&&(codes.Length==1?GroupedAnnotation.Unwrap(found.Item) is not TextAnnotation:GroupedAnnotation.Unwrap(found.Item) is not MultiCodeTextAnnotation))throw new NotSupportedException("Text update must preserve single-code or multi-code kind.");
        Budget(page,new(definition.Creator,definition.LastModificationDate,definition.Remark,definition.Visible,definition.ReadOnly),found.Item,adds:id==null);Charge();
        var measured=codes.Select(c=>reader.MeasureAnnotationText(c)).ToArray();var next=maximum;var cs=rgbId??new OfdId(checked(++next));var aid=id??new OfdId(checked(++next));var gid=id!=null?found.Item!.GraphicId:new OfdId(checked(++next));
        var singles=codes.Select((c,i)=>TextAnnotation.Create(aid,gid,cs,c,measured[i])).ToArray();AnnotationAppearance annotation=codes.Length==1?singles[0]:MultiCodeTextAnnotation.Create(singles);
        var active=pages.Values.Count(v=>v.Count>0)+(id==null&&(!pages.TryGetValue(page,out var current)||current.Count==0)?1:0);
        var outputParts=reader.Parts.Count-originalAnnotationParts.Count+(active>0?active+1:0)+1+(imageAssets.Count>0?imageAssets.Count+1:0);
        if(outputParts>limits.MaxParts)throw new InvalidDataException("Text annotation output part budget exceeded.");
        long notes=pages.Values.SelectMany(v=>v).Where(a=>id==null||a.Id!=id.Value).Sum(a=>(long)CompositeGraphicUnit.Measure(a.ToXml()).Nodes);notes+=CompositeGraphicUnit.Measure(PreserveGroups(found.Item,annotation).ToXml()).Nodes;
        if(OutputNodes(notes,active,true,imageAssets.Count)>limits.MaxNodes)throw new InvalidDataException("Text annotation output XML node budget exceeded.");
        if(id==null){if(!pages.TryGetValue(page,out var list)){list=[];pages.Add(page,list);indexOrder.Add(page);pagePaths.Add(page,Reserve(PackagePath.Directory(indexPath)+"/OfdrwNet-Page-"+page+".xml"));}list.Add(annotation);}
        else found.List[found.Index]=PreserveGroups(found.Item,annotation);maximum=next;rgbId=cs;return annotation;
    }
    /// <summary>Add one validated selected PNG/JPEG/BMP/static GIF/TIFF Watermark appearance. Encoded bytes are snapshotted; duplicates within this editor share one new resource. The legacy parameter name png is retained for source compatibility.</summary>
    public OfdId AddImage(int pageNumber,ImageAnnotationDefinition image,ReadOnlySpan<byte> png)
        =>EditImage(pageNumber,null,image,png).Id;
    /// <summary>Replace the complete image definition; empty png retains its existing resource. ReadOnly and kind checks apply.</summary>
    public OfdAnnotationEditor UpdateImage(int pageNumber,OfdId id,ImageAnnotationDefinition image,ReadOnlySpan<byte> png=default)
    {_=EditImage(pageNumber,id,image,png);return this;}
    private ImageAnnotation EditImage(int pageNumber,OfdId? id,ImageAnnotationDefinition image,ReadOnlySpan<byte> png)
    {
        ArgumentNullException.ThrowIfNull(image);image.Validate();var page=Page(pageNumber);var found=id is{}old?Find(pageNumber,old):default;
        if(id!=null&&GroupedAnnotation.Unwrap(found.Item) is not ImageAnnotation)throw new NotSupportedException("UpdateImage requires an image primitive.");
        Charge();imageInputWork+=png.Length;if(imageInputWork>128*1024*1024)throw new InvalidDataException("Annotation image input-work budget exceeded.");
        var next=maximum;ImageAsset? asset=null;string? digest=null;var unique=false;var resource=(found.Item==null?null:GroupedAnnotation.Unwrap(found.Item) as ImageAnnotation)?.ResourceId;
        if(!png.IsEmpty)
        {
            if(png.Length>16*1024*1024||png.Length>limits.MaxPartBytes)throw new InvalidDataException("Annotation image encoded asset limit exceeded.");
            var snapshot=png.ToArray();digest=Convert.ToHexString(SHA256.HashData(snapshot));
            if(!imageAssets.TryGetValue(digest,out asset))
            {
                var encoded=imageAssets.Values.Sum(a=>(long)a.Data.Length);var pixels=inputImagePixels+imageAssets.Values.Sum(a=>(long)a.Width*a.Height);
                if(encoded+snapshot.Length>32*1024*1024||inputBinaryBytes+encoded+snapshot.Length>limits.MaxBinaryBytes||inputBytes+encoded+snapshot.Length>limits.MaxTotalBytes||pixels>=8*1024*1024)throw new InvalidDataException("Annotation image aggregate byte/pixel budget exceeded.");
                var format=Ofdrw.Imaging.EncodedImageFormat.Detect(snapshot);var maxPixels=(int)Math.Min(4*1024*1024,8*1024*1024-pixels);int width,height;
                if(format=="PNG"){var decoded=Ofdrw.Imaging.PngImage.Decode(snapshot,maxPixels);width=decoded.Width;height=decoded.Height;}
                else
                {
                    var allowance=128L*1024*1024-imageDecodeWork;if(allowance<=0)throw new InvalidDataException("Annotation raster decode work budget exhausted.");
                    // One non-PNG pool across codecs. Failures keep their whole reservation;
                    // successful duplicates reuse the validated immutable asset without decoding.
                    imageDecodeWork+=allowance;long used;
                    switch(format)
                    {
                        case"JPEG":{var d=Ofdrw.Imaging.JpegDecoder.Decode(snapshot,new(MaxBytes:16*1024*1024,MaxPixels:maxPixels,MaxCoefficientBytes:32*1024*1024,MaxWork:allowance));width=d.Width;height=d.Height;used=d.WorkUnits;break;}
                        case"BMP":{var d=Ofdrw.Imaging.BmpDecoder.Decode(snapshot,new(MaxBytes:16*1024*1024,MaxPixels:maxPixels,MaxWork:allowance));width=d.Width;height=d.Height;used=d.WorkUnits;break;}
                        case"GIF":{var d=Ofdrw.Imaging.GifDecoder.Decode(snapshot,new(MaxBytes:16*1024*1024,MaxPixels:maxPixels,MaxWork:allowance));width=d.Width;height=d.Height;used=d.WorkUnits;break;}
                        case"TIFF":{var d=Ofdrw.Imaging.TiffDecoder.Decode(snapshot,new(MaxBytes:16*1024*1024,MaxPixels:maxPixels,MaxWork:allowance));width=d.Width;height=d.Height;used=d.WorkUnits;break;}
                        default:throw new NotSupportedException("Image annotation codec is unsupported.");
                    }
                    imageDecodeWork-=allowance-used;
                }
                var media=new OfdId(checked(++next));asset=new(media,Available(PackagePath.Directory(indexPath)+"/OfdrwNet-Image-"+media+(format switch{"JPEG"=>".jpg","BMP"=>".bmp","GIF"=>".gif","TIFF"=>".tif",_=>".png"})),snapshot,width,height,format);unique=true;
            }
            resource=asset.Id;
        }
        if(resource==null)throw new ArgumentException("Adding an image annotation requires supported encoded raster data.");
        var annotationId=id??new OfdId(checked(++next));var graphic=id!=null?found.Item!.GraphicId:new OfdId(checked(++next));var annotation=ImageAnnotation.Create(annotationId,graphic,resource.Value,image);
        Budget(page,annotation.Metadata,found.Item,adds:id==null,needsRgb:false,newImages:unique?1:0);
        var active=pages.Values.Count(v=>v.Count>0)+(id==null&&(!pages.TryGetValue(page,out var current)||current.Count==0)?1:0);var assets=imageAssets.Count+(unique?1:0);
        var outputParts=reader.Parts.Count-originalAnnotationParts.Count+(active>0?active+1:0)+(rgbId!=null?1:0)+(assets>0?assets+1:0);
        if(outputParts>limits.MaxParts)throw new InvalidDataException("Annotation image output part budget exceeded.");
        // Reserve actual record/container nodes before committing image identities/resources.
        long notes=pages.Values.SelectMany(v=>v).Where(a=>id==null||a.Id!=id.Value).Sum(a=>(long)CompositeGraphicUnit.Measure(a.ToXml()).Nodes);notes+=CompositeGraphicUnit.Measure(PreserveGroups(found.Item,annotation).ToXml()).Nodes;
        if(OutputNodes(notes,active,rgbId!=null,assets)>limits.MaxNodes)throw new InvalidDataException("Annotation image output XML node budget exceeded.");
        if(unique){imageResourcePath??=Reserve(PackagePath.Directory(indexPath)+"/OfdrwNet-Images.xml");reserved.Add(asset!.Path);imageAssets.Add(digest!,asset);}
        if(id==null)
        {if(!pages.TryGetValue(page,out var list)){list=[];pages.Add(page,list);indexOrder.Add(page);pagePaths.Add(page,Reserve(PackagePath.Directory(indexPath)+"/OfdrwNet-Page-"+page+".xml"));}list.Add(annotation);}
        else found.List[found.Index]=PreserveGroups(found.Item,annotation);
        maximum=next;return annotation;
    }
    private string Available(string basis)
    {basis=PackagePath.Resolve("",basis);var path=basis;for(var i=1;reserved.Contains(path);i++)path=basis+"-"+i.ToString(System.Globalization.CultureInfo.InvariantCulture);return path;}
    /// <summary>Moves to the end of the destination annotation order; moving to the same page is a no-op.</summary>
    public OfdAnnotationEditor Move(int pageNumber,OfdId id,int destinationPage)
    {
        var found=Find(pageNumber,id);var destination=Page(destinationPage);if(Page(pageNumber)==destination)return this;
        if(pages.TryGetValue(destination,out var target)&&target.Count>=limits.MaxAnnotationsPerPage)throw new InvalidDataException("Destination annotation count limit exceeded.");Charge();
        if(target==null){target=[];pages.Add(destination,target);indexOrder.Add(destination);pagePaths.Add(destination,Reserve(PackagePath.Directory(indexPath)+"/OfdrwNet-Page-"+destination+".xml"));}
        found.List.RemoveAt(found.Index);target.Add(found.Item.WithLastModificationDate(modificationDate));return this;
    }
    public OfdAnnotationEditor Remove(int pageNumber,OfdId id){var found=Find(pageNumber,id);Charge();found.List.RemoveAt(found.Index);return this;}
    public OfdPackageBuilder Build()
    {
        var document=reader.ReadXmlPart(reader.GetDocumentPath());var root=document.Root!;root.Elements(OfdXml.Namespace+"Annotations").Remove();root.RequireElement("CommonData").RequireElement("MaxUnitID").Value=maximum.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var changes=new SortedDictionary<string,byte[]>(StringComparer.Ordinal);void Xml(string p,XDocument x)=>changes.Add(p,OfdXml.Serialize(x));
        var entries=indexOrder.Where(p=>pages[p].Count>0).ToArray();
        if(entries.Length>0)
        {
            root.Add(OfdXml.Element("Annotations","/"+indexPath));
            Xml(indexPath,OfdXml.Document(OfdXml.Element("Annotations",entries.Select(p=>OfdXml.Element("Page",new XAttribute("PageID",p),OfdXml.Element("FileLoc","/"+pagePaths[p]))))));
            foreach(var page in entries)Xml(pagePaths[page],OfdXml.Document(OfdXml.Element("PageAnnot",pages[page].Select(a=>a.ToXml()))));
        }
        if(rgbId is{}cs)
        {
            root.RequireElement("CommonData").Add(OfdXml.Element("DocumentRes","/"+rgbPath));
            Xml(rgbPath,OfdXml.Document(OfdXml.Element("Res",new XAttribute("BaseLoc","."),OfdXml.Element("ColorSpaces",new ColorSpaceDefinition().ToXml(cs)))));
        }
        if(imageAssets.Count>0)
        {
            root.RequireElement("CommonData").Add(OfdXml.Element("DocumentRes","/"+imageResourcePath));
            Xml(imageResourcePath!,OfdXml.Document(OfdXml.Element("Res",new XAttribute("BaseLoc","."),OfdXml.Element("MultiMedias",imageAssets.Values.Select(a=>OfdXml.Element("MultiMedia",new XAttribute("ID",a.Id),new XAttribute("Type","Image"),new XAttribute("Format",a.Format),OfdXml.Element("MediaFile","/"+a.Path)))))));
        }
        Xml(reader.GetDocumentPath(),document);
        var result=new OfdPackageBuilder();using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);hash.AppendData("OFDRW.NET annotation edit v1"u8);long bytes=0;var parts=0;long nodes=0,resources=0,binaryBytes=0;
        void Add(string path,byte[] data)
        {
            if(++parts>limits.MaxParts||data.LongLength>limits.MaxPartBytes||data.LongLength>limits.MaxTotalBytes-bytes)throw new InvalidDataException("Annotation output package budget exceeded.");bytes+=data.LongLength;
            if(path=="OFD.xml"||definitionParts.Contains(path)||changes.ContainsKey(path))
            {
                using var xml=new MemoryStream(data,false);var parsed=OfdXml.Load(xml);nodes+=XmlSnapshot.Measure(parsed,1000000,16*1024*1024).Nodes;
                if(nodes>limits.MaxNodes)throw new InvalidDataException("Annotation output XML node budget exceeded.");
                foreach(var e in parsed.Root!.DescendantsAndSelf())
                {
                    if(e.Name.Namespace==OfdXml.Namespace&&e.Attribute("ID")!=null&&e.Name.LocalName is "Font" or "MultiMedia" or "DrawParam" or "ColorSpace" or "CompositeGraphicUnit")if(++resources>limits.MaxResources)throw new InvalidDataException("Annotation output resource budget exceeded.");
                }
            }
            else {binaryBytes+=data.LongLength;if(binaryBytes>limits.MaxBinaryBytes)throw new InvalidDataException("Annotation output binary budget exceeded.");}
            result.AddPart(path,data);hash.AppendData(Encoding.UTF8.GetBytes(path));hash.AppendData(new byte[]{0});hash.AppendData(SHA256.HashData(data));
        }
        foreach(var path in reader.Parts.Order(StringComparer.Ordinal))if(path!="OFD.xml"&&!changes.ContainsKey(path)&&!originalAnnotationParts.Contains(path))Add(path,reader.ReadPart(path,Math.Min(limits.MaxPartBytes,limits.MaxTotalBytes-bytes)));
        foreach(var change in changes)Add(change.Key,change.Value);
        foreach(var asset in imageAssets.Values)Add(asset.Path,asset.Data);
        var ofd=reader.ReadXmlPart("OFD.xml");var info=ofd.Root!.RequireElement("DocBody").RequireElement("DocInfo");var date=modificationDate.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        info.Elements(OfdXml.Namespace+"ModDate").Remove();info.Add(OfdXml.Element("ModDate",date));info.RequireElement("DocID").Value="annotation-edit-metadata";hash.AppendData(OfdXml.Serialize(ofd));
        info.RequireElement("DocID").Value=Convert.ToHexString(hash.GetHashAndReset().AsSpan(0,16)).ToLowerInvariant();Add("OFD.xml",OfdXml.Serialize(ofd));OfdMerger.ValidateAnnotationOutput(result);return result;
    }
    public void Write(string path)
    {
        // No overwrite: the caller's source and existing output files remain protected.
        if(File.Exists(path))throw new IOException("Annotation target already exists.");Build().Write(path);
    }
}
