using Ofdrw.Core;

namespace Ofdrw.Reader;

public sealed record SourceTextSearchLimits(int MaxMatches = 1024, long MaxWork = 1000000,
    long MaxOutputReservationBytes = 2 * 1024 * 1024);
public sealed record SourceTextSearchUsage(long Queries, long Work, long Matches, long ReservedOutputBytes);
public sealed record SourceTextMatch(int PageNumber, int DocumentIndex, string SourcePath, int SourceInstance,
    OfdId ObjectId, int CodeIndex, bool IsTemplate, int TemplateInstance, OfdId? CompositeOwnerId,
    OfdId? CompositeResourceId, string Keyword, int Utf16Start, int Utf16Length,
    IReadOnlyList<TextRegionCharacter> Characters);

public sealed partial class OfdReader
{
    private long searchQueries, searchWork, searchMatches, searchOutput;
    public SourceTextSearchUsage SourceTextSearchUsage
    {
        get { EnsureOpen(); return new(searchQueries, searchWork, searchMatches, searchOutput); }
    }

    /// <summary>Ordinal, case-sensitive, non-overlapping matches inside each TextCode's source text.
    /// Non-overlap is determined on the complete source code before the half-open region filters
    /// matches; separate TextCodes never join. Every matched scalar baseline must be inside the region.
    /// Results follow source/drawing order and retain
    /// original UTF16 indices. This is not a visible glyph box, OCR, redaction or cross-code search.
    /// Region extraction and search budgets are both charged, including failed calls.</summary>
    public IReadOnlyList<SourceTextMatch> FindSourceTextInRegion(int pageNumber, Box region, string keyword,
        int documentIndex = 0, bool includeTemplatesAndComposites = false,
        SourceTextSearchLimits? limits = null, TextRegionLimits? regionLimits = null)
        =>FindSourceTextCore(pageNumber,region,keyword,documentIndex,includeTemplatesAndComposites,limits,regionLimits,null);

    private IReadOnlyList<SourceTextMatch> FindSourceTextCore(int pageNumber,Box? region,string keyword,
        int documentIndex,bool includeTemplatesAndComposites,SourceTextSearchLimits? limits,
        TextRegionLimits? regionLimits,Action<long,int>? admitMatch)
    {
        EnsureOpen(); ArgumentNullException.ThrowIfNull(keyword); if(region is{}frame)ValidateTextRegion(frame);
        var l = limits ?? new();
        if (l.MaxMatches is < 1 or > 1024 || l.MaxWork is < 1 or > 1000000 ||
            l.MaxOutputReservationBytes is < 1 or > 2 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(limits));
        if (keyword.Length is < 1 or > 256)
            throw new ArgumentException("Source keyword UTF16 length must be1..256.", nameof(keyword));
        for (var i = 0; i < keyword.Length; i++)
        {
            if (!char.IsSurrogate(keyword[i])) continue;
            if (!char.IsHighSurrogate(keyword[i]) || i + 1 == keyword.Length || !char.IsLowSurrogate(keyword[++i]))
                throw new ArgumentException("Source keyword must contain whole Unicode scalars.", nameof(keyword));
        }
        if (searchQueries >= 256) throw new InvalidDataException("Reader source search query budget exceeded.");
        searchQueries++;
        long work = 0, output = 0;
        void Charge(long count = 1)
        {
            if (count > l.MaxWork - work || count > 16000000 - searchWork)
                throw new InvalidDataException("Source search work budget exceeded.");
            work += count; searchWork += count;
        }
        // Reserve the bounded prefix-table work before allocation. KMP avoids keyword-length
        // multiplication on repeated near-matches; only charged character comparisons are performed.
        Charge(keyword.Length);
        var prefix = new int[keyword.Length];
        for (var i = 1; i < keyword.Length; i++)
        {
            var q = prefix[i - 1];
            while (q > 0) { Charge(); if (keyword[i] == keyword[q]) break; q = prefix[q - 1]; }
            Charge(); if (keyword[i] == keyword[q]) q++;
            prefix[i] = q;
        }
        var hits = ReadPageSourceText(pageNumber, null, documentIndex, includeTemplatesAndComposites, regionLimits);
        var matches = new List<SourceTextMatch>();
        foreach (var hit in hits)
        {
            Charge(1L + hit.Text.Length);
            // Java String.trim removes units <= U+0020, not all Unicode whitespace.
            // NBSP and ideographic-space TextCodes remain searchable in the pinned source.
            var blank = true;
            foreach (var unit in hit.Text) if (unit > 0x20) { blank = false; break; }
            if (blank) continue;
            var q = 0; var compact = 0; var previousEnd = -1;
            for (var ci = 0; ci < hit.Characters.Count; ci++)
            {
                Charge(); var character = hit.Characters[ci];
                if (character.Utf16Start != previousEnd) q = 0;
                previousEnd = character.Utf16Start + character.Utf16Length;
                for (var unit = 0; unit < character.Utf16Length; unit++)
                {
                    Charge(); var value = hit.Text[compact++];
                    while (q > 0) { Charge(); if (value == keyword[q]) break; q = prefix[q - 1]; }
                    Charge(); if (value == keyword[q]) q++;
                    if (q != keyword.Length) continue;
                    var start = character.Utf16Start + unit + 1 - keyword.Length;
                    var first = ci;
                    while (hit.Characters[first].Utf16Start > start) { Charge(); first--; }
                    if (hit.Characters[first].Utf16Start != start || unit + 1 != character.Utf16Length)
                        throw new InvalidDataException("Source keyword match split a Unicode scalar.");
                    var count = ci - first + 1;
                    Charge(count);
                    var inside = true;
                    for (var j = first; region is{}selection&&j <= ci; j++)
                    {
                        var p = hit.Characters[j].Baseline;
                        if (p.X >= selection.X && p.X - selection.X < selection.Width &&
                            p.Y >= selection.Y && p.Y - selection.Y < selection.Height) continue;
                        inside = false; break;
                    }
                    q = 0; // Upstream advances by the full keyword before any region filter.
                    if (!inside) continue;
                    var reservation = 512L + hit.SourcePath.Length * 6L + keyword.Length * 6L + count * 128L;
                    if (matches.Count >= l.MaxMatches || searchMatches >= 200000 ||
                        reservation > l.MaxOutputReservationBytes - output || reservation > 32 * 1024 * 1024 - searchOutput)
                        throw new InvalidDataException("Source search match/output budget exceeded before allocation.");
                    admitMatch?.Invoke(reservation,count);
                    output += reservation; searchOutput += reservation; searchMatches++;
                    var characters = new TextRegionCharacter[count];
                    for (var j = 0; j < count; j++) characters[j] = hit.Characters[first + j];
                    matches.Add(new(pageNumber, documentIndex, hit.SourcePath, hit.SourceInstance, hit.ObjectId,
                        hit.CodeIndex, hit.IsTemplate, hit.TemplateInstance, hit.CompositeOwnerId,
                        hit.CompositeResourceId, keyword, start, keyword.Length, Array.AsReadOnly(characters)));
                }
            }
        }
        return matches.AsReadOnly();
    }
}
