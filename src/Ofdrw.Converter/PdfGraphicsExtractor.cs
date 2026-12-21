using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Converter;

internal sealed record ExtractedPdfPath(
    PathData Path,
    Box Boundary,
    bool Stroke,
    bool Fill,
    bool EvenOdd,
    RgbColor StrokeColor,
    RgbColor FillColor,
    double LineWidthMm,
    string? Cap = null,
    string? Join = null,
    IReadOnlyList<double>? DashPattern = null,
    double? DashOffset = null,
    double? MiterLimit = null,
    ClipSet? Clips = null);

internal sealed record ExtractedPdfImage(
    string ResourceName,
    int Width,
    int Height,
    byte[]? RgbPixels,
    byte[]? RgbaPixels,
    byte[]? JpegBytes,
    Box Boundary,
    byte Alpha = 255,
    ClipSet? Clips = null);

internal sealed record PdfGraphicsPageResult(
    IReadOnlyList<ExtractedPdfPath> Paths,
    IReadOnlyList<ExtractedPdfImage> Images);

/// <summary>Bounded extractor for PDF content-stream vector paths (q/Q/cm/rg/RG/g/G/k/K/cs/CS/sc/SC/scn/SCN/
/// gs/w/J/j/M/d/m/l/c/v/y/re/h/n/W/W*/S/s/f/F/f*/B/b/B*/b*), inline images (BI..ID..EI),
/// XObject Image placements (Do for Flate/LZW/RunLength/ASCII85/ASCIIHex/CCITTFax/DCT with RGB/Gray/CMYK/Indexed/
/// ICCBased/CalRGB/CalGray, 1/2/4/8-bit, /ImageMask, /Decode, optional SMask), and Form XObjects (up to depth 8).</summary>
internal static class PdfGraphicsExtractor
{
    private const double PointsToMm = 25.4 / 72d;
    private const int MaxStateDepth = 32;
    private const int MaxFormDepth = 8;
    private const int MaxPathsPerPage = 10000;
    private const int MaxImagesPerPage = 1024;
    private const int MaxClipVertices = 8192;
    private const long MaxDecodedImagePixelsTotal = 16 * 1024 * 1024;

    private enum PdfCsKind { Gray, Rgb, Cmyk, Indexed }

    private sealed record PdfColorSpaceInfo(
        PdfCsKind Kind,
        int Components,
        PdfColorSpaceInfo? Base = null,
        int HiVal = 0,
        byte[]? Lookup = null);

    private static readonly PdfColorSpaceInfo CsGray = new(PdfCsKind.Gray, 1);
    private static readonly PdfColorSpaceInfo CsRgb = new(PdfCsKind.Rgb, 3);
    private static readonly PdfColorSpaceInfo CsCmyk = new(PdfCsKind.Cmyk, 4);

    private sealed record PdfClipShape(IReadOnlyList<IReadOnlyList<Point>> ContoursMm, bool EvenOdd);

    private readonly record struct GState(
        AffineMatrix Ctm,
        RgbColor StrokeColor,
        RgbColor FillColor,
        double FillAlpha,
        double StrokeAlpha,
        double LineWidthPt,
        string? Cap,
        string? Join,
        double? MiterLimit,
        double[]? DashPattern,
        double? DashOffset,
        PdfColorSpaceInfo FillCs,
        PdfColorSpaceInfo StrokeCs,
        IReadOnlyList<PdfClipShape> Clips,
        double SoftMaskFactor = 1.0);

    private enum PathOpKind { Move, Line, Curve, Close }
    private sealed record RawSeg(PathOpKind Kind, double[] Pts);
    internal sealed record CachedImageAsset(int Width, int Height, byte[]? Rgb, byte[]? Rgba, byte[]? Jpg);

    internal static PdfGraphicsPageResult Extract(
        PdfReader reader,
        PdfDict page,
        double pageWidthPt,
        double pageHeightPt,
        PdfTextLimits limits,
        bool includeGraphics,
        bool includeImages,
        bool allowClipOperators = false,
        bool allowSoftMaskAndBlendDegradation = false,
        List<string>? diagnostics = null)
    {
        if (!includeGraphics && !includeImages)
            return new PdfGraphicsPageResult(Array.Empty<ExtractedPdfPath>(), Array.Empty<ExtractedPdfImage>());

        var content = reader.ReadDecodedContent(page);
        if (content.Length > limits.MaxContentBytes)
            throw new InvalidDataException("PDF content stream byte limit exceeded.");
        var xobjects = reader.ResourceXObjects(page);
        var extGStates = reader.ResourceExtGStates(page);
        var colorSpaces = reader.ResourceColorSpaces(page);
        var imageCache = new Dictionary<string, CachedImageAsset>(StringComparer.Ordinal);
        long totalImagePixels = 0;

        var paths = new List<ExtractedPdfPath>();
        var images = new List<ExtractedPdfImage>();
        var state = new GState(
            AffineMatrix.Identity,
            new RgbColor(0, 0, 0),
            new RgbColor(0, 0, 0),
            1.0, 1.0, 1.0,
            null, null, null, null, null,
            CsGray, CsGray,
            Array.Empty<PdfClipShape>());

        InterpretStream(
            reader, content, xobjects, extGStates, colorSpaces, state,
            pageWidthPt, pageHeightPt, limits,
            includeGraphics, includeImages, allowClipOperators,
            allowSoftMaskAndBlendDegradation, diagnostics,
            imageCache, ref totalImagePixels, paths, images, formDepth: 0);

        return new PdfGraphicsPageResult(Array.AsReadOnly(paths.ToArray()), Array.AsReadOnly(images.ToArray()));
    }

    internal static void ExtractSubStream(
        PdfReader reader,
        byte[] content,
        PdfDict? resources,
        AffineMatrix initialCtm,
        double pageWidthPt,
        double pageHeightPt,
        PdfTextLimits limits,
        bool allowClipOperators,
        bool allowSoftMaskAndBlendDegradation,
        List<string>? diagnostics,
        List<ExtractedPdfPath> paths,
        List<ExtractedPdfImage> images,
        int formDepth = 1)
    {
        if (content.Length > limits.MaxContentBytes)
            throw new InvalidDataException("PDF sub-stream byte limit exceeded.");
        var xobjects = resources is not null && resources.TryGetValue("XObject", out var xo) ? reader.Resolve(xo) as PdfDict : null;
        var extGStates = resources is not null && resources.TryGetValue("ExtGState", out var gso) ? reader.Resolve(gso) as PdfDict : null;
        var colorSpaces = resources is not null && resources.TryGetValue("ColorSpace", out var cso) ? reader.Resolve(cso) as PdfDict : null;
        var imageCache = new Dictionary<string, CachedImageAsset>(StringComparer.Ordinal);
        long totalImagePixels = 0;
        var state = new GState(
            initialCtm,
            new RgbColor(0, 0, 0),
            new RgbColor(0, 0, 0),
            1.0, 1.0, 1.0,
            null, null, null, null, null,
            CsGray, CsGray,
            Array.Empty<PdfClipShape>());

        InterpretStream(
            reader, content, xobjects, extGStates, colorSpaces, state,
            pageWidthPt, pageHeightPt, limits,
            includeGraphics: true, includeImages: true, allowClipOperators,
            allowSoftMaskAndBlendDegradation, diagnostics,
            imageCache, ref totalImagePixels, paths, images, formDepth);
    }

    private static void InterpretStream(
        PdfReader reader,
        byte[] content,
        PdfDict? xobjects,
        PdfDict? extGStates,
        PdfDict? colorSpaces,
        GState state,
        double pageWidthPt,
        double pageHeightPt,
        PdfTextLimits limits,
        bool includeGraphics,
        bool includeImages,
        bool allowClipOperators,
        bool allowSoftMaskAndBlendDegradation,
        List<string>? diagnostics,
        Dictionary<string, CachedImageAsset> imageCache,
        ref long totalImagePixels,
        List<ExtractedPdfPath> paths,
        List<ExtractedPdfImage> images,
        int formDepth)
    {
        if (formDepth > MaxFormDepth)
            throw new InvalidDataException("PDF Form XObject nesting depth exceeded.");

        var stack = new Stack<GState>();
        var currentPath = new List<RawSeg>();
        var curX = 0d;
        var curY = 0d;
        var subStartX = 0d;
        var subStartY = 0d;
        var hasCurrent = false;
        var pendingClip = false;
        var pendingClipEvenOdd = false;

        var numbers = new List<double>();
        List<double>? currentArray = null;
        List<double>? lastArray = null;
        string? lastName = null;

        var at = 0;
        while (at < content.Length)
        {
            var b = content[at];
            if (b is 0 or 9 or 10 or 12 or 13 or 32) { at++; continue; }
            if (b == '%') { while (at < content.Length && content[at] is not (10 or 13)) at++; continue; }
            if (b == '(') { var c = new Cursor(content, at); _ = c.ReadLiteralString(); at = c.Position; continue; }
            if (b == '<') { var c = new Cursor(content, at); _ = c.ReadHexString(); at = c.Position; continue; }
            if (b == '[') { currentArray = []; at++; continue; }
            if (b == ']') { lastArray = currentArray; currentArray = null; at++; continue; }
            if (b == '/') { var c = new Cursor(content, at); lastName = c.ReadName(); at = c.Position; continue; }
            if (b is (byte)'+' or (byte)'-' or (byte)'.' or >= (byte)'0' and <= (byte)'9')
            {
                var c = new Cursor(content, at);
                var token = c.ReadNumberToken();
                at = c.Position;
                var val = double.Parse(token, CultureInfo.InvariantCulture);
                if (currentArray is not null) currentArray.Add(val);
                else numbers.Add(val);
                continue;
            }
            if (char.IsLetter((char)b) || b is (byte)'\'' or (byte)'"')
            {
                var start = at;
                if (content[at] is (byte)'\'' or (byte)'"') at++;
                else
                {
                    while (at < content.Length && char.IsLetterOrDigit((char)content[at])) at++;
                    if (at < content.Length && content[at] == (byte)'*') at++;
                }
                var op = Encoding.ASCII.GetString(content, start, at - start);

                if (op == "BT" || op == "ET") { numbers.Clear(); lastName = null; lastArray = null; continue; }

                switch (op)
                {
                    case "q":
                        if (stack.Count >= MaxStateDepth) throw new InvalidDataException("PDF graphics state stack depth exceeded.");
                        stack.Push(state);
                        break;
                    case "Q":
                        if (stack.Count == 0) throw new InvalidDataException("PDF Q operator without matching q.");
                        state = stack.Pop();
                        break;
                    case "cm":
                        RequireNumbers(numbers, 6, "cm");
                        var m = new AffineMatrix(numbers[^6], numbers[^5], numbers[^4], numbers[^3], numbers[^2], numbers[^1]);
                        state = state with { Ctm = Concat(m, state.Ctm) };
                        break;
                    case "w":
                        RequireNumbers(numbers, 1, "w");
                        if (!double.IsFinite(numbers[^1]) || numbers[^1] < 0) throw new InvalidDataException("PDF line width invalid.");
                        state = state with { LineWidthPt = numbers[^1] };
                        break;
                    case "J":
                        RequireNumbers(numbers, 1, "J");
                        state = state with { Cap = MapLineCap((int)numbers[^1]) };
                        break;
                    case "j":
                        RequireNumbers(numbers, 1, "j");
                        state = state with { Join = MapLineJoin((int)numbers[^1]) };
                        break;
                    case "M":
                        RequireNumbers(numbers, 1, "M");
                        if (double.IsFinite(numbers[^1]) && numbers[^1] >= 1)
                            state = state with { MiterLimit = numbers[^1] };
                        break;
                    case "d":
                        RequireNumbers(numbers, 1, "d");
                        if (lastArray is null) throw new InvalidDataException("PDF d operator expects dash array.");
                        state = lastArray.Count == 0 || lastArray.All(v => v == 0)
                            ? state with { DashPattern = null, DashOffset = null }
                            : state with { DashPattern = lastArray.ToArray(), DashOffset = numbers[^1] };
                        break;
                    case "ri":
                    case "i":
                        break;
                    case "rg":
                        RequireNumbers(numbers, 3, "rg");
                        state = state with { FillCs = CsRgb, FillColor = ToRgb(numbers[^3], numbers[^2], numbers[^1], state.FillAlpha * state.SoftMaskFactor) };
                        break;
                    case "RG":
                        RequireNumbers(numbers, 3, "RG");
                        state = state with { StrokeCs = CsRgb, StrokeColor = ToRgb(numbers[^3], numbers[^2], numbers[^1], state.StrokeAlpha * state.SoftMaskFactor) };
                        break;
                    case "g":
                        RequireNumbers(numbers, 1, "g");
                        state = state with { FillCs = CsGray, FillColor = ToRgb(numbers[^1], numbers[^1], numbers[^1], state.FillAlpha * state.SoftMaskFactor) };
                        break;
                    case "G":
                        RequireNumbers(numbers, 1, "G");
                        state = state with { StrokeCs = CsGray, StrokeColor = ToRgb(numbers[^1], numbers[^1], numbers[^1], state.StrokeAlpha * state.SoftMaskFactor) };
                        break;
                    case "k":
                        RequireNumbers(numbers, 4, "k");
                        state = state with { FillCs = CsCmyk, FillColor = CmykToRgb(numbers[^4], numbers[^3], numbers[^2], numbers[^1], state.FillAlpha * state.SoftMaskFactor) };
                        break;
                    case "K":
                        RequireNumbers(numbers, 4, "K");
                        state = state with { StrokeCs = CsCmyk, StrokeColor = CmykToRgb(numbers[^4], numbers[^3], numbers[^2], numbers[^1], state.StrokeAlpha * state.SoftMaskFactor) };
                        break;
                    case "cs":
                        if (string.IsNullOrEmpty(lastName)) throw new InvalidDataException("PDF cs operator lacks ColorSpace name.");
                        state = state with { FillCs = ResolveColorSpaceByName(reader, colorSpaces, lastName) };
                        break;
                    case "CS":
                        if (string.IsNullOrEmpty(lastName)) throw new InvalidDataException("PDF CS operator lacks ColorSpace name.");
                        state = state with { StrokeCs = ResolveColorSpaceByName(reader, colorSpaces, lastName) };
                        break;
                    case "sc":
                    case "scn":
                        state = state with { FillColor = EvalColorSpace(state.FillCs, numbers, state.FillAlpha * state.SoftMaskFactor) };
                        break;
                    case "SC":
                    case "SCN":
                        state = state with { StrokeColor = EvalColorSpace(state.StrokeCs, numbers, state.StrokeAlpha * state.SoftMaskFactor) };
                        break;
                    case "gs":
                        if (string.IsNullOrEmpty(lastName)) throw new InvalidDataException("PDF gs operator lacks ExtGState name.");
                        state = ApplyExtGState(reader, extGStates, lastName, state, allowSoftMaskAndBlendDegradation, diagnostics);
                        break;
                    case "d0":
                    case "d1":
                        // Type3 glyph width/bbox metric operators — safe to consume inside CharProcs.
                        break;
                    case "m":
                        RequireGraphicsEnabled(includeGraphics || allowClipOperators, op);
                        RequireNumbers(numbers, 2, "m");
                        curX = subStartX = numbers[^2];
                        curY = subStartY = numbers[^1];
                        hasCurrent = true;
                        currentPath.Add(new RawSeg(PathOpKind.Move, [curX, curY]));
                        break;
                    case "l":
                        RequireGraphicsEnabled(includeGraphics || allowClipOperators, op);
                        RequireNumbers(numbers, 2, "l");
                        if (!hasCurrent) throw new InvalidDataException("PDF l operator requires current point.");
                        curX = numbers[^2]; curY = numbers[^1];
                        currentPath.Add(new RawSeg(PathOpKind.Line, [curX, curY]));
                        break;
                    case "c":
                        RequireGraphicsEnabled(includeGraphics || allowClipOperators, op);
                        RequireNumbers(numbers, 6, "c");
                        if (!hasCurrent) throw new InvalidDataException("PDF c operator requires current point.");
                        curX = numbers[^2]; curY = numbers[^1];
                        currentPath.Add(new RawSeg(PathOpKind.Curve, [numbers[^6], numbers[^5], numbers[^4], numbers[^3], curX, curY]));
                        break;
                    case "v":
                        RequireGraphicsEnabled(includeGraphics || allowClipOperators, op);
                        RequireNumbers(numbers, 4, "v");
                        if (!hasCurrent) throw new InvalidDataException("PDF v operator requires current point.");
                        var vx0 = curX; var vy0 = curY;
                        curX = numbers[^2]; curY = numbers[^1];
                        currentPath.Add(new RawSeg(PathOpKind.Curve, [vx0, vy0, numbers[^4], numbers[^3], curX, curY]));
                        break;
                    case "y":
                        RequireGraphicsEnabled(includeGraphics || allowClipOperators, op);
                        RequireNumbers(numbers, 4, "y");
                        if (!hasCurrent) throw new InvalidDataException("PDF y operator requires current point.");
                        curX = numbers[^2]; curY = numbers[^1];
                        currentPath.Add(new RawSeg(PathOpKind.Curve, [numbers[^4], numbers[^3], curX, curY, curX, curY]));
                        break;
                    case "h":
                        RequireGraphicsEnabled(includeGraphics || allowClipOperators, op);
                        if (hasCurrent)
                        {
                            curX = subStartX; curY = subStartY;
                            currentPath.Add(new RawSeg(PathOpKind.Close, []));
                        }
                        break;
                    case "re":
                        RequireGraphicsEnabled(includeGraphics || allowClipOperators, op);
                        RequireNumbers(numbers, 4, "re");
                        var rx = numbers[^4]; var ry = numbers[^3]; var rw = numbers[^2]; var rh = numbers[^1];
                        currentPath.Add(new RawSeg(PathOpKind.Move, [rx, ry]));
                        currentPath.Add(new RawSeg(PathOpKind.Line, [rx + rw, ry]));
                        currentPath.Add(new RawSeg(PathOpKind.Line, [rx + rw, ry + rh]));
                        currentPath.Add(new RawSeg(PathOpKind.Line, [rx, ry + rh]));
                        currentPath.Add(new RawSeg(PathOpKind.Close, []));
                        curX = subStartX = rx; curY = subStartY = ry; hasCurrent = true;
                        break;
                    case "W":
                    case "W*":
                        if (!allowClipOperators)
                            throw new NotSupportedException("PDF graphics operator is unsupported in PDF->OFD conversion: " + op);
                        pendingClip = true;
                        pendingClipEvenOdd = op == "W*";
                        break;
                    case "n":
                        if (pendingClip && currentPath.Count > 0)
                        {
                            var clipShape = BuildClipShape(currentPath, state.Ctm, pageHeightPt, pendingClipEvenOdd);
                            if (clipShape is not null)
                                state = state with { Clips = state.Clips.Concat([clipShape]).ToArray() };
                        }
                        pendingClip = false;
                        pendingClipEvenOdd = false;
                        currentPath.Clear();
                        hasCurrent = false;
                        break;
                    case "S":
                    case "s":
                    case "f":
                    case "F":
                    case "f*":
                    case "B":
                    case "b":
                    case "B*":
                    case "b*":
                        RequireGraphicsEnabled(includeGraphics, op);
                        if (op is "s" or "b" or "b*" && hasCurrent)
                            currentPath.Add(new RawSeg(PathOpKind.Close, []));
                        var stroke = op is "S" or "s" or "B" or "b" or "B*" or "b*";
                        var fill = op is "f" or "F" or "f*" or "B" or "b" or "B*" or "b*";
                        var evenOdd = op is "f*" or "B*" or "b*";
                        if (currentPath.Count > 0)
                        {
                            if (paths.Count >= MaxPathsPerPage) throw new InvalidDataException("PDF page path count limit exceeded.");
                            paths.Add(BuildPath(currentPath, state, pageWidthPt, pageHeightPt, stroke, fill, evenOdd));
                            if (pendingClip)
                            {
                                var clipShape = BuildClipShape(currentPath, state.Ctm, pageHeightPt, pendingClipEvenOdd);
                                if (clipShape is not null)
                                    state = state with { Clips = state.Clips.Concat([clipShape]).ToArray() };
                            }
                        }
                        pendingClip = false;
                        pendingClipEvenOdd = false;
                        currentPath.Clear();
                        hasCurrent = false;
                        break;
                    case "Do":
                        if (!includeImages && !includeGraphics)
                            throw new NotSupportedException("PDF XObject Do requires IncludeImages or IncludeGraphics.");
                        if (string.IsNullOrEmpty(lastName))
                            throw new InvalidDataException("PDF Do operator lacks XObject resource name.");
                        ExecuteDo(reader, xobjects, extGStates, colorSpaces, lastName, state, pageWidthPt, pageHeightPt, limits,
                            includeGraphics, includeImages, allowClipOperators, allowSoftMaskAndBlendDegradation, diagnostics, imageCache, ref totalImagePixels, paths, images, formDepth);
                        break;
                    case "BI":
                        if (!includeImages)
                            throw new NotSupportedException("PDF inline image BI requires IncludeImages=true.");
                        if (images.Count >= MaxImagesPerPage)
                            throw new InvalidDataException("PDF page image count limit exceeded.");
                        var inlineStream = ParseInlineImage(content, ref at);
                        var inlineKey = $"inline:{formDepth}:{images.Count}:{state.FillColor.Red}:{state.FillColor.Green}:{state.FillColor.Blue}:{state.FillColor.Alpha}";
                        images.Add(LoadImagePlacement(reader, colorSpaces, inlineKey, "inline", inlineStream, state, pageWidthPt, pageHeightPt, imageCache, ref totalImagePixels));
                        break;
                    case "sh":
                        throw new NotSupportedException("PDF graphics operator is unsupported in PDF->OFD conversion: " + op);
                    default:
                        break;
                }
                numbers.Clear();
                lastName = null;
                lastArray = null;
                continue;
            }
            at++;
        }
    }

    private static string MapLineCap(int v) => v switch
    {
        0 => "Butt",
        1 => "Round",
        2 => "Square",
        _ => "Butt"
    };

    private static string MapLineJoin(int v) => v switch
    {
        0 => "Miter",
        1 => "Round",
        2 => "Bevel",
        _ => "Miter"
    };

    private static GState ApplyExtGState(
        PdfReader reader,
        PdfDict? extGStates,
        string name,
        GState state,
        bool allowSoftMaskAndBlendDegradation,
        List<string>? diagnostics)
    {
        if (extGStates is null || !extGStates.TryGetValue(name, out var gsRef))
            throw new InvalidDataException($"PDF content references undeclared ExtGState /{name}.");
        if (reader.Resolve(gsRef) is not PdfDict gs)
            throw new InvalidDataException($"PDF ExtGState /{name} is not a dictionary.");

        if (gs.TryGetValue("BM", out var bmObj))
        {
            var bm = reader.Resolve(bmObj);
            string? bmLabel = bm switch
            {
                PdfName bmName when bmName.Value is not ("Normal" or "Compatible") => bmName.Value,
                PdfArray bmArr => bmArr.Items.Select(x => reader.Resolve(x) is PdfName xn ? xn.Value : null)
                    .FirstOrDefault(v => v is not null and not ("Normal" or "Compatible")),
                _ => null
            };
            if (bmLabel is not null)
            {
                if (!allowSoftMaskAndBlendDegradation)
                    throw new NotSupportedException($"PDF ExtGState /{name} blend mode /{bmLabel} is unsupported.");
                diagnostics?.Add($"Degraded PDF ExtGState /{name} blend mode /{bmLabel} to Normal.");
            }
        }
        if (gs.TryGetValue("SMask", out var smObj))
        {
            var sm = reader.Resolve(smObj);
            if (sm is PdfName { Value: "None" } || sm is PdfNull)
            {
                state = state with
                {
                    SoftMaskFactor = 1.0,
                    FillColor = state.FillColor with { Alpha = AlphaByte(state.FillAlpha) },
                    StrokeColor = state.StrokeColor with { Alpha = AlphaByte(state.StrokeAlpha) }
                };
            }
            else if (sm is PdfDict smDict)
            {
                if (!allowSoftMaskAndBlendDegradation)
                    throw new NotSupportedException($"PDF ExtGState /{name} SMask dictionary is unsupported.");
                var subtype = smDict.TryGetValue("S", out var sObj) && reader.Resolve(sObj) is PdfName sn ? sn.Value : "Luminosity";
                var maskFactor = EvaluateSoftMaskFactor(reader, smDict, subtype);
                state = state with
                {
                    SoftMaskFactor = maskFactor,
                    FillColor = state.FillColor with { Alpha = AlphaByte(state.FillAlpha * maskFactor) },
                    StrokeColor = state.StrokeColor with { Alpha = AlphaByte(state.StrokeAlpha * maskFactor) }
                };
                diagnostics?.Add($"Applied PDF ExtGState /{name} SMask (/{subtype}, factor={maskFactor:0.###}).");
            }
            else
            {
                throw new NotSupportedException($"PDF ExtGState /{name} SMask dictionary is unsupported.");
            }
        }

        if (gs.TryGetValue("ca", out var caObj) && reader.Resolve(caObj) is PdfNumber caNum)
        {
            var fa = Math.Clamp(caNum.Value, 0.0, 1.0);
            state = state with { FillAlpha = fa, FillColor = state.FillColor with { Alpha = AlphaByte(fa * state.SoftMaskFactor) } };
        }
        if (gs.TryGetValue("CA", out var cAObj) && reader.Resolve(cAObj) is PdfNumber cANum)
        {
            var sa = Math.Clamp(cANum.Value, 0.0, 1.0);
            state = state with { StrokeAlpha = sa, StrokeColor = state.StrokeColor with { Alpha = AlphaByte(sa * state.SoftMaskFactor) } };
        }
        if (gs.TryGetValue("LW", out var lwObj) && reader.Resolve(lwObj) is PdfNumber lwNum && lwNum.Value >= 0)
            state = state with { LineWidthPt = lwNum.Value };
        if (gs.TryGetValue("LC", out var lcObj) && reader.Resolve(lcObj) is PdfNumber lcNum)
            state = state with { Cap = MapLineCap((int)lcNum.Value) };
        if (gs.TryGetValue("LJ", out var ljObj) && reader.Resolve(ljObj) is PdfNumber ljNum)
            state = state with { Join = MapLineJoin((int)ljNum.Value) };
        if (gs.TryGetValue("ML", out var mlObj) && reader.Resolve(mlObj) is PdfNumber mlNum && mlNum.Value >= 1)
            state = state with { MiterLimit = mlNum.Value };
        if (gs.TryGetValue("D", out var dObj) && reader.Resolve(dObj) is PdfArray dArr && dArr.Items.Count == 2)
        {
            if (reader.Resolve(dArr.Items[0]) is PdfArray patArr && reader.Resolve(dArr.Items[1]) is PdfNumber phaseNum)
            {
                var pat = patArr.Items.Select(x => reader.Resolve(x) is PdfNumber xn ? xn.Value : 0d).ToArray();
                state = pat.Length == 0 || pat.All(v => v == 0)
                    ? state with { DashPattern = null, DashOffset = null }
                    : state with { DashPattern = pat, DashOffset = phaseNum.Value };
            }
        }
        return state;
    }

    private static PdfColorSpaceInfo ResolveColorSpaceByName(PdfReader reader, PdfDict? csResources, string name)
    {
        if (name is "DeviceGray" or "G") return CsGray;
        if (name is "DeviceRGB" or "RGB") return CsRgb;
        if (name is "DeviceCMYK" or "CMYK") return CsCmyk;
        if (csResources is not null && csResources.TryGetValue(name, out var obj))
            return ResolveColorSpaceObject(reader, csResources, obj);
        throw new NotSupportedException($"PDF ColorSpace '/{name}' is unknown or unsupported.");
    }

    private static PdfColorSpaceInfo ResolveColorSpaceObject(PdfReader reader, PdfDict? csResources, IPdfObject obj)
    {
        var r = reader.Resolve(obj);
        if (r is PdfName n) return ResolveColorSpaceByName(reader, csResources, n.Value);
        if (r is PdfArray arr && arr.Items.Count >= 1 && reader.Resolve(arr.Items[0]) is PdfName kind)
        {
            switch (kind.Value)
            {
                case "CalGray":
                    return CsGray;
                case "CalRGB":
                    return CsRgb;
                case "ICCBased":
                    if (arr.Items.Count < 2 || reader.Resolve(arr.Items[1]) is not PdfStream iccStream)
                        throw new InvalidDataException("PDF ICCBased ColorSpace missing stream.");
                    var nComp = iccStream.Dict.TryGetValue("N", out var nObj) && reader.Resolve(nObj) is PdfNumber nn ? (int)nn.Value : 0;
                    return nComp switch
                    {
                        1 => CsGray,
                        3 => CsRgb,
                        4 => CsCmyk,
                        _ => throw new NotSupportedException($"PDF ICCBased ColorSpace N={nComp} is unsupported.")
                    };
                case "Indexed":
                case "I":
                    if (arr.Items.Count < 4) throw new InvalidDataException("PDF Indexed ColorSpace requires 4 elements.");
                    var baseCs = ResolveColorSpaceObject(reader, csResources, arr.Items[1]);
                    var hiVal = reader.Resolve(arr.Items[2]) is PdfNumber hNum ? (int)hNum.Value : -1;
                    if (hiVal is < 0 or > 255) throw new InvalidDataException($"PDF Indexed ColorSpace hival invalid: {hiVal}.");
                    var lookupObj = reader.Resolve(arr.Items[3]);
                    var lookup = lookupObj switch
                    {
                        PdfString s => s.Bytes,
                        PdfStream stm => reader.DecodeStream(stm),
                        _ => throw new InvalidDataException("PDF Indexed ColorSpace lookup must be string or stream.")
                    };
                    var expected = (hiVal + 1) * baseCs.Components;
                    if (lookup.Length < expected)
                        throw new InvalidDataException($"PDF Indexed ColorSpace lookup too short ({lookup.Length} < {expected}).");
                    return new PdfColorSpaceInfo(PdfCsKind.Indexed, 1, baseCs, hiVal, lookup);
            }
        }
        throw new NotSupportedException("PDF ColorSpace definition is unsupported.");
    }

    private static RgbColor EvalColorSpace(PdfColorSpaceInfo cs, List<double> nums, double alpha)
    {
        switch (cs.Kind)
        {
            case PdfCsKind.Gray:
                RequireNumbers(nums, 1, "sc/SC");
                return ToRgb(nums[^1], nums[^1], nums[^1], alpha);
            case PdfCsKind.Rgb:
                RequireNumbers(nums, 3, "sc/SC");
                return ToRgb(nums[^3], nums[^2], nums[^1], alpha);
            case PdfCsKind.Cmyk:
                RequireNumbers(nums, 4, "sc/SC");
                return CmykToRgb(nums[^4], nums[^3], nums[^2], nums[^1], alpha);
            case PdfCsKind.Indexed:
                RequireNumbers(nums, 1, "sc/SC");
                var idx = Math.Clamp((int)Math.Round(nums[^1]), 0, cs.HiVal);
                return SampleIndexedColor(cs, idx, alpha);
            default:
                return ToRgb(0, 0, 0, alpha);
        }
    }

    private static RgbColor SampleIndexedColor(PdfColorSpaceInfo cs, int idx, double alpha)
    {
        var baseCs = cs.Base!;
        var off = idx * baseCs.Components;
        var l = cs.Lookup!;
        return baseCs.Kind switch
        {
            PdfCsKind.Gray => new RgbColor(l[off], l[off], l[off], AlphaByte(alpha)),
            PdfCsKind.Rgb => new RgbColor(l[off], l[off + 1], l[off + 2], AlphaByte(alpha)),
            PdfCsKind.Cmyk => CmykToRgb(l[off] / 255.0, l[off + 1] / 255.0, l[off + 2] / 255.0, l[off + 3] / 255.0, alpha),
            _ => new RgbColor(0, 0, 0, AlphaByte(alpha))
        };
    }

    private static PdfStream ParseInlineImage(byte[] content, ref int at)
    {
        var pos = at;
        var dict = new PdfDict();
        static string ExpandKey(string k) => k switch
        {
            "BPC" => "BitsPerComponent",
            "CS" => "ColorSpace",
            "D" => "Decode",
            "DP" => "DecodeParms",
            "F" => "Filter",
            "H" => "Height",
            "IM" => "ImageMask",
            "I" => "Interpolate",
            "W" => "Width",
            _ => k
        };
        static string ExpandValName(string n) => n switch
        {
            "G" => "DeviceGray",
            "RGB" => "DeviceRGB",
            "CMYK" => "DeviceCMYK",
            "I" => "Indexed",
            "AHx" => "ASCIIHexDecode",
            "A85" => "ASCII85Decode",
            "LZW" => "LZWDecode",
            "Fl" => "FlateDecode",
            "RL" => "RunLengthDecode",
            "CCF" => "CCITTFaxDecode",
            "DCT" => "DCTDecode",
            _ => n
        };
        IPdfObject ReadInlineVal()
        {
            while (pos < content.Length && content[pos] is 0 or 9 or 10 or 12 or 13 or 32) pos++;
            if (pos >= content.Length) throw new InvalidDataException("PDF inline image dictionary truncated.");
            var b = content[pos];
            if (b == '/')
            {
                var c = new Cursor(content, pos);
                var n = c.ReadName();
                pos = c.Position;
                return new PdfName(ExpandValName(n));
            }
            if (b == '[')
            {
                pos++;
                var items = new List<IPdfObject>();
                while (pos < content.Length)
                {
                    while (pos < content.Length && content[pos] is 0 or 9 or 10 or 12 or 13 or 32) pos++;
                    if (pos < content.Length && content[pos] == ']') { pos++; break; }
                    items.Add(ReadInlineVal());
                }
                return new PdfArray(items);
            }
            if (b == '(')
            {
                var c = new Cursor(content, pos);
                var bytes = c.ReadLiteralString();
                pos = c.Position;
                return new PdfString(bytes);
            }
            if (b == '<')
            {
                var c = new Cursor(content, pos);
                var bytes = c.ReadHexString();
                pos = c.Position;
                return new PdfString(bytes);
            }
            if (b is (byte)'+' or (byte)'-' or (byte)'.' or >= (byte)'0' and <= (byte)'9')
            {
                var c = new Cursor(content, pos);
                var tok = c.ReadNumberToken();
                pos = c.Position;
                return new PdfNumber(double.Parse(tok, CultureInfo.InvariantCulture));
            }
            var ks = pos;
            while (pos < content.Length && char.IsLetter((char)content[pos])) pos++;
            var kw = Encoding.ASCII.GetString(content, ks, pos - ks);
            if (kw == "true") return new PdfBool(true);
            if (kw == "false") return new PdfBool(false);
            throw new InvalidDataException($"Unexpected token '{kw}' in PDF inline image dictionary.");
        }

        while (pos < content.Length)
        {
            while (pos < content.Length && content[pos] is 0 or 9 or 10 or 12 or 13 or 32) pos++;
            if (pos + 1 < content.Length && content[pos] == (byte)'I' && content[pos + 1] == (byte)'D')
            {
                pos += 2;
                if (pos < content.Length && content[pos] == 13 && pos + 1 < content.Length && content[pos + 1] == 10) pos += 2;
                else if (pos < content.Length) pos++;
                break;
            }
            if (pos >= content.Length || content[pos] != (byte)'/')
                throw new InvalidDataException("PDF inline image missing ID marker or malformed key.");
            var kc = new Cursor(content, pos);
            var key = ExpandKey(kc.ReadName());
            pos = kc.Position;
            dict[key] = ReadInlineVal();
        }

        var dataStart = pos;
        var eiPos = -1;
        for (var i = dataStart; i + 2 <= content.Length; i++)
        {
            if (content[i] == (byte)'E' && content[i + 1] == (byte)'I')
            {
                var prevOk = i > dataStart && content[i - 1] is 0 or 9 or 10 or 12 or 13 or 32;
                var nextOk = i + 2 >= content.Length || content[i + 2] is 0 or 9 or 10 or 12 or 13 or 32;
                if (prevOk && nextOk) { eiPos = i; break; }
            }
        }
        if (eiPos < 0) throw new InvalidDataException("PDF inline image missing EI terminator.");
        var dataEnd = eiPos;
        if (dataEnd > dataStart && content[dataEnd - 1] is 10 or 32 or 13)
        {
            dataEnd--;
            if (dataEnd > dataStart && content[dataEnd - 1] == 13 && content[dataEnd] == 10) dataEnd--;
        }
        var data = content.AsSpan(dataStart, dataEnd - dataStart).ToArray();
        at = eiPos + 2;
        return new PdfStream(dict, data);
    }

    private static double EvaluateSoftMaskFactor(PdfReader reader, PdfDict smDict, string subtype)
    {
        if (!smDict.TryGetValue("G", out var gObj) || reader.Resolve(gObj) is not PdfStream gStream)
            return 1.0;
        byte[] gBytes;
        try { gBytes = reader.DecodeStream(gStream); }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { return 1.0; }
        if (gBytes.Length == 0) return 0.0;
        if (gBytes.Length > 65536) gBytes = gBytes[..65536];

        var gsDict = gStream.Dict.TryGetValue("Resources", out var resObj)
            && reader.Resolve(resObj) is PdfDict resDict
            && resDict.TryGetValue("ExtGState", out var gso)
            ? reader.Resolve(gso) as PdfDict
            : null;

        var effAlpha = 1.0;
        var lumSum = 0.0;
        var lumCount = 0;
        var numbers = new List<double>();
        string? lastName = null;
        var at = 0;
        while (at < gBytes.Length)
        {
            var b = gBytes[at];
            if (b is 0 or 9 or 10 or 12 or 13 or 32) { at++; continue; }
            if (b == '%') { while (at < gBytes.Length && gBytes[at] is not (10 or 13)) at++; continue; }
            if (b == '/') { var c = new Cursor(gBytes, at); lastName = c.ReadName(); at = c.Position; continue; }
            if (b is (byte)'+' or (byte)'-' or (byte)'.' or >= (byte)'0' and <= (byte)'9')
            {
                var c = new Cursor(gBytes, at);
                var tok = c.ReadNumberToken();
                at = c.Position;
                if (double.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
                    numbers.Add(val);
                continue;
            }
            if (char.IsLetter((char)b))
            {
                var start = at;
                while (at < gBytes.Length && char.IsLetter((char)gBytes[at])) at++;
                var op = Encoding.ASCII.GetString(gBytes, start, at - start);
                if (op == "gs" && lastName is not null && gsDict is not null && gsDict.TryGetValue(lastName, out var eObj) && reader.Resolve(eObj) is PdfDict ed)
                {
                    if (ed.TryGetValue("ca", out var caObj) && reader.Resolve(caObj) is PdfNumber caNum)
                        effAlpha = Math.Clamp(caNum.Value, 0.0, 1.0);
                }
                else if (op == "g" && numbers.Count >= 1)
                {
                    lumSum += Math.Clamp(numbers[^1], 0.0, 1.0);
                    lumCount++;
                }
                else if (op == "rg" && numbers.Count >= 3)
                {
                    lumSum += 0.299 * Math.Clamp(numbers[^3], 0.0, 1.0)
                            + 0.587 * Math.Clamp(numbers[^2], 0.0, 1.0)
                            + 0.114 * Math.Clamp(numbers[^1], 0.0, 1.0);
                    lumCount++;
                }
                else if (op == "k" && numbers.Count >= 4)
                {
                    var rgb = CmykToRgb(numbers[^4], numbers[^3], numbers[^2], numbers[^1]);
                    lumSum += (0.299 * rgb.Red + 0.587 * rgb.Green + 0.114 * rgb.Blue) / 255.0;
                    lumCount++;
                }
                numbers.Clear();
                lastName = null;
                continue;
            }
            at++;
        }

        if (string.Equals(subtype, "Alpha", StringComparison.OrdinalIgnoreCase))
            return Math.Clamp(effAlpha, 0.0, 1.0);
        var avgLum = lumCount > 0 ? lumSum / lumCount : 1.0;
        return Math.Clamp(avgLum * effAlpha, 0.0, 1.0);
    }

    private static void ExecuteDo(
        PdfReader reader,
        PdfDict? xobjects,
        PdfDict? extGStates,
        PdfDict? colorSpaces,
        string name,
        GState state,
        double pageWidthPt,
        double pageHeightPt,
        PdfTextLimits limits,
        bool includeGraphics,
        bool includeImages,
        bool allowClipOperators,
        bool allowSoftMaskAndBlendDegradation,
        List<string>? diagnostics,
        Dictionary<string, CachedImageAsset> imageCache,
        ref long totalImagePixels,
        List<ExtractedPdfPath> paths,
        List<ExtractedPdfImage> images,
        int formDepth)
    {
        if (xobjects is null || !xobjects.TryGetValue(name, out var refObj))
            throw new InvalidDataException($"PDF content references undeclared XObject /{name}.");
        if (reader.Resolve(refObj) is not PdfStream xStream)
            throw new InvalidDataException($"PDF XObject /{name} is not a stream.");

        var dict = xStream.Dict;
        var subtype = dict.TryGetValue("Subtype", out var st) && reader.Resolve(st) is PdfName sn ? sn.Value : null;

        if (subtype == "Form")
        {
            var formBytes = reader.DecodeStream(xStream);
            if (formBytes.Length > limits.MaxContentBytes)
                throw new InvalidDataException("PDF Form XObject stream byte limit exceeded.");
            var formState = state;
            if (dict.TryGetValue("Matrix", out var matObj) && reader.Resolve(matObj) is PdfArray matArr)
            {
                if (matArr.Items.Count != 6 || matArr.Items.Any(i => i is not PdfNumber))
                    throw new InvalidDataException($"PDF Form XObject /{name} Matrix invalid.");
                var m = new AffineMatrix(
                    ((PdfNumber)matArr.Items[0]).Value,
                    ((PdfNumber)matArr.Items[1]).Value,
                    ((PdfNumber)matArr.Items[2]).Value,
                    ((PdfNumber)matArr.Items[3]).Value,
                    ((PdfNumber)matArr.Items[4]).Value,
                    ((PdfNumber)matArr.Items[5]).Value);
                formState = formState with { Ctm = Concat(m, state.Ctm) };
            }
            var hasOwnRes = dict.ContainsKey("Resources");
            var formXObjects = hasOwnRes ? reader.ResourceXObjects(dict) : xobjects;
            var formGs = hasOwnRes ? reader.ResourceExtGStates(dict) : extGStates;
            var formCs = hasOwnRes ? reader.ResourceColorSpaces(dict) : colorSpaces;
            InterpretStream(
                reader, formBytes, formXObjects, formGs, formCs, formState,
                pageWidthPt, pageHeightPt, limits,
                includeGraphics, includeImages, allowClipOperators,
                allowSoftMaskAndBlendDegradation, diagnostics,
                imageCache, ref totalImagePixels, paths, images, formDepth + 1);
            return;
        }

        if (subtype != "Image")
            throw new NotSupportedException($"PDF XObject /{name} Subtype '{subtype}' is unsupported.");
        if (!includeImages)
            throw new NotSupportedException("PDF Image XObject Do requires IncludeImages=true.");
        if (images.Count >= MaxImagesPerPage)
            throw new InvalidDataException("PDF page image count limit exceeded.");

        var isMask = dict.TryGetValue("ImageMask", out var imObj) && reader.Resolve(imObj) is PdfBool { Value: true };
        var key = refObj is PdfRef r ? $"obj:{r.Number}:{r.Generation}" : $"name:{formDepth}:{name}";
        if (isMask) key += $":mask:{state.FillColor.Red}:{state.FillColor.Green}:{state.FillColor.Blue}:{state.FillColor.Alpha}";
        images.Add(LoadImagePlacement(reader, colorSpaces, key, name, xStream, state, pageWidthPt, pageHeightPt, imageCache, ref totalImagePixels));
    }

    private static void RequireGraphicsEnabled(bool enabled, string op)
    {
        if (!enabled) throw new NotSupportedException("PDF graphics operator requires IncludeGraphics=true: " + op);
    }

    private static void RequireNumbers(List<double> nums, int count, string op)
    {
        if (nums.Count < count) throw new InvalidDataException($"PDF {op} operator expects {count} numeric operand(s).");
    }

    private static byte AlphaByte(double alpha) => (byte)Math.Clamp((int)Math.Round(alpha * 255.0), 0, 255);

    private static RgbColor ToRgb(double r, double g, double b, double alpha = 1.0)
    {
        static byte ClampByte(double v) => (byte)Math.Clamp((int)Math.Round(v * 255.0), 0, 255);
        return new RgbColor(ClampByte(r), ClampByte(g), ClampByte(b), AlphaByte(alpha));
    }

    private static RgbColor CmykToRgb(double c, double m, double y, double k, double alpha = 1.0)
    {
        c = Math.Clamp(c, 0, 1); m = Math.Clamp(m, 0, 1); y = Math.Clamp(y, 0, 1); k = Math.Clamp(k, 0, 1);
        return ToRgb((1 - c) * (1 - k), (1 - m) * (1 - k), (1 - y) * (1 - k), alpha);
    }

    private static AffineMatrix Concat(AffineMatrix m, AffineMatrix ctm) => new(
        m.A * ctm.A + m.B * ctm.C,
        m.A * ctm.B + m.B * ctm.D,
        m.C * ctm.A + m.D * ctm.C,
        m.C * ctm.B + m.D * ctm.D,
        m.E * ctm.A + m.F * ctm.C + ctm.E,
        m.E * ctm.B + m.F * ctm.D + ctm.F);

    private static (double XMm, double YMm) MapPoint(double xPt, double yPt, AffineMatrix ctm, double pageHeightPt)
    {
        var px = xPt * ctm.A + yPt * ctm.C + ctm.E;
        var py = xPt * ctm.B + yPt * ctm.D + ctm.F;
        return (px * PointsToMm, (pageHeightPt - py) * PointsToMm);
    }

    private static PdfClipShape? BuildClipShape(List<RawSeg> segs, AffineMatrix ctm, double pageHeightPt, bool evenOdd)
    {
        var contours = new List<IReadOnlyList<Point>>();
        List<Point>? current = null;
        var totalVerts = 0;

        void AddPt(double x, double y)
        {
            if (current is null) current = [];
            if (++totalVerts > MaxClipVertices) throw new InvalidDataException("PDF clip polygon vertex limit exceeded.");
            current.Add(new Point(x, y));
        }

        void FlattenCubic(double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3, int depth)
        {
            if (depth >= 6 || (Math.Abs(x1 - (2 * x0 + x3) / 3) + Math.Abs(y1 - (2 * y0 + y3) / 3) +
                               Math.Abs(x2 - (x0 + 2 * x3) / 3) + Math.Abs(y2 - (y0 + 2 * y3) / 3)) < 0.1)
            {
                AddPt(x3, y3);
                return;
            }
            double x01 = (x0 + x1) * 0.5, y01 = (y0 + y1) * 0.5;
            double x12 = (x1 + x2) * 0.5, y12 = (y1 + y2) * 0.5;
            double x23 = (x2 + x3) * 0.5, y23 = (y2 + y3) * 0.5;
            double x012 = (x01 + x12) * 0.5, y012 = (y01 + y12) * 0.5;
            double x123 = (x12 + x23) * 0.5, y123 = (y12 + y23) * 0.5;
            double x0123 = (x012 + x123) * 0.5, y0123 = (y012 + y123) * 0.5;
            FlattenCubic(x0, y0, x01, y01, x012, y012, x0123, y0123, depth + 1);
            FlattenCubic(x0123, y0123, x123, y123, x23, y23, x3, y3, depth + 1);
        }

        foreach (var s in segs)
        {
            switch (s.Kind)
            {
                case PathOpKind.Move:
                    if (current is { Count: >= 3 }) contours.Add(current.AsReadOnly());
                    current = [];
                    var (mx, my) = MapPoint(s.Pts[0], s.Pts[1], ctm, pageHeightPt);
                    AddPt(mx, my);
                    break;
                case PathOpKind.Line:
                    var (lx, ly) = MapPoint(s.Pts[0], s.Pts[1], ctm, pageHeightPt);
                    AddPt(lx, ly);
                    break;
                case PathOpKind.Curve:
                    if (current is null or { Count: 0 }) break;
                    var p0 = current[^1];
                    var (c1x, c1y) = MapPoint(s.Pts[0], s.Pts[1], ctm, pageHeightPt);
                    var (c2x, c2y) = MapPoint(s.Pts[2], s.Pts[3], ctm, pageHeightPt);
                    var (c3x, c3y) = MapPoint(s.Pts[4], s.Pts[5], ctm, pageHeightPt);
                    FlattenCubic(p0.X, p0.Y, c1x, c1y, c2x, c2y, c3x, c3y, 0);
                    break;
                case PathOpKind.Close:
                    if (current is { Count: >= 3 }) contours.Add(current.AsReadOnly());
                    current = null;
                    break;
            }
        }
        if (current is { Count: >= 3 }) contours.Add(current.AsReadOnly());
        return contours.Count == 0 ? null : new PdfClipShape(contours.AsReadOnly(), evenOdd);
    }

    private static ClipSet? BuildClipSet(IReadOnlyList<PdfClipShape> clips, Box boundary)
    {
        if (clips.Count == 0) return null;
        var root = OfdXml.Element("Clips", new XAttribute("TransFlag", "false"));
        foreach (var clip in clips)
        {
            var cmds = new List<PathCommand>();
            foreach (var contour in clip.ContoursMm)
            {
                if (contour.Count < 3) continue;
                cmds.Add(new PathCommand("M", contour[0].X - boundary.X, contour[0].Y - boundary.Y));
                for (var i = 1; i < contour.Count; i++)
                    cmds.Add(new PathCommand("L", contour[i].X - boundary.X, contour[i].Y - boundary.Y));
                cmds.Add(new PathCommand("C"));
            }
            if (cmds.Count == 0) continue;
            var pathEl = OfdXml.Element("Path",
                new XAttribute("Stroke", "false"),
                new XAttribute("Fill", "true"),
                new XAttribute("Rule", clip.EvenOdd ? "Even-Odd" : "NonZero"),
                OfdXml.Element("AbbreviatedData", new PathData(cmds)));
            root.Add(OfdXml.Element("Clip", OfdXml.Element("Area", pathEl)));
        }
        return root.HasElements ? new ClipSet(root) : null;
    }

    private static ExtractedPdfPath BuildPath(
        List<RawSeg> segs,
        GState state,
        double pageWidthPt,
        double pageHeightPt,
        bool stroke,
        bool fill,
        bool evenOdd)
    {
        var mapped = new List<(PathOpKind Kind, double[] Coords)>(segs.Count);
        var minX = double.PositiveInfinity;
        var minY = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var maxY = double.NegativeInfinity;

        void Track(double xMm, double yMm)
        {
            if (xMm < minX) minX = xMm;
            if (yMm < minY) minY = yMm;
            if (xMm > maxX) maxX = xMm;
            if (yMm > maxY) maxY = yMm;
        }

        foreach (var s in segs)
        {
            switch (s.Kind)
            {
                case PathOpKind.Move:
                case PathOpKind.Line:
                {
                    var (xm, ym) = MapPoint(s.Pts[0], s.Pts[1], state.Ctm, pageHeightPt);
                    Track(xm, ym);
                    mapped.Add((s.Kind, [xm, ym]));
                    break;
                }
                case PathOpKind.Curve:
                {
                    var (x1, y1) = MapPoint(s.Pts[0], s.Pts[1], state.Ctm, pageHeightPt);
                    var (x2, y2) = MapPoint(s.Pts[2], s.Pts[3], state.Ctm, pageHeightPt);
                    var (x3, y3) = MapPoint(s.Pts[4], s.Pts[5], state.Ctm, pageHeightPt);
                    Track(x1, y1); Track(x2, y2); Track(x3, y3);
                    mapped.Add((s.Kind, [x1, y1, x2, y2, x3, y3]));
                    break;
                }
                case PathOpKind.Close:
                    mapped.Add((s.Kind, []));
                    break;
            }
        }

        var ctmScale = Math.Max(
            Math.Sqrt(state.Ctm.A * state.Ctm.A + state.Ctm.B * state.Ctm.B),
            Math.Sqrt(state.Ctm.C * state.Ctm.C + state.Ctm.D * state.Ctm.D));
        var lineWidthMm = Math.Max(0.01, state.LineWidthPt * ctmScale * PointsToMm);
        var pad = stroke ? lineWidthMm : 0.0;
        minX = Math.Max(0, minX - pad);
        minY = Math.Max(0, minY - pad);
        maxX = Math.Min(pageWidthPt * PointsToMm, maxX + pad);
        maxY = Math.Min(pageHeightPt * PointsToMm, maxY + pad);
        var bw = Math.Max(0.01, maxX - minX);
        var bh = Math.Max(0.01, maxY - minY);
        var boundary = new Box(minX, minY, bw, bh);
        boundary.Validate();

        var cmds = new List<PathCommand>(mapped.Count);
        foreach (var (kind, coords) in mapped)
        {
            switch (kind)
            {
                case PathOpKind.Move: cmds.Add(new PathCommand("M", coords[0] - minX, coords[1] - minY)); break;
                case PathOpKind.Line: cmds.Add(new PathCommand("L", coords[0] - minX, coords[1] - minY)); break;
                case PathOpKind.Curve: cmds.Add(new PathCommand("B", coords[0] - minX, coords[1] - minY, coords[2] - minX, coords[3] - minY, coords[4] - minX, coords[5] - minY)); break;
                case PathOpKind.Close: cmds.Add(new PathCommand("C")); break;
            }
        }

        var dashMm = state.DashPattern?.Select(v => Math.Max(0, v * ctmScale * PointsToMm)).ToArray();
        var dashOffMm = state.DashOffset is { } dOff ? dOff * ctmScale * PointsToMm : (double?)null;
        var clips = BuildClipSet(state.Clips, boundary);

        return new ExtractedPdfPath(
            new PathData(cmds), boundary, stroke, fill, evenOdd,
            state.StrokeColor, state.FillColor, lineWidthMm,
            state.Cap, state.Join, dashMm, dashOffMm, state.MiterLimit, clips);
    }

    private static ExtractedPdfImage LoadImagePlacement(
        PdfReader reader,
        PdfDict? csResources,
        string cacheKey,
        string name,
        PdfStream imgStream,
        GState state,
        double pageWidthPt,
        double pageHeightPt,
        Dictionary<string, CachedImageAsset> cache,
        ref long totalPixels)
    {
        if (!cache.TryGetValue(cacheKey, out var asset))
        {
            var dict = imgStream.Dict;
            if (dict.ContainsKey("Mask"))
                throw new NotSupportedException($"PDF Image XObject /{name} with color-key /Mask is unsupported.");

            var isImageMask = dict.TryGetValue("ImageMask", out var imObj) && reader.Resolve(imObj) is PdfBool { Value: true };

            if (!dict.TryGetValue("Width", out var wObj) || reader.Resolve(wObj) is not PdfNumber wNum ||
                !dict.TryGetValue("Height", out var hObj) || reader.Resolve(hObj) is not PdfNumber hNum)
                throw new InvalidDataException($"PDF Image XObject /{name} missing Width/Height.");
            var w = (int)wNum.Value;
            var h = (int)hNum.Value;
            if (w <= 0 || h <= 0 || wNum.Value != w || hNum.Value != h)
                throw new InvalidDataException($"PDF Image XObject /{name} dimensions invalid.");
            if ((long)w * h > MaxDecodedImagePixelsTotal - totalPixels)
                throw new InvalidDataException("PDF image decoded pixel budget exceeded.");

            var bpc = dict.TryGetValue("BitsPerComponent", out var bpcObj) && reader.Resolve(bpcObj) is PdfNumber bn ? (int)bn.Value : (isImageMask ? 1 : 8);
            if (bpc is not (1 or 2 or 4 or 8))
                throw new NotSupportedException($"PDF Image XObject /{name} BitsPerComponent={bpc} unsupported (only 1/2/4/8 supported).");

            var cs = isImageMask
                ? CsGray
                : dict.TryGetValue("ColorSpace", out var csObj)
                    ? ResolveColorSpaceObject(reader, csResources, csObj)
                    : CsGray;

            double[]? decodeArr = null;
            if (dict.TryGetValue("Decode", out var decObj) && reader.Resolve(decObj) is PdfArray decArray)
            {
                decodeArr = decArray.Items.Select(x => reader.Resolve(x) is PdfNumber dn ? dn.Value : 0d).ToArray();
            }

            byte[]? alphaPlane = null;
            if (dict.TryGetValue("SMask", out var smaskObj))
            {
                if (reader.Resolve(smaskObj) is not PdfStream smaskStream)
                    throw new InvalidDataException($"PDF Image XObject /{name} SMask is missing or not a stream.");
                var sd = smaskStream.Dict;
                var smW = sd.TryGetValue("Width", out var sw) && reader.Resolve(sw) is PdfNumber swn ? (int)swn.Value : -1;
                var smH = sd.TryGetValue("Height", out var sh) && reader.Resolve(sh) is PdfNumber shn ? (int)shn.Value : -1;
                var smBpc = sd.TryGetValue("BitsPerComponent", out var sb) && reader.Resolve(sb) is PdfNumber sbn ? (int)sbn.Value : 8;
                var smCs = sd.TryGetValue("ColorSpace", out var sc) && reader.Resolve(sc) is PdfName scn ? scn.Value : null;
                if (smW != w || smH != h || smBpc != 8 || smCs != "DeviceGray")
                    throw new NotSupportedException($"PDF Image XObject /{name} SMask must be 8-bit DeviceGray matching image dimensions.");
                alphaPlane = reader.DecodeStream(smaskStream);
                if (alphaPlane.LongLength != (long)w * h)
                    throw new InvalidDataException($"PDF Image XObject /{name} SMask stream byte count mismatch.");
            }

            var preDecoded = reader.DecodeStreamBeforeDct(imgStream, out var isDct);
            if (isDct)
            {
                if (alphaPlane is not null)
                    throw new NotSupportedException($"PDF DCTDecode Image XObject /{name} with SMask is unsupported.");
                if (preDecoded.Length < 2 || preDecoded[0] != 0xFF || preDecoded[1] != 0xD8)
                    throw new InvalidDataException($"PDF DCTDecode Image XObject /{name} lacks JPEG header.");
                preDecoded = TrimTrailingJpegZeroPadding(preDecoded);
                totalPixels += (long)w * h;
                asset = new CachedImageAsset(w, h, null, null, preDecoded);
            }
            else
            {
                var channels = cs.Components;
                var rowBits = checked(w * channels * bpc);
                var rowBytes = (rowBits + 7) / 8;
                var expectedBytes = checked((long)rowBytes * h);
                if (preDecoded.LongLength < expectedBytes)
                    throw new InvalidDataException($"PDF Image XObject /{name} stream length {preDecoded.LongLength} < expected {expectedBytes}.");

                var maxSample = (1 << bpc) - 1;
                int ReadSample(int row, int sampleIdx)
                {
                    var byteOff = row * rowBytes;
                    if (bpc == 8) return preDecoded[byteOff + sampleIdx];
                    var bitOff = sampleIdx * bpc;
                    var bIdx = byteOff + (bitOff >> 3);
                    var shift = 8 - bpc - (bitOff & 7);
                    return (preDecoded[bIdx] >> shift) & maxSample;
                }
                double DecodeSample(int rawVal, int chIdx)
                {
                    if (decodeArr is not null && decodeArr.Length >= (chIdx + 1) * 2)
                    {
                        var dMin = decodeArr[chIdx * 2];
                        var dMax = decodeArr[chIdx * 2 + 1];
                        return dMin + (rawVal * (dMax - dMin) / maxSample);
                    }
                    return rawVal / (double)maxSample;
                }

                if (isImageMask)
                {
                    var rgba = new byte[w * h * 4];
                    var fc = state.FillColor;
                    var invert = decodeArr is { Length: >= 2 } && decodeArr[0] > decodeArr[1];
                    for (var y = 0; y < h; y++)
                    {
                        for (var x = 0; x < w; x++)
                        {
                            var bit = ReadSample(y, x);
                            var paint = invert ? bit != 0 : bit == 0;
                            var o = (y * w + x) * 4;
                            if (paint) { rgba[o] = fc.Red; rgba[o + 1] = fc.Green; rgba[o + 2] = fc.Blue; rgba[o + 3] = fc.Alpha; }
                        }
                    }
                    totalPixels += (long)w * h;
                    asset = new CachedImageAsset(w, h, null, rgba, null);
                }
                else
                {
                    var hasAlpha = alphaPlane is not null;
                    var buf = hasAlpha ? new byte[w * h * 4] : new byte[w * h * 3];
                    for (var y = 0; y < h; y++)
                    {
                        for (var x = 0; x < w; x++)
                        {
                            byte r, g, b;
                            if (cs.Kind == PdfCsKind.Indexed)
                            {
                                var rawIdx = ReadSample(y, x);
                                var mappedIdx = decodeArr is { Length: >= 2 }
                                    ? (int)Math.Round(decodeArr[0] + rawIdx * (decodeArr[1] - decodeArr[0]) / maxSample)
                                    : rawIdx;
                                var col = SampleIndexedColor(cs, Math.Clamp(mappedIdx, 0, cs.HiVal), 1.0);
                                r = col.Red; g = col.Green; b = col.Blue;
                            }
                            else if (cs.Kind == PdfCsKind.Gray)
                            {
                                var gray = DecodeSample(ReadSample(y, x), 0);
                                r = g = b = (byte)Math.Clamp((int)Math.Round(gray * 255.0), 0, 255);
                            }
                            else if (cs.Kind == PdfCsKind.Rgb)
                            {
                                var c0 = DecodeSample(ReadSample(y, x * 3), 0);
                                var c1 = DecodeSample(ReadSample(y, x * 3 + 1), 1);
                                var c2 = DecodeSample(ReadSample(y, x * 3 + 2), 2);
                                r = (byte)Math.Clamp((int)Math.Round(c0 * 255.0), 0, 255);
                                g = (byte)Math.Clamp((int)Math.Round(c1 * 255.0), 0, 255);
                                b = (byte)Math.Clamp((int)Math.Round(c2 * 255.0), 0, 255);
                            }
                            else // Cmyk
                            {
                                var c = DecodeSample(ReadSample(y, x * 4), 0);
                                var m = DecodeSample(ReadSample(y, x * 4 + 1), 1);
                                var yk = DecodeSample(ReadSample(y, x * 4 + 2), 2);
                                var k = DecodeSample(ReadSample(y, x * 4 + 3), 3);
                                var rgb = CmykToRgb(c, m, yk, k);
                                r = rgb.Red; g = rgb.Green; b = rgb.Blue;
                            }
                            var o = (y * w + x) * (hasAlpha ? 4 : 3);
                            buf[o] = r; buf[o + 1] = g; buf[o + 2] = b;
                            if (hasAlpha) buf[o + 3] = alphaPlane![y * w + x];
                        }
                    }
                    totalPixels += (long)w * h;
                    asset = hasAlpha
                        ? new CachedImageAsset(w, h, null, buf, null)
                        : new CachedImageAsset(w, h, buf, null, null);
                }
            }
            cache[cacheKey] = asset;
        }

        var ctm = state.Ctm;
        if (Math.Abs(ctm.B) > 1e-6 || Math.Abs(ctm.C) > 1e-6 || ctm.A <= 0 || ctm.D <= 0)
            throw new NotSupportedException($"PDF Image XObject /{name} requires axis-aligned positive CTM placement.");

        var (x0, y1) = MapPoint(0, 0, ctm, pageHeightPt);
        var (x1, y0) = MapPoint(1, 1, ctm, pageHeightPt);
        var minX = Math.Min(x0, x1);
        var minY = Math.Min(y0, y1);
        var bw = Math.Abs(x1 - x0);
        var bh = Math.Abs(y1 - y0);
        if (bw <= 0 || bh <= 0 || minX < 0 || minY < 0 || minX + bw > pageWidthPt * PointsToMm + 1e-3 || minY + bh > pageHeightPt * PointsToMm + 1e-3)
            throw new InvalidDataException($"PDF Image XObject /{name} placement out of page bounds.");
        var box = new Box(minX, minY, bw, bh);
        box.Validate();
        var clips = BuildClipSet(state.Clips, box);
        return new ExtractedPdfImage(cacheKey, asset.Width, asset.Height, asset.Rgb, asset.Rgba, asset.Jpg, box, AlphaByte(state.FillAlpha * state.SoftMaskFactor), clips);
    }

    private static byte[] TrimTrailingJpegZeroPadding(byte[] bytes)
    {
        var end = bytes.Length;
        while (end > 2 && bytes[end - 1] == 0x00) end--;
        if (end < bytes.Length && end >= 4 && bytes[end - 2] == 0xFF && bytes[end - 1] == 0xD9)
            return bytes[..end];
        return bytes;
    }
}
