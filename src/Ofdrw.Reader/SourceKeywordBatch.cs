using Ofdrw.Core;

namespace Ofdrw.Reader;

public sealed record SourceKeywordBatchLimits(int MaxKeywords = 16, int MaxTotalKeywordUtf16 = 1024,
    int MaxMatches = 1024, long MaxWork = 1000000, long MaxOutputReservationBytes = 2 * 1024 * 1024);
public sealed record SourceKeywordBatchUsage(long Queries, long Keywords, long Matches, long Work, long ReservedOutputBytes);
public sealed record IndexedSourceTextMatch(int KeywordIndex, SourceTextMatch Match);

public sealed partial class OfdReader
{
    private long keywordBatchQueries, keywordBatchKeywords, keywordBatchMatches, keywordBatchWork, keywordBatchOutput;
    public SourceKeywordBatchUsage SourceKeywordBatchUsage
    {
        get { EnsureOpen(); return new(keywordBatchQueries, keywordBatchKeywords, keywordBatchMatches, keywordBatchWork, keywordBatchOutput); }
    }

    /// <summary>Pure bounded request validation; does not open a package or inspect the filesystem.
    /// Actual page/document existence is checked against the reader during the query.</summary>
    public static void ValidateSourceKeywordBatchInput(int pageNumber, Box region, IReadOnlyList<string> keywords,
        int documentIndex = 0, SourceKeywordBatchLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(keywords); ValidateTextRegion(region);
        if (pageNumber < 1 || documentIndex < 0) throw new ArgumentOutOfRangeException(nameof(pageNumber));
        var l = limits ?? new();
        if (l.MaxKeywords is < 1 or > 16 || l.MaxTotalKeywordUtf16 is < 1 or > 1024 ||
            l.MaxMatches is < 1 or > 1024 || l.MaxWork is < 1 or > 1000000 ||
            l.MaxOutputReservationBytes is < 1 or > 2 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(limits));
        if (keywords.Count < 1 || keywords.Count > l.MaxKeywords)
            throw new ArgumentException("Source keyword batch requires1..16 bounded inputs.", nameof(keywords));
        var units = 0;
        foreach (var text in keywords) ValidateBatchKeyword(text, ref units, l.MaxTotalKeywordUtf16);
    }

    private static void ValidateBatchKeyword(string? text, ref int units, int maximum)
    {
        if (text is null || text.Length is < 1 or > 256 || text.Length > maximum - units)
            throw new ArgumentException("Keyword batch UTF16 limits exceeded.", "keywords");
        units += text.Length;
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i])) continue;
            if (!char.IsHighSurrogate(text[i]) || i + 1 == text.Length || !char.IsLowSurrogate(text[++i]))
                throw new ArgumentException("Keyword batch requires whole Unicode scalars.", "keywords");
        }
    }

    /// <summary>Bounded array adaptation of upstream contained matches: source TextCode order,
    /// then input keyword order, then non-overlapping offsets. Duplicate inputs remain distinct.
    /// Uses the existing same-Code source baseline search independently for each keyword;
    /// its reader-wide query/snapshot/work limits remain in force. No cross-Code joining,
    /// font rectangles, word boundaries, normalization or visible-ink/OCR claim.</summary>
    public IReadOnlyList<IndexedSourceTextMatch> FindSourceKeywordsInRegion(int pageNumber, Box region,
        IReadOnlyList<string> keywords, int documentIndex = 0, bool includeTemplatesAndComposites = false,
        SourceKeywordBatchLimits? limits = null, SourceTextSearchLimits? searchLimits = null,
        TextRegionLimits? regionLimits = null)
    {
        EnsureOpen(); ValidateSourceKeywordBatchInput(pageNumber, region, keywords, documentIndex, limits);
        var l = limits ?? new();
        var count = keywords.Count;
        if (count < 1 || count > l.MaxKeywords) throw new ArgumentException("Source keyword batch requires1..16 bounded inputs.", nameof(keywords));
        if (keywordBatchQueries >= 64 || count > 256 - keywordBatchKeywords)
            throw new InvalidDataException("Reader keyword batch query/input budget exceeded.");
        keywordBatchQueries++; keywordBatchKeywords += count;
        long work = 0, reserved = 0;
        void Charge(long amount)
        {
            if (amount > l.MaxWork - work || amount > 4000000 - keywordBatchWork)
                throw new InvalidDataException("Keyword batch coordination work budget exceeded.");
            work += amount; keywordBatchWork += amount;
        }
        Charge(count * 8L);
        var snapshot = new string[count]; var units = 0;
        for (var index = 0; index < count; index++)
        {
            var text = keywords[index] ?? throw new ArgumentException("Null source keyword.", nameof(keywords));
            if (text.Length > 256) throw new ArgumentException("Source keyword UTF16 limit exceeded.", nameof(keywords));
            Charge(text.Length); ValidateBatchKeyword(text, ref units, l.MaxTotalKeywordUtf16);
            snapshot[index] = text;
        }
        var matches = new List<IndexedSourceTextMatch>();
        for (var index = 0; index < count; index++)
        {
            Charge(1);
            var found = FindSourceTextInRegion(pageNumber, region, snapshot[index], documentIndex,
                includeTemplatesAndComposites, searchLimits, regionLimits);
            foreach (var hit in found)
            {
                Charge(1);
                var cost = 640L + hit.SourcePath.Length * 6L + hit.Keyword.Length * 6L + hit.Characters.Count * 128L;
                if (matches.Count >= l.MaxMatches || keywordBatchMatches >= 16384 ||
                    cost > l.MaxOutputReservationBytes - reserved || cost > 32 * 1024 * 1024 - keywordBatchOutput)
                    throw new InvalidDataException("Keyword batch match/output budget exceeded before allocation.");
                reserved += cost; keywordBatchOutput += cost; keywordBatchMatches++;
                matches.Add(new(index, hit));
            }
        }
        // Reserve a conservative bounded introsort comparison allowance before sorting;
        // underlying source traversal/matching is charged by the existing two usage categories.
        var levels = 1; for (var n = matches.Count; n > 1; n = (n + 1) / 2) levels++;
        Charge(matches.Count * 64L * levels);
        matches.Sort(static (a, b) =>
        {
            var order = a.Match.SourceInstance.CompareTo(b.Match.SourceInstance);
            if (order == 0) order = a.Match.CodeIndex.CompareTo(b.Match.CodeIndex);
            if (order == 0) order = a.KeywordIndex.CompareTo(b.KeywordIndex);
            return order == 0 ? a.Match.Utf16Start.CompareTo(b.Match.Utf16Start) : order;
        });
        return matches.AsReadOnly();
    }
}
