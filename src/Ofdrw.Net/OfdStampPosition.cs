using System.Globalization;
using Ofdrw.Core;
using Ofdrw.Reader;
using Ofdrw.Tool;

namespace Ofdrw.Net;

/// <summary>
/// Helpers for computing OFD <see cref="OfdStampAnnotSpec"/> stamp placements (normal, riding/straddling seam, and keyword-based),
/// mirroring Java <c>ofdrw-sign</c>'s <c>NormalStampPos</c>, <c>RidingStampPos</c>, and <c>KeywordPos</c>.
/// </summary>
public static class OfdStampPosition
{
    /// <summary>
    /// Creates a stamp annotation specification at explicit millimeter coordinates on a single 1-based page.
    /// </summary>
    /// <param name="reader">Open OFD reader for resolving the target page ID.</param>
    /// <param name="oneBasedPageNumber">1-based target page number.</param>
    /// <param name="xMm">Left edge X coordinate in millimeters.</param>
    /// <param name="yMm">Top edge Y coordinate in millimeters.</param>
    /// <param name="widthMm">Stamp width in millimeters.</param>
    /// <param name="heightMm">Stamp height in millimeters.</param>
    /// <param name="id">Annotation identifier.</param>
    /// <param name="clip">Optional clip rectangle relative to the stamp boundary origin.</param>
    /// <param name="documentIndex">0-based document index.</param>
    /// <returns>An <see cref="OfdStampAnnotSpec"/> referencing the target page.</returns>
    public static OfdStampAnnotSpec Normal(
        OfdReader reader,
        int oneBasedPageNumber,
        double xMm,
        double yMm,
        double widthMm,
        double heightMm,
        string id = "sa1",
        Box? clip = null,
        int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var doc = reader.GetDocument(documentIndex);
        if (oneBasedPageNumber < 1 || oneBasedPageNumber > doc.Pages.Count)
            throw new ArgumentOutOfRangeException(nameof(oneBasedPageNumber), "Page number is out of range.");
        if (widthMm <= 0 || heightMm <= 0)
            throw new ArgumentOutOfRangeException(nameof(widthMm), "Stamp dimensions must be positive.");
        var pageId = doc.Pages[oneBasedPageNumber - 1].Id.ToString();
        return new OfdStampAnnotSpec(id, pageId, new Box(xMm, yMm, widthMm, heightMm), clip);
    }

    /// <summary>
    /// Creates riding (straddling-seam / 骑缝章) stamp annotations by slicing a seal evenly across multiple pages.
    /// </summary>
    /// <param name="reader">Open OFD reader.</param>
    /// <param name="widthMm">Full seal width in millimeters.</param>
    /// <param name="heightMm">Full seal height in millimeters.</param>
    /// <param name="yMm">Top Y offset in millimeters along the page edge.</param>
    /// <param name="rightEdge">If <c>true</c>, anchors slices along each page's right edge; otherwise the left edge.</param>
    /// <param name="pageNumbers">Optional 1-based page numbers to stamp; defaults to all pages in ascending order.</param>
    /// <param name="idPrefix">Prefix for generated annotation IDs.</param>
    /// <param name="documentIndex">0-based document index.</param>
    /// <returns>One <see cref="OfdStampAnnotSpec"/> per selected page with exact clip slices.</returns>
    public static IReadOnlyList<OfdStampAnnotSpec> Riding(
        OfdReader reader,
        double widthMm,
        double heightMm,
        double yMm,
        bool rightEdge = true,
        IReadOnlyList<int>? pageNumbers = null,
        string idPrefix = "riding-",
        int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (widthMm <= 0 || heightMm <= 0)
            throw new ArgumentOutOfRangeException(nameof(widthMm), "Stamp dimensions must be positive.");
        var doc = reader.GetDocument(documentIndex);
        if (doc.Pages.Count == 0)
            throw new InvalidDataException("Document contains no pages.");

        var pages = pageNumbers is { Count: > 0 }
            ? pageNumbers.ToArray()
            : Enumerable.Range(1, doc.Pages.Count).ToArray();
        var sliceWidth = widthMm / pages.Length;
        var specs = new List<OfdStampAnnotSpec>(pages.Length);

        for (var i = 0; i < pages.Length; i++)
        {
            var pageNo = pages[i];
            if (pageNo < 1 || pageNo > doc.Pages.Count)
                throw new ArgumentOutOfRangeException(nameof(pageNumbers), $"Page number {pageNo} is out of range.");
            var pageBox = reader.GetPageBox(pageNo, documentIndex);
            var sliceOffset = i * sliceWidth;
            var boundaryX = rightEdge
                ? pageBox.X + pageBox.Width - sliceWidth - sliceOffset
                : pageBox.X - sliceOffset;
            var boundary = new Box(boundaryX, pageBox.Y + yMm, widthMm, heightMm);
            var clip = new Box(sliceOffset, 0, sliceWidth, heightMm);
            var pageId = doc.Pages[pageNo - 1].Id.ToString();
            var id = $"{idPrefix}{(i + 1).ToString(CultureInfo.InvariantCulture)}";
            specs.Add(new OfdStampAnnotSpec(id, pageId, boundary, clip));
        }
        return Array.AsReadOnly(specs.ToArray());
    }

    /// <summary>
    /// Locates occurrences of a keyword via <see cref="OfdReader.ExtractKeywordPositions"/> and returns stamp
    /// annotations centered over each matched keyword box.
    /// </summary>
    /// <param name="reader">Open OFD reader.</param>
    /// <param name="keyword">Keyword text to match.</param>
    /// <param name="widthMm">Stamp width in millimeters.</param>
    /// <param name="heightMm">Stamp height in millimeters.</param>
    /// <param name="offsetXMm">Horizontal center offset in millimeters.</param>
    /// <param name="offsetYMm">Vertical center offset in millimeters.</param>
    /// <param name="pageNumbers">Optional 1-based page filter.</param>
    /// <param name="idPrefix">Prefix for generated annotation IDs.</param>
    /// <param name="documentIndex">0-based document index.</param>
    /// <param name="includeTemplates">Whether to search template pages and composite objects.</param>
    /// <returns>One <see cref="OfdStampAnnotSpec"/> per matched keyword occurrence.</returns>
    public static IReadOnlyList<OfdStampAnnotSpec> FromKeyword(
        OfdReader reader,
        string keyword,
        double widthMm,
        double heightMm,
        double offsetXMm = 0,
        double offsetYMm = 0,
        IReadOnlyList<int>? pageNumbers = null,
        string idPrefix = "kw-",
        int documentIndex = 0,
        bool includeTemplates = false)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (string.IsNullOrEmpty(keyword))
            throw new ArgumentException("Keyword is required.", nameof(keyword));
        if (widthMm <= 0 || heightMm <= 0)
            throw new ArgumentOutOfRangeException(nameof(widthMm), "Stamp dimensions must be positive.");

        var doc = reader.GetDocument(documentIndex);
        var positions = reader.ExtractKeywordPositions([keyword], pageNumbers, documentIndex, includeTemplates);
        var specs = new List<OfdStampAnnotSpec>(positions.Count);

        for (var i = 0; i < positions.Count; i++)
        {
            var hit = positions[i];
            var centerX = hit.Box.X + hit.Box.Width / 2.0 + offsetXMm;
            var centerY = hit.Box.Y + hit.Box.Height / 2.0 + offsetYMm;
            var x = Math.Max(0, centerX - widthMm / 2.0);
            var y = Math.Max(0, centerY - heightMm / 2.0);
            var pageId = doc.Pages[hit.PageNumber - 1].Id.ToString();
            var id = $"{idPrefix}{(i + 1).ToString(CultureInfo.InvariantCulture)}";
            specs.Add(new OfdStampAnnotSpec(id, pageId, new Box(x, y, widthMm, heightMm)));
        }
        return Array.AsReadOnly(specs.ToArray());
    }
}
