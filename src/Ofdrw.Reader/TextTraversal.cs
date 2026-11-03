namespace Ofdrw.Reader;

public sealed record TextContentPage(int PageNumber,int DocumentIndex,IReadOnlyList<string> Items);
public sealed record TextTraversalLimits(int MaxPages=128,TextExtractionLimits? Extraction=null);
public sealed record TextTraversalResult(int PageCount,int NonemptyPages,int DeliveredPages,int VisitedObjects,int VisitedCodes,long Work,int ReservedOutputBytes);
public sealed record TextTraversalUsage(long Traversals,long PageVisits,long Deliveries,long Objects,long Codes,long Work,long ReservedOutputBytes);

public sealed partial class OfdReader
{
    private bool textTraversalActive,textTraversalExtracting;
    private long traversalQueries,traversalPages,traversalDeliveries,traversalObjects,traversalCodes,traversalWork,traversalOutput;
    public TextTraversalUsage TextTraversalUsage
    {get{EnsureOpen();return new(traversalQueries,traversalPages,traversalDeliveries,traversalObjects,traversalCodes,traversalWork,traversalOutput);}}

    private static (TextTraversalLimits Limits,TextExtractionLimits Extraction) TraversalInput(int documentIndex,TextTraversalLimits? limits)
    {
        if(documentIndex<0)throw new ArgumentOutOfRangeException(nameof(documentIndex));var l=limits??new();var e=l.Extraction??new();
        if(l.MaxPages is<1 or>128||e.MaxObjects is<0 or>10000||e.MaxCodes is<0 or>100000||e.MaxCodeUtf16 is<1 or>32768||e.MaxOutputBytes is<0 or>4*1024*1024||e.MaxWork is<1 or>4*1024*1024)
            throw new ArgumentException("Invalid source traversal budgets.");
        return(l,e);
    }
    /// <summary>Pure bounded parameter validation, without package access or callbacks.</summary>
    public static void ValidateTextTraversalInput(int documentIndex=0,TextTraversalLimits? limits=null)=>_=TraversalInput(documentIndex,limits);

    /// <summary>Source host/PageBlock TextCodes in ascending actual page order. Invoke a
    /// trusted synchronous receiver only for a nonempty result list (an empty string still
    /// counts as an item). Null receiver performs the same bounded scan without delivery.
    /// A filter retains the existing Java-trim semantics. Whole-query limits are shared
    /// with every existing ExtractPageContent call. Earlier receiver side effects cannot
    /// be rolled back after later page/filter/receiver failure. No template/composite/
    /// annotation expansion, visible ink/OCR/redaction or signature verification.</summary>
    public TextTraversalResult TraversePageContent(Action<TextContentPage>? receiver=null,int documentIndex=0,
        ExtractorFilter? filter=null,TextTraversalLimits? limits=null)
    {
        EnsureOpen();if(textTraversalActive||textExtractionActive)throw new InvalidOperationException("Source text traversal cannot be reentered on the same reader.");
        var(l,e)=TraversalInput(documentIndex,limits);
        if(traversalQueries>=64)throw new InvalidDataException("Reader source traversal query budget exceeded.");traversalQueries++;
        RequireUnrestrictedPermissions(documentIndex,"Source text traversal");var pages=GetPageCount(documentIndex);
        if(pages>l.MaxPages||pages>128-extractionQueries)throw new InvalidDataException("Source traversal exceeds page or remaining extraction queries before callbacks.");
        var nonempty=0;var deliveries=0;var objects=0;var codes=0;var output=0;long work=0;
        textTraversalActive=true;
        try
        {
            for(var page=1;page<=pages;page++)
            {
                var remaining=e with{MaxObjects=e.MaxObjects-objects,MaxCodes=e.MaxCodes-codes,MaxOutputBytes=e.MaxOutputBytes-output,MaxWork=e.MaxWork-work};
                var oldObjects=extractionObjects;var oldCodes=extractionCodes;var oldWork=extractionWork;var oldOutput=extractionOutput;
                TextExtractionResult found;traversalPages++;textTraversalExtracting=true;
                try{found=ExtractPageContent(page,filter,documentIndex,remaining);}
                finally
                {
                    textTraversalExtracting=false;
                    var addedObjects=extractionObjects-oldObjects;var addedCodes=extractionCodes-oldCodes;var addedWork=extractionWork-oldWork;var addedOutput=extractionOutput-oldOutput;
                    objects+=checked((int)addedObjects);codes+=checked((int)addedCodes);work+=addedWork;output+=checked((int)addedOutput);
                    traversalObjects+=addedObjects;traversalCodes+=addedCodes;traversalWork+=addedWork;traversalOutput+=addedOutput;
                }
                if(found.Items.Count==0)continue;
                nonempty++;
                if(receiver is not null)
                {
                    // Count invocation before trusted application code. A throw does not
                    // undo accepted source work or earlier callbacks/other side effects.
                    deliveries++;traversalDeliveries++;receiver(new(page,documentIndex,found.Items));EnsureOpen();
                }
            }
            return new(pages,nonempty,deliveries,objects,codes,work,output);
        }
        finally{textTraversalExtracting=false;textTraversalActive=false;}
    }
}
