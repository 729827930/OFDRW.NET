using System.Runtime.ExceptionServices;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Reader;

/// <summary>Per-reader aggregate cold-resolution/retained-snapshot/public-clone limits.
/// Cache hits return immutable values; public XML snapshots still consume return work.</summary>
public sealed record StyleLimits(int MaxDefinitions=4096,int MaxResolvedParameters=4096,int MaxDepth=128,
    long MaxReferenceVisits=1000000,long MaxXmlNodes=1000000,long MaxCharacters=16*1024*1024,
    long MaxReturnedNodes=4000000,long MaxReturnedCharacters=64*1024*1024);
public sealed record StyleUsage(int Definitions,int ResolvedParameters,int CachedFailures,long ReferenceVisits,long XmlNodes,long Characters,long ReturnedNodes,long ReturnedCharacters);

internal sealed record ParameterModel(XElement Xml,DrawingParameterDefinition Fields,CompositeXmlCost Cost);
internal sealed class StyleCache
{
    private readonly StyleLimits limits;
    private readonly Dictionary<ResourceDescriptor,object> models=[];
    private readonly Dictionary<ResourceDescriptor,ExceptionDispatchInfo> modelFailures=[];
    private readonly Dictionary<(ResourceCatalog Scope,OfdId Id),ParameterModel> effective=[];
    private readonly Dictionary<(ResourceCatalog Scope,OfdId Id),ExceptionDispatchInfo> effectiveFailures=[];
    private int definitions,results;private long visits,nodes,characters,returnedNodes,returnedCharacters;
    internal StyleCache(StyleLimits value)
    {
        limits=value??throw new ArgumentNullException(nameof(value));
        if(value.MaxDefinitions is <1 or >16384||value.MaxResolvedParameters is <1 or >16384||value.MaxDepth is <1 or >128||value.MaxReferenceVisits is <1 or >4000000||value.MaxXmlNodes is <1 or >4000000||value.MaxCharacters is <1 or >64*1024*1024||value.MaxReturnedNodes is <1 or >16000000||value.MaxReturnedCharacters is <1 or >256*1024*1024)throw new ArgumentOutOfRangeException(nameof(value));
    }
    internal StyleUsage Usage=>new(definitions,results,modelFailures.Count+effectiveFailures.Count,visits,nodes,characters,returnedNodes,returnedCharacters);
    private static bool Expected(Exception e)=>e is InvalidDataException or NotSupportedException or FormatException or OverflowException or ArgumentException or KeyNotFoundException or System.Xml.XmlException;
    private void Retain(CompositeXmlCost cost)
    {if(cost.Nodes>limits.MaxXmlNodes-nodes||cost.Characters>limits.MaxCharacters-characters)throw new InvalidDataException("Aggregate style XML snapshot budget exceeded before cloning.");nodes+=cost.Nodes;characters+=cost.Characters;}
    private static CompositeXmlCost ComplexFieldCost(XElement? fill)
        =>fill?.HasElements==true?CompositeGraphicUnit.Measure(fill):default;
    private object Model(ResourceDescriptor descriptor)
    {
        if(models.TryGetValue(descriptor,out var model))return model;if(modelFailures.TryGetValue(descriptor,out var failure))failure.Throw();
        if(definitions>=limits.MaxDefinitions)throw new InvalidDataException("Style definition admission budget exceeded.");definitions++;
        try
        {
            var cost=descriptor.SnapshotCost;
            if(descriptor.Kind==ResourceKind.DrawParam&&(cost.Nodes>4096||cost.Characters>256*1024))throw new InvalidDataException("Drawing parameter definition exceeds4096nodes/256KiCharacters.");
            Retain(cost);var xml=descriptor.ToXml();
            // Complex Fields own an independent color XML snapshot in addition
            // to ParameterModel.Xml. Reserve it before Parse makes that clone.
            if(descriptor.Kind==ResourceKind.DrawParam)Retain(ComplexFieldCost(xml.Element(OfdXml.Namespace+"FillColor")));
            model=descriptor.Kind==ResourceKind.DrawParam?new ParameterModel(xml,DrawingParameterDefinition.Parse(xml),cost):ColorSpaceDefinition.Parse(xml);
            models.Add(descriptor,model);return model;
        }
        catch(Exception error)when(Expected(error)){modelFailures.Add(descriptor,ExceptionDispatchInfo.Capture(error));throw;}
    }
    internal ColorSpaceDefinition ColorSpace(ResourceDescriptor descriptor)=>(ColorSpaceDefinition)Model(descriptor);
    internal ParameterModel RawParameters(ResourceCatalog scope,OfdId id)
    {var descriptor=scope.Get(id).Descriptor;if(descriptor.Kind!=ResourceKind.DrawParam)throw new InvalidDataException("Resource is not a DrawParam.");return(ParameterModel)Model(descriptor);}
    internal ParameterModel Parameters(ResourceCatalog scope,OfdId id)
    {
        id.Validate();var key=(scope,id);if(effective.TryGetValue(key,out var result))return result;if(effectiveFailures.TryGetValue(key,out var failure))failure.Throw();
        if(results>=limits.MaxResolvedParameters)throw new InvalidDataException("Resolved drawing parameter admission budget exceeded.");results++;
        try
        {
            var chain=new List<ParameterModel>();var seen=new HashSet<OfdId>();
            while(true)
            {
                if(!seen.Add(id))throw new InvalidDataException("Cyclic DrawParam Relative reference.");if(chain.Count>=limits.MaxDepth)throw new InvalidDataException("DrawParam inheritance depth limit exceeded.");
                if(visits>=limits.MaxReferenceVisits)throw new InvalidDataException("Aggregate style reference traversal budget exceeded.");visits++;
                var descriptor=scope.Get(id).Descriptor;if(descriptor.Kind!=ResourceKind.DrawParam)throw new InvalidDataException("Resource is not a DrawParam.");
                var part=(ParameterModel)Model(descriptor);chain.Add(part);if(part.Fields.Relative is not{}parent)break;id=parent;
            }
            var own=chain[0];var attributes=new Dictionary<string,XAttribute>();var colors=new Dictionary<string,XElement>();var cost=own.Cost;
            foreach(var parent in chain.Skip(1))
            {
                foreach(var name in new[]{"LineWidth","Join","Cap","DashOffset","DashPattern","MiterLimit"})if(own.Xml.Attribute(name)==null&&!attributes.ContainsKey(name)&&parent.Xml.Attribute(name)is{}a)attributes.Add(name,a);
                foreach(var name in new[]{"FillColor","StrokeColor"})if(own.Xml.Element(OfdXml.Namespace+name)==null&&!colors.ContainsKey(name)&&parent.Xml.Element(OfdXml.Namespace+name)is{}c){colors.Add(name,c);var extra=CompositeGraphicUnit.Measure(c);cost=new(checked(cost.Nodes+extra.Nodes),checked(cost.Characters+extra.Characters));}
            }
            foreach(var a in attributes.Values)cost=cost with{Characters=checked(cost.Characters+a.Name.LocalName.Length+a.Value.Length+6)};
            if(cost.Nodes>4096||cost.Characters>256*1024)throw new InvalidDataException("Resolved DrawParam exceeds4096nodes/256KiCharacters.");Retain(cost);
            Retain(ComplexFieldCost(own.Xml.Element(OfdXml.Namespace+"FillColor")??colors.GetValueOrDefault("FillColor")));
            var xml=new XElement(own.Xml);xml.Attribute("Relative")?.Remove();foreach(var a in attributes.Values)xml.Add(new XAttribute(a));foreach(var c in colors.Values)xml.Add(new XElement(c));
            result=new(xml,DrawingParameterDefinition.Parse(xml),cost);effective.Add(key,result);return result;
        }
        catch(Exception error)when(Expected(error)){effectiveFailures.Add(key,ExceptionDispatchInfo.Capture(error));throw;}
    }
    internal XElement Snapshot(ParameterModel model)
    {
        if(model.Cost.Nodes>limits.MaxReturnedNodes-returnedNodes||model.Cost.Characters>limits.MaxReturnedCharacters-returnedCharacters)throw new InvalidDataException("Public drawing parameter snapshot return-work budget exceeded.");
        returnedNodes+=model.Cost.Nodes;returnedCharacters+=model.Cost.Characters;return new(model.Xml);
    }
}
