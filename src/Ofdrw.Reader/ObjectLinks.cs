using Ofdrw.Core;
using System.Runtime.ExceptionServices;
using System.Xml.Linq;

namespace Ofdrw.Reader;

public sealed record ResolvedObjectLink(OfdId ObjectId,Box Boundary,OfdDestination Destination,string? SourcePath=null,OfdId? TemplateId=null,int TemplateInstance=-1,bool HasExplicitRegion=false)
{public bool IsTemplate=>TemplateId!=null;
    /// <summary>Inclusive hit test in the validated page-world rectangle; no action is executed.</summary>
    public bool HitTest(Point worldPoint)=>worldPoint.X>=Boundary.X&&worldPoint.Y>=Boundary.Y&&worldPoint.X<=Boundary.X+Boundary.Width&&worldPoint.Y<=Boundary.Y+Boundary.Height;
}
public sealed record ObjectLinkUsage(int PhysicalLinkedPages,int PhysicalLinks,int ValidatedScopes,int CachedFailures,int ResolvedLinks,long PageModelInputBytes,long TemplateReferenceWork=0,long TemplatePathWorkBytes=0);

public sealed record ResolvedExternalObjectLink(OfdId ObjectId,Box Boundary,string Uri,string? Base,string? SourcePath=null,OfdId? TemplateId=null,int TemplateInstance=-1,bool HasExplicitRegion=false)
    {
    public bool IsTemplate=>TemplateId!=null;
    /// <summary>Inclusive hit test in the validated page-world rectangle; the URI is never resolved or executed.</summary>
    public bool HitTest(Point worldPoint)=>worldPoint.X>=Boundary.X&&worldPoint.Y>=Boundary.Y&&worldPoint.X<=Boundary.X+Boundary.Width&&worldPoint.Y<=Boundary.Y+Boundary.Height;
}
public sealed record ResolvedUnsupportedAction(OfdId ObjectId,string OwnerKind,string Kind,string? Event,string? SourcePath=null,OfdId? TemplateId=null,int TemplateInstance=-1)
{
    public bool IsTemplate=>TemplateId!=null;
}
public sealed partial class OfdReader
{
    private int physicalLinkedPages,physicalLinks,resolvedLinkInstances;private long pageModelInputBytes,templateLinkWork;
    private readonly Dictionary<(string Document,string Page),IReadOnlyList<ResolvedObjectLink>> resolvedLinks=[];
    private readonly Dictionary<string,IReadOnlyDictionary<OfdId,int>> linkOwnerCounts=new(StringComparer.Ordinal);
    private readonly Dictionary<(string Document,string Page),ExceptionDispatchInfo> linkFailures=[];
    public ObjectLinkUsage ObjectLinkUsage{get{EnsureOpen();return new(physicalLinkedPages,physicalLinks,resolvedLinks.Count,linkFailures.Count,resolvedLinkInstances,pageModelInputBytes,templateLinkWork,templatePathWorkBytes);}}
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
    /// <summary>Supported default-Boundary/explicit-rectangle CLICK instances in whole-source order; Boundary is the actual world hit rectangle. No action is executed.</summary>
    public IReadOnlyList<ResolvedObjectLink> GetPageLinks(int pageNumber,int documentIndex=0)
    {
        var key=(GetDocumentPath(documentIndex),GetPagePath(pageNumber,documentIndex));if(resolvedLinks.TryGetValue(key,out var cached))return cached;if(linkFailures.TryGetValue(key,out var failure))failure.Throw();
        if(resolvedLinks.Count+linkFailures.Count>=4096)throw new InvalidDataException("Reader validated object-link scope budget exceeded.");
        try
        {
            var page=GetPage(pageNumber,documentIndex);var area=GetPageArea(pageNumber,documentIndex);
            if(page.Templates.Count>=4096)throw new InvalidDataException("Object-link template references exceed4095 per host.");
            var sources=new List<(OfdPage Page,string Path,OfdId? Template,int Instance,LayerType Order)>();var expanded=page.Links.Count;
            for(var i=0;i<page.Templates.Count;i++)
            {
                if(templateLinkWork>=1000000)throw new InvalidDataException("Reader template-link reference work exceeds1000000.");templateLinkWork++;
                var reference=page.Templates[i];var template=GetTemplate(reference.Id,documentIndex);expanded+=template.Links.Count;
                if(expanded>256)throw new InvalidDataException("Expanded page object-link instances exceed256.");
                // As pinned Java, first-level template references have no geometric transform;
                // nested references are ineffective on read (merge/edit still refuse them).
                if(template.Links.Count>0)sources.Add((template,GetTemplatePath(reference.Id,documentIndex),reference.Id,i,reference.Order??LayerType.Body));
            }
            if(expanded>4096-resolvedLinkInstances)throw new InvalidDataException("Reader aggregate resolved object-link instances exceed4096.");
            if(page.Links.Count>0)sources.Add((page,key.Item2,null,-1,LayerType.Body));
            if(expanded==0){cached=Array.Empty<ResolvedObjectLink>();resolvedLinks.Add(key,cached);return cached;}
            var links=new List<ResolvedObjectLink>();
            foreach(var source in sources.OrderBy(s=>s.Order))
            {
                if(!linkOwnerCounts.TryGetValue(source.Path,out var ids))
                {
                    if(source.Page.Objects.Count>100000)throw new InvalidDataException("Object-link source object lookup exceeds100000.");
                    var wanted=source.Page.Links.Select(l=>l.ObjectId).ToHashSet();var counts=new Dictionary<OfdId,int>();
                    foreach(var graphic in source.Page.Objects)if(graphic.Id is{}id&&wanted.Contains(id))counts[id]=counts.GetValueOrDefault(id)+1;
                    ids=counts;linkOwnerCounts.Add(source.Path,ids);
                }
                foreach(var link in source.Page.Links)
                {
                    if(ids.GetValueOrDefault(link.ObjectId)!=1)throw new InvalidDataException("Linked object ID is ambiguous in its physical page/template.");
                    OfdObjectLink.ValidateViewport(link.HitBox,area);links.Add(new(link.ObjectId,link.HitBox,ResolveLinkTarget(link.Target,documentIndex),source.Path,source.Template,source.Instance,link.Region!=null));
                }
            }
            cached=links.AsReadOnly();resolvedLinks.Add(key,cached);resolvedLinkInstances+=links.Count;return cached;
        }
        catch(Exception error)when(error is IOException or InvalidDataException or ArgumentException or NotSupportedException or FormatException or OverflowException or KeyNotFoundException or System.Xml.XmlException)
        {if(linkFailures.Count<4096)linkFailures.TryAdd(key,ExceptionDispatchInfo.Capture(error));throw;}
    }

    private readonly Dictionary<(string Document,string Page),IReadOnlyList<ResolvedExternalObjectLink>> resolvedExternalLinks=[];
    private readonly Dictionary<string,IReadOnlyDictionary<OfdId,int>> externalLinkOwnerCounts=new(StringComparer.Ordinal);
    private readonly Dictionary<(string Document,string Page),ExceptionDispatchInfo> externalLinkFailures=[];
    private int resolvedExternalLinkInstances;
    public (int ValidatedScopes,int CachedFailures,int ResolvedLinks) ExternalObjectLinkUsage=>new(resolvedExternalLinks.Count,externalLinkFailures.Count,resolvedExternalLinkInstances);
    /// <summary>Supported default-Boundary/explicit-rectangle CLICK URI instances in whole-source order. The URI and optional Base are validated bounded ASCII references and are never opened, resolved or executed.</summary>
    public IReadOnlyList<ResolvedExternalObjectLink> GetPageExternalLinks(int pageNumber,int documentIndex=0)
    {
        var key=(GetDocumentPath(documentIndex),GetPagePath(pageNumber,documentIndex));if(resolvedExternalLinks.TryGetValue(key,out var cached))return cached;if(externalLinkFailures.TryGetValue(key,out var failure))failure.Throw();
        if(resolvedExternalLinks.Count+externalLinkFailures.Count>=4096)throw new InvalidDataException("Reader validated external object-link scope budget exceeded.");
        try
        {
            var page=GetPage(pageNumber,documentIndex);var area=GetPageArea(pageNumber,documentIndex);
            if(page.Templates.Count>=4096)throw new InvalidDataException("External object-link template references exceed4095 per host.");
            var sources=new List<(OfdPage Page,string Path,OfdId? Template,int Instance,LayerType Order)>();var expanded=page.ExternalLinks.Count;
            for(var i=0;i<page.Templates.Count;i++)
            {
                if(templateLinkWork>=1000000)throw new InvalidDataException("Reader template-link reference work exceeds1000000.");templateLinkWork++;
                var reference=page.Templates[i];var template=GetTemplate(reference.Id,documentIndex);expanded+=template.ExternalLinks.Count;
                if(expanded>256)throw new InvalidDataException("Expanded page external object-link instances exceed256.");
                if(template.ExternalLinks.Count>0)sources.Add((template,GetTemplatePath(reference.Id,documentIndex),reference.Id,i,reference.Order??LayerType.Body));
            }
            if(expanded>4096-resolvedExternalLinkInstances)throw new InvalidDataException("Reader aggregate resolved external object-link instances exceed4096.");
            if(page.ExternalLinks.Count>0)sources.Add((page,key.Item2,null,-1,LayerType.Body));
            if(expanded==0){cached=Array.Empty<ResolvedExternalObjectLink>();resolvedExternalLinks.Add(key,cached);return cached;}
            var links=new List<ResolvedExternalObjectLink>();
            foreach(var source in sources.OrderBy(s=>s.Order))
            {
                if(!externalLinkOwnerCounts.TryGetValue(source.Path,out var ids))
                {
                    if(source.Page.Objects.Count>100000)throw new InvalidDataException("External object-link source object lookup exceeds100000.");
                    var wanted=source.Page.ExternalLinks.Select(l=>l.ObjectId).ToHashSet();var counts=new Dictionary<OfdId,int>();
                    foreach(var graphic in source.Page.Objects)if(graphic.Id is{}id&&wanted.Contains(id))counts[id]=counts.GetValueOrDefault(id)+1;
                    ids=counts;externalLinkOwnerCounts.Add(source.Path,ids);
                }
                foreach(var link in source.Page.ExternalLinks)
                {
                    if(ids.GetValueOrDefault(link.ObjectId)!=1)throw new InvalidDataException("External linked object ID is ambiguous in its physical page/template.");
                    OfdObjectLink.ValidateViewport(link.HitBox,area);links.Add(new(link.ObjectId,link.HitBox,link.Uri,link.Base,source.Path,source.Template,source.Instance,link.Region!=null));
                }
            }
            cached=links.AsReadOnly();resolvedExternalLinks.Add(key,cached);resolvedExternalLinkInstances+=links.Count;return cached;
        }
        catch(Exception error)when(error is IOException or InvalidDataException or ArgumentException or NotSupportedException or FormatException or OverflowException or KeyNotFoundException or System.Xml.XmlException)
        {if(externalLinkFailures.Count<4096)externalLinkFailures.TryAdd(key,ExceptionDispatchInfo.Capture(error));throw;}
    }
    private readonly Dictionary<(string Document,string Page),IReadOnlyList<ResolvedUnsupportedAction>> resolvedUnsupportedActions=[];
    private readonly Dictionary<(string Document,string Page),ExceptionDispatchInfo> unsupportedActionFailures=[];
    private int resolvedUnsupportedActionInstances;
    public (int ValidatedScopes,int CachedFailures,int ResolvedActions) UnsupportedActionUsage=>new(resolvedUnsupportedActions.Count,unsupportedActionFailures.Count,resolvedUnsupportedActionInstances);
    /// <summary>Well-formed actions this port records but never executes or exports. Page loading is tolerated; structural malformed actions still refuse.</summary>
    public IReadOnlyList<ResolvedUnsupportedAction> GetPageUnsupportedActions(int pageNumber,int documentIndex=0)
    {
        var key=(GetDocumentPath(documentIndex),GetPagePath(pageNumber,documentIndex));if(resolvedUnsupportedActions.TryGetValue(key,out var cached))return cached;if(unsupportedActionFailures.TryGetValue(key,out var failure))failure.Throw();
        if(resolvedUnsupportedActions.Count+unsupportedActionFailures.Count>=4096)throw new InvalidDataException("Reader validated unsupported-action scope budget exceeded.");
        try
        {
            var page=GetPage(pageNumber,documentIndex);var sources=new List<(OfdPage Page,string Path,OfdId? Template,int Instance,LayerType Order)>();var expanded=page.UnsupportedActions.Count;
            for(var i=0;i<page.Templates.Count;i++)
            {
                if(templateLinkWork>=1000000)throw new InvalidDataException("Reader template-link reference work exceeds1000000.");templateLinkWork++;
                var reference=page.Templates[i];var template=GetTemplate(reference.Id,documentIndex);expanded+=template.UnsupportedActions.Count;
                if(expanded>256)throw new InvalidDataException("Expanded page unsupported-action instances exceed256.");
                if(template.UnsupportedActions.Count>0)sources.Add((template,GetTemplatePath(reference.Id,documentIndex),reference.Id,i,reference.Order??LayerType.Body));
            }
            if(expanded>4096-resolvedUnsupportedActionInstances)throw new InvalidDataException("Reader aggregate resolved unsupported-action instances exceed4096.");
            if(page.UnsupportedActions.Count>0)sources.Add((page,key.Item2,null,-1,LayerType.Body));
            if(expanded==0){cached=Array.Empty<ResolvedUnsupportedAction>();resolvedUnsupportedActions.Add(key,cached);return cached;}
            var result=new List<ResolvedUnsupportedAction>();
            foreach(var source in sources.OrderBy(s=>s.Order))foreach(var action in source.Page.UnsupportedActions)result.Add(new(action.ObjectId,action.OwnerKind,action.Kind,action.Event,source.Path,source.Template,source.Instance));
            cached=result.AsReadOnly();resolvedUnsupportedActions.Add(key,cached);resolvedUnsupportedActionInstances+=result.Count;return cached;
        }
        catch(Exception error)when(error is IOException or InvalidDataException or ArgumentException or NotSupportedException or FormatException or OverflowException or KeyNotFoundException or System.Xml.XmlException)
        {if(unsupportedActionFailures.Count<4096)unsupportedActionFailures.TryAdd(key,ExceptionDispatchInfo.Capture(error));throw;}
    }
    public void ValidateAllLinks(int documentIndex=0)
    {var count=GetPageCount(documentIndex);if(count>1000)throw new InvalidDataException("Object-link document exceeds1000pages.");for(var i=1;i<=count;i++){_=GetPageLinks(i,documentIndex);_=GetPageExternalLinks(i,documentIndex);_=GetPageUnsupportedActions(i,documentIndex);}}
}
