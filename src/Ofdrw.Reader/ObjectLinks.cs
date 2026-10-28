using Ofdrw.Core;
using System.Runtime.ExceptionServices;
using System.Xml.Linq;

namespace Ofdrw.Reader;

public sealed record ResolvedObjectLink(OfdId ObjectId,Box Boundary,OfdDestination Destination);
public sealed record ObjectLinkUsage(int PhysicalLinkedPages,int PhysicalLinks,int ValidatedScopes,int CachedFailures,int ResolvedLinks,long PageModelInputBytes);

public sealed partial class OfdReader
{
    private int physicalLinkedPages,physicalLinks,resolvedLinkInstances;private long pageModelInputBytes;
    private readonly Dictionary<(string Document,string Page),IReadOnlyList<ResolvedObjectLink>> resolvedLinks=[];
    private readonly Dictionary<(string Document,string Page),ExceptionDispatchInfo> linkFailures=[];
    public ObjectLinkUsage ObjectLinkUsage{get{EnsureOpen();return new(physicalLinkedPages,physicalLinks,resolvedLinks.Count,linkFailures.Count,resolvedLinkInstances,pageModelInputBytes);}}
    private int PreflightObjectLinks(XDocument xml)
    {
        var count=xml.Descendants().Count(e=>e.Name.LocalName=="Actions");
        if(count>256||count>4096-physicalLinks||count>0&&physicalLinkedPages>=1000)throw new InvalidDataException("Reader aggregate physical object-link definition budget exceeded.");return count;
    }
    public OfdDestination ResolveLinkTarget(NavigationTarget target,int documentIndex=0)
    {
        ArgumentNullException.ThrowIfNull(target);target.Validate();var nav=GetNavigation(documentIndex);
        var destination=target.Destination??nav.Bookmarks.FirstOrDefault(b=>b.Name==target.Bookmark)?.Destination??throw new InvalidDataException("Object link references an undeclared bookmark.");
        var document=GetDocument(documentIndex);if(document.Pages.Count>1000)throw new InvalidDataException("Object-link page lookup exceeds1000.");
        var number=-1;for(var i=0;i<document.Pages.Count;i++)if(document.Pages[i].Id==destination.PageId){number=i+1;break;}
        if(number<1)throw new InvalidDataException("Object-link destination is not a page of this document.");
        OfdNavigation.ValidateDestination(destination,GetPageArea(number,documentIndex));return destination;
    }
    /// <summary>Default-Boundary CLICK links on host objects, in source order. No action is executed.</summary>
    public IReadOnlyList<ResolvedObjectLink> GetPageLinks(int pageNumber,int documentIndex=0)
    {
        var key=(GetDocumentPath(documentIndex),GetPagePath(pageNumber,documentIndex));if(resolvedLinks.TryGetValue(key,out var cached))return cached;if(linkFailures.TryGetValue(key,out var failure))failure.Throw();
        if(resolvedLinks.Count+linkFailures.Count>=4096)throw new InvalidDataException("Reader validated object-link scope budget exceeded.");
        try
        {
            var page=GetPage(pageNumber,documentIndex);var area=GetPageArea(pageNumber,documentIndex);
            if(page.Links.Count>4096-resolvedLinkInstances)throw new InvalidDataException("Reader aggregate resolved object-link instances exceed4096.");
            foreach(var template in page.Templates)if(GetTemplate(template.Id,documentIndex).Links.Count>0)throw new NotSupportedException("Template object links require instance-specific semantics and are unsupported.");
            if(page.Links.Count==0){cached=Array.Empty<ResolvedObjectLink>();resolvedLinks.Add(key,cached);return cached;}
            if(page.Objects.Count>100000)throw new InvalidDataException("Object-link host object lookup exceeds100000.");
            var ids=page.Objects.Where(o=>o.Id!=null).GroupBy(o=>o.Id!.Value).ToDictionary(g=>g.Key,g=>g.Count());var links=new List<ResolvedObjectLink>();
            foreach(var link in page.Links)
            {if(ids.GetValueOrDefault(link.ObjectId)!=1)throw new InvalidDataException("Linked object ID is ambiguous in its host page.");OfdObjectLink.ValidateViewport(link.Boundary,area);links.Add(new(link.ObjectId,link.Boundary,ResolveLinkTarget(link.Target,documentIndex)));}
            cached=links.AsReadOnly();resolvedLinks.Add(key,cached);resolvedLinkInstances+=links.Count;return cached;
        }
        catch(Exception error)when(error is IOException or InvalidDataException or ArgumentException or NotSupportedException or FormatException or OverflowException or KeyNotFoundException or System.Xml.XmlException)
        {if(linkFailures.Count<4096)linkFailures.TryAdd(key,ExceptionDispatchInfo.Capture(error));throw;}
    }
    public void ValidateAllLinks(int documentIndex=0)
    {var count=GetPageCount(documentIndex);if(count>1000)throw new InvalidDataException("Object-link document exceeds1000pages.");for(var i=1;i<=count;i++)_=GetPageLinks(i,documentIndex);}
}
