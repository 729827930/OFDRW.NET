using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Font;

namespace Ofdrw.Reader;

/// <summary>Budgets for keyword bounding-box extraction mirroring upstream KeywordsExtractor.</summary>
public sealed record KeywordPositionLimits(
    int MaxPages = 32,
    int MaxKeywords = 16,
    int MaxTotalKeywordUtf16 = 1024,
    int MaxMatches = 1024,
    long MaxWork = 1_000_000,
    long MaxOutputReservationBytes = 2 * 1024 * 1024);

/// <summary>Bounded keyword match result carrying page number (1-based) and world-space millimeter bounding Box.</summary>
public sealed record KeywordPosition(
    int PageNumber,
    int DocumentIndex,
    string Keyword,
    Box Box,
    string SourcePath,
    int SourceInstance,
    OfdId ObjectId,
    int CodeIndex,
    int Utf16Start,
    int Utf16Length);

/// <summary>Upstream-mirrored keyword position extractor returning exact page + Box bounding rectangles
/// across one or more pages inside an <see cref="OfdReader"/>.</summary>
public static class KeywordsExtractor
{
    public static IReadOnlyList<KeywordPosition> GetKeyWordPositionList(
        OfdReader reader,
        string keyword,
        IReadOnlyList<int>? pageNumbers = null,
        int documentIndex = 0,
        bool includeTemplatesAndComposites = false,
        KeywordPositionLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.ExtractKeywordPositions([keyword], pageNumbers, documentIndex, includeTemplatesAndComposites, limits);
    }

    public static IReadOnlyList<KeywordPosition> GetKeyWordPositionList(
        OfdReader reader,
        IReadOnlyList<string> keywords,
        IReadOnlyList<int>? pageNumbers = null,
        int documentIndex = 0,
        bool includeTemplatesAndComposites = false,
        KeywordPositionLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.ExtractKeywordPositions(keywords, pageNumbers, documentIndex, includeTemplatesAndComposites, limits);
    }
}

public sealed partial class OfdReader
{
    /// <summary>Locate all occurrences of one or more keywords across selected pages (null/empty = all pages)
    /// and compute each matched span's world-space bounding <see cref="Box"/> in millimeter coordinates.</summary>
    public IReadOnlyList<KeywordPosition> ExtractKeywordPositions(
        IReadOnlyList<string> keywords,
        IReadOnlyList<int>? pageNumbers = null,
        int documentIndex = 0,
        bool includeTemplatesAndComposites = false,
        KeywordPositionLimits? limits = null)
    {
        EnsureOpen();
        ArgumentNullException.ThrowIfNull(keywords);
        var l = limits ?? new KeywordPositionLimits();
        if (l.MaxPages is < 1 or > 32 || l.MaxKeywords is < 1 or > 16 ||
            l.MaxTotalKeywordUtf16 is < 1 or > 1024 || l.MaxMatches is < 1 or > 1024 ||
            l.MaxWork is < 1 or > 1_000_000 || l.MaxOutputReservationBytes is < 1 or > 2 * 1024 * 1024)
            throw new ArgumentOutOfRangeException(nameof(limits));
        if (keywords.Count < 1 || keywords.Count > l.MaxKeywords)
            throw new ArgumentException($"Keywords must contain 1..{l.MaxKeywords} items.", nameof(keywords));

        var kwUnits = 0;
        var kwSnapshot = new string[keywords.Count];
        for (var i = 0; i < keywords.Count; i++)
        {
            var kw = keywords[i] ?? throw new ArgumentException("Null keyword.", nameof(keywords));
            if (kw.Length is < 1 or > 256 || kw.Length > l.MaxTotalKeywordUtf16 - kwUnits)
                throw new ArgumentException("Keyword UTF-16 budget exceeded.", nameof(keywords));
            kwUnits += kw.Length;
            kwSnapshot[i] = kw;
        }

        var pageLimits = new SourcePageSearchLimits(l.MaxPages, MaxMatches: l.MaxMatches,
            MaxCoordinationWork: l.MaxWork, MaxOutputReservationBytes: l.MaxOutputReservationBytes);
        var textLimits = new SourceTextSearchLimits(l.MaxMatches, l.MaxWork, l.MaxOutputReservationBytes);

        // Cache per-page TextObject lookups by (SourcePath, SourceInstance, ObjectId) across keywords
        var pageObjects = new Dictionary<(int Page, string SourcePath, int SourceInstance, OfdId ObjectId), GraphicObject>();
        var pageCatalogs = new Dictionary<int, ResourceCatalog>();
        var fontCache = new Dictionary<(int Doc, OfdId FontId), SfntFont?>();

        void EnsurePageLoaded(int page)
        {
            if (pageCatalogs.ContainsKey(page)) return;
            pageCatalogs[page] = GetPageResources(page, documentIndex);
            var ordinal = 0;
            if (includeTemplatesAndComposites)
            {
                foreach (var scene in GetRenderableSequence(page, documentIndex).Where(s => !s.IsAnnotation))
                foreach (var g in scene.Layer.Objects)
                {
                    var idx = ordinal++;
                    if (g.Kind == "TextObject" && g.Id is { } gid)
                        pageObjects[(page, scene.PagePath, idx, gid)] = g;
                }
            }
            else
            {
                var path = GetPagePath(page, documentIndex);
                foreach (var g in GetPage(page, documentIndex).Objects)
                {
                    var idx = ordinal++;
                    if (g.Kind == "TextObject" && g.Id is { } gid)
                        pageObjects[(page, path, idx, gid)] = g;
                }
            }
        }

        SfntFont? TryGetEmbeddedFont(int page, OfdId fontId)
        {
            if (fontCache.TryGetValue((documentIndex, fontId), out var cached)) return cached;
            SfntFont? resolved = null;
            try { resolved = pageCatalogs[page].ResolveEmbeddedFont(fontId).Font; }
            catch (Exception e) when (e is KeyNotFoundException or NotSupportedException or InvalidDataException) { }
            fontCache[(documentIndex, fontId)] = resolved;
            return resolved;
        }

        var results = new List<KeywordPosition>();
        foreach (var kw in kwSnapshot)
        {
            var found = FindSourceTextOnPages(kw, pageNumbers, documentIndex, includeTemplatesAndComposites, pageLimits, textLimits);
            foreach (var match in found.Matches)
            {
                if (results.Count >= l.MaxMatches)
                    throw new InvalidDataException("Keyword position match limit exceeded.");
                EnsurePageLoaded(match.PageNumber);
                var key = (match.PageNumber, match.SourcePath, match.SourceInstance, match.ObjectId);
                if (!pageObjects.TryGetValue(key, out var graphic))
                    throw new InvalidDataException($"Matched TextObject '{match.ObjectId}' missing from page {match.PageNumber}.");
                var box = ComputeMatchBox(match, graphic, TryGetEmbeddedFont);
                results.Add(new KeywordPosition(
                    match.PageNumber,
                    match.DocumentIndex,
                    match.Keyword,
                    box,
                    match.SourcePath,
                    match.SourceInstance,
                    match.ObjectId,
                    match.CodeIndex,
                    match.Utf16Start,
                    match.Utf16Length));
            }
        }

        return results
            .OrderBy(r => r.PageNumber)
            .ThenBy(r => r.Box.Y)
            .ThenBy(r => r.Box.X)
            .ToArray()
            .AsReadOnly();
    }

    private static Box ComputeMatchBox(SourceTextMatch match, GraphicObject graphic, Func<int, OfdId, SfntFont?> tryGetFont)
    {
        var xml = graphic.ToXml();
        var objBox = graphic.Boundary ?? throw new InvalidDataException("Matched TextObject lacks Boundary.");
        var m = graphic.Style.Transform ?? AffineMatrix.Identity;
        var fontSize = OfdXml.ParseNumber((string?)xml.Attribute("Size") ?? throw new InvalidDataException("TextObject missing Size."));
        var hScale = xml.Attribute("HScale") is { } hs ? OfdXml.ParseNumber(hs.Value) : 1.0;
        var charDir = TextOrientation.Parse((string?)xml.Attribute("CharDirection"));
        var fontId = OfdId.Parse((string?)xml.Attribute("Font") ?? throw new InvalidDataException("TextObject missing Font."));
        var font = tryGetFont(match.PageNumber, fontId);

        var codes = xml.Elements(OfdXml.Namespace + "TextCode").ToArray();
        if (match.CodeIndex < 0 || match.CodeIndex >= codes.Length)
            throw new InvalidDataException("Matched TextCode index out of range.");

        double? ox = null, oy = null;
        for (var i = 0; i <= match.CodeIndex; i++)
        {
            if (codes[i].Attribute("X") is { } xAttr) ox = OfdXml.ParseNumber(xAttr.Value);
            if (codes[i].Attribute("Y") is { } yAttr) oy = OfdXml.ParseNumber(yAttr.Value);
        }
        var code = codes[match.CodeIndex];
        var runes = code.Value.EnumerateRunes().ToArray();
        var dx = ParseCodeDeltas((string?)code.Attribute("DeltaX"), runes.Length);
        var dy = ParseCodeDeltas((string?)code.Attribute("DeltaY"), runes.Length);

        var sx = ox ?? throw new InvalidDataException("TextCode missing inherited X origin.");
        var sy = oy ?? throw new InvalidDataException("TextCode missing inherited Y origin.");

        var localXs = new double[runes.Length];
        var localYs = new double[runes.Length];
        var scalarUtf16 = new int[runes.Length];
        var u16 = 0;
        for (var i = 0; i < runes.Length; i++)
        {
            localXs[i] = sx;
            localYs[i] = sy;
            scalarUtf16[i] = u16;
            u16 += runes[i].Utf16SequenceLength;
            if (i + 1 < runes.Length)
            {
                sx += dx[i];
                sy += dy[i];
            }
        }

        var matchEndUtf16 = match.Utf16Start + match.Utf16Length;
        var firstIdx = -1;
        var lastIdx = -1;
        for (var i = 0; i < runes.Length; i++)
        {
            if (firstIdx < 0 && scalarUtf16[i] >= match.Utf16Start) firstIdx = i;
            if (scalarUtf16[i] < matchEndUtf16) lastIdx = i;
        }
        if (firstIdx < 0 || lastIdx < firstIdx)
            throw new InvalidDataException("Matched UTF-16 span did not align to TextCode scalars.");

        var lastRune = runes[lastIdx];
        double advX = 0, advY = 0;
        if (lastIdx + 1 < runes.Length)
        {
            advX = dx[lastIdx];
            advY = dy[lastIdx];
        }
        else if (font is not null)
        {
            var rawAdv = font.GetGlyphMetrics(font.GetGlyphId(lastRune.Value)).AdvanceWidth * (fontSize / font.UnitsPerEm) * hScale;
            if (charDir is 90 or 270) advY = charDir == 90 ? rawAdv : -rawAdv;
            else advX = charDir == 180 ? -rawAdv : rawAdv;
        }
        else if ((lastIdx < dx.Length && dx[lastIdx] != 0) || (lastIdx < dy.Length && dy[lastIdx] != 0))
        {
            advX = lastIdx < dx.Length ? dx[lastIdx] : 0;
            advY = lastIdx < dy.Length ? dy[lastIdx] : 0;
        }
        else if (dx.Length > 0 && dy.Length > 0 && (dx[^1] != 0 || dy[^1] != 0))
        {
            advX = dx[^1];
            advY = dy[^1];
        }
        else
        {
            var fallback = Math.Max(0.1, fontSize * hScale);
            if (charDir is 90 or 270) advY = charDir == 90 ? fallback : -fallback;
            else advX = charDir == 180 ? -fallback : fallback;
        }

        // Local bounds enclosing every baseline in the match plus the final glyph advance
        var lxMin = double.PositiveInfinity;
        var lxMax = double.NegativeInfinity;
        var lyMin = double.PositiveInfinity;
        var lyMax = double.NegativeInfinity;
        for (var i = firstIdx; i <= lastIdx; i++)
        {
            lxMin = Math.Min(lxMin, localXs[i]);
            lxMax = Math.Max(lxMax, localXs[i]);
            lyMin = Math.Min(lyMin, localYs[i]);
            lyMax = Math.Max(lyMax, localYs[i]);
        }
        lxMin = Math.Min(lxMin, localXs[lastIdx] + advX);
        lxMax = Math.Max(lxMax, localXs[lastIdx] + advX);
        lyMin = Math.Min(lyMin, localYs[lastIdx] + advY);
        lyMax = Math.Max(lyMax, localYs[lastIdx] + advY);

        // Expand perpendicular to advance direction by fontSize so even single-char matches have positive Box height/width
        if (charDir is 90 or 270)
        {
            lxMin -= fontSize * 0.5;
            lxMax += fontSize * 0.5;
        }
        else
        {
            lyMin -= fontSize * 0.88;
            lyMax += fontSize * 0.12;
        }
        if (lxMax <= lxMin) lxMax = lxMin + Math.Max(0.1, fontSize * hScale);
        if (lyMax <= lyMin) lyMax = lyMin + Math.Max(0.1, fontSize);

        // Transform the 4 local box corners through CTM + objBox origin
        ReadOnlySpan<(double X, double Y)> corners =
        [
            (lxMin, lyMin), (lxMax, lyMin), (lxMin, lyMax), (lxMax, lyMax)
        ];
        var wxMin = double.PositiveInfinity;
        var wxMax = double.NegativeInfinity;
        var wyMin = double.PositiveInfinity;
        var wyMax = double.NegativeInfinity;
        foreach (var (cx, cy) in corners)
        {
            var wx = m.A * cx + m.C * cy + m.E + objBox.X;
            var wy = m.B * cx + m.D * cy + m.F + objBox.Y;
            wxMin = Math.Min(wxMin, wx);
            wxMax = Math.Max(wxMax, wx);
            wyMin = Math.Min(wyMin, wy);
            wyMax = Math.Max(wyMax, wy);
        }

        // Clamp inside object boundary cleanly when axis-aligned and baseline stays near boundary
        if (Math.Abs(m.B) < 1e-9 && Math.Abs(m.C) < 1e-9)
        {
            wyMin = Math.Max(objBox.Y, wyMin);
            wyMax = Math.Min(objBox.Y + objBox.Height, wyMax);
            if (wyMax <= wyMin)
            {
                wyMin = objBox.Y;
                wyMax = objBox.Y + objBox.Height;
            }
        }

        return new Box(wxMin, wyMin, Math.Max(1e-6, wxMax - wxMin), Math.Max(1e-6, wyMax - wyMin));
    }

    private static double[] ParseCodeDeltas(string? text, int count)
    {
        var values = new List<double>();
        if (!string.IsNullOrWhiteSpace(text))
        {
            var tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < tokens.Length; i++)
            {
                var repeats = 1;
                if (tokens[i] == "g")
                {
                    if (i + 2 >= tokens.Length || !int.TryParse(tokens[++i], NumberStyles.None, CultureInfo.InvariantCulture, out repeats) || repeats <= 0)
                        throw new FormatException("Invalid TextCode delta repetition.");
                    i++;
                }
                var value = OfdXml.ParseNumber(tokens[i]);
                for (var j = 0; j < repeats; j++) values.Add(value);
            }
        }
        while (values.Count < Math.Max(0, count - 1)) values.Add(values.Count == 0 ? 0 : values[^1]);
        return values.ToArray();
    }
}
