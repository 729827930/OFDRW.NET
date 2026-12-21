using System.Globalization;
using System.IO.Compression;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

namespace Ofdrw.Medical;

/// <summary>Placement direction relative to the matched keyword bounding box.</summary>
public enum OfdStampDirection
{
    /// <summary>Place the stamp immediately to the right of the keyword box.</summary>
    Right = 0,
    /// <summary>Place the stamp immediately below the keyword box.</summary>
    Below = 1,
    /// <summary>Center the stamp directly over the keyword box.</summary>
    Center = 2,
    /// <summary>Place the stamp immediately to the left of the keyword box.</summary>
    Left = 3,
    /// <summary>Place the stamp immediately above the keyword box.</summary>
    Above = 4
}

/// <summary>Strategy for selecting which keyword matches receive stamps.</summary>
public enum OfdStampMatchSelection
{
    /// <summary>Place a stamp for every matched keyword occurrence.</summary>
    All = 0,
    /// <summary>Place a stamp only for the first match in reading order.</summary>
    First = 1,
    /// <summary>Place a stamp only for the last match in reading order.</summary>
    Last = 2,
    /// <summary>Place a stamp for the first match on each page that contains a match.</summary>
    FirstPerPage = 3,
    /// <summary>Place a stamp for the last match on each page that contains a match.</summary>
    LastPerPage = 4,
    /// <summary>Place stamps only for the explicit 0-based indexes specified in <see cref="OfdKeywordStampOptions.MatchIndexes"/>.</summary>
    ExplicitIndexes = 5
}

/// <summary>Collision-avoidance strategy when a candidate stamp overlaps an existing or previously planned stamp.</summary>
public enum OfdStampCollisionPolicy
{
    /// <summary>Try shifting rightward along the same row first, then wrap downward to subsequent rows, then leftward/upward.</summary>
    ShiftHorizontalThenVertical = 0,
    /// <summary>Try shifting downward along the same column first, then shift to columns rightward, then upward/leftward.</summary>
    ShiftVerticalThenHorizontal = 1,
    /// <summary>Try shifting leftward along the same row first, then wrap downward to subsequent rows, then rightward/upward.</summary>
    ShiftLeftThenVertical = 2,
    /// <summary>Throw <see cref="InvalidOperationException"/> immediately if the initial position overlaps another stamp.</summary>
    FailOnOverlap = 3,
    /// <summary>Allow overlapping stamp placements without shifting.</summary>
    AllowOverlap = 4
}

/// <summary>Handling policy when the initial stamp position extends beyond the usable page margins.</summary>
public enum OfdStampOutOfBoundsPolicy
{
    /// <summary>Clamp the stamp boundary inside the usable page area.</summary>
    ClampToPage = 0,
    /// <summary>Throw <see cref="InvalidOperationException"/> when the initial stamp boundary falls outside the usable page area.</summary>
    Throw = 1
}

/// <summary>Options for locating keyword anchors and planning collision-free electronic stamp placements.</summary>
/// <param name="Keywords">One or more non-empty keywords to locate in page order.</param>
/// <param name="StampWidthMm">Seal appearance width in millimeters.</param>
/// <param name="StampHeightMm">Seal appearance height in millimeters.</param>
public sealed record OfdKeywordStampOptions(
    IReadOnlyList<string> Keywords,
    double StampWidthMm,
    double StampHeightMm)
{
    /// <summary>Direction relative to each matched keyword box.</summary>
    public OfdStampDirection Direction { get; init; } = OfdStampDirection.Right;

    /// <summary>Horizontal spacing in millimeters between the keyword box and the stamp for <see cref="OfdStampDirection.Right"/> / <see cref="OfdStampDirection.Left"/>.</summary>
    public double GapXMm { get; init; } = 2.0;

    /// <summary>Vertical spacing in millimeters between the keyword box and the stamp for <see cref="OfdStampDirection.Below"/> / <see cref="OfdStampDirection.Above"/>.</summary>
    public double GapYMm { get; init; } = 1.5;

    /// <summary>Additional horizontal offset in millimeters applied after directional placement.</summary>
    public double OffsetXMm { get; init; }

    /// <summary>Additional vertical offset in millimeters applied after directional placement.</summary>
    public double OffsetYMm { get; init; }

    /// <summary>Determines which matched occurrences receive stamps.</summary>
    public OfdStampMatchSelection MatchSelection { get; init; } = OfdStampMatchSelection.First;

    /// <summary>Explicit 0-based match indexes used when <see cref="MatchSelection"/> is <see cref="OfdStampMatchSelection.ExplicitIndexes"/>.</summary>
    public IReadOnlyList<int>? MatchIndexes { get; init; }

    /// <summary>Optional 1-based page number filter; null or empty searches all pages.</summary>
    public IReadOnlyList<int>? PageNumbers { get; init; }

    /// <summary>0-based document index inside the OFD package.</summary>
    public int DocumentIndex { get; init; }

    /// <summary>When <c>true</c>, includes template pages and composite objects during keyword search.</summary>
    public bool IncludeTemplates { get; init; }

    /// <summary>When <c>true</c>, matches keywords split across consecutive <c>TextCode</c> elements inside one <c>TextObject</c>.</summary>
    public bool CrossTextCode { get; init; } = true;

    /// <summary>Strategy for resolving overlaps with existing seals or earlier placements in the same batch.</summary>
    public OfdStampCollisionPolicy CollisionPolicy { get; init; } = OfdStampCollisionPolicy.ShiftHorizontalThenVertical;

    /// <summary>Minimum clearance gap in millimeters maintained between non-overlapping stamps.</summary>
    public double CollisionGapMm { get; init; } = 1.5;

    /// <summary>Maximum number of candidate offset steps inspected before throwing on overlap exhaustion.</summary>
    public int MaxCollisionSteps { get; init; } = 32;

    /// <summary>Handling policy when the initial placement falls outside the usable page margins.</summary>
    public OfdStampOutOfBoundsPolicy OutOfBoundsPolicy { get; init; } = OfdStampOutOfBoundsPolicy.ClampToPage;

    /// <summary>Minimum margin in millimeters kept inside each page edge.</summary>
    public double PageMarginMm { get; init; } = 2.0;

    /// <summary>Prefix for generated unique <see cref="OfdStampAnnotSpec.Id"/> values.</summary>
    public string IdPrefix { get; init; } = "kw-stamp-";

    /// <summary>When <c>true</c>, throws <see cref="InvalidOperationException"/> if no keyword occurrence matches; otherwise returns an empty plan.</summary>
    public bool ThrowIfNoMatch { get; init; } = true;
}

/// <summary>Detailed result for a single planned keyword-anchored stamp annotation.</summary>
/// <param name="PageNumber">1-based target page number.</param>
/// <param name="PageId">Target OFD page element ID.</param>
/// <param name="Keyword">Matched keyword text.</param>
/// <param name="KeywordBox">World-space bounding box of the matched keyword in millimeters.</param>
/// <param name="InitialBoundary">Initial directional boundary before clamping or collision shifting.</param>
/// <param name="FinalBoundary">Final collision-free stamp boundary written to <see cref="StampAnnot"/>.</param>
/// <param name="WasShiftedForCollision">Indicates whether the stamp was moved to avoid overlapping another stamp.</param>
/// <param name="WasClampedToPage">Indicates whether the initial boundary was clamped to stay within page margins.</param>
/// <param name="CollisionShiftCount">Number of collision candidate steps evaluated before finding an open slot.</param>
/// <param name="StampAnnot">Ready-to-sign <see cref="OfdStampAnnotSpec"/> instance.</param>
public sealed record OfdPlannedStamp(
    int PageNumber,
    string PageId,
    string Keyword,
    Box KeywordBox,
    Box InitialBoundary,
    Box FinalBoundary,
    bool WasShiftedForCollision,
    bool WasClampedToPage,
    int CollisionShiftCount,
    OfdStampAnnotSpec StampAnnot);

/// <summary>Aggregated placement plan returned by <see cref="OfdHKeywordStampSigner.PlanStamps"/>.</summary>
/// <param name="Placements">Ordered list of planned stamp placements.</param>
/// <param name="TotalKeywordMatches">Total keyword occurrences found before applying <see cref="OfdStampMatchSelection"/>.</param>
/// <param name="ExistingStampCount">Number of existing stamp appearances discovered in prior signatures/seals.</param>
public sealed record OfdKeywordStampPlan(
    IReadOnlyList<OfdPlannedStamp> Placements,
    int TotalKeywordMatches,
    int ExistingStampCount)
{
    /// <summary>Convenience projection of all planned <see cref="OfdStampAnnotSpec"/> annotations.</summary>
    public IReadOnlyList<OfdStampAnnotSpec> StampAnnots
        => Array.AsReadOnly(Placements.Select(p => p.StampAnnot).ToArray());
}

/// <summary>Options for locating keyword anchors and immediately signing the document with collision-free stamps.</summary>
/// <param name="Container">Signing container (SM2 digital signature, SES v1/v4/v5 electronic seal, or external HSM/UKey container).</param>
/// <param name="StampOptions">Keyword matching, offset, collision-avoidance, and page-boundary options.</param>
public sealed record OfdKeywordSignOptions(
    OfdSignContainerOptions Container,
    OfdKeywordStampOptions StampOptions)
{
    /// <summary>Optional signing protection mode. When <c>null</c>, defaults to <see cref="OfdSignMode.WholeProtected"/> (preserving existing signatures on already-signed packages where <c>OFD.xml</c> already declares <c>Signatures.xml</c>).</summary>
    public OfdSignMode? SignMode { get; init; }

    /// <summary>Optional explicit signature date/time string (defaults to reader-compatible <c>yyyyMMddHHmmss</c>).</summary>
    public string? SignatureDateTime { get; init; }

    /// <summary>When <c>true</c> and <c>DocumentIndex == 0</c>, excludes <c>Doc_0/Annots/</c> from the digest so OFD-H post-sign annotations remain valid.</summary>
    public bool ExcludeAnnotationsFromDigest { get; init; } = true;

    /// <summary>Optional additional digest part filter composed with <see cref="ExcludeAnnotationsFromDigest"/>.</summary>
    public Func<string, bool>? PartFilter { get; init; }

    /// <summary>When <c>true</c>, preserves linearized ZIP entry ordering when signing an OFD-H or already-linearized package.</summary>
    public bool PreserveLinearization { get; init; } = true;

    /// <summary>Signature provider name recorded in <c>Signature.xml</c>.</summary>
    public string ProviderName { get; init; } = "ofdrw-sign";

    /// <summary>When <c>true</c>, chains the new signature to the previous signature entry via <c>Relative</c>.</summary>
    public bool ChainToPrevious { get; init; } = true;
}

/// <summary>Combined signing output and stamp placement plan returned by <see cref="OfdHKeywordStampSigner.SignByKeyword"/>.</summary>
/// <param name="SignResult">Cryptographic signing result containing the signed package bytes and signature metadata.</param>
/// <param name="Plan">Resolved keyword stamp plan that was embedded in the new signature.</param>
public sealed record OfdKeywordSignResult(
    OfdDocumentSignResult SignResult,
    OfdKeywordStampPlan Plan)
{
    /// <summary>Signed OFD package bytes (linearized if preserved).</summary>
    public byte[] PackageBytes => SignResult.PackageBytes;
}

/// <summary>
/// High-level helper for medical record and contract signing: locates keyword signature fields,
/// reads existing seal/stamp bounding boxes, applies deterministic collision avoidance inside page
/// margins, and signs or chains (<c>ContinueSign</c> / <c>WholeProtected</c>) without overlapping prior stamps.
/// </summary>
public static class OfdHKeywordStampSigner
{
    private const double Eps = 1e-6;
    private const int MaxPagesPerSearchChunk = 32;

    /// <summary>Computes collision-free stamp placements anchored to matched keywords without modifying the package.</summary>
    /// <param name="ofdBytes">Source OFD or OFD-H package bytes (signed or unsigned).</param>
    /// <param name="options">Keyword search, directional offset, collision-avoidance, and margin options.</param>
    /// <returns>An <see cref="OfdKeywordStampPlan"/> containing the resolved placements and diagnostics.</returns>
    public static OfdKeywordStampPlan PlanStamps(byte[] ofdBytes, OfdKeywordStampOptions options)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        ValidateOptions(options);

        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        using var reader = OfdReader.Open(pkg);
        var doc = reader.GetDocument(options.DocumentIndex);
        if (doc.Pages.Count == 0)
            throw new InvalidDataException("Document contains no pages.");

        var targetPages = ResolveTargetPages(options.PageNumbers, doc.Pages.Count);
        var allMatches = SearchKeywordsChunked(reader, options, targetPages);

        // Read existing seal/stamp bounding boxes and IDs so new stamps avoid overlaps and ID collisions.
        var obstaclesByPage = new Dictionary<string, List<Box>>(StringComparer.Ordinal);
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        var existingStampCount = 0;

        using (var sealReader = new OfdSealReader(pkg, leaveOpen: true))
        {
            var seals = sealReader.GetSeals(options.DocumentIndex);
            foreach (var seal in seals)
            {
                foreach (var stamp in seal.StampAnnots)
                {
                    existingStampCount++;
                    if (!string.IsNullOrEmpty(stamp.Id)) usedIds.Add(stamp.Id);
                    var visibleBox = GetEffectiveVisibleBox(stamp);
                    if (!obstaclesByPage.TryGetValue(stamp.PageRef, out var list))
                    {
                        list = [];
                        obstaclesByPage[stamp.PageRef] = list;
                    }
                    list.Add(visibleBox);
                }
            }
        }

        if (allMatches.Count == 0)
        {
            if (options.ThrowIfNoMatch)
                throw new InvalidOperationException($"No keyword match found for: {string.Join(", ", options.Keywords)}.");
            return new OfdKeywordStampPlan([], 0, existingStampCount);
        }

        var selectedMatches = SelectMatches(allMatches, options);
        var placements = new List<OfdPlannedStamp>(selectedMatches.Count);
        var idSeq = 1;

        foreach (var hit in selectedMatches)
        {
            var pageId = doc.Pages[hit.PageNumber - 1].Id.ToString();
            var pageBox = reader.GetPageBox(hit.PageNumber, options.DocumentIndex);
            var w = options.StampWidthMm;
            var h = options.StampHeightMm;

            var minX = pageBox.X + options.PageMarginMm;
            var maxX = pageBox.X + pageBox.Width - options.PageMarginMm - w;
            var minY = pageBox.Y + options.PageMarginMm;
            var maxY = pageBox.Y + pageBox.Height - options.PageMarginMm - h;
            if (maxX < minX - Eps || maxY < minY - Eps)
                throw new InvalidOperationException($"Stamp dimensions ({w:0.###}x{h:0.###} mm) plus PageMarginMm ({options.PageMarginMm:0.###} mm) exceed usable area on page {hit.PageNumber}.");
            if (maxX < minX) maxX = minX;
            if (maxY < minY) maxY = minY;

            var initial = ComputeInitialBoundary(hit.Box, options);
            var outOfBounds = initial.X < minX - Eps || initial.X > maxX + Eps
                || initial.Y < minY - Eps || initial.Y > maxY + Eps;
            var wasClamped = false;
            var startX = initial.X;
            var startY = initial.Y;

            if (outOfBounds)
            {
                if (options.OutOfBoundsPolicy == OfdStampOutOfBoundsPolicy.Throw)
                    throw new InvalidOperationException($"Initial stamp boundary ({initial}) for keyword '{hit.Keyword}' on page {hit.PageNumber} extends outside usable page bounds.");
                startX = Math.Clamp(initial.X, minX, maxX);
                startY = Math.Clamp(initial.Y, minY, maxY);
                wasClamped = true;
            }
            else
            {
                startX = Math.Clamp(startX, minX, maxX);
                startY = Math.Clamp(startY, minY, maxY);
            }

            if (!obstaclesByPage.TryGetValue(pageId, out var obstacles))
            {
                obstacles = [];
                obstaclesByPage[pageId] = obstacles;
            }

            var candidate = new Box(startX, startY, w, h);
            var wasShifted = false;
            var shiftCount = 0;

            if (options.CollisionPolicy != OfdStampCollisionPolicy.AllowOverlap
                && HasOverlap(candidate, obstacles, options.CollisionGapMm))
            {
                if (options.CollisionPolicy == OfdStampCollisionPolicy.FailOnOverlap)
                    throw new InvalidOperationException($"Stamp placement for keyword '{hit.Keyword}' on page {hit.PageNumber} overlaps an existing stamp.");

                var found = false;
                foreach (var (cx, cy) in EnumerateCandidates(hit.Box, startX, startY, minX, maxX, minY, maxY, w, h, options))
                {
                    if (shiftCount >= options.MaxCollisionSteps) break;
                    shiftCount++;
                    var testBox = new Box(cx, cy, w, h);
                    if (!HasOverlap(testBox, obstacles, options.CollisionGapMm))
                    {
                        candidate = testBox;
                        wasShifted = true;
                        found = true;
                        break;
                    }
                }

                if (!found)
                    throw new InvalidOperationException($"Unable to find a non-overlapping stamp position for keyword '{hit.Keyword}' on page {hit.PageNumber} within {options.MaxCollisionSteps} steps.");
            }

            var stampId = AllocateUniqueId(options.IdPrefix, usedIds, ref idSeq);
            var stampSpec = new OfdStampAnnotSpec(stampId, pageId, candidate);
            obstacles.Add(candidate);
            placements.Add(new OfdPlannedStamp(
                hit.PageNumber,
                pageId,
                hit.Keyword,
                hit.Box,
                initial,
                candidate,
                wasShifted,
                wasClamped,
                shiftCount,
                stampSpec));
        }

        return new OfdKeywordStampPlan(Array.AsReadOnly(placements.ToArray()), allMatches.Count, existingStampCount);
    }

    /// <summary>Plans collision-free keyword-anchored stamp placements and signs the OFD/OFD-H package.</summary>
    /// <param name="ofdBytes">Source OFD or OFD-H package bytes (signed or unsigned).</param>
    /// <param name="options">Signing container, digest policy, and keyword stamp options.</param>
    /// <returns>Combined <see cref="OfdKeywordSignResult"/> with the signed bytes and resolved placement plan.</returns>
    public static OfdKeywordSignResult SignByKeyword(byte[] ofdBytes, OfdKeywordSignOptions options)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Container);
        ValidateOptions(options.StampOptions);

        var plan = PlanStamps(ofdBytes, options.StampOptions);
        if (plan.Placements.Count == 0)
            throw new InvalidOperationException("No keyword stamp placements were resolved for signing.");

        var effectiveSignMode = options.SignMode ?? OfdSignMode.WholeProtected;
        var excludeAnnots = options.ExcludeAnnotationsFromDigest && options.StampOptions.DocumentIndex == 0;
        var refreshManifest = HasUnsignedEntryManifest(ofdBytes);
        var userFilter = options.PartFilter;
        Func<string, bool>? combinedFilter = (excludeAnnots, refreshManifest, userFilter) switch
        {
            (false, false, null) => null,
            _ => p =>
                (!excludeAnnots || !p.StartsWith("Doc_0/Annots/", StringComparison.OrdinalIgnoreCase))
                && (!refreshManifest || !string.Equals(p, OfdEntryManifest.PartName, StringComparison.OrdinalIgnoreCase))
                && (userFilter is null || userFilter(p))
        };

        OfdDocumentSignResult signResult;
        using (var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false)))
        {
            var signOpts = new OfdDocumentSignOptions(
                options.Container,
                ProviderName: options.ProviderName,
                SignatureDateTime: options.SignatureDateTime,
                ChainToPrevious: options.ChainToPrevious,
                DocumentIndex: options.StampOptions.DocumentIndex,
                StampAnnots: plan.StampAnnots,
                PartFilter: combinedFilter)
            {
                SignMode = effectiveSignMode
            };
            signResult = OfdDocumentSigning.Sign(pkg, signOpts);
        }

        if (refreshManifest)
        {
            signResult = signResult with
            {
                PackageBytes = OfdHPackager.AttachEntryManifest(signResult.PackageBytes, signedValueLoc: signResult.SignedValuePart)
            };
        }

        if (options.PreserveLinearization && ShouldPreserveLinearization(ofdBytes))
        {
            signResult = signResult with
            {
                PackageBytes = OfdHPackager.LinearizeBytes(signResult.PackageBytes)
            };
        }

        return new OfdKeywordSignResult(signResult, plan);
    }

    private static void ValidateOptions(OfdKeywordStampOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Keywords is null || options.Keywords.Count == 0 || options.Keywords.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("At least one non-empty keyword is required.", nameof(options));
        if (!double.IsFinite(options.StampWidthMm) || options.StampWidthMm <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "StampWidthMm must be a positive finite number.");
        if (!double.IsFinite(options.StampHeightMm) || options.StampHeightMm <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "StampHeightMm must be a positive finite number.");
        if (!double.IsFinite(options.GapXMm) || !double.IsFinite(options.GapYMm)
            || !double.IsFinite(options.OffsetXMm) || !double.IsFinite(options.OffsetYMm))
            throw new ArgumentOutOfRangeException(nameof(options), "Offsets and gaps must be finite numbers.");
        if (!double.IsFinite(options.CollisionGapMm) || options.CollisionGapMm < 0)
            throw new ArgumentOutOfRangeException(nameof(options), "CollisionGapMm must be a non-negative finite number.");
        if (!double.IsFinite(options.PageMarginMm) || options.PageMarginMm < 0)
            throw new ArgumentOutOfRangeException(nameof(options), "PageMarginMm must be a non-negative finite number.");
        if (options.MaxCollisionSteps is < 0 or > 512)
            throw new ArgumentOutOfRangeException(nameof(options), "MaxCollisionSteps must be in 0..512.");
        if (string.IsNullOrWhiteSpace(options.IdPrefix))
            throw new ArgumentException("IdPrefix must be non-empty.", nameof(options));
        if (options.DocumentIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(options), "DocumentIndex must be >= 0.");
        if (options.MatchSelection == OfdStampMatchSelection.ExplicitIndexes
            && (options.MatchIndexes is null || options.MatchIndexes.Count == 0))
            throw new ArgumentException("MatchIndexes must be non-empty when MatchSelection is ExplicitIndexes.", nameof(options));
    }

    private static int[] ResolveTargetPages(IReadOnlyList<int>? pageNumbers, int pageCount)
    {
        if (pageNumbers is null || pageNumbers.Count == 0)
            return Enumerable.Range(1, pageCount).ToArray();
        var seen = new HashSet<int>();
        var list = new List<int>(pageNumbers.Count);
        foreach (var p in pageNumbers)
        {
            if (p < 1 || p > pageCount)
                throw new ArgumentOutOfRangeException(nameof(pageNumbers), $"Page number {p} is out of range (1..{pageCount}).");
            if (seen.Add(p)) list.Add(p);
        }
        list.Sort();
        return list.ToArray();
    }

    private static List<KeywordPosition> SearchKeywordsChunked(OfdReader reader, OfdKeywordStampOptions options, int[] targetPages)
    {
        var limits = new KeywordPositionLimits { CrossTextCode = options.CrossTextCode };
        var matches = new List<KeywordPosition>();
        for (var i = 0; i < targetPages.Length; i += MaxPagesPerSearchChunk)
        {
            var len = Math.Min(MaxPagesPerSearchChunk, targetPages.Length - i);
            var chunk = new int[len];
            Array.Copy(targetPages, i, chunk, 0, len);
            matches.AddRange(reader.ExtractKeywordPositions(options.Keywords, chunk, options.DocumentIndex, options.IncludeTemplates, limits));
        }
        return matches;
    }

    private static List<KeywordPosition> SelectMatches(List<KeywordPosition> allMatches, OfdKeywordStampOptions options)
    {
        return options.MatchSelection switch
        {
            OfdStampMatchSelection.All => allMatches,
            OfdStampMatchSelection.First => [allMatches[0]],
            OfdStampMatchSelection.Last => [allMatches[^1]],
            OfdStampMatchSelection.FirstPerPage => allMatches
                .GroupBy(m => m.PageNumber)
                .OrderBy(g => g.Key)
                .Select(g => g.First())
                .ToList(),
            OfdStampMatchSelection.LastPerPage => allMatches
                .GroupBy(m => m.PageNumber)
                .OrderBy(g => g.Key)
                .Select(g => g.Last())
                .ToList(),
            OfdStampMatchSelection.ExplicitIndexes => SelectExplicit(allMatches, options.MatchIndexes!),
            _ => throw new ArgumentOutOfRangeException(nameof(options), $"Unsupported MatchSelection: {options.MatchSelection}.")
        };
    }

    private static List<KeywordPosition> SelectExplicit(List<KeywordPosition> allMatches, IReadOnlyList<int> indexes)
    {
        var list = new List<KeywordPosition>(indexes.Count);
        foreach (var idx in indexes)
        {
            if (idx < 0 || idx >= allMatches.Count)
                throw new ArgumentOutOfRangeException(nameof(indexes), $"Match index {idx} is out of range (0..{allMatches.Count - 1}).");
            list.Add(allMatches[idx]);
        }
        return list;
    }

    private static Box GetEffectiveVisibleBox(OfdStampAnnotSpec stamp)
    {
        if (stamp.Clip is { } clip)
            return new Box(stamp.Boundary.X + clip.X, stamp.Boundary.Y + clip.Y, clip.Width, clip.Height);
        return stamp.Boundary;
    }

    private static Box ComputeInitialBoundary(Box kw, OfdKeywordStampOptions options)
    {
        var w = options.StampWidthMm;
        var h = options.StampHeightMm;
        var (x, y) = options.Direction switch
        {
            OfdStampDirection.Right => (kw.X + kw.Width + options.GapXMm + options.OffsetXMm, kw.Y + (kw.Height - h) / 2.0 + options.OffsetYMm),
            OfdStampDirection.Left => (kw.X - options.GapXMm - w + options.OffsetXMm, kw.Y + (kw.Height - h) / 2.0 + options.OffsetYMm),
            OfdStampDirection.Below => (kw.X + options.OffsetXMm, kw.Y + kw.Height + options.GapYMm + options.OffsetYMm),
            OfdStampDirection.Above => (kw.X + options.OffsetXMm, kw.Y - options.GapYMm - h + options.OffsetYMm),
            OfdStampDirection.Center => (kw.X + (kw.Width - w) / 2.0 + options.OffsetXMm, kw.Y + (kw.Height - h) / 2.0 + options.OffsetYMm),
            _ => throw new ArgumentOutOfRangeException(nameof(options), $"Unsupported Direction: {options.Direction}.")
        };
        return new Box(x, y, w, h);
    }

    private static bool HasOverlap(Box candidate, List<Box> obstacles, double gap)
    {
        foreach (var b in obstacles)
        {
            if (candidate.X < b.X + b.Width + gap - Eps
                && candidate.X + candidate.Width + gap - Eps > b.X
                && candidate.Y < b.Y + b.Height + gap - Eps
                && candidate.Y + candidate.Height + gap - Eps > b.Y)
            {
                return true;
            }
        }
        return false;
    }

    private static IEnumerable<(double X, double Y)> EnumerateCandidates(
        Box kw,
        double x0,
        double y0,
        double minX,
        double maxX,
        double minY,
        double maxY,
        double w,
        double h,
        OfdKeywordStampOptions options)
    {
        var stepX = w + options.CollisionGapMm;
        var stepY = h + options.CollisionGapMm;
        var maxCols = stepX > Eps ? Math.Max(1, (int)Math.Ceiling((maxX - minX) / stepX) + 1) : 1;
        var maxRows = stepY > Eps ? Math.Max(1, (int)Math.Ceiling((maxY - minY) / stepY) + 1) : 1;
        var visited = new HashSet<(long, long)> { Quantize(x0, y0) };

        (double X, double Y)? TryAccept(double x, double y)
        {
            if (x < minX - Eps || x > maxX + Eps || y < minY - Eps || y > maxY + Eps)
                return null;
            var sx = Math.Clamp(x, minX, maxX);
            var sy = Math.Clamp(y, minY, maxY);
            if (!visited.Add(Quantize(sx, sy)))
                return null;
            return (sx, sy);
        }

        if (options.CollisionPolicy == OfdStampCollisionPolicy.ShiftVerticalThenHorizontal)
        {
            // 1. Same column downward
            for (var r = 1; r <= maxRows; r++)
                if (TryAccept(x0, y0 + r * stepY) is { } p) yield return p;

            // 2. Columns rightward
            for (var c = 1; c <= maxCols; c++)
            {
                var cx = x0 + c * stepX;
                if (TryAccept(cx, y0) is { } p0) yield return p0;
                for (var r = 1; r <= maxRows; r++)
                    if (TryAccept(cx, y0 + r * stepY) is { } pd) yield return pd;
                for (var r = 1; r <= maxRows; r++)
                    if (TryAccept(cx, y0 - r * stepY) is { } pu) yield return pu;
            }

            // 3. Same column upward
            for (var r = 1; r <= maxRows; r++)
                if (TryAccept(x0, y0 - r * stepY) is { } p) yield return p;

            // 4. Columns leftward
            for (var c = 1; c <= maxCols; c++)
            {
                var cx = x0 - c * stepX;
                if (TryAccept(cx, y0) is { } p0) yield return p0;
                for (var r = 1; r <= maxRows; r++)
                    if (TryAccept(cx, y0 + r * stepY) is { } pd) yield return pd;
                for (var r = 1; r <= maxRows; r++)
                    if (TryAccept(cx, y0 - r * stepY) is { } pu) yield return pu;
            }
            yield break;
        }

        var leftFirst = options.CollisionPolicy == OfdStampCollisionPolicy.ShiftLeftThenVertical;
        var kwAlignedX = Math.Clamp(kw.X, minX, maxX);

        IEnumerable<double> RowXOrder(double baseX, bool includeBase)
        {
            if (includeBase) yield return baseX;
            if (leftFirst)
            {
                for (var c = 1; c <= maxCols; c++) yield return baseX - c * stepX;
                for (var c = 1; c <= maxCols; c++) yield return baseX + c * stepX;
            }
            else
            {
                for (var c = 1; c <= maxCols; c++) yield return baseX + c * stepX;
                for (var c = 1; c <= maxCols; c++) yield return baseX - c * stepX;
            }
        }

        // 1. Primary direction on the same row
        for (var c = 1; c <= maxCols; c++)
        {
            var cx = leftFirst ? x0 - c * stepX : x0 + c * stepX;
            if (TryAccept(cx, y0) is { } p) yield return p;
        }

        // 2. Wrap downward to lower rows
        for (var r = 1; r <= maxRows; r++)
        {
            var cy = y0 + r * stepY;
            if (TryAccept(x0, cy) is { } p0) yield return p0;
            foreach (var cx in RowXOrder(x0, includeBase: false))
                if (TryAccept(cx, cy) is { } px) yield return px;
            if (Math.Abs(kwAlignedX - x0) > Eps)
            {
                foreach (var cx in RowXOrder(kwAlignedX, includeBase: true))
                    if (TryAccept(cx, cy) is { } pk) yield return pk;
            }
        }

        // 3. Opposite direction on the same row
        for (var c = 1; c <= maxCols; c++)
        {
            var cx = leftFirst ? x0 + c * stepX : x0 - c * stepX;
            if (TryAccept(cx, y0) is { } p) yield return p;
        }

        // 4. Upper rows
        for (var r = 1; r <= maxRows; r++)
        {
            var cy = y0 - r * stepY;
            foreach (var cx in RowXOrder(x0, includeBase: true))
                if (TryAccept(cx, cy) is { } p) yield return p;
        }
    }

    private static (long, long) Quantize(double x, double y)
        => ((long)Math.Round(x * 10000.0), (long)Math.Round(y * 10000.0));

    private static string AllocateUniqueId(string prefix, HashSet<string> usedIds, ref int seq)
    {
        while (true)
        {
            var id = $"{prefix}{seq.ToString(CultureInfo.InvariantCulture)}";
            seq++;
            if (usedIds.Add(id)) return id;
        }
    }

    private static bool ShouldPreserveLinearization(byte[] ofdBytes)
    {
        try
        {
            using var ms = new MemoryStream(ofdBytes, writable: false);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: false);
            var entries = zip.Entries
                .Where(e => !string.IsNullOrEmpty(e.Name))
                .Select(e => e.FullName.Replace('\\', '/'))
                .ToArray();
            if (OfdHPackager.IsOrderLinearized(entries)) return true;

            using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
            if (!pkg.Parts.Contains("OFD.xml", StringComparer.Ordinal)) return false;
            using var ofdMs = new MemoryStream(pkg.ReadPart("OFD.xml"), writable: false);
            var doc = OfdXml.Load(ofdMs, 1024 * 1024, 32);
            return string.Equals((string?)doc.Root?.Attribute("DocType"), "OFD-H", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or System.Xml.XmlException)
        {
            return false;
        }
    }

    private static bool HasUnsignedEntryManifest(byte[] ofdBytes)
    {
        try
        {
            using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
            if (!pkg.Parts.Contains(OfdEntryManifest.PartName, StringComparer.Ordinal))
                return false;
            foreach (var part in pkg.Parts.Where(p => p.EndsWith("/Signature.xml", StringComparison.OrdinalIgnoreCase)))
            {
                using var ms = new MemoryStream(pkg.ReadPart(part), writable: false);
                var doc = OfdXml.Load(ms, 4 * 1024 * 1024, 32);
                if (doc.Descendants(OfdXml.Namespace + "Reference")
                    .Any(r => string.Equals(((string?)r.Attribute("FileRef"))?.Trim().TrimStart('/'), OfdEntryManifest.PartName, StringComparison.Ordinal)))
                {
                    return false;
                }
            }
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or System.Xml.XmlException)
        {
            return false;
        }
    }
}
