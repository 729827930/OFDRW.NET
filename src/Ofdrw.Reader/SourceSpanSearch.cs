using Ofdrw.Core;

namespace Ofdrw.Reader;

public sealed record SourceSpanSearchLimits(int MaxMatches = 1024, int MaxFragments = 4096,
    long MaxWork = 1000000, long MaxOutputReservationBytes = 2 * 1024 * 1024);
public sealed record SourceSpanSearchUsage(long Queries, long Matches, long Fragments, long Work,
    long ReservedOutputBytes);
/// <summary>One source match, possibly split across TextCodes. Each fragment's Keyword is its
/// own exact substring, with local UTF16 offsets and original source identity/baselines.</summary>
public sealed record SourceSpanMatch(int PageNumber, int DocumentIndex, string Keyword,
    IReadOnlyList<SourceTextMatch> Fragments);

public sealed partial class OfdReader
{
    private long spanQueries, spanMatches, spanFragments, spanWork, spanOutput;
    public SourceSpanSearchUsage SourceSpanSearchUsage
    {
        get { EnsureOpen(); return new(spanQueries, spanMatches, spanFragments, spanWork, spanOutput); }
    }

    /// <summary>Pure input validation, without opening a package or touching the filesystem.</summary>
    public static void ValidateSourceSpanSearchInput(int pageNumber, Box region, string keyword,
        int documentIndex = 0, SourceSpanSearchLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(keyword); ValidateTextRegion(region);
        if (pageNumber < 1 || documentIndex < 0) throw new ArgumentOutOfRangeException(nameof(pageNumber));
        var l = limits ?? new();
        if (l.MaxMatches is < 1 or > 1024 || l.MaxFragments is < 1 or > 4096 ||
            l.MaxWork is < 1 or > 1000000 || l.MaxOutputReservationBytes is < 1 or > 2 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(limits));
        var units = 0; ValidateBatchKeyword(keyword, ref units, 256);
    }

    /// <summary>Bounded adaptation of the pinned KeywordExtractor's matching order: contained
    /// non-overlapping matches take priority per TextCode; otherwise try its whole prefix or
    /// last occurrence of the keyword's first UTF16 unit as a suffix. Continue in page source
    /// order, skipping Java-trim-empty codes. No separators, cross-page joining or geometry
    /// adjacency inference. Every matched scalar baseline must be inside the half-open region,
    /// after matching priority is resolved. Source text can be hidden/clipped. Not font/glyph
    /// boxes, visible ink, reading-order reconstruction, OCR, redaction or Java AWT parity.
    /// Longer suffixes cannot be keyword prefixes and return no match without indexing beyond it.
    /// Extraction and search quotas both charge failed calls.</summary>
    public IReadOnlyList<SourceSpanMatch> FindSourceTextAcrossCodes(int pageNumber, Box region, string keyword,
        int documentIndex = 0, bool includeTemplatesAndComposites = false,
        SourceSpanSearchLimits? limits = null, TextRegionLimits? regionLimits = null)
    {
        EnsureOpen(); ValidateSourceSpanSearchInput(pageNumber, region, keyword, documentIndex, limits);
        var l = limits ?? new();
        if (spanQueries >= 128) throw new InvalidDataException("Reader source span query budget exceeded.");
        spanQueries++;
        long work = 0, output = 0; var fragments = 0;
        void Charge(long count = 1)
        {
            if (count > l.MaxWork - work || count > 16000000 - spanWork)
                throw new InvalidDataException("Source span search work budget exceeded.");
            work += count; spanWork += count;
        }
        Charge(keyword.Length);
        var prefix = new int[keyword.Length];
        for (var i = 1; i < keyword.Length; i++)
        {
            var q = prefix[i - 1];
            while (q > 0) { Charge(); if (keyword[i] == keyword[q]) break; q = prefix[q - 1]; }
            Charge(); if (keyword[i] == keyword[q]) q++;
            prefix[i] = q;
        }
        var source = ReadPageSourceText(pageNumber, null, documentIndex, includeTemplatesAndComposites, regionLimits);
        // At most4096 hits and16384 selected scalars under the existing extraction ceilings.
        // Strip only Java String.trim-empty codes. NBSP/ideographic spaces remain literal data.
        var hits = new List<TextRegionHit>();
        foreach (var hit in source)
        {
            Charge(1 + hit.Text.Length); var blank = true;
            foreach (var unit in hit.Text) if (unit > 0x20) { blank = false; break; }
            if (!blank) hits.Add(hit);
        }
        var result = new List<SourceSpanMatch>();
        IEnumerable<int> Contained(string text)
        {
            var q = 0;
            for (var i = 0; i < text.Length; i++)
            {
                while (q > 0) { Charge(); if (text[i] == keyword[q]) break; q = prefix[q - 1]; }
                Charge(); if (text[i] == keyword[q]) q++;
                if (q != keyword.Length) continue;
                yield return i + 1 - keyword.Length; q = 0;
            }
        }
        bool Prefix(string text, int start, int keywordStart, int length)
        {
            for (var i = 0; i < length; i++) { Charge(); if (text[start + i] != keyword[keywordStart + i]) return false; }
            return true;
        }
        int CharacterAt(TextRegionHit hit, int start)
        {
            var low = 0; var high = hit.Characters.Count - 1;
            while (low <= high)
            {
                Charge(); var middle = low + (high - low) / 2; var at = hit.Characters[middle].Utf16Start;
                if (at == start) return middle;
                if (at < start) low = middle + 1; else high = middle - 1;
            }
            throw new InvalidDataException("Source span starts inside a Unicode scalar.");
        }
        void Emit(List<(int Hit, int Start, int Length)> plans)
        {
            // Candidate temporary state is bounded by the keyword's256 UTF16 units;
            // no result/character array is allocated until complete region/budget preflight.
            Charge(plans.Count);
            var slices = new (int First, int Count)[plans.Count];
            long reservation = 512L + keyword.Length * 6L; var scalarCount = 0;
            for (var p = 0; p < plans.Count; p++)
            {
                var plan = plans[p]; var hit = hits[plan.Hit]; var first = CharacterAt(hit, plan.Start);
                var end = plan.Start + plan.Length; var count = 0; var position = plan.Start;
                for (var j = first; position < end; j++)
                {
                    Charge(); if (j >= hit.Characters.Count) throw new InvalidDataException("Incomplete source span.");
                    var c = hit.Characters[j];
                    if (c.Utf16Start != position || c.Utf16Length > end - position)
                        throw new InvalidDataException("Source span splits a Unicode scalar.");
                    if (!(c.Baseline.X >= region.X && c.Baseline.X - region.X < region.Width &&
                          c.Baseline.Y >= region.Y && c.Baseline.Y - region.Y < region.Height)) return;
                    position += c.Utf16Length; count++;
                }
                slices[p] = (first, count); scalarCount += count;
                reservation += 512L + hit.SourcePath.Length * 6L + plan.Length * 6L + count * 128L;
            }
            if (result.Count >= l.MaxMatches || spanMatches >= 16384 || plans.Count > l.MaxFragments - fragments ||
                plans.Count > 65536 - spanFragments || reservation > l.MaxOutputReservationBytes - output ||
                reservation > 32 * 1024 * 1024 - spanOutput)
                throw new InvalidDataException("Source span match/fragment/output budget exceeded before result allocation.");
            Charge(1L + plans.Count + scalarCount);
            output += reservation; spanOutput += reservation; fragments += plans.Count; spanFragments += plans.Count; spanMatches++;
            var values = new SourceTextMatch[plans.Count];
            for (var p = 0; p < plans.Count; p++)
            {
                var plan = plans[p]; var hit = hits[plan.Hit]; var slice = slices[p];
                var characters = new TextRegionCharacter[slice.Count];
                for (var j = 0; j < characters.Length; j++) characters[j] = hit.Characters[slice.First + j];
                values[p] = new(pageNumber, documentIndex, hit.SourcePath, hit.SourceInstance, hit.ObjectId,
                    hit.CodeIndex, hit.IsTemplate, hit.TemplateInstance, hit.CompositeOwnerId, hit.CompositeResourceId,
                    hit.Text.Substring(plan.Start, plan.Length), plan.Start, plan.Length, Array.AsReadOnly(characters));
            }
            result.Add(new(pageNumber, documentIndex, keyword, Array.AsReadOnly(values)));
        }
        for (var i = 0; i < hits.Count; i++)
        {
            Charge(); var text = hits[i].Text; var found = false;
            foreach (var start in Contained(text)) { found = true; Emit([(i, start, keyword.Length)]); }
            if (found) continue; // Contained source matches take priority even if outside the region.
            var at = 0;
            if (text.Length >= keyword.Length || !Prefix(text, 0, 0, text.Length))
            {
                at = text.Length - 1;
                while (at >= 0) { Charge(); if (text[at] == keyword[0]) break; at--; }
                if (at < 0 || text.Length - at >= keyword.Length || !Prefix(text, at, 0, text.Length - at)) continue;
            }
            var used = text.Length - at;
            var plans = new List<(int Hit, int Start, int Length)> { (i, at, used) };
            for (var next = i + 1; next < hits.Count; next++)
            {
                Charge(); var tail = hits[next].Text; var take = Math.Min(tail.Length, keyword.Length - used);
                if (!Prefix(tail, 0, used, take)) break;
                Charge(); plans.Add((next, 0, take)); used += take;
                if (used == keyword.Length) { Emit(plans); break; }
            }
        }
        return result.AsReadOnly();
    }
}
