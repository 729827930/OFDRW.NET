using Ofdrw.Core;
using System.Xml.Linq;
using System.Runtime.ExceptionServices;

namespace Ofdrw.Reader;

public sealed record NavigationUsage(int Definitions,int OutlineOccurrences,int Bookmarks,long TextCharacters,long DocumentModelInputBytes);
public sealed partial class OfdReader
{
    private readonly HashSet<string> validatedNavigation=new(StringComparer.Ordinal);
    private readonly Dictionary<string,ExceptionDispatchInfo> navigationFailures=new(StringComparer.Ordinal);
    private int navigationDefinitions,navigationOutlines,navigationBookmarks;private long navigationCharacters;
    public NavigationUsage NavigationUsage{get{EnsureOpen();return new(navigationDefinitions,navigationOutlines,navigationBookmarks,navigationCharacters,documentModelInputBytes);}}
    private readonly record struct NavigationCharge(int Definitions,int Outlines,int Bookmarks,long Characters);
    private NavigationCharge PreflightNavigationDefinition(XDocument xml)
    {
        var roots=xml.Root!.Elements().Where(e=>e.Name==OfdXml.Namespace+"Outlines"||e.Name==OfdXml.Namespace+"Bookmarks");int outlines=0,bookmarks=0;long characters=0;
        foreach(var root in roots)foreach(var element in root.DescendantsAndSelf())
        {
            if(element.Name==OfdXml.Namespace+"OutlineElem")outlines++;
            if(root.Name==OfdXml.Namespace+"Bookmarks"&&ReferenceEquals(element.Parent,root)&&element.Name==OfdXml.Namespace+"Bookmark")bookmarks++;
            foreach(var attribute in element.Attributes().Where(a=>a.Name.Namespace==XNamespace.None&&a.Name.LocalName is "Title"or"Name"))characters+=attribute.Value.Length;
            if(outlines>512||bookmarks>256||characters>65536)throw new InvalidDataException("Navigation per-definition count/text budget exceeded before model construction.");
        }
        var definitions=outlines+bookmarks>0?1:0;
        if(definitions>128-navigationDefinitions||outlines>4096-navigationOutlines||bookmarks>2048-navigationBookmarks||characters>1024*1024-navigationCharacters)throw new InvalidDataException("Reader aggregate distinct navigation definition/count/text budget exceeded.");return new(definitions,outlines,bookmarks,characters);
    }
    private void RetainNavigationDefinition(NavigationCharge c){navigationDefinitions+=c.Definitions;navigationOutlines+=c.Outlines;navigationBookmarks+=c.Bookmarks;navigationCharacters+=c.Characters;}
    /// <summary>Immutable bounded inline bookmarks/outlines. Validates actual page-ID scope and XYZ viewports.</summary>
    public OfdNavigation GetNavigation(int documentIndex=0)
    {
        EnsureOpen();var navigation=GetDocument(documentIndex).Navigation;var path=GetDocumentPath(documentIndex);if(validatedNavigation.Contains(path))return navigation;if(navigationFailures.TryGetValue(path,out var failure))failure.Throw();
        try{ValidateNavigation(navigation,documentIndex);validatedNavigation.Add(path);return navigation;}
        catch(Exception error)when(error is IOException or InvalidDataException or ArgumentException or NotSupportedException or FormatException or OverflowException or KeyNotFoundException or System.Xml.XmlException){navigationFailures.Add(path,ExceptionDispatchInfo.Capture(error));throw;}
    }
    public void ValidateNavigation(OfdNavigation navigation,int documentIndex=0)
    {
        ArgumentNullException.ThrowIfNull(navigation);var document=GetDocument(documentIndex);if(!navigation.HasContent)return;
        if(document.Pages.Count>1000)throw new InvalidDataException("Navigation page lookup exceeds1000pages.");
        var numbers=document.Pages.Select((page,index)=>(page.Id,Number:index+1)).ToDictionary(p=>p.Id,p=>p.Number);
        foreach(var destination in navigation.Destinations())
        {
            if(!numbers.TryGetValue(destination.PageId,out var number))throw new InvalidDataException("Navigation target is not a page of this document.");
            OfdNavigation.ValidateDestination(destination,GetPageArea(number,documentIndex));
        }
    }
}
