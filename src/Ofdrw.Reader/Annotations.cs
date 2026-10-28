using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Reader;

public sealed partial class OfdReader
{
    private readonly Dictionary<int,IReadOnlyList<AnnotationPage>> annotations=[];
    /// <summary>Strict supported Path rectangle annotations in index and per-page drawing order. Missing/malformed parts never disappear silently.</summary>
    public IReadOnlyList<AnnotationPage> GetAnnotations(int documentIndex=0)
    {
        EnsureOpen();if(annotations.TryGetValue(documentIndex,out var old))return old;
        var document=GetDocument(documentIndex);var docXml=ReadXmlPart(GetDocumentPath(documentIndex)).Root!;
        if(docXml.Elements(OfdXml.Namespace+"Pages").Count()!=1||docXml.Elements(OfdXml.Namespace+"CommonData").Count()!=1)throw new InvalidDataException("Ambiguous document page/common data for annotation association.");
        var pointers=docXml.Elements(OfdXml.Namespace+"Annotations").ToArray();if(pointers.Length>1)throw new InvalidDataException("Duplicate document Annotations pointer.");
        if(pointers.Length==0){var none=Array.AsReadOnly(Array.Empty<AnnotationPage>());annotations.Add(documentIndex,none);return none;}
        PathAnnotation.Check(pointers[0],"","",true);
        var index=PackagePath.Resolve(PackagePath.Directory(GetDocumentPath(documentIndex)),pointers[0].Value.Trim());
        var occupied=GetDefinitionParts(documentIndex).ToHashSet(StringComparer.Ordinal);
        void BinaryPaths(ResourceCatalog catalog){foreach(var resource in catalog.Resources)if(resource.DataPath is{}path)occupied.Add(path);}
        BinaryPaths(GetResources(documentIndex));for(var i=1;i<=document.Pages.Count;i++)BinaryPaths(GetPageResources(i,documentIndex));foreach(var t in document.Templates)BinaryPaths(GetTemplateResources(t.Id,documentIndex));
        if(index=="OFD.xml"||occupied.Contains(index))throw new InvalidDataException("Annotation index aliases a document part.");
        var xml=ReadXmlPart(index).Root!;if(xml.Name!=OfdXml.Namespace+"Annotations")throw new InvalidDataException("Expected Annotations index.");
        Collection(xml,"Page");var pageIds=new HashSet<OfdId>();var paths=new HashSet<string>(StringComparer.Ordinal){index};var ids=GetDefinitionIds(documentIndex);var total=0;long metadata=0;
        var result=new List<AnnotationPage>();var catalog=GetResources(documentIndex);
        foreach(var page in xml.Elements())
        {
            if(result.Count>=1000)throw new InvalidDataException("Annotation page count limit exceeded.");
            PathAnnotation.Check(page,"PageID","FileLoc");var id=OfdId.Parse(page.RequireAttribute("PageID"));
            if(!document.Pages.Any(p=>p.Id==id)||!pageIds.Add(id))throw new InvalidDataException("Unknown or duplicate annotation PageID.");
            var loc=page.RequireElement("FileLoc");PathAnnotation.Check(loc,"","",true);
            var path=PackagePath.Resolve(PackagePath.Directory(index),loc.Value.Trim());
            if(path=="OFD.xml"||occupied.Contains(path)||!paths.Add(path))throw new InvalidDataException("Duplicate/aliased annotation part.");
            var root=ReadXmlPart(path).Root!;if(root.Name!=OfdXml.Namespace+"PageAnnot")throw new InvalidDataException("Expected PageAnnot.");Collection(root,"Annot");var list=new List<PathAnnotation>();
            foreach(var e in root.Elements())
            {
                if(list.Count>=256||++total>4096)throw new InvalidDataException("Annotation count limit exceeded.");
                var annotation=PathAnnotation.Parse(e,catalog.GetColorSpace,document.DefaultColorSpace,parsing);
                metadata+=annotation.Rectangle.Creator.Length+(annotation.Rectangle.Remark?.Length??0);if(metadata>1024*1024)throw new InvalidDataException("Annotation metadata budget exceeded.");
                if(!ids.Add(annotation.Id)||!ids.Add(annotation.GraphicId))throw new InvalidDataException("Annotation IDs collide with document/annotation definitions.");list.Add(annotation);
            }
            result.Add(new(id,path,list.AsReadOnly()));
        }
        var readOnly=result.AsReadOnly();annotations.Add(documentIndex,readOnly);return readOnly;
    }
    private static void Collection(XElement root,string child)
    {
        if(root.Name.Namespace!=OfdXml.Namespace||root.Attributes().Any(a=>!a.IsNamespaceDeclaration)||root.Elements().Any(e=>e.Name!=OfdXml.Namespace+child)||root.Nodes().OfType<XText>().Any(t=>!string.IsNullOrWhiteSpace(t.Value)))throw new NotSupportedException("Unsupported annotation collection structure.");
    }
    /// <summary>XML definition roles, not filename suffixes: a binary resource named .xml is never parsed as XML.</summary>
    public IReadOnlyList<string> GetDefinitionParts(int documentIndex=0)
    {
        var document=GetDocument(documentIndex);if(document.Pages.Count>1000||document.Templates.Count>1000)throw new InvalidDataException("Annotation document page/template budget exceeded.");
        var result=new HashSet<string>(StringComparer.Ordinal){GetDocumentPath(documentIndex)};foreach(var p in GetResourcePaths(documentIndex))result.Add(p);
        void Page(string path,OfdPage page)
        {result.Add(path);foreach(var r in page.ResourcePaths)result.Add(PackagePath.Resolve(PackagePath.Directory(path),r));if(result.Count>10000)throw new InvalidDataException("Annotation definition-part limit exceeded.");}
        for(var i=1;i<=document.Pages.Count;i++)Page(GetPagePath(i,documentIndex),GetPage(i,documentIndex));
        foreach(var t in document.Templates)Page(GetTemplatePath(t.Id,documentIndex),GetTemplate(t.Id,documentIndex));return Array.AsReadOnly(result.ToArray());
    }
    /// <summary>Known document/page/template/resource definition IDs; scoped duplicate resource IDs are retained as one occupied value.</summary>
    public HashSet<OfdId> GetDefinitionIds(int documentIndex=0)
    {
        var ids=new HashSet<OfdId>();long nodes=0;
        foreach(var path in GetDefinitionParts(documentIndex))foreach(var e in ReadXmlPart(path).Root!.DescendantsAndSelf())
        {if(++nodes>1000000)throw new InvalidDataException("Annotation XML definition budget exceeded.");if(e.Attribute("ID")is{}id)ids.Add(OfdId.Parse(id.Value));}
        return ids;
    }
}
