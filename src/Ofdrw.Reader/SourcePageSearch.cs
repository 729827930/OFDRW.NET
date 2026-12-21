namespace Ofdrw.Reader;

public sealed record SourcePageSearchLimits(int MaxPages=32,int MaxSelectionEntries=128,int MaxMatches=1024,
    long MaxCoordinationWork=1000000,long MaxOutputReservationBytes=2*1024*1024);
public sealed record SourcePageSearchUsage(long Queries,long PageVisits,long Matches,long Work,long ReservedOutputBytes);
public sealed record SourcePageSearchResult(IReadOnlyList<int> PageNumbers,IReadOnlyList<SourceTextMatch> Matches);

public sealed partial class OfdReader
{
    private long pageSearchQueries,pageSearchVisits,pageSearchMatches,pageSearchWork,pageSearchOutput;
    public SourcePageSearchUsage SourcePageSearchUsage
    {get{EnsureOpen();return new(pageSearchQueries,pageSearchVisits,pageSearchMatches,pageSearchWork,pageSearchOutput);}}

    private static (SourcePageSearchLimits Limits,int[] Selection) PageSearchInput(string keyword,IReadOnlyList<int>? pages,int documentIndex,SourcePageSearchLimits? limits)
    {
        ArgumentNullException.ThrowIfNull(keyword);if(documentIndex<0)throw new ArgumentOutOfRangeException(nameof(documentIndex));
        var l=limits??new();
        if(l.MaxPages is<1 or>32||l.MaxSelectionEntries is<1 or>128||l.MaxMatches is<1 or>1024||l.MaxCoordinationWork is<1 or>1000000||l.MaxOutputReservationBytes is<1 or>2*1024*1024)
            throw new ArgumentOutOfRangeException(nameof(limits));
        if(keyword.Length is<1 or>256)throw new ArgumentException("Page search keyword requires1..256UTF16units.",nameof(keyword));
        for(var i=0;i<keyword.Length;i++)if(char.IsSurrogate(keyword[i])&&(!char.IsHighSurrogate(keyword[i])||i+1==keyword.Length||!char.IsLowSurrogate(keyword[++i])))
            throw new ArgumentException("Page search keyword requires complete Unicode scalars.",nameof(keyword));
        var n=pages?.Count??0;if(n<0||n>l.MaxSelectionEntries)throw new InvalidDataException("Source page selection entry budget exceeded.");
        var snapshot=new int[n];for(var i=0;i<n;i++){var page=pages![i];if(page<1)throw new ArgumentOutOfRangeException(nameof(pages));snapshot[i]=page;}
        return(l,snapshot);
    }
    /// <summary>Pure bounded syntax validation, without package/filesystem access. Null/empty
    /// page selection means all pages; actual document/page existence is reader-dependent.</summary>
    public static void ValidateSourcePageSearchInput(string keyword,IReadOnlyList<int>? pageNumbers=null,int documentIndex=0,SourcePageSearchLimits? limits=null)
        =>_=PageSearchInput(keyword,pageNumbers,documentIndex,limits);

    /// <summary>Ordinal, case-sensitive non-overlapping source matches in separate complete
    /// TextCodes. Null/empty pages selects all; other values are an ascending, deduplicated
    /// membership filter as pinned KeywordExtractor. Never joins codes or pages. Source
    /// baselines include hidden/clipped/off-page text; no glyph box, visible ink, OCR or
    /// redaction claim. Results return only after all selected pages succeed. Failed queries
    /// retain work/output charges, including the existing per-page search/region budgets.</summary>
    public SourcePageSearchResult FindSourceTextOnPages(string keyword,IReadOnlyList<int>? pageNumbers=null,
        int documentIndex=0,bool includeTemplatesAndComposites=false,SourcePageSearchLimits? limits=null,
        SourceTextSearchLimits? searchLimits=null,TextRegionLimits? regionLimits=null)
        =>FindSourceTextOnPagesInternal(keyword,pageNumbers,documentIndex,includeTemplatesAndComposites,limits,searchLimits,regionLimits,chargeQuery:true);

    internal SourcePageSearchResult FindSourceTextOnPagesInternal(string keyword,IReadOnlyList<int>? pageNumbers=null,
        int documentIndex=0,bool includeTemplatesAndComposites=false,SourcePageSearchLimits? limits=null,
        SourceTextSearchLimits? searchLimits=null,TextRegionLimits? regionLimits=null,bool chargeQuery=true)
    {
        EnsureOpen();var(l,selection)=PageSearchInput(keyword,pageNumbers,documentIndex,limits);
        if(chargeQuery){if(pageSearchQueries>=64)throw new InvalidDataException("Reader source page search query budget exceeded.");pageSearchQueries++;}
        long work=0,reserved=0;var matches=0;
        void Charge(long n)
        {if(n<0||n>l.MaxCoordinationWork-work||n>4000000-pageSearchWork)throw new InvalidDataException("Source page search coordination work exceeded.");work+=n;pageSearchWork+=n;}
        Charge(1L+selection.Length+keyword.Length);var count=GetPageCount(documentIndex);
        if(count<1)throw new NotSupportedException("Source page search requires a document with pages.");
        foreach(var page in selection)if(page>count)throw new ArgumentOutOfRangeException(nameof(pageNumbers));
        if(selection.Length==0)
        {if(count>l.MaxPages)throw new InvalidDataException("All-page source search exceeds MaxPages; select an explicit bounded page set.");selection=Enumerable.Range(1,count).ToArray();}
        else selection=selection.Distinct().Order().ToArray();
        if(selection.Length>l.MaxPages||selection.Length>256-pageSearchVisits)throw new InvalidDataException("Source page search page visit budget exceeded.");
        void Admit(long bytes,int characters)
        {
            Charge(1L+characters);
            if(matches>=l.MaxMatches||pageSearchMatches>=8192||bytes>l.MaxOutputReservationBytes-reserved||bytes>8*1024*1024-pageSearchOutput)
                throw new InvalidDataException("Source page search match/output budget exceeded before allocation.");
            matches++;pageSearchMatches++;reserved+=bytes;pageSearchOutput+=bytes;
        }
        var output=new List<SourceTextMatch>();
        foreach(var page in selection)
        {
            Charge(1);pageSearchVisits++;
            var found=FindSourceTextCore(page,null,keyword,documentIndex,includeTemplatesAndComposites,searchLimits,regionLimits,Admit);
            output.AddRange(found);
        }
        return new(Array.AsReadOnly(selection),output.AsReadOnly());
    }
}
