using Ofdrw.Core;

namespace Ofdrw.Writer;

public sealed partial class FixedDocumentBuilder
{
    /// <summary>Optional immutable internal bookmarks/outlines. Every Build validates all resolved
    /// targets against the current body pages and their effective viewports. No external actions,
    /// automatic execution, GUI enforcement or full Java mutable-navigation API parity.</summary>
    public OfdNavigation? Navigation {get;set;}

    private OfdPage[]? BuildNavigationSnapshot(OfdNavigation navigation,out Dictionary<OfdId,OfdPage>? builtTemplates)
    {
        builtTemplates=null;
        if(!navigation.HasContent&&!pages.Any(p=>p.HasObjectLinks))return null; // Preserve the existing no-action path.
        if(pages.Count>1000)throw new InvalidDataException("Writer navigation page lookup exceeds1000pages.");
        var models=pages.Select(p=>p.Build()).ToArray();
        var definitions=templates.ToDictionary(t=>t.Definition.Id);
        var cachedTemplates=new Dictionary<OfdId,OfdPage>();
        var areas=new Dictionary<OfdId,PageArea>();
        for(var i=0;i<models.Length;i++)
        {
            var model=models[i];var area=model.Area;
            if(area==null)
            {
                if(model.Templates.Count>=4096)throw new InvalidDataException("Writer navigation template reference lookup exceeds Reader bounds.");
                var highest=-1;
                // Match the existing Reader effective-area rule, including definition order and
                // first occurrence for a tie. Reference Order still controls drawing independently.
                foreach(var reference in model.Templates)
                {
                    var template=definitions[reference.Id];
                    if(!cachedTemplates.TryGetValue(reference.Id,out var snapshot))
                    {snapshot=template.Page.Build();cachedTemplates.Add(reference.Id,snapshot);}
                    if(snapshot.Area?.EffectiveBox!=null&&(int)template.Definition.Order>highest)
                    {area=snapshot.Area;highest=(int)template.Definition.Order;}
                }
            }
            areas.Add(pages[i].Id,area??new PageArea(DefaultPageBox));
        }
        foreach(var destination in navigation.Destinations())
        {
            if(!areas.TryGetValue(destination.PageId,out var area))
                throw new InvalidDataException("Writer navigation target is not a body page of this document.");
            OfdNavigation.ValidateDestination(destination,area);
        }
        var bookmarks=navigation.Bookmarks.ToDictionary(b=>b.Name,b=>b.Destination,StringComparer.Ordinal);
        var physicalLinks=0;var linkedPages=0;
        for(var i=0;i<models.Length;i++)
        {
            var links=models[i].Links;
            if(links.Count==0)continue;
            if(++linkedPages>1000||links.Count>4096-physicalLinks)
                throw new InvalidDataException("Writer aggregate object-link definition budget exceeds Reader bounds.");
            physicalLinks+=links.Count;
            foreach(var link in links)
            {
                OfdObjectLink.ValidateViewport(link.HitBox,areas[pages[i].Id]);
                var destination=link.Target.Destination??(bookmarks.TryGetValue(link.Target.Bookmark!,out var named)?named:
                    throw new InvalidDataException("Writer object link references an undeclared bookmark."));
                if(!areas.TryGetValue(destination.PageId,out var targetArea))
                    throw new InvalidDataException("Writer object-link target is not a body page of this document.");
                OfdNavigation.ValidateDestination(destination,targetArea);
            }
        }
        builtTemplates=cachedTemplates;return models;
    }
}
