namespace Ofdrw.Net;

/// <summary>
/// Represents an attachment extracted from an OFD package along with its raw payload bytes.
/// </summary>
/// <param name="Id">Attachment identifier.</param>
/// <param name="Name">Attachment display name.</param>
/// <param name="Format">Optional declared format string.</param>
/// <param name="Bytes">Raw attachment payload bytes (null if metadata-only).</param>
public sealed record OfdAttachmentPayload(string Id, string Name, string? Format, byte[]? Bytes);

/// <summary>
/// Represents a single rendered page output (PNG, JPEG, BMP, or SVG) returned directly as bytes.
/// </summary>
/// <param name="PageNumber">1-based page number in the source document.</param>
/// <param name="Width">Pixel width (or rounded millimeter/viewbox width for SVG).</param>
/// <param name="Height">Pixel height (or rounded millimeter/viewbox height for SVG).</param>
/// <param name="Extension">Recommended file extension including leading dot (e.g., <c>.png</c>).</param>
/// <param name="Bytes">Raw encoded image or SVG bytes.</param>
public sealed record OfdRenderedPage(int PageNumber, int Width, int Height, string Extension, byte[] Bytes);

/// <summary>
/// Simplified PDF export options for <see cref="OfdToolkit"/>.
/// </summary>
/// <param name="DocumentIndex">Optional 0-based document index; null exports all documents.</param>
/// <param name="FlattenAnnotations">Flatten static annotation appearances into the PDF.</param>
/// <param name="EmbedAttachments">Embed OFD attachments into the PDF.</param>
/// <param name="EmbedCustomTags">Embed OFD custom tags into the PDF.</param>
/// <param name="FlattenSignatures">Opt-in visual stamp overlay for signed OFDs.</param>
/// <param name="EmbedTrueTypeFonts">Embed TrueType fonts for searchable PDF text selection.</param>
public sealed record OfdPdfOptions(
    int? DocumentIndex = null,
    bool FlattenAnnotations = false,
    bool EmbedAttachments = false,
    bool EmbedCustomTags = false,
    bool FlattenSignatures = false,
    bool EmbedTrueTypeFonts = false);

/// <summary>
/// Simplified raster image export options using standard DPI for <see cref="OfdToolkit"/>.
/// </summary>
/// <param name="Dpi">Rendering density in dots per inch (default 150).</param>
/// <param name="Rotation">Clockwise quarter-turn rotation (0, 90, 180, or 270).</param>
/// <param name="DocumentIndex">0-based document index.</param>
/// <param name="PageNumbers">Optional 1-based page numbers to export; null exports all pages.</param>
/// <param name="FlattenSignatures">Opt-in visual stamp overlay for signed OFDs.</param>
/// <param name="Quality">JPEG encoding quality (1..100, ignored for PNG/BMP).</param>
public sealed record OfdImageOptions(
    double Dpi = 150,
    int Rotation = 0,
    int DocumentIndex = 0,
    IReadOnlyList<int>? PageNumbers = null,
    bool FlattenSignatures = false,
    int Quality = 90);

/// <summary>
/// Simplified SVG export options for <see cref="OfdToolkit"/>.
/// </summary>
/// <param name="Dpi">Nominal scaling density in dots per inch (default 150).</param>
/// <param name="DocumentIndex">0-based document index.</param>
/// <param name="PageNumbers">Optional 1-based page numbers to export; null exports all pages.</param>
/// <param name="FlattenAnnotations">Flatten supported static annotation appearances.</param>
/// <param name="FlattenSignatures">Opt-in visual stamp overlay for signed OFDs.</param>
/// <param name="EmitTextElements">Emit SVG &lt;text&gt; elements instead of outlined paths where possible.</param>
public sealed record OfdSvgOptions(
    double Dpi = 150,
    int DocumentIndex = 0,
    IReadOnlyList<int>? PageNumbers = null,
    bool FlattenAnnotations = false,
    bool FlattenSignatures = false,
    bool EmitTextElements = false);

/// <summary>
/// Simplified static HTML export options for <see cref="OfdToolkit"/>.
/// </summary>
/// <param name="DocumentIndex">0-based document index.</param>
/// <param name="WidthPixels">Target preview page width in pixels.</param>
/// <param name="PageNumbers">Optional 1-based page numbers to export; null exports all pages.</param>
/// <param name="FlattenAnnotations">Flatten supported static annotation appearances.</param>
/// <param name="FlattenSignatures">Opt-in visual stamp overlay for signed OFDs.</param>
public sealed record OfdHtmlOptions(
    int DocumentIndex = 0,
    int WidthPixels = 1000,
    IReadOnlyList<int>? PageNumbers = null,
    bool FlattenAnnotations = false,
    bool FlattenSignatures = false);
