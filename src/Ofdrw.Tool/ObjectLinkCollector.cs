using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

internal sealed class ObjectLinkCollector(NavigationCollector targets)
{
    private readonly List<(XElement Graphic,OfdReader Reader,int Document,OfdDestination Destination)> pending=[];
    internal bool HasContent=>pending.Count>0;
    internal int AdditionalXmlNodes{get;private set;}
    internal void Add(XElement graphic,OfdReader reader,int document,OfdDestination destination,PageArea? area)
    {
        if(pending.Count>=4096)throw new InvalidDataException("Merged/composed object-link instance count exceeds4096.");
        var link=OfdObjectLink.ParseOwner(graphic)??throw new InvalidDataException("Missing object link.");if(area!=null)OfdObjectLink.ValidateViewport(link.HitBox,area);pending.Add((graphic,reader,document,destination));
    }
    internal void Finish()
    {
        foreach(var entry in pending)
        {
            var mapped=targets.MapDestination(entry.Reader,entry.Document,entry.Destination);
            var old=entry.Graphic.Element(OfdXml.Namespace+"Actions")!;var replacement=OfdObjectLink.Actions(new(mapped),OfdObjectLink.ParseOwner(entry.Graphic)!.Region);
            AdditionalXmlNodes+=Math.Max(0,replacement.DescendantsAndSelf().Count()-old.DescendantsAndSelf().Count());old.ReplaceWith(replacement);
        }
    }
}
