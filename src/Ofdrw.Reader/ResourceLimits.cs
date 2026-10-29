namespace Ofdrw.Reader;

/// <summary>Aggregate resource work and retained-index limits shared by all document/page/template scopes of one reader.
/// Cache hits avoid work; every actually traversed reference/descriptor is charged, including repeated paths and overrides.</summary>
public sealed record ResourceLimits(int MaxCatalogs=2048,int MaxPathVisits=10000,long MaxPathCharacters=1024*1024,
    int MaxDocuments=10000,int MaxParsedDefinitions=100000,long MaxDefinitionVisits=1000000,
    int MaxEffectiveEntries=200000,long MaxXmlNodes=1000000)
{
    public StyleLimits Styles { get; init; } = new();
    public EmbeddedFontLimits Fonts { get; init; } = new();
}
public sealed record ResourceUsage(int Catalogs,int PathVisits,long PathCharacters,int Documents,int ParsedDefinitions,
    long DefinitionVisits,int EffectiveEntries,long XmlNodes);

internal sealed class ResourceBudget
{
    internal readonly ResourceLimits Limits;
    internal readonly StyleCache Styles;
    private int catalogs,paths,documents,definitions,effective;
    private long characters,visits,nodes;
    internal ResourceBudget(ResourceLimits limits)
    {
        Limits=limits;
        Styles=new(limits.Styles);
        if(limits.MaxCatalogs is <1 or >8192||limits.MaxPathVisits is <1 or >100000||limits.MaxPathCharacters is <1 or >16*1024*1024||limits.MaxDocuments is <1 or >10000||limits.MaxParsedDefinitions is <1 or >1000000||limits.MaxDefinitionVisits is <1 or >8000000||limits.MaxEffectiveEntries is <1 or >2000000||limits.MaxXmlNodes is <1 or >4000000)throw new ArgumentOutOfRangeException(nameof(limits));
    }
    internal ResourceUsage Usage=>new(catalogs,paths,characters,documents,definitions,visits,effective,nodes);
    internal void Reference(string directory,string location)
    {
        var cost=(long)location.Length+(location.StartsWith('/')?0:directory.Length);
        if(paths>=Limits.MaxPathVisits||cost>Limits.MaxPathCharacters-characters)throw new InvalidDataException("Aggregate resource path work budget exceeded.");paths++;characters+=cost;
    }
    internal void Catalog(){if(catalogs>=Limits.MaxCatalogs)throw new InvalidDataException("Aggregate resource catalog budget exceeded.");catalogs++;}
    internal void Document(int count,long xmlNodes)
    {
        if(documents>=Limits.MaxDocuments||count>Limits.MaxParsedDefinitions-definitions||xmlNodes>Limits.MaxXmlNodes-nodes)throw new InvalidDataException("Aggregate parsed resource definition/XML budget exceeded.");documents++;definitions+=count;nodes+=xmlNodes;
    }
    internal void Xml(long count)
    {if(count>Limits.MaxXmlNodes-nodes)throw new InvalidDataException("Aggregate definition XML scan budget exceeded.");nodes+=count;}
    internal void Visit(long count)
    {if(count>Limits.MaxDefinitionVisits-visits)throw new InvalidDataException("Aggregate resource definition traversal budget exceeded.");visits+=count;}
    internal void Effective(int count)
    {if(count>Limits.MaxEffectiveEntries-effective)throw new InvalidDataException("Aggregate effective resource index budget exceeded.");effective+=count;}
}
