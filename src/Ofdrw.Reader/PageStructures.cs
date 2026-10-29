using Ofdrw.Core;
using System.Runtime.ExceptionServices;

namespace Ofdrw.Reader;

public sealed record PageStructureUsage(int PhysicalModels,int FailedPhysicalModels,int Blocks,int Objects,
    long XmlNodes,long Characters,int Scenes,int FailedScenes,long SceneOccurrences);

public sealed partial class OfdReader
{
    private readonly Dictionary<string,ExceptionDispatchInfo> pageFailures = new(StringComparer.Ordinal);
    private readonly Dictionary<(OfdDocument Document,string Path,OfdId Page),IReadOnlyList<SceneLayer>> drawingScenes = [];
    private readonly Dictionary<(OfdDocument Document,string Path,OfdId Page),ExceptionDispatchInfo> drawingFailures = [];
    private int structureBlocks,structureObjects; private long structureNodes,structureCharacters,sceneOccurrences;
    public PageStructureUsage PageStructureUsage { get { EnsureOpen(); return new(pages.Count,pageFailures.Count,structureBlocks,structureObjects,structureNodes,structureCharacters,drawingScenes.Count,drawingFailures.Count,sceneOccurrences); } }
    private void ChargePageStructure(PageStructureStatistics cost)
    {
        if(cost.Blocks>16384-structureBlocks||cost.Objects>1000000-structureObjects||cost.XmlNodes>1000000-structureNodes||cost.Characters>64*1024*1024-structureCharacters)
            throw new InvalidDataException("Reader aggregate page structure block/object/XML budget exceeded before cloning.");
        structureBlocks+=cost.Blocks;structureObjects+=cost.Objects;structureNodes+=cost.XmlNodes;structureCharacters+=cost.Characters;
    }

    /// <summary>Stable raw leaf order with a bounded ordered structural tree on each source layer.
    /// Canonical document/path/logical-page scopes share success and failure work.</summary>
    public IReadOnlyList<SceneLayer> GetDrawingSequence(int pageNumber,int documentIndex=0)
    {
        var document=GetDocument(documentIndex);var path=CanonicalPartPath(GetPagePath(pageNumber,documentIndex));
        var key=(document,path,document.Pages[pageNumber-1].Id);
        if(drawingScenes.TryGetValue(key,out var cached))return cached;
        if(drawingFailures.TryGetValue(key,out var failure))failure.Throw();
        if(drawingScenes.Count+drawingFailures.Count>=2048)throw new InvalidDataException("Reader drawing scene admission exceeds2048.");
        try { cached=BuildDrawingSequence(pageNumber,documentIndex);drawingScenes.Add(key,cached);return cached; }
        catch(Exception error)when(CompositeError(error)){drawingFailures.Add(key,ExceptionDispatchInfo.Capture(error));throw;}
    }
}
