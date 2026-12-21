using System.Security.Cryptography;
using System.Text;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Medical;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;

namespace Ofdrw.Net;

/// <summary>
/// High-level, single-entry facade for common OFD workflows: reading, searching, exporting (PDF/PNG/JPEG/BMP/SVG/HTML),
/// importing (images/PDF/text), merging/splitting/editing, GM/SM2 signing &amp; validation, encryption, and OFD-A archiving.
/// </summary>
public static class OfdToolkit
{
    private const double MmPerInch = 25.4;

    private static OfdReader OpenReader(byte[] ofdBytes)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        return OfdReader.Open(new MemoryStream(ofdBytes, writable: false));
    }

    private static OfdReader OpenReader(Stream ofdStream)
    {
        ArgumentNullException.ThrowIfNull(ofdStream);
        return OfdReader.Open(ofdStream, leaveOpen: true);
    }

    private static byte[] ToPackageBytes(OfdPackageBuilder builder)
    {
        using var ms = new MemoryStream();
        builder.Write(ms);
        return ms.ToArray();
    }

    private static void WriteFileAtomic(string outputPath, byte[] data, bool overwrite)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
            throw new ArgumentException("Output path is required.", nameof(outputPath));
        var full = Path.GetFullPath(outputPath);
        if (!overwrite && File.Exists(full))
            throw new IOException($"Output file already exists: {full}");
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir ?? ".", $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(tmp, data);
            if (overwrite && File.Exists(full)) File.Replace(tmp, full, null);
            else File.Move(tmp, full);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private static IReadOnlyList<string> WritePagesToDirectory(
        IReadOnlyList<OfdRenderedPage> pages,
        string outputDirectory,
        string fileNamePrefix,
        bool overwrite)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory))
            throw new ArgumentException("Output directory is required.", nameof(outputDirectory));
        Directory.CreateDirectory(outputDirectory);
        var paths = new List<string>(pages.Count);
        foreach (var page in pages)
        {
            var path = Path.Combine(outputDirectory, $"{fileNamePrefix}{page.PageNumber}{page.Extension}");
            WriteFileAtomic(path, page.Bytes, overwrite);
            paths.Add(path);
        }
        return Array.AsReadOnly(paths.ToArray());
    }

    private static double DpiToPpm(double dpi)
    {
        if (!double.IsFinite(dpi) || dpi <= 0)
            throw new ArgumentOutOfRangeException(nameof(dpi), "DPI must be a positive finite number.");
        return dpi / MmPerInch;
    }

    // -------------------------------------------------------------------------
    // Reading, metadata, search, and attachments
    // -------------------------------------------------------------------------

    /// <summary>Extracts all literal text from an OFD byte array.</summary>
    public static string ReadText(byte[] ofdBytes, int documentIndex = 0, bool includeTemplates = false)
    {
        using var reader = OpenReader(ofdBytes);
        return string.Join(Environment.NewLine, ReadPageTexts(reader, documentIndex, includeTemplates));
    }

    /// <summary>Extracts all literal text from an OFD stream.</summary>
    public static string ReadText(Stream ofdStream, int documentIndex = 0, bool includeTemplates = false)
    {
        using var reader = OpenReader(ofdStream);
        return string.Join(Environment.NewLine, ReadPageTexts(reader, documentIndex, includeTemplates));
    }

    /// <summary>Extracts all literal text from an OFD file.</summary>
    public static string ReadText(string ofdPath, int documentIndex = 0, bool includeTemplates = false)
        => ReadText(File.ReadAllBytes(ofdPath), documentIndex, includeTemplates);

    /// <summary>Extracts literal text per page from an OFD byte array.</summary>
    public static IReadOnlyList<string> ReadPageTexts(byte[] ofdBytes, int documentIndex = 0, bool includeTemplates = false)
    {
        using var reader = OpenReader(ofdBytes);
        return ReadPageTexts(reader, documentIndex, includeTemplates);
    }

    /// <summary>Extracts literal text per page from an OFD stream.</summary>
    public static IReadOnlyList<string> ReadPageTexts(Stream ofdStream, int documentIndex = 0, bool includeTemplates = false)
    {
        using var reader = OpenReader(ofdStream);
        return ReadPageTexts(reader, documentIndex, includeTemplates);
    }

    /// <summary>Extracts literal text per page from an OFD file.</summary>
    public static IReadOnlyList<string> ReadPageTexts(string ofdPath, int documentIndex = 0, bool includeTemplates = false)
        => ReadPageTexts(File.ReadAllBytes(ofdPath), documentIndex, includeTemplates);

    private static IReadOnlyList<string> ReadPageTexts(OfdReader reader, int documentIndex, bool includeTemplates)
    {
        var count = reader.GetPageCount(documentIndex);
        var list = new List<string>(count);
        for (var p = 1; p <= count; p++)
            list.Add(string.Join(Environment.NewLine, includeTemplates ? reader.GetPageTextWithTemplates(p, documentIndex) : reader.GetPageText(p, documentIndex)));
        return Array.AsReadOnly(list.ToArray());
    }

    /// <summary>Returns the page count of the specified document inside an OFD byte array.</summary>
    public static int GetPageCount(byte[] ofdBytes, int documentIndex = 0)
    {
        using var reader = OpenReader(ofdBytes);
        return reader.GetPageCount(documentIndex);
    }

    /// <summary>Returns the page count of the specified document inside an OFD file.</summary>
    public static int GetPageCount(string ofdPath, int documentIndex = 0)
        => GetPageCount(File.ReadAllBytes(ofdPath), documentIndex);

    /// <summary>Returns metadata (<see cref="DocumentInfo"/>) for the specified document inside an OFD byte array.</summary>
    public static DocumentInfo GetDocumentInfo(byte[] ofdBytes, int documentIndex = 0)
    {
        using var reader = OpenReader(ofdBytes);
        return reader.Root.Documents[documentIndex].Info;
    }

    /// <summary>Returns metadata (<see cref="DocumentInfo"/>) for the specified document inside an OFD file.</summary>
    public static DocumentInfo GetDocumentInfo(string ofdPath, int documentIndex = 0)
        => GetDocumentInfo(File.ReadAllBytes(ofdPath), documentIndex);

    /// <summary>Finds keyword bounding boxes in millimeters across pages of an OFD byte array.</summary>
    public static IReadOnlyList<KeywordPosition> FindKeywordPositions(
        byte[] ofdBytes,
        IReadOnlyList<string> keywords,
        IReadOnlyList<int>? pageNumbers = null,
        int documentIndex = 0,
        bool includeTemplates = false)
    {
        using var reader = OpenReader(ofdBytes);
        return reader.ExtractKeywordPositions(keywords, pageNumbers, documentIndex, includeTemplates, new KeywordPositionLimits { CrossTextCode = true });
    }

    /// <summary>Finds keyword bounding boxes in millimeters across pages of an OFD file.</summary>
    public static IReadOnlyList<KeywordPosition> FindKeywordPositions(
        string ofdPath,
        IReadOnlyList<string> keywords,
        IReadOnlyList<int>? pageNumbers = null,
        int documentIndex = 0,
        bool includeTemplates = false)
        => FindKeywordPositions(File.ReadAllBytes(ofdPath), keywords, pageNumbers, documentIndex, includeTemplates);

    /// <summary>Extracts all declared attachments and their payload bytes from an OFD byte array.</summary>
    public static IReadOnlyList<OfdAttachmentPayload> ExtractAttachments(byte[] ofdBytes, int documentIndex = 0)
    {
        using var reader = OpenReader(ofdBytes);
        var entries = reader.GetAttachments(documentIndex);
        var list = new List<OfdAttachmentPayload>(entries.Count);
        foreach (var entry in entries)
        {
            var payload = entry.PartPath != null ? reader.ReadAttachment(entry.Metadata.Id, documentIndex) : null;
            list.Add(new OfdAttachmentPayload(entry.Metadata.Id, entry.Metadata.Name, entry.Metadata.Format, payload));
        }
        return Array.AsReadOnly(list.ToArray());
    }

    /// <summary>Extracts all declared attachments and their payload bytes from an OFD file.</summary>
    public static IReadOnlyList<OfdAttachmentPayload> ExtractAttachments(string ofdPath, int documentIndex = 0)
        => ExtractAttachments(File.ReadAllBytes(ofdPath), documentIndex);

    // -------------------------------------------------------------------------
    // Export: PDF, PNG, JPEG, BMP, SVG, HTML (direct bytes or files)
    // -------------------------------------------------------------------------

    /// <summary>Converts an OFD byte array to searchable vector PDF bytes.</summary>
    public static byte[] ToPdfBytes(byte[] ofdBytes, OfdPdfOptions? options = null)
    {
        using var reader = OpenReader(ofdBytes);
        return ToPdfBytes(reader, options);
    }

    /// <summary>Converts an OFD stream to searchable vector PDF bytes.</summary>
    public static byte[] ToPdfBytes(Stream ofdStream, OfdPdfOptions? options = null)
    {
        using var reader = OpenReader(ofdStream);
        return ToPdfBytes(reader, options);
    }

    /// <summary>Converts an OFD file to a PDF file on disk.</summary>
    public static void ToPdf(string inputOfdPath, string outputPdfPath, OfdPdfOptions? options = null, bool overwrite = true)
        => WriteFileAtomic(outputPdfPath, ToPdfBytes(File.ReadAllBytes(inputOfdPath), options), overwrite);

    private static byte[] ToPdfBytes(OfdReader reader, OfdPdfOptions? options)
    {
        options ??= new OfdPdfOptions();
        var pdfOpts = new PdfExportOptions(options.FlattenAnnotations, options.EmbedAttachments, options.EmbedCustomTags)
        {
            FlattenSignatures = options.FlattenSignatures,
            EmbedTrueTypeFonts = options.EmbedTrueTypeFonts,
            AllowExtendedDocTypes = true
        };
        return PdfExporter.BuildWithOptions(reader, pdfOpts, options.DocumentIndex);
    }

    /// <summary>Renders OFD pages directly to PNG byte arrays (without wrapping in a ZIP archive).</summary>
    public static IReadOnlyList<OfdRenderedPage> ToPngPages(byte[] ofdBytes, OfdImageOptions? options = null)
    {
        using var reader = OpenReader(ofdBytes);
        return ToPngPages(reader, options);
    }

    /// <summary>Renders OFD pages directly to PNG files in <paramref name="outputDirectory"/>.</summary>
    public static IReadOnlyList<string> ToPngFiles(string inputOfdPath, string outputDirectory, OfdImageOptions? options = null, string fileNamePrefix = "page-", bool overwrite = true)
        => WritePagesToDirectory(ToPngPages(File.ReadAllBytes(inputOfdPath), options), outputDirectory, fileNamePrefix, overwrite);

    private static IReadOnlyList<OfdRenderedPage> ToPngPages(OfdReader reader, OfdImageOptions? options)
    {
        options ??= new OfdImageOptions();
        var opts = new CanvasPngOptions(
            DocumentIndex: options.DocumentIndex,
            PageIndexes: options.PageNumbers,
            PixelsPerMillimeter: DpiToPpm(options.Dpi),
            Rotation: options.Rotation)
        {
            FlattenSignatures = options.FlattenSignatures,
            OmitCustomTags = true
        };
        var pages = CanvasPngExporter.Build(reader, opts);
        return Array.AsReadOnly(pages.Select(p => new OfdRenderedPage(p.Info.PageIndex, p.Info.Width, p.Info.Height, ".png", p.GetPngBytes())).ToArray());
    }

    /// <summary>Renders OFD pages directly to JPEG byte arrays (without wrapping in a ZIP archive).</summary>
    public static IReadOnlyList<OfdRenderedPage> ToJpegPages(byte[] ofdBytes, OfdImageOptions? options = null)
    {
        using var reader = OpenReader(ofdBytes);
        return ToJpegPages(reader, options);
    }

    /// <summary>Renders OFD pages directly to JPEG files in <paramref name="outputDirectory"/>.</summary>
    public static IReadOnlyList<string> ToJpegFiles(string inputOfdPath, string outputDirectory, OfdImageOptions? options = null, string fileNamePrefix = "page-", bool overwrite = true)
        => WritePagesToDirectory(ToJpegPages(File.ReadAllBytes(inputOfdPath), options), outputDirectory, fileNamePrefix, overwrite);

    private static IReadOnlyList<OfdRenderedPage> ToJpegPages(OfdReader reader, OfdImageOptions? options)
    {
        options ??= new OfdImageOptions();
        var opts = new CanvasJpegOptions(
            DocumentIndex: options.DocumentIndex,
            PageIndexes: options.PageNumbers,
            PixelsPerMillimeter: DpiToPpm(options.Dpi),
            Rotation: options.Rotation)
        {
            Quality = options.Quality,
            FlattenSignatures = options.FlattenSignatures,
            OmitCustomTags = true
        };
        var pages = CanvasJpegExporter.Build(reader, opts);
        return Array.AsReadOnly(pages.Select(p => new OfdRenderedPage(p.Info.PageIndex, p.Info.Width, p.Info.Height, ".jpg", p.GetJpegBytes())).ToArray());
    }

    /// <summary>Renders OFD pages directly to 24-bit BMP byte arrays.</summary>
    public static IReadOnlyList<OfdRenderedPage> ToBmpPages(byte[] ofdBytes, OfdImageOptions? options = null)
    {
        using var reader = OpenReader(ofdBytes);
        return ToBmpPages(reader, options);
    }

    /// <summary>Renders OFD pages directly to BMP files in <paramref name="outputDirectory"/>.</summary>
    public static IReadOnlyList<string> ToBmpFiles(string inputOfdPath, string outputDirectory, OfdImageOptions? options = null, string fileNamePrefix = "page-", bool overwrite = true)
        => WritePagesToDirectory(ToBmpPages(File.ReadAllBytes(inputOfdPath), options), outputDirectory, fileNamePrefix, overwrite);

    private static IReadOnlyList<OfdRenderedPage> ToBmpPages(OfdReader reader, OfdImageOptions? options)
    {
        options ??= new OfdImageOptions();
        var opts = new CanvasBmpOptions(
            DocumentIndex: options.DocumentIndex,
            PageIndexes: options.PageNumbers,
            PixelsPerMillimeter: DpiToPpm(options.Dpi),
            Rotation: options.Rotation)
        {
            FlattenSignatures = options.FlattenSignatures,
            OmitCustomTags = true
        };
        var pages = CanvasBmpExporter.Build(reader, opts);
        return Array.AsReadOnly(pages.Select(p => new OfdRenderedPage(p.Info.PageIndex, p.Info.Width, p.Info.Height, ".bmp", p.GetBmpBytes())).ToArray());
    }

    /// <summary>Exports OFD pages directly to outlined SVG byte arrays.</summary>
    public static IReadOnlyList<OfdRenderedPage> ToSvgPages(byte[] ofdBytes, OfdSvgOptions? options = null)
    {
        using var reader = OpenReader(ofdBytes);
        options ??= new OfdSvgOptions();
        var count = reader.GetPageCount(options.DocumentIndex);
        var pageNumbers = options.PageNumbers is { Count: > 0 }
            ? options.PageNumbers.ToArray()
            : Enumerable.Range(1, count).ToArray();
        var ppm = DpiToPpm(options.Dpi);
        var svgOpts = new SvgPageOptions(options.DocumentIndex, ppm, options.FlattenAnnotations)
        {
            FlattenSignatures = options.FlattenSignatures,
            EmitTextElements = options.EmitTextElements,
            AllowExtendedDocTypes = true,
            OmitCustomTags = true,
            OmitAttachments = true
        };
        var list = new List<OfdRenderedPage>(pageNumbers.Length);
        foreach (var pageNo in pageNumbers)
        {
            var box = reader.GetPageBox(pageNo, options.DocumentIndex);
            var bytes = SvgPageExporter.Build(reader, pageNo, svgOpts);
            list.Add(new OfdRenderedPage(pageNo, (int)Math.Ceiling(box.Width * ppm), (int)Math.Ceiling(box.Height * ppm), ".svg", bytes));
        }
        return Array.AsReadOnly(list.ToArray());
    }

    /// <summary>Exports OFD pages directly to SVG files in <paramref name="outputDirectory"/>.</summary>
    public static IReadOnlyList<string> ToSvgFiles(string inputOfdPath, string outputDirectory, OfdSvgOptions? options = null, string fileNamePrefix = "page-", bool overwrite = true)
        => WritePagesToDirectory(ToSvgPages(File.ReadAllBytes(inputOfdPath), options), outputDirectory, fileNamePrefix, overwrite);

    /// <summary>Exports an OFD byte array as a self-contained static HTML preview document.</summary>
    public static byte[] ToHtmlBytes(byte[] ofdBytes, OfdHtmlOptions? options = null)
    {
        using var reader = OpenReader(ofdBytes);
        options ??= new OfdHtmlOptions();
        var htmlOpts = new HtmlExportOptions(options.DocumentIndex, options.PageNumbers, options.WidthPixels, options.FlattenAnnotations)
        {
            FlattenSignatures = options.FlattenSignatures,
            AllowExtendedDocTypes = true,
            OmitCustomTags = true,
            OmitAttachments = true
        };
        return HtmlExporter.Build(reader, htmlOpts);
    }

    /// <summary>Exports an OFD file to a self-contained static HTML preview file.</summary>
    public static void ToHtml(string inputOfdPath, string outputHtmlPath, OfdHtmlOptions? options = null, bool overwrite = true)
        => WriteFileAtomic(outputHtmlPath, ToHtmlBytes(File.ReadAllBytes(inputOfdPath), options), overwrite);

    // -------------------------------------------------------------------------
    // Import / Create: Images, PDF, Text -> OFD
    // -------------------------------------------------------------------------

    /// <summary>Converts one or more encoded images (PNG/JPEG/BMP/GIF/TIFF) into an OFD byte array.</summary>
    public static byte[] FromImagesToBytes(IReadOnlyList<byte[]> images, ImageConversionOptions? options = null, DocumentInfo? info = null)
    {
        ArgumentNullException.ThrowIfNull(images);
        var inputs = images.Select(b => new ImagePageInput(b)).ToArray();
        return ToPackageBytes(ImageConverter.Build(inputs, options, info).Package);
    }

    /// <summary>Converts one or more image files into an OFD file.</summary>
    public static void FromImages(IReadOnlyList<string> imagePaths, string outputOfdPath, ImageConversionOptions? options = null, DocumentInfo? info = null, bool overwrite = true)
    {
        ArgumentNullException.ThrowIfNull(imagePaths);
        var bytes = imagePaths.Select(File.ReadAllBytes).ToArray();
        WriteFileAtomic(outputOfdPath, FromImagesToBytes(bytes, options, info), overwrite);
    }

    /// <summary>Converts a PDF byte array into an OFD byte array using an explicit embedded SFNT font.</summary>
    public static byte[] FromPdfToBytes(byte[] pdfBytes, byte[] embeddedFontBytes, bool includeGraphics = true, bool includeImages = true, string? password = null)
        => FromPdfToBytes(pdfBytes, embeddedFontBytes, fontResolver: null, includeGraphics, includeImages, password);

    /// <summary>Converts a PDF byte array into an OFD byte array using a fallback SFNT font and optional font resolver for multi-font/weight fidelity.</summary>
    public static byte[] FromPdfToBytes(byte[] pdfBytes, byte[] fallbackFontBytes, Func<PdfFontReference, PdfResolvedFont?>? fontResolver, bool includeGraphics = true, bool includeImages = true, string? password = null)
    {
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentNullException.ThrowIfNull(fallbackFontBytes);
        var result = PdfOfdConverter.Convert(pdfBytes, fallbackFontBytes, new PdfOfdConversionOptions(includeGraphics, includeImages)
        {
            AllowClipOperators = true,
            AllowTransformedTextMatrix = true,
            OmitUnusedFont = true,
            AutoSubsetFont = true,
            FontResolver = fontResolver,
            InputLimits = new PdfInputLimits
            {
                AllowXRefStreams = true,
                AllowCropBoxAndRotate = true,
                AllowStandardEncryption = true,
                AllowOffsetStartXRef = true,
                Password = password
            }
        });
        return ToPackageBytes(result.Package);
    }

    /// <summary>Converts a PDF byte array into an OFD byte array using explicit <see cref="PdfOfdConversionOptions"/> (e.g. <see cref="PdfOfdConversionOptions.CreateLenient"/>).</summary>
    /// <param name="pdfBytes">Source PDF bytes.</param>
    /// <param name="fallbackFontBytes">Fallback SFNT font bytes used when a glyph is not covered by embedded/resolved fonts.</param>
    /// <param name="options">Explicit PDF→OFD conversion options.</param>
    /// <returns>Converted OFD package bytes.</returns>
    public static byte[] FromPdfToBytes(byte[] pdfBytes, byte[] fallbackFontBytes, PdfOfdConversionOptions options)
        => ToPackageBytes(ConvertPdf(pdfBytes, fallbackFontBytes, options).Package);

    /// <summary>Converts a PDF byte array into an OFD package and returns full conversion metadata and recovery/degradation diagnostics.</summary>
    /// <param name="pdfBytes">Source PDF bytes.</param>
    /// <param name="fallbackFontBytes">Fallback SFNT font bytes.</param>
    /// <param name="options">Explicit PDF→OFD conversion options.</param>
    /// <returns>Full <see cref="PdfOfdConversionResult"/> including diagnostics.</returns>
    public static PdfOfdConversionResult ConvertPdf(byte[] pdfBytes, byte[] fallbackFontBytes, PdfOfdConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentNullException.ThrowIfNull(fallbackFontBytes);
        ArgumentNullException.ThrowIfNull(options);
        return PdfOfdConverter.Convert(pdfBytes, fallbackFontBytes, options);
    }

    /// <summary>Converts a PDF file into an OFD file using an explicit embedded SFNT font.</summary>
    public static void FromPdf(string inputPdfPath, string outputOfdPath, byte[] embeddedFontBytes, bool includeGraphics = true, bool includeImages = true, bool overwrite = true, string? password = null)
        => WriteFileAtomic(outputOfdPath, FromPdfToBytes(File.ReadAllBytes(inputPdfPath), embeddedFontBytes, includeGraphics, includeImages, password), overwrite);

    /// <summary>Converts a PDF file into an OFD file using a fallback SFNT font and optional font resolver for multi-font/weight fidelity.</summary>
    public static void FromPdf(string inputPdfPath, string outputOfdPath, byte[] fallbackFontBytes, Func<PdfFontReference, PdfResolvedFont?>? fontResolver, bool includeGraphics = true, bool includeImages = true, bool overwrite = true, string? password = null)
        => WriteFileAtomic(outputOfdPath, FromPdfToBytes(File.ReadAllBytes(inputPdfPath), fallbackFontBytes, fontResolver, includeGraphics, includeImages, password), overwrite);

    /// <summary>Converts plain UTF-8 text into a paginated OFD byte array using an explicit embedded SFNT font.</summary>
    public static byte[] FromTextToBytes(string text, byte[] embeddedFontBytes, string? title = null, double fontSizeMm = 3.5)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(embeddedFontBytes);
        var info = title is null ? null : new DocumentInfo(Guid.NewGuid().ToString("N"), Title: title);
        var result = TextConverter.Build([Encoding.UTF8.GetBytes(text)], embeddedFontBytes, new TextConversionOptions(FontSize: fontSizeMm), info);
        return ToPackageBytes(result.Flow.Package);
    }

    /// <summary>Converts plain text into a paginated OFD file using an explicit embedded SFNT font.</summary>
    public static void FromText(string text, byte[] embeddedFontBytes, string outputOfdPath, string? title = null, double fontSizeMm = 3.5, bool overwrite = true)
        => WriteFileAtomic(outputOfdPath, FromTextToBytes(text, embeddedFontBytes, title, fontSizeMm), overwrite);

    /// <summary>Converts a bounded Markdown string into an OFD byte array using the caller-supplied licensed SFNT font.</summary>
    /// <param name="markdown">UTF-8 Markdown content.</param>
    /// <param name="embeddedFontBytes">Caller-supplied licensed SFNT font bytes.</param>
    /// <param name="options">Optional Markdown layout and local-image security options.</param>
    /// <param name="title">Optional document title metadata.</param>
    /// <returns>Serialized OFD package bytes.</returns>
    public static byte[] FromMarkdownToBytes(string markdown, byte[] embeddedFontBytes, MarkdownOfdOptions? options = null, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        ArgumentNullException.ThrowIfNull(embeddedFontBytes);
        var info = title is null ? null : new DocumentInfo(Guid.NewGuid().ToString("N"), Title: title);
        return ToPackageBytes(MarkdownOfdConverter.Convert(markdown, embeddedFontBytes, options, info).Flow.Package);
    }

    /// <summary>Converts a bounded Markdown string into an OFD file using the caller-supplied licensed SFNT font.</summary>
    /// <param name="markdown">UTF-8 Markdown content.</param>
    /// <param name="embeddedFontBytes">Caller-supplied licensed SFNT font bytes.</param>
    /// <param name="outputOfdPath">Target OFD file path.</param>
    /// <param name="options">Optional Markdown layout and local-image security options.</param>
    /// <param name="title">Optional document title metadata.</param>
    /// <param name="overwrite">Whether to overwrite an existing file.</param>
    public static void FromMarkdown(string markdown, byte[] embeddedFontBytes, string outputOfdPath, MarkdownOfdOptions? options = null, string? title = null, bool overwrite = true)
        => WriteFileAtomic(outputOfdPath, FromMarkdownToBytes(markdown, embeddedFontBytes, options, title), overwrite);

    /// <summary>Converts a bounded safe HTML subset into an OFD byte array using the caller-supplied licensed SFNT font.</summary>
    /// <param name="html">Safe HTML subset markup (scripts/iframes/external URLs are stripped with diagnostics).</param>
    /// <param name="embeddedFontBytes">Caller-supplied licensed SFNT font bytes.</param>
    /// <param name="options">Optional HTML layout and local-image security options.</param>
    /// <param name="title">Optional document title metadata.</param>
    /// <returns>Serialized OFD package bytes.</returns>
    public static byte[] FromHtmlToBytes(string html, byte[] embeddedFontBytes, SimpleHtmlOfdOptions? options = null, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(html);
        ArgumentNullException.ThrowIfNull(embeddedFontBytes);
        var info = title is null ? null : new DocumentInfo(Guid.NewGuid().ToString("N"), Title: title);
        return ToPackageBytes(SimpleHtmlOfdConverter.Convert(html, embeddedFontBytes, options, info).Flow.Package);
    }

    /// <summary>Converts a bounded safe HTML subset into an OFD file using the caller-supplied licensed SFNT font.</summary>
    /// <param name="html">Safe HTML subset markup (scripts/iframes/external URLs are stripped with diagnostics).</param>
    /// <param name="embeddedFontBytes">Caller-supplied licensed SFNT font bytes.</param>
    /// <param name="outputOfdPath">Target OFD file path.</param>
    /// <param name="options">Optional HTML layout and local-image security options.</param>
    /// <param name="title">Optional document title metadata.</param>
    /// <param name="overwrite">Whether to overwrite an existing file.</param>
    public static void FromHtml(string html, byte[] embeddedFontBytes, string outputOfdPath, SimpleHtmlOfdOptions? options = null, string? title = null, bool overwrite = true)
        => WriteFileAtomic(outputOfdPath, FromHtmlToBytes(html, embeddedFontBytes, options, title), overwrite);

    // -------------------------------------------------------------------------
    // Merge, extract, delete, rotate
    // -------------------------------------------------------------------------

    /// <summary>Merges multiple unsigned OFD byte arrays into a single OFD package.</summary>
    public static byte[] MergeBytes(IReadOnlyList<byte[]> ofdPackages, DocumentInfo? info = null)
    {
        ArgumentNullException.ThrowIfNull(ofdPackages);
        var readers = new List<OfdReader>(ofdPackages.Count);
        try
        {
            foreach (var bytes in ofdPackages)
                readers.Add(OpenReader(bytes));
            var sources = readers.Select(r => new MergeSource(r)).ToArray();
            return ToPackageBytes(OfdMerger.Build(sources, info));
        }
        finally
        {
            foreach (var r in readers) r.Dispose();
        }
    }

    /// <summary>Merges multiple unsigned OFD files into a single OFD file.</summary>
    public static void Merge(IReadOnlyList<string> inputOfdPaths, string outputOfdPath, DocumentInfo? info = null, bool overwrite = true)
    {
        ArgumentNullException.ThrowIfNull(inputOfdPaths);
        WriteFileAtomic(outputOfdPath, MergeBytes(inputOfdPaths.Select(File.ReadAllBytes).ToArray(), info), overwrite);
    }

    /// <summary>Returns the number of <c>DocBody</c> documents inside an OFD byte array.</summary>
    /// <param name="ofdBytes">Source OFD package bytes.</param>
    /// <returns>Document count (1 for standard single-document OFD/OFD-H).</returns>
    public static int GetDocumentCount(byte[] ofdBytes)
        => OfdMultiDocumentTool.GetDocumentCount(ofdBytes);

    /// <summary>Combines multiple unsigned OFD packages into one multi-document OFD (<c>Doc_0</c>, <c>Doc_1</c>, ...).</summary>
    /// <param name="ofdPackages">Unsigned source OFD packages.</param>
    /// <returns>Combined multi-document OFD bytes.</returns>
    public static byte[] CombineAsMultiDocument(IReadOnlyList<byte[]> ofdPackages)
        => OfdMultiDocumentTool.CombineAsMultiDocument(ofdPackages);

    /// <summary>Appends an unsigned OFD document as a new isolated <c>Doc_k</c> entry inside <paramref name="baseOfdBytes"/>.</summary>
    /// <param name="baseOfdBytes">Base unsigned OFD bytes.</param>
    /// <param name="additionalOfdBytes">Additional unsigned OFD bytes to append.</param>
    /// <returns>Updated multi-document OFD bytes.</returns>
    public static byte[] AppendDocument(byte[] baseOfdBytes, byte[] additionalOfdBytes)
        => OfdMultiDocumentTool.AppendDocument(baseOfdBytes, additionalOfdBytes);

    /// <summary>Splits a multi-document OFD package into standalone single-document OFD byte arrays.</summary>
    /// <param name="multiDocOfdBytes">Source multi-document OFD bytes.</param>
    /// <returns>One standalone OFD byte array per <c>DocBody</c>.</returns>
    public static IReadOnlyList<byte[]> SplitDocuments(byte[] multiDocOfdBytes)
        => OfdMultiDocumentTool.SplitDocuments(multiDocOfdBytes);

    /// <summary>Extracts the specified 1-based pages (in order) into a new OFD byte array.</summary>
    public static byte[] ExtractPages(byte[] ofdBytes, IReadOnlyList<int> oneBasedPages, int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(oneBasedPages);
        using var reader = OpenReader(ofdBytes);
        return ToPackageBytes(OfdMerger.Build([new MergeSource(reader, documentIndex, oneBasedPages)]));
    }

    /// <summary>Splits an unsigned OFD into multiple OFD chunks containing up to <paramref name="pagesPerChunk"/> pages each.</summary>
    public static IReadOnlyList<byte[]> SplitPages(byte[] ofdBytes, int pagesPerChunk = 1, int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        if (pagesPerChunk < 1) throw new ArgumentOutOfRangeException(nameof(pagesPerChunk), "pagesPerChunk must be >= 1.");
        using var reader = OpenReader(ofdBytes);
        var count = reader.GetPageCount(documentIndex);
        var chunks = new List<byte[]>();
        for (var start = 1; start <= count; start += pagesPerChunk)
        {
            var end = Math.Min(count, start + pagesPerChunk - 1);
            var range = Enumerable.Range(start, end - start + 1).ToArray();
            chunks.Add(ToPackageBytes(OfdMerger.Build([new MergeSource(reader, documentIndex, range)])));
        }
        return Array.AsReadOnly(chunks.ToArray());
    }

    /// <summary>Splits an unsigned OFD file into numbered chunk files in <paramref name="outputDirectory"/>.</summary>
    public static IReadOnlyList<string> SplitPagesToDirectory(
        string inputOfdPath,
        string outputDirectory,
        int pagesPerChunk = 1,
        string fileNamePrefix = "part-",
        int documentIndex = 0,
        bool overwrite = true)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory))
            throw new ArgumentException("Output directory is required.", nameof(outputDirectory));
        Directory.CreateDirectory(outputDirectory);
        var chunks = SplitPages(File.ReadAllBytes(inputOfdPath), pagesPerChunk, documentIndex);
        var paths = new List<string>(chunks.Count);
        for (var i = 0; i < chunks.Count; i++)
        {
            var path = Path.Combine(outputDirectory, $"{fileNamePrefix}{i + 1}.ofd");
            WriteFileAtomic(path, chunks[i], overwrite);
            paths.Add(path);
        }
        return Array.AsReadOnly(paths.ToArray());
    }

    /// <summary>Converts a single- or multi-page TIFF byte array into an OFD byte array (1 page per TIFF frame).</summary>
    public static byte[] FromTiffToBytes(byte[] tiffBytes, ImageConversionOptions? options = null, DocumentInfo? info = null)
    {
        ArgumentNullException.ThrowIfNull(tiffBytes);
        var opts = (options ?? new ImageConversionOptions()) with { ExpandTiffPages = true };
        return ToPackageBytes(ImageConverter.Build([new ImagePageInput(tiffBytes)], opts, info).Package);
    }

    /// <summary>Converts a single- or multi-page TIFF file into an OFD file.</summary>
    public static void FromTiff(string inputTiffPath, string outputOfdPath, ImageConversionOptions? options = null, DocumentInfo? info = null, bool overwrite = true)
        => WriteFileAtomic(outputOfdPath, FromTiffToBytes(File.ReadAllBytes(inputTiffPath), options, info), overwrite);

    /// <summary>Converts a single- or multi-page TIFF byte array into a GB/T 48666-2026 OFD-H byte array.</summary>
    public static byte[] FromTiffToOfdHBytes(byte[] tiffBytes, OfdHPackageOptions options)
    {
        ArgumentNullException.ThrowIfNull(tiffBytes);
        ArgumentNullException.ThrowIfNull(options);
        var baseOfd = FromTiffToBytes(tiffBytes, info: options.Metadata.ToDocumentInfo());
        return OfdHPackager.PackageFromOfd(baseOfd, options);
    }

    /// <summary>Lists decoded electronic seals and digital signatures inside an OFD byte array.</summary>
    public static IReadOnlyList<OfdSealSummary> GetSeals(byte[] ofdBytes, int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        using var sealReader = OfdSealReader.Open(ofdBytes);
        return sealReader.GetSeals(documentIndex);
    }

    /// <summary>Lists declared historical document versions (<c>OFD.xml</c> <c>Versions</c>).</summary>
    public static IReadOnlyList<OfdVersionEntry> GetVersions(byte[] ofdBytes, int documentIndex = 0)
    {
        using var reader = OpenReader(ofdBytes);
        return OfdVersionReader.ListVersions(reader, documentIndex);
    }

    /// <summary>Removes the specified 1-based pages from an unsigned OFD byte array.</summary>
    public static byte[] DeletePages(byte[] ofdBytes, IReadOnlyList<int> oneBasedPages, int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(oneBasedPages);
        using var reader = OpenReader(ofdBytes);
        var editor = new OfdEditor(reader, documentIndex);
        editor.RemovePages(oneBasedPages);
        return ToPackageBytes(editor.Build());
    }

    /// <summary>Rotates pages clockwise by 0, 90, 180, or 270 degrees.</summary>
    public static byte[] RotatePages(byte[] ofdBytes, int clockwiseDegrees, IReadOnlyList<int>? oneBasedPages = null, int documentIndex = 0)
    {
        using var reader = OpenReader(ofdBytes);
        var editor = new OfdEditor(reader, documentIndex);
        var pages = oneBasedPages is { Count: > 0 }
            ? oneBasedPages.ToArray()
            : Enumerable.Range(1, editor.PageCount).ToArray();
        foreach (var pageNo in pages)
            editor.RotatePage(pageNo, clockwiseDegrees);
        return ToPackageBytes(editor.Build());
    }

    // -------------------------------------------------------------------------
    // Signing, verification, encryption, and archive normalization
    // -------------------------------------------------------------------------

    /// <summary>Signs an OFD byte array using an SM2 PKCS#12 (<c>.p12</c> / <c>.pfx</c>) identity.</summary>
    public static OfdDocumentSignResult SignWithPkcs12(
        byte[] ofdBytes,
        byte[] p12Bytes,
        string password,
        byte[]? sealDer = null,
        IReadOnlyList<OfdStampAnnotSpec>? stampAnnots = null,
        string? timeInfo = null)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        var identity = Pkcs12Tools.LoadSm2Pkcs12(p12Bytes, password);
        OfdSignContainerOptions container = sealDer is null
            ? new OfdDigitalSignContainerOptions(identity.PrivateKey, identity.CertificateDer)
            : new OfdSesSignContainerOptions(sealDer, identity.PrivateKey, identity.CertificateDer, timeInfo);
        return SignWithExternalSigner(ofdBytes, container, stampAnnots);
    }

    /// <summary>Signs an OFD byte array using PEM-encoded SM2 private key and certificate.</summary>
    public static OfdDocumentSignResult SignWithPem(
        byte[] ofdBytes,
        string privateKeyPem,
        string certificatePem,
        byte[]? sealDer = null,
        IReadOnlyList<OfdStampAnnotSpec>? stampAnnots = null,
        string? timeInfo = null)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        var key = PemLoader.LoadPrivateKeyFromPem(privateKeyPem);
        var certs = PemLoader.LoadCertificatesFromPem(certificatePem);
        if (certs.Count == 0) throw new InvalidDataException("Certificate PEM contains no CERTIFICATE block.");
        OfdSignContainerOptions container = sealDer is null
            ? new OfdDigitalSignContainerOptions(key.PrivateKey, certs[0])
            : new OfdSesSignContainerOptions(sealDer, key.PrivateKey, certs[0], timeInfo);
        return SignWithExternalSigner(ofdBytes, container, stampAnnots);
    }

    /// <summary>Signs an OFD byte array using any <see cref="OfdSignContainerOptions"/> (including external HSM/UKey containers).</summary>
    public static OfdDocumentSignResult SignWithExternalSigner(
        byte[] ofdBytes,
        OfdSignContainerOptions container,
        IReadOnlyList<OfdStampAnnotSpec>? stampAnnots = null,
        OfdSignMode signMode = OfdSignMode.WholeProtected)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        ArgumentNullException.ThrowIfNull(container);
        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        return OfdDocumentSigning.Sign(pkg, new OfdDocumentSignOptions(container, StampAnnots: stampAnnots) { SignMode = signMode });
    }

    /// <summary>Signs an OFD byte array with an RSA private key (PKCS#1 v1.5 or PSS) using international CMS <c>SignedData</c>.</summary>
    /// <param name="ofdBytes">Source OFD package bytes.</param>
    /// <param name="privateKey">Caller-owned RSA private key.</param>
    /// <param name="certificateDer">DER-encoded X.509 signing certificate.</param>
    /// <param name="hashAlgorithm">Hash algorithm (SHA-256 / SHA-384 / SHA-512).</param>
    /// <param name="paddingMode">RSA signature padding mode (PKCS#1 v1.5 or PSS).</param>
    /// <param name="stampAnnots">Optional stamp annotation specifications.</param>
    /// <param name="signMode">Signing protection mode.</param>
    /// <param name="extraCertificates">Optional additional CA/intermediate certificates.</param>
    /// <returns>Signing result containing the signed OFD bytes and metadata.</returns>
    public static OfdDocumentSignResult SignWithRsa(
        byte[] ofdBytes,
        RSA privateKey,
        byte[] certificateDer,
        OfdCmsHashAlgorithm hashAlgorithm = OfdCmsHashAlgorithm.Sha256,
        OfdRsaSignaturePaddingMode paddingMode = OfdRsaSignaturePaddingMode.Pkcs1,
        IReadOnlyList<OfdStampAnnotSpec>? stampAnnots = null,
        OfdSignMode signMode = OfdSignMode.WholeProtected,
        IReadOnlyList<byte[]>? extraCertificates = null)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        var container = new OfdRsaSignContainerOptions(privateKey, certificateDer, hashAlgorithm, paddingMode, extraCertificates);
        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        return OfdDocumentSigning.Sign(pkg, new OfdDocumentSignOptions(
            container,
            CheckMethod: OfdInternationalSigning.CheckMethodName(hashAlgorithm),
            StampAnnots: stampAnnots)
        {
            SignMode = signMode
        });
    }

    /// <summary>Signs an OFD byte array with an ECDSA private key (P-256 / P-384 / P-521) using international CMS <c>SignedData</c>.</summary>
    /// <param name="ofdBytes">Source OFD package bytes.</param>
    /// <param name="privateKey">Caller-owned ECDSA private key.</param>
    /// <param name="certificateDer">DER-encoded X.509 signing certificate.</param>
    /// <param name="hashAlgorithm">Hash algorithm (SHA-256 / SHA-384 / SHA-512).</param>
    /// <param name="stampAnnots">Optional stamp annotation specifications.</param>
    /// <param name="signMode">Signing protection mode.</param>
    /// <param name="extraCertificates">Optional additional CA/intermediate certificates.</param>
    /// <returns>Signing result containing the signed OFD bytes and metadata.</returns>
    public static OfdDocumentSignResult SignWithEcdsa(
        byte[] ofdBytes,
        ECDsa privateKey,
        byte[] certificateDer,
        OfdCmsHashAlgorithm hashAlgorithm = OfdCmsHashAlgorithm.Sha256,
        IReadOnlyList<OfdStampAnnotSpec>? stampAnnots = null,
        OfdSignMode signMode = OfdSignMode.WholeProtected,
        IReadOnlyList<byte[]>? extraCertificates = null)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        var container = new OfdEcdsaSignContainerOptions(privateKey, certificateDer, hashAlgorithm, extraCertificates);
        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        return OfdDocumentSigning.Sign(pkg, new OfdDocumentSignOptions(
            container,
            CheckMethod: OfdInternationalSigning.CheckMethodName(hashAlgorithm),
            StampAnnots: stampAnnots)
        {
            SignMode = signMode
        });
    }

    /// <summary>Signs an OFD byte array using an RSA or ECDSA PKCS#12 (<c>.pfx</c>/<c>.p12</c>) bundle without touching OS certificate stores.</summary>
    /// <param name="ofdBytes">Source OFD package bytes.</param>
    /// <param name="pfxBytes">Raw PKCS#12 bytes.</param>
    /// <param name="password">Optional PKCS#12 password.</param>
    /// <param name="hashAlgorithm">Hash algorithm (SHA-256 / SHA-384 / SHA-512).</param>
    /// <param name="rsaPadding">RSA padding mode when the PFX contains an RSA key.</param>
    /// <param name="stampAnnots">Optional stamp annotation specifications.</param>
    /// <param name="signMode">Signing protection mode.</param>
    /// <returns>Signing result containing the signed OFD bytes and metadata.</returns>
    public static OfdDocumentSignResult SignWithInternationalPkcs12(
        byte[] ofdBytes,
        byte[] pfxBytes,
        string? password,
        OfdCmsHashAlgorithm hashAlgorithm = OfdCmsHashAlgorithm.Sha256,
        OfdRsaSignaturePaddingMode rsaPadding = OfdRsaSignaturePaddingMode.Pkcs1,
        IReadOnlyList<OfdStampAnnotSpec>? stampAnnots = null,
        OfdSignMode signMode = OfdSignMode.WholeProtected)
        => OfdInternationalSigning.SignWithPkcs12(ofdBytes, pfxBytes, password, hashAlgorithm, rsaPadding, stampAnnots, signMode);

    /// <summary>Signs an OFD byte array using a PEM-encoded RSA or ECDSA private key and certificate chain.</summary>
    /// <param name="ofdBytes">Source OFD package bytes.</param>
    /// <param name="privateKeyPem">PEM-encoded RSA or ECDSA private key (PKCS#8/SEC1/PKCS#1).</param>
    /// <param name="certificatePem">PEM-encoded X.509 certificate chain (leaf first).</param>
    /// <param name="hashAlgorithm">Hash algorithm (SHA-256 / SHA-384 / SHA-512).</param>
    /// <param name="rsaPadding">RSA padding mode when signing with an RSA key.</param>
    /// <param name="stampAnnots">Optional stamp annotation specifications.</param>
    /// <param name="signMode">Signing protection mode.</param>
    /// <param name="privateKeyPassword">Optional password for encrypted PKCS#8 PEM private keys.</param>
    /// <returns>Signing result containing the signed OFD bytes and metadata.</returns>
    public static OfdDocumentSignResult SignWithInternationalPem(
        byte[] ofdBytes,
        string privateKeyPem,
        string certificatePem,
        OfdCmsHashAlgorithm hashAlgorithm = OfdCmsHashAlgorithm.Sha256,
        OfdRsaSignaturePaddingMode rsaPadding = OfdRsaSignaturePaddingMode.Pkcs1,
        IReadOnlyList<OfdStampAnnotSpec>? stampAnnots = null,
        OfdSignMode signMode = OfdSignMode.WholeProtected,
        string? privateKeyPassword = null)
        => OfdInternationalSigning.SignWithPem(ofdBytes, privateKeyPem, certificatePem, hashAlgorithm, rsaPadding, stampAnnots, signMode, privateKeyPassword: privateKeyPassword);

    /// <summary>Builds a DER-encoded RFC 3161 / GM/T 0033 <c>TimeStampReq</c> for <paramref name="data"/>.</summary>
    public static byte[] CreateTimestampRequest(byte[] data, string hashAlgorithmOid = "1.2.156.10197.1.401", byte[]? nonce = null)
        => OfdTimestampTools.CreateTimeStampRequest(data, hashAlgorithmOid, nonce);

    /// <summary>Verifies an RFC 3161 / GM/T 0033 <c>TimeStampToken</c> against <paramref name="originalData"/>.</summary>
    public static OfdTimestampInfo VerifyTimestampToken(byte[] tokenDer, byte[] originalData, OfdTrustVerificationOptions? trust = null)
        => OfdTimestampTools.VerifyTimeStampToken(tokenDer, originalData, trust);

    /// <summary>Validates all declared signatures inside an OFD byte array, optionally evaluating certificate trust.</summary>
    public static OfdDocumentValidateReport ValidateSignatures(
        byte[] ofdBytes,
        OfdTrustVerificationOptions? trust = null,
        int documentIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        return OfdDocumentSigning.Validate(pkg, documentIndex, new OfdDocumentValidateOptions(Trust: trust) { AllowCompatibilityVariants = true });
    }

    /// <summary>Encrypts an OFD byte array with a user password (GM/T 0099 case 1.1.1).</summary>
    public static byte[] EncryptWithPassword(byte[] ofdBytes, string password, string userName = "User")
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        return OfdDocumentCrypto.Encrypt(pkg, new OfdEncryptOptions([new OfdPasswordRecipient(password, userName)])).PackageBytes;
    }

    /// <summary>Decrypts a password-protected OFD byte array (GM/T 0099 case 1.1.1).</summary>
    public static byte[] DecryptWithPassword(byte[] ofdBytes, string password, string? userName = null)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        return OfdDocumentCrypto.DecryptWithPassword(pkg, password, userName, new OfdDocumentCryptoLimits { AllowJavaOfdrwInterop = true }).PackageBytes;
    }

    /// <summary>Encrypts an OFD byte array for an SM2 certificate recipient (GM/T 0099 case 1.1.2).</summary>
    public static byte[] EncryptWithCertificate(byte[] ofdBytes, byte[] certificateDer, string userName = "User")
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        var cert = X509Structure.ParseCertificate(certificateDer);
        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        return OfdDocumentCrypto.Encrypt(pkg, new OfdEncryptOptions([new OfdCertRecipient(cert.Tbs.SubjectPublicKeyInfo.PublicKey, certificateDer, userName)])).PackageBytes;
    }

    /// <summary>Decrypts an SM2 certificate-protected OFD byte array using the recipient's 32-byte private key scalar.</summary>
    public static byte[] DecryptWithPrivateKey(byte[] ofdBytes, byte[] privateKey, string? userName = null)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        using var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false));
        return OfdDocumentCrypto.DecryptWithPrivateKey(pkg, privateKey, userName, new OfdDocumentCryptoLimits { AllowJavaOfdrwInterop = true }).PackageBytes;
    }

    /// <summary>Stamps a centered or tiled rotated text watermark onto selected pages of an existing unsigned OFD.</summary>
    public static byte[] AddWatermark(byte[] ofdBytes, OfdWatermarkOptions options)
        => OfdDocumentEditor.AddWatermark(ofdBytes, options);

    /// <summary>Overlays custom text/vector/image content onto selected pages of an existing unsigned OFD.</summary>
    public static byte[] OverlayPages(byte[] ofdBytes, Action<int, Box, Ofdrw.Writer.FixedPageBuilder> drawOverlay, IReadOnlyList<int>? pageNumbers = null, int documentIndex = 0)
        => OfdDocumentEditor.OverlayPages(ofdBytes, drawOverlay, pageNumbers, documentIndex);

    /// <summary>Runs bounded OFD-A preflight diagnostics across all 24 supported rules.</summary>
    public static ArchivePreflightReport CheckArchive(byte[] ofdBytes)
    {
        using var reader = OpenReader(ofdBytes);
        return OfdArchivePreflight.Check(reader);
    }

    /// <summary>Normalizes an unsigned OFD byte array (setting <c>DocType="OFD-A"</c>, optional orphan pruning and permission removal).</summary>
    public static ArchiveNormalizationResult NormalizeArchive(byte[] ofdBytes, ArchiveNormalizationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        return OfdArchiveNormalizer.Normalize(ofdBytes, options);
    }

    /// <summary>Normalizes an unsigned OFD byte array using <see cref="ArchiveNormalizationOptions.OfdAStrict"/> to repair common OFD-A violations.</summary>
    public static ArchiveNormalizationResult NormalizeArchiveStrict(byte[] ofdBytes)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        return OfdArchiveNormalizer.Normalize(ofdBytes, ArchiveNormalizationOptions.OfdAStrict);
    }

    // -------------------------------------------------------------------------
    // OFD-H (GB/T 48666-2026) electronic medical record packaging & validation
    // -------------------------------------------------------------------------

    /// <summary>Converts a PDF byte array into a GB/T 48666-2026 (OFD-H) byte array.</summary>
    public static byte[] FromPdfToOfdHBytes(
        byte[] pdfBytes,
        byte[] fallbackFontBytes,
        OfdHPackageOptions options,
        Func<PdfFontReference, PdfResolvedFont?>? fontResolver = null,
        string? pdfPassword = null)
    {
        ArgumentNullException.ThrowIfNull(pdfBytes);
        ArgumentNullException.ThrowIfNull(fallbackFontBytes);
        return OfdHPackager.ConvertPdfToOfdH(pdfBytes, fallbackFontBytes, options, fontResolver, pdfPassword);
    }

    /// <summary>Converts a PDF file into a GB/T 48666-2026 (OFD-H) file.</summary>
    public static void FromPdfToOfdH(
        string inputPdfPath,
        string outputOfdPath,
        byte[] fallbackFontBytes,
        OfdHPackageOptions options,
        Func<PdfFontReference, PdfResolvedFont?>? fontResolver = null,
        bool overwrite = true,
        string? pdfPassword = null)
        => WriteFileAtomic(outputOfdPath, FromPdfToOfdHBytes(File.ReadAllBytes(inputPdfPath), fallbackFontBytes, options, fontResolver, pdfPassword), overwrite);

    /// <summary>Packages an existing unsigned, unencrypted single-document OFD byte array as GB/T 48666-2026 OFD-H.</summary>
    public static byte[] PackageAsOfdH(byte[] sourceOfdBytes, OfdHPackageOptions options)
        => OfdHPackager.PackageFromOfd(sourceOfdBytes, options);

    /// <summary>Creates a double-layer scanned EMR OFD-H (Background scan image + invisible Body OCR text layer).</summary>
    public static byte[] CreateDoubleLayerOfdH(
        IReadOnlyList<OfdHDoubleLayerPage> pages,
        byte[] embeddedFontBytes,
        OfdHPackageOptions options)
    {
        ArgumentNullException.ThrowIfNull(embeddedFontBytes);
        return OfdHPackager.CreateDoubleLayerOfdH(pages, embeddedFontBytes, options);
    }

    /// <summary>Evaluates an OFD-H byte array against GB/T 48666-2026 compliance clauses.</summary>
    public static OfdHValidationReport ValidateOfdH(byte[] ofdHBytes, OfdTrustVerificationOptions? trust = null)
        => OfdHValidator.Validate(ofdHBytes, trust);

    /// <summary>Evaluates an OFD-H byte array with full validation options including byte-level media inspection and pluggable medical schema validators.</summary>
    /// <param name="ofdHBytes">OFD-H package bytes to validate.</param>
    /// <param name="options">Validation options controlling trust anchors, media header inspection, and schema validators.</param>
    /// <returns>Compliance evaluation report.</returns>
    public static OfdHValidationReport ValidateOfdH(byte[] ofdHBytes, OfdHValidationOptions options)
        => OfdHValidator.Validate(ofdHBytes, options);

    /// <summary>Inspects raw audio/video container headers and codec identifiers against GB/T 48666-2026 §7.2.e/f.</summary>
    /// <param name="mediaBytes">Raw media file bytes.</param>
    /// <param name="expectedMediaType">Optional OFD media type (<c>Audio</c> or <c>Video</c>).</param>
    /// <param name="fileName">Optional file name used to detect disguised extensions.</param>
    /// <returns>Container and codec inspection result.</returns>
    public static OfdHMediaInspectionResult InspectOfdHMedia(byte[] mediaBytes, string? expectedMediaType = null, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(mediaBytes);
        return OfdHMediaInspector.Inspect(mediaBytes, expectedMediaType, fileName);
    }

    /// <summary>Reads summary metadata, structure pointers, encryption, and linearization state from an OFD-H byte array.</summary>
    public static OfdHDocumentInfo ReadOfdHInfo(byte[] ofdHBytes)
        => OfdHPackager.ReadInfo(ofdHBytes);

    /// <summary>Appends a post-sign or pre-sign annotation record under <c>Doc_0/Annots/</c> (§3.12 / §6.3.f/g).</summary>
    public static byte[] AddOfdHAnnotation(
        byte[] ofdHBytes,
        OfdHAnnotationRecord record,
        OfdSignContainerOptions? reSignContainer = null,
        string? signatureDateTime = null)
        => OfdHPackager.AddAnnotationRecord(ofdHBytes, record, reSignContainer, signatureDateTime);

    /// <summary>Reads all annotation records from an OFD-H package (§3.12 / §5.3.3).</summary>
    public static IReadOnlyList<OfdHAnnotationHit> ReadOfdHAnnotations(byte[] ofdHBytes)
        => OfdHPackager.ReadAnnotationRecords(ofdHBytes);

    /// <summary>Searches OFD-H annotations by keyword across remarks and creators (§5.3.3).</summary>
    public static IReadOnlyList<OfdHAnnotationHit> SearchOfdHAnnotations(byte[] ofdHBytes, string keyword)
        => OfdHPackager.SearchAnnotations(ofdHBytes, keyword);

    /// <summary>Combines multiple OFD-H packages for patient-level exchange (§3.10 / §5.3.2).</summary>
    public static byte[] CombineOfdHForExchange(IReadOnlyList<byte[]> ofdHPackages, OfdHCombineOptions options)
        => OfdHPackager.CombineForExchange(ofdHPackages, options);

    /// <summary>Saves a full <c>Versions</c> / <c>DocVersion.xml</c> snapshot on an unsigned OFD-H (§7.6).</summary>
    public static byte[] AppendOfdHVersionSnapshot(byte[] unsignedOfdHBytes, string versionId, string versionName)
        => OfdHPackager.AppendVersionSnapshot(unsignedOfdHBytes, versionId, versionName);

    /// <summary>Attaches an <c>OFDEntries.xml</c> anti-smuggling manifest to an OFD-H package (Table 1).</summary>
    public static byte[] AttachOfdHEntryManifest(byte[] ofdHBytes, string manifestId = "entries-1", string signedValueLoc = "Doc_0/Signs/Sign_1/SignedValue.dat")
        => OfdHPackager.AttachEntryManifest(ofdHBytes, manifestId, signedValueLoc);

    /// <summary>Locates keyword signature fields and plans collision-free electronic stamp placements without modifying the package.</summary>
    /// <param name="ofdBytes">Source OFD or OFD-H package bytes (signed or unsigned).</param>
    /// <param name="options">Keyword matching, directional offset, collision-avoidance, and page-margin options.</param>
    /// <returns>An <see cref="OfdKeywordStampPlan"/> describing every planned placement.</returns>
    public static OfdKeywordStampPlan PlanKeywordStamps(byte[] ofdBytes, OfdKeywordStampOptions options)
        => OfdHKeywordStampSigner.PlanStamps(ofdBytes, options);

    /// <summary>Locates keyword signature fields in an OFD/OFD-H file and plans collision-free electronic stamp placements.</summary>
    /// <param name="ofdPath">Path to the source OFD or OFD-H file.</param>
    /// <param name="options">Keyword matching, directional offset, collision-avoidance, and page-margin options.</param>
    /// <returns>An <see cref="OfdKeywordStampPlan"/> describing every planned placement.</returns>
    public static OfdKeywordStampPlan PlanKeywordStamps(string ofdPath, OfdKeywordStampOptions options)
        => OfdHKeywordStampSigner.PlanStamps(File.ReadAllBytes(ofdPath), options);

    /// <summary>Locates keyword signature fields, avoids existing stamp overlaps, and signs the OFD/OFD-H byte array.</summary>
    /// <param name="ofdBytes">Source OFD or OFD-H package bytes (signed or unsigned).</param>
    /// <param name="options">Signing container, digest policy, and keyword stamp options.</param>
    /// <returns>Combined signing result and resolved placement plan.</returns>
    public static OfdKeywordSignResult SignByKeyword(byte[] ofdBytes, OfdKeywordSignOptions options)
        => OfdHKeywordStampSigner.SignByKeyword(ofdBytes, options);

    /// <summary>Locates keyword signature fields, avoids existing stamp overlaps, and writes the signed OFD/OFD-H file.</summary>
    /// <param name="inputOfdPath">Path to the source OFD or OFD-H file.</param>
    /// <param name="outputOfdPath">Destination path for the signed OFD or OFD-H file.</param>
    /// <param name="options">Signing container, digest policy, and keyword stamp options.</param>
    /// <param name="overwrite">Whether to overwrite an existing destination file.</param>
    /// <returns>Combined signing result and resolved placement plan.</returns>
    public static OfdKeywordSignResult SignByKeyword(
        string inputOfdPath,
        string outputOfdPath,
        OfdKeywordSignOptions options,
        bool overwrite = true)
    {
        var result = OfdHKeywordStampSigner.SignByKeyword(File.ReadAllBytes(inputOfdPath), options);
        WriteFileAtomic(outputOfdPath, result.PackageBytes, overwrite);
        return result;
    }
}
