using Ofdrw.Core;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

internal sealed class PdfNavigation(PdfFile file,OfdReader reader,bool namespaceBookmarks=false)
{
    private readonly Dictionary<int,OfdNavigation> documents=[];
    private readonly Dictionary<(int,OfdId),(int Page,Box Box)> pages=[];
    private readonly List<OfdBookmark> bookmarks=[];private readonly List<OfdOutline> outlines=[];
    private long scopedCharacters;private int scopedOutlineCount;
    private string Name(int document,string original)=>namespaceBookmarks?"doc"+(document+1L).ToString(System.Globalization.CultureInfo.InvariantCulture)+"/"+original:original;
    internal void AddDocument(int document)
    {
        var nav=reader.GetNavigation(document);if(!nav.HasContent)return;
        if(namespaceBookmarks)
        {
            // Each source navigation is already validated. Bound the aggregate without
            // merging source name scopes or resolving a target against another document.
            long added=nav.Bookmarks.Sum(b=>(long)Name(document,b.Name).Length);var nodes=0;
            void Visit(OfdOutline node){nodes++;added+=node.Title.Length+(node.Target?.Bookmark?.Length??0);foreach(var child in node.Children)Visit(child);}
            foreach(var node in nav.Outlines)Visit(node);
            if(nav.Bookmarks.Count>256-bookmarks.Count||nodes>512-scopedOutlineCount||added>65536-scopedCharacters)throw new InvalidDataException("Scoped PDF navigation exceeds aggregate bookmark/outline/text budgets.");
            scopedCharacters+=added;scopedOutlineCount+=nodes;
        }
        else
        {
            foreach(var b in nav.Bookmarks)if(bookmarks.Any(existing=>existing.Name==b.Name))throw new NotSupportedException("PDF bookmark Name collision across documents; explicitly rename or enable NamespaceBookmarks before export.");
            _=new OfdNavigation(bookmarks.Concat(nav.Bookmarks),outlines.Concat(nav.Outlines));
        }
        bookmarks.AddRange(nav.Bookmarks);outlines.AddRange(nav.Outlines);documents.Add(document,nav);
    }
    internal void Page(int document,OfdId id,int pdfPage,Box box,bool repeatedOccurrence=false)
    {
        if(repeatedOccurrence){if(!pages.TryGetValue((document,id),out var first)||first.Box!=box)throw new InvalidDataException("PDF repeated occurrence lacks the same original page geometry.");return;}
        pages.Add((document,id),(pdfPage,box));
    }
    internal string Destination(int document,OfdDestination destination)
    {
        if(!pages.TryGetValue((document,destination.PageId),out var page))throw new InvalidDataException("PDF navigation target page is not exported.");
        if(destination.Kind==DestinationKind.Fit)return $"[{page.Page} 0 R /Fit]";
        const double k=72d/25.4;
        if(destination.Kind==DestinationKind.FitR)
        {
            var left=((destination.Left??0)-page.Box.X)*k;var bottom=(page.Box.Y+page.Box.Height-(destination.Bottom??0))*k;
            var right=((destination.Right??0)-page.Box.X)*k;var top=(page.Box.Y+page.Box.Height-(destination.Top??0))*k;
            if(!(right>left&&top>bottom))throw new NotSupportedException("FitR conversion loses positive rectangle area at PDF numeric precision.");
            return $"[{page.Page} 0 R /FitR {PdfFile.Number(left)} {PdfFile.Number(bottom)} {PdfFile.Number(right)} {PdfFile.Number(top)}]";
        }
        if(destination.Kind==DestinationKind.FitH)return $"[{page.Page} 0 R /FitH {PdfFile.Number((page.Box.Y+page.Box.Height-(destination.Top??0))*k)}]";
        if(destination.Kind==DestinationKind.FitV)return $"[{page.Page} 0 R /FitV {PdfFile.Number(((destination.Left??0)-page.Box.X)*k)}]";
        var x=((destination.Left??0)-page.Box.X)*k;var y=(page.Box.Y+page.Box.Height-(destination.Top??0))*k;
        return $"[{page.Page} 0 R /XYZ {PdfFile.Number(x)} {PdfFile.Number(y)} {(destination.Zoom is{}zoom&&zoom!=0?PdfFile.Number(zoom):"null")}]";
    }
    internal (string NameEntries,string OutlineEntry) Finish()
    {
        var named=documents.SelectMany(d=>d.Value.Bookmarks.Select(b=>(Document:d.Key,Bookmark:b,Name:Name(d.Key,b.Name)))).OrderBy(x=>x.Name,StringComparer.Ordinal).ToArray();var names="";
        if(named.Length>0){var entries=named.Select(v=>$"{PdfFile.Unicode(v.Name)} {file.Add("<< /D "+Destination(v.Document,v.Bookmark.Destination)+" >>")} 0 R");var tree=file.Add("<< /Names ["+string.Join(' ',entries)+"] >>");names=$" /Dests {tree} 0 R";}
        var roots=documents.SelectMany(d=>d.Value.Outlines.Select(n=>(Document:d.Key,Node:n))).ToArray();if(roots.Length==0)return(names,"");var root=file.Reserve();
        int Visible(IEnumerable<OfdOutline> nodes)=>nodes.Sum(n=>1+(n.Expanded?Visible(n.Children):0));
        (int First,int Last) Nodes((int Document,OfdOutline Node)[] nodes,int parent)
        {
            var ids=nodes.Select(_=>file.Reserve()).ToArray();for(var i=0;i<nodes.Length;i++)
            {
                var(doc,node)=nodes[i];var syntax=$"/Title {PdfFile.Unicode(node.Title)} /Parent {parent} 0 R";
                if(i>0)syntax+=$" /Prev {ids[i-1]} 0 R";if(i+1<ids.Length)syntax+=$" /Next {ids[i+1]} 0 R";
                if(node.Target is{}target)syntax+=" /Dest "+Destination(doc,documents[doc].Resolve(target));
                if(node.Children.Count>0){var children=Nodes(node.Children.Select(n=>(doc,n)).ToArray(),ids[i]);var count=Visible(node.Children);syntax+=$" /First {children.First} 0 R /Last {children.Last} 0 R /Count {(node.Expanded?count:-count)}";}
                file.Set(ids[i],"<< "+syntax+" >>");
            }return(ids[0],ids[^1]);
        }
        var top=Nodes(roots,root);file.Set(root,$"<< /Type /Outlines /First {top.First} 0 R /Last {top.Last} 0 R /Count {Visible(roots.Select(r=>r.Node))} >>");return(names,$" /Outlines {root} 0 R");
    }
}
