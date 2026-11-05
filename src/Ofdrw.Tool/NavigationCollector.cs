using Ofdrw.Core;
using Ofdrw.Reader;
using System.Xml.Linq;

namespace Ofdrw.Tool;

/// <summary>Document navigation is collected once. Repeated pages bind to their first surviving output occurrence.</summary>
internal sealed class NavigationCollector(bool namespaceBookmarks=false)
{
    private readonly List<(OfdReader Reader,int Document,OfdNavigation Navigation,int SourceIndex)> sources=[];
    private readonly Dictionary<(OfdReader,int,OfdId),(OfdId Id,PageArea Area,AffineMatrix Matrix)> targets=[];
    internal static PageArea Area(XElement area)
    {Box? Read(string name)=>area.Element(OfdXml.Namespace+name)is{}value?Box.Parse(value.Value):null;return new(Read("PhysicalBox"),Read("ApplicationBox"),Read("ContentBox"),Read("BleedBox"));}
    internal readonly List<MergedBookmarkIdentity> BookmarkIdentities=[];
    internal void Register(OfdReader reader,int document,int sourceIndex=-1)
    {
        if(sources.Any(s=>ReferenceEquals(s.Reader,reader)&&s.Document==document))return;var nav=reader.GetNavigation(document);if(!nav.HasContent)return;
        if(sources.Count>=128)throw new InvalidDataException("Navigation source document limit exceeded.");sources.Add((reader,document,nav,sourceIndex));
    }
    internal void Target(OfdReader reader,int document,OfdId oldId,OfdId newId,PageArea area,AffineMatrix matrix)=>targets.TryAdd((reader,document,oldId),(newId,area,matrix));
    internal OfdDestination MapDestination(OfdReader reader,int document,OfdDestination d)
    {
        if(!targets.TryGetValue((reader,document,d.PageId),out var target))throw new NotSupportedException("Navigation/link target page was removed/not selected; explicitly remove its links/navigation before editing.");
        if(d.Kind==DestinationKind.FitR)
        {
            var m=target.Matrix;
            if(!(m.B==0&&m.C==0&&m.A!=0&&m.D!=0||m.A==0&&m.D==0&&m.B!=0&&m.C!=0))throw new NotSupportedException("FitR target transforms must preserve rectangles without shear or degeneracy.");
            var points=new[]{new Point(d.Left??0,d.Top??0),new Point(d.Right??0,d.Top??0),new Point(d.Right??0,d.Bottom??0),new Point(d.Left??0,d.Bottom??0)}.Select(m.Transform).ToArray();
            var rectangle=new OfdDestination(target.Id,DestinationKind.FitR,points.Min(p=>p.X),points.Min(p=>p.Y)){Right=points.Max(p=>p.X),Bottom=points.Max(p=>p.Y)};
            OfdNavigation.ValidateDestination(rectangle,target.Area);return rectangle;
        }
        if(d.Kind is DestinationKind.FitH or DestinationKind.FitV)
        {
            var m=target.Matrix;var horizontal=d.Kind==DestinationKind.FitH;var value=horizontal?d.Top??0:d.Left??0;DestinationKind kind;double axis;
            if(m.B==0&&m.C==0&&m.A!=0&&m.D!=0)
            {kind=d.Kind;axis=horizontal?m.D*value+m.F:m.A*value+m.E;}
            else if(m.A==0&&m.D==0&&m.B!=0&&m.C!=0)
            {kind=horizontal?DestinationKind.FitV:DestinationKind.FitH;axis=horizontal?m.C*value+m.E:m.B*value+m.F;}
            else throw new NotSupportedException("FitH/FitV target transforms must preserve or exchange page axes without shear/degeneracy.");
            var axisTarget=new OfdDestination(target.Id,kind,kind==DestinationKind.FitV?axis:null,kind==DestinationKind.FitH?axis:null);
            OfdNavigation.ValidateDestination(axisTarget,target.Area);return axisTarget;
        }
        var point=d.Kind==DestinationKind.XYZ?target.Matrix.Transform(new(d.Left??0,d.Top??0)):default;
        var result=d with{PageId=target.Id,Left=d.Kind==DestinationKind.XYZ?point.X:null,Top=d.Kind==DestinationKind.XYZ?point.Y:null};OfdNavigation.ValidateDestination(result,target.Area);return result;
    }
    internal OfdNavigation Build(bool preserve=true)
    {
        if(!preserve)return OfdNavigation.Empty;var bookmarks=new List<OfdBookmark>();var outlines=new List<OfdOutline>();var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var source in sources)
        {
            OfdDestination Map(OfdDestination d)=>MapDestination(source.Reader,source.Document,d);
            var mapped=source.Navigation.Map(Map);
            if(namespaceBookmarks)
            {
                if(source.SourceIndex<0)throw new InvalidDataException("Bookmark namespace requires a contributing source identity.");
                if(mapped.Bookmarks.Count>256-bookmarks.Count)throw new InvalidDataException("Merged bookmark count exceeds256.");
                var rename=new Dictionary<string,string>(StringComparer.Ordinal);var ordinal=0;
                foreach(var bookmark in mapped.Bookmarks)
                {
                    var name=FormattableString.Invariant($"bookmark-{source.SourceIndex+1}-{++ordinal}");
                    rename.Add(bookmark.Name,name);BookmarkIdentities.Add(new(source.SourceIndex,source.Document,bookmark.Name,name));
                }
                OfdOutline Copy(OfdOutline node)=>new(node.Title,node.Target?.Bookmark is{}name?new(Bookmark:rename[name]):node.Target,node.Children.Select(Copy),node.Expanded,node.AdvisoryCount);
                mapped=new(mapped.Bookmarks.Select(b=>b with{Name=rename[b.Name]}),mapped.Outlines.Select(Copy));
            }
            foreach(var bookmark in mapped.Bookmarks){if(!names.Add(bookmark.Name))throw new NotSupportedException("Cross-document bookmark Name collision; explicitly rename source bookmarks before merging.");bookmarks.Add(bookmark);}outlines.AddRange(mapped.Outlines);
            // Bound aggregate occurrences/text while adding documents, not only after an unbounded copy.
            _=new OfdNavigation(bookmarks,outlines);
        }
        return new(bookmarks,outlines);
    }
}
