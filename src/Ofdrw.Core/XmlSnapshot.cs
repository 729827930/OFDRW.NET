using System.Xml.Linq;

namespace Ofdrw.Core;

/// <summary>Pre-clone work/cost accounting for every retained XML node and string.
/// Names are measured without allocating expanded QName strings.</summary>
public static class XmlSnapshot
{
    public static CompositeXmlCost Measure(XNode source,int maxNodes,long maxCharacters,int maxDepth=OfdXml.DefaultMaxDepth)
    {
        ArgumentNullException.ThrowIfNull(source);
        if(maxNodes is <1 or >4000000||maxCharacters is <1 or >256*1024*1024||maxDepth is <1 or >256)throw new ArgumentOutOfRangeException(nameof(maxNodes));
        var pending=new Stack<(XNode Node,int Depth)>();var scheduled=0;var nodes=0;long chars=0;
        void Push(XNode node,int depth){if(++scheduled>maxNodes)throw new InvalidDataException("XML snapshot node admission budget exceeded.");pending.Push((node,depth));}
        Push(source,0);
        while(pending.TryPop(out var current))
        {
            nodes++;if(current.Depth>maxDepth)throw new InvalidDataException("XML snapshot depth budget exceeded before cloning.");
            switch(current.Node)
            {
                case XElement e:
                    chars+=(long)e.Name.LocalName.Length+e.Name.NamespaceName.Length+18;
                    foreach(var a in e.Attributes())chars+=(long)a.Name.LocalName.Length+a.Name.NamespaceName.Length+a.Value.Length+6;
                    foreach(var child in e.Nodes())Push(child,current.Depth+1);break;
                case XDocument d:
                    if(d.Declaration is{}declaration)chars+=(long)(declaration.Version?.Length??0)+(declaration.Encoding?.Length??0)+(declaration.Standalone?.Length??0)+24;
                    foreach(var child in d.Nodes())Push(child,current.Depth);break;
                case XText t:chars+=t.Value.Length;break;
                case XComment c:chars+=(long)c.Value.Length+7;break;
                case XProcessingInstruction pi:chars+=(long)pi.Target.Length+pi.Data.Length+5;break;
                default:throw new NotSupportedException("Unsupported XML snapshot node kind.");
            }
            if(chars>maxCharacters)throw new InvalidDataException("XML snapshot character budget exceeded before cloning.");
        }
        return new(nodes,chars);
    }
}
