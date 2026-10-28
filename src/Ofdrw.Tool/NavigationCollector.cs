using Ofdrw.Core;
using Ofdrw.Reader;
using System.Xml.Linq;

namespace Ofdrw.Tool;

/// <summary>Document navigation is collected once. Repeated pages bind to their first surviving output occurrence.</summary>
internal sealed class NavigationCollector
{
    private readonly List<(OfdReader Reader,int Document,OfdNavigation Navigation)> sources=[];
    private readonly Dictionary<(OfdReader,int,OfdId),(OfdId Id,PageArea Area,AffineMatrix Matrix)> targets=[];
    internal static PageArea Area(XElement area)
    {Box? Read(string name)=>area.Element(OfdXml.Namespace+name)is{}value?Box.Parse(value.Value):null;return new(Read("PhysicalBox"),Read("ApplicationBox"),Read("ContentBox"),Read("BleedBox"));}
    internal void Register(OfdReader reader,int document)
    {
        if(sources.Any(s=>ReferenceEquals(s.Reader,reader)&&s.Document==document))return;var nav=reader.GetNavigation(document);if(!nav.HasContent)return;
        if(sources.Count>=128)throw new InvalidDataException("Navigation source document limit exceeded.");sources.Add((reader,document,nav));
    }
    internal void Target(OfdReader reader,int document,OfdId oldId,OfdId newId,PageArea area,AffineMatrix matrix)=>targets.TryAdd((reader,document,oldId),(newId,area,matrix));
    internal OfdDestination MapDestination(OfdReader reader,int document,OfdDestination d)
    {
        if(!targets.TryGetValue((reader,document,d.PageId),out var target))throw new NotSupportedException("Navigation/link target page was removed/not selected; explicitly remove its links/navigation before editing.");
        var point=d.Kind==DestinationKind.XYZ?target.Matrix.Transform(new(d.Left!.Value,d.Top!.Value)):default;
        var result=d with{PageId=target.Id,Left=d.Kind==DestinationKind.XYZ?point.X:null,Top=d.Kind==DestinationKind.XYZ?point.Y:null};OfdNavigation.ValidateDestination(result,target.Area);return result;
    }
    internal OfdNavigation Build(bool preserve=true)
    {
        if(!preserve)return OfdNavigation.Empty;var bookmarks=new List<OfdBookmark>();var outlines=new List<OfdOutline>();var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var source in sources)
        {
            OfdDestination Map(OfdDestination d)=>MapDestination(source.Reader,source.Document,d);
            var mapped=source.Navigation.Map(Map);foreach(var bookmark in mapped.Bookmarks){if(!names.Add(bookmark.Name))throw new NotSupportedException("Cross-document bookmark Name collision; explicitly rename source bookmarks before merging.");bookmarks.Add(bookmark);}outlines.AddRange(mapped.Outlines);
            // Bound aggregate occurrences/text while adding documents, not only after an unbounded copy.
            _=new OfdNavigation(bookmarks,outlines);
        }
        return new(bookmarks,outlines);
    }
}
