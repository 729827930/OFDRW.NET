using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

/// <summary>Dedicated unsigned single-document rectangle annotation editor. Body, font and image bytes/IDs remain intact.
/// Removing annotations is not redaction; unreferenced original resources may remain in the package.</summary>
public sealed class OfdAnnotationEditor
{
    private readonly OfdReader reader;
    private readonly DateOnly modificationDate;
    private readonly MergeLimits limits;
    private readonly Dictionary<OfdId,List<PathAnnotation>> pages=[];
    private readonly Dictionary<OfdId,string> pagePaths=[];
    private readonly List<OfdId> indexOrder=[];
    private readonly HashSet<string> originalAnnotationParts=new(StringComparer.Ordinal);
    private readonly HashSet<string> reserved;
    private readonly string indexPath,rgbPath;
    private uint maximum;
    private OfdId? rgbId;
    private readonly int inputResources;
    private readonly HashSet<string> definitionParts;
    private long work;
    public OfdAnnotationEditor(OfdReader reader,DateOnly modificationDate,MergeLimits? limits=null)
    {
        ArgumentNullException.ThrowIfNull(reader);this.reader=reader;this.modificationDate=modificationDate;this.limits=limits??new();
        if(this.limits.MaxParts is <=0 or >10000||this.limits.MaxTotalBytes is <=0 or >128*1024*1024||this.limits.MaxPartBytes is <=0 or >64*1024*1024||this.limits.MaxPages<=0||this.limits.MaxTemplates<=0||this.limits.MaxNodes<=0||this.limits.MaxResources<=0||this.limits.MaxBinaryBytes<=0||this.limits.MaxAnnotations is <1 or >4096||this.limits.MaxAnnotationsPerPage is <1 or >256||this.limits.MaxAnnotationCharacters is <1 or >1024*1024)throw new ArgumentOutOfRangeException(nameof(limits));
        if(reader.Root.Documents.Count!=1)throw new NotSupportedException("Annotation editing currently requires exactly one document body.");
        OfdMerger.ValidateAnnotationBase(reader,this.limits);
        definitionParts=reader.GetDefinitionParts().ToHashSet(StringComparer.Ordinal);
        void Canonical(string path){using var bytes=new MemoryStream(reader.ReadPart(path),false);if(OfdXml.Load(bytes).Root?.Name.Namespace!=OfdXml.Namespace)throw new NotSupportedException("Annotation editing currently requires canonical 2016 XML parts; legacy namespace rewriting is not supported.");}
        foreach(var path in definitionParts.Append("OFD.xml"))Canonical(path);
        inputResources=definitionParts.SelectMany(p=>reader.ReadXmlPart(p).Root!.DescendantsAndSelf()).Count(e=>e.Attribute("ID")!=null&&e.Name.Namespace==OfdXml.Namespace&&e.Name.LocalName is "Font" or "MultiMedia" or "DrawParam" or "ColorSpace");
        var document=reader.GetDocument();maximum=document.MaxUnitId;foreach(var id in reader.GetDefinitionIds())maximum=Math.Max(maximum,id.Value);
        reserved=reader.Parts.ToHashSet(StringComparer.Ordinal);var directory=PackagePath.Directory(reader.GetDocumentPath());var prefix=directory.Length==0?"":directory+"/";
        indexPath=document.Annotations is{}pointer?PackagePath.Resolve(directory,pointer.Trim()):Reserve(prefix+"Annots/OfdrwNet-Annotations.xml");
        if(document.Annotations!=null)originalAnnotationParts.Add(indexPath);
        rgbPath=Reserve(prefix+"Annots/OfdrwNet-RGB.xml");
        foreach(var page in reader.GetAnnotations())
        {
            Canonical(page.PartPath);
            pages.Add(page.PageId,page.Annotations.ToList());indexOrder.Add(page.PageId);pagePaths.Add(page.PageId,page.PartPath);originalAnnotationParts.Add(page.PartPath);
            foreach(var annotation in page.Annotations){maximum=Math.Max(maximum,Math.Max(annotation.Id.Value,annotation.GraphicId.Value));}
        }
        if(document.Annotations!=null)Canonical(indexPath);
        if(pages.Values.Sum(p=>p.Count)>this.limits.MaxAnnotations||pages.Values.Any(p=>p.Count>this.limits.MaxAnnotationsPerPage)||pages.Values.SelectMany(p=>p).Sum(a=>(long)a.Rectangle.Creator.Length+(a.Rectangle.Remark?.Length??0))>this.limits.MaxAnnotationCharacters)throw new InvalidDataException("Input annotation count/metadata budget exceeded.");
    }
    private string Reserve(string basis)
    {basis=PackagePath.Resolve("",basis);var path=basis;for(var i=1;!reserved.Add(path);i++)path=basis+"-"+i.ToString(System.Globalization.CultureInfo.InvariantCulture);return path;}
    private OfdId Page(int number)
    {var all=reader.GetDocument().Pages;if(number<1||number>all.Count)throw new ArgumentOutOfRangeException(nameof(number));return all[number-1].Id;}
    private (List<PathAnnotation> List,int Index,PathAnnotation Item) Find(int pageNumber,OfdId id)
    {id.Validate();var key=Page(pageNumber);if(!pages.TryGetValue(key,out var list))throw new KeyNotFoundException("Page has no annotations.");var index=list.FindIndex(a=>a.Id==id);if(index<0)throw new KeyNotFoundException("Annotation does not belong to the selected page.");var a=list[index];if(a.Rectangle.ReadOnly)throw new NotSupportedException("ReadOnly annotation cannot be updated, moved or removed.");return(list,index,a);}
    private void Charge(){work+=1+pages.Values.Sum(p=>p.Count);if(work>4*1024*1024)throw new InvalidDataException("Annotation edit operation budget exceeded.");}
    private void Budget(OfdId page,RectangleAnnotation? replacement=null,PathAnnotation? removed=null,bool adds=false)
    {
        if(rgbId==null&&inputResources>=limits.MaxResources)throw new InvalidDataException("New annotation color resource exceeds output resource budget.");
        var count=pages.Values.Sum(p=>p.Count)+(adds?1:0);if(count>limits.MaxAnnotations||(pages.TryGetValue(page,out var list)?list.Count:0)+(adds?1:0)>limits.MaxAnnotationsPerPage)throw new InvalidDataException("Annotation count limit exceeded.");
        long chars=pages.Values.SelectMany(x=>x).Sum(a=>(long)a.Rectangle.Creator.Length+(a.Rectangle.Remark?.Length??0));if(removed!=null)chars-=removed.Rectangle.Creator.Length+(removed.Rectangle.Remark?.Length??0);if(replacement!=null)chars+=replacement.Creator.Length+(replacement.Remark?.Length??0);if(chars>limits.MaxAnnotationCharacters)throw new InvalidDataException("Annotation metadata budget exceeded.");
    }
    public OfdId AddRectangle(int pageNumber,RectangleAnnotation rectangle)
    {
        ArgumentNullException.ThrowIfNull(rectangle);rectangle.Validate();var page=Page(pageNumber);Budget(page,rectangle,adds:true);Charge();
        var next=maximum;var cs=rgbId??new OfdId(checked(++next));var id=new OfdId(checked(++next));var graphic=new OfdId(checked(++next));var annotation=PathAnnotation.Create(id,graphic,cs,rectangle);
        if(!pages.TryGetValue(page,out var list)){list=[];pages.Add(page,list);indexOrder.Add(page);pagePaths.Add(page,Reserve(PackagePath.Directory(indexPath)+"/OfdrwNet-Page-"+page+".xml"));}list.Add(annotation);maximum=next;rgbId=cs;return id;
    }
    public OfdAnnotationEditor UpdateRectangle(int pageNumber,OfdId id,RectangleAnnotation rectangle)
    {
        ArgumentNullException.ThrowIfNull(rectangle);rectangle.Validate();var found=Find(pageNumber,id);Budget(Page(pageNumber),rectangle,found.Item);Charge();var next=maximum;var cs=rgbId??new OfdId(checked(++next));var annotation=PathAnnotation.Create(id,found.Item.GraphicId,cs,rectangle);found.List[found.Index]=annotation;maximum=next;rgbId=cs;return this;
    }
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
        Xml(reader.GetDocumentPath(),document);
        var result=new OfdPackageBuilder();using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);hash.AppendData("OFDRW.NET annotation edit v1"u8);long bytes=0;var parts=0;long nodes=0,resources=0;
        void Add(string path,byte[] data)
        {
            if(++parts>limits.MaxParts||data.LongLength>limits.MaxPartBytes||data.LongLength>limits.MaxTotalBytes-bytes)throw new InvalidDataException("Annotation output package budget exceeded.");bytes+=data.LongLength;
            if(path=="OFD.xml"||definitionParts.Contains(path)||changes.ContainsKey(path))
            {
                using var xml=new MemoryStream(data,false);foreach(var e in OfdXml.Load(xml).Root!.DescendantsAndSelf())
                {
                    if(++nodes>limits.MaxNodes)throw new InvalidDataException("Annotation output XML node budget exceeded.");
                    if(e.Name.Namespace==OfdXml.Namespace&&e.Attribute("ID")!=null&&e.Name.LocalName is "Font" or "MultiMedia" or "DrawParam" or "ColorSpace")if(++resources>limits.MaxResources)throw new InvalidDataException("Annotation output resource budget exceeded.");
                }
            }
            result.AddPart(path,data);hash.AppendData(Encoding.UTF8.GetBytes(path));hash.AppendData(new byte[]{0});hash.AppendData(SHA256.HashData(data));
        }
        foreach(var path in reader.Parts.Order(StringComparer.Ordinal))if(path!="OFD.xml"&&!changes.ContainsKey(path)&&!originalAnnotationParts.Contains(path))Add(path,reader.ReadPart(path,Math.Min(limits.MaxPartBytes,limits.MaxTotalBytes-bytes)));
        foreach(var change in changes)Add(change.Key,change.Value);
        var ofd=reader.ReadXmlPart("OFD.xml");var info=ofd.Root!.RequireElement("DocBody").RequireElement("DocInfo");var date=modificationDate.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        info.Elements(OfdXml.Namespace+"ModDate").Remove();info.Add(OfdXml.Element("ModDate",date));info.RequireElement("DocID").Value="annotation-edit-metadata";hash.AppendData(OfdXml.Serialize(ofd));
        info.RequireElement("DocID").Value=Convert.ToHexString(hash.GetHashAndReset().AsSpan(0,16)).ToLowerInvariant();Add("OFD.xml",OfdXml.Serialize(ofd));return result;
    }
    public void Write(string path)
    {
        // No overwrite: the caller's source and existing output files remain protected.
        if(File.Exists(path))throw new IOException("Annotation target already exists.");Build().Write(path);
    }
}
