using System.Globalization;
using System.Text;
using Ofdrw.Core;

namespace Ofdrw.Converter;

internal sealed record ExtractedPdfPath(
    PathData Path,
    Box Boundary,
    bool Stroke,
    bool Fill,
    RgbColor StrokeColor,
    RgbColor FillColor,
    double LineWidthMm);

internal sealed record ExtractedPdfImage(
    string ResourceName,
    int Width,
    int Height,
    byte[]? RgbPixels,
    byte[]? JpegBytes,
    Box Boundary);

internal sealed record PdfGraphicsPageResult(
    IReadOnlyList<ExtractedPdfPath> Paths,
    IReadOnlyList<ExtractedPdfImage> Images);

/// <summary>Bounded extractor for PDF content-stream vector paths (q/Q/cm/rg/RG/g/G/w/m/l/c/re/h/n/S/s/f/F/B/b)
/// and XObject Image placements (Do for FlateDecode/Identity 8-bit DeviceRGB/DeviceGray and DCTDecode).</summary>
internal static class PdfGraphicsExtractor
{
    private const double PointsToMm = 25.4 / 72d;
    private const int MaxStateDepth = 32;
    private const int MaxPathsPerPage = 10000;
    private const int MaxImagesPerPage = 1024;
    private const long MaxDecodedImagePixelsTotal = 16 * 1024 * 1024;

    private readonly record struct GState(
        AffineMatrix Ctm,
        RgbColor StrokeColor,
        RgbColor FillColor,
        double LineWidthPt);

    private enum PathOpKind { Move, Line, Curve, Close }
    private sealed record RawSeg(PathOpKind Kind, double[] Pts);

    internal static PdfGraphicsPageResult Extract(
        PdfReader reader,
        PdfDict page,
        double pageWidthPt,
        double pageHeightPt,
        PdfTextLimits limits,
        bool includeGraphics,
        bool includeImages)
    {
        if (!includeGraphics && !includeImages)
            return new PdfGraphicsPageResult(Array.Empty<ExtractedPdfPath>(), Array.Empty<ExtractedPdfImage>());

        var content = reader.ReadDecodedContent(page);
        if (content.Length > limits.MaxContentBytes)
            throw new InvalidDataException("PDF content stream byte limit exceeded.");
        var xobjects = reader.ResourceXObjects(page);
        var imageCache = new Dictionary<string, (int W, int H, byte[]? Rgb, byte[]? Jpg)>(StringComparer.Ordinal);
        long totalImagePixels = 0;

        var paths = new List<ExtractedPdfPath>();
        var images = new List<ExtractedPdfImage>();
        var stack = new Stack<GState>();
        var state = new GState(AffineMatrix.Identity, new RgbColor(0, 0, 0), new RgbColor(0, 0, 0), 1.0);
        var currentPath = new List<RawSeg>();
        var curX = 0d;
        var curY = 0d;
        var subStartX = 0d;
        var subStartY = 0d;
        var hasCurrent = false;
        var inText = false;

        var numbers = new List<double>();
        string? lastName = null;

        var at = 0;
        while (at < content.Length)
        {
            var b = content[at];
            if (b is 0 or 9 or 10 or 12 or 13 or 32) { at++; continue; }
            if (b == '%') { while (at < content.Length && content[at] is not (10 or 13)) at++; continue; }
            if (b == '(') { var c = new Cursor(content, at); _ = c.ReadLiteralString(); at = c.Position; continue; }
            if (b == '<') { var c = new Cursor(content, at); _ = c.ReadHexString(); at = c.Position; continue; }
            if (b is (byte)'[' or (byte)']') { at++; continue; }
            if (b == '/') { var c = new Cursor(content, at); lastName = c.ReadName(); at = c.Position; continue; }
            if (b is (byte)'+' or (byte)'-' or (byte)'.' or >= (byte)'0' and <= (byte)'9')
            {
                var c = new Cursor(content, at);
                var token = c.ReadNumberToken();
                at = c.Position;
                numbers.Add(double.Parse(token, CultureInfo.InvariantCulture));
                continue;
            }
            if (char.IsLetter((char)b) || b is (byte)'\'' or (byte)'"')
            {
                var start = at;
                if (content[at] is (byte)'\'' or (byte)'"') at++;
                else
                {
                    while (at < content.Length && char.IsLetter((char)content[at])) at++;
                    if (at < content.Length && content[at] == (byte)'*') at++;
                }
                var op = Encoding.ASCII.GetString(content, start, at - start);

                if (op == "BT") { inText = true; numbers.Clear(); lastName = null; continue; }
                if (op == "ET") { inText = false; numbers.Clear(); lastName = null; continue; }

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
                    case "rg":
                        RequireNumbers(numbers, 3, "rg");
                        state = state with { FillColor = ToRgb(numbers[^3], numbers[^2], numbers[^1]) };
                        break;
                    case "RG":
                        RequireNumbers(numbers, 3, "RG");
                        state = state with { StrokeColor = ToRgb(numbers[^3], numbers[^2], numbers[^1]) };
                        break;
                    case "g":
                        RequireNumbers(numbers, 1, "g");
                        state = state with { FillColor = ToRgb(numbers[^1], numbers[^1], numbers[^1]) };
                        break;
                    case "G":
                        RequireNumbers(numbers, 1, "G");
                        state = state with { StrokeColor = ToRgb(numbers[^1], numbers[^1], numbers[^1]) };
                        break;
                    case "m":
                        RequireGraphicsEnabled(includeGraphics, op);
                        RequireNumbers(numbers, 2, "m");
                        curX = subStartX = numbers[^2];
                        curY = subStartY = numbers[^1];
                        hasCurrent = true;
                        currentPath.Add(new RawSeg(PathOpKind.Move, [curX, curY]));
                        break;
                    case "l":
                        RequireGraphicsEnabled(includeGraphics, op);
                        RequireNumbers(numbers, 2, "l");
                        if (!hasCurrent) throw new InvalidDataException("PDF l operator requires current point.");
                        curX = numbers[^2]; curY = numbers[^1];
                        currentPath.Add(new RawSeg(PathOpKind.Line, [curX, curY]));
                        break;
                    case "c":
                        RequireGraphicsEnabled(includeGraphics, op);
                        RequireNumbers(numbers, 6, "c");
                        if (!hasCurrent) throw new InvalidDataException("PDF c operator requires current point.");
                        curX = numbers[^2]; curY = numbers[^1];
                        currentPath.Add(new RawSeg(PathOpKind.Curve, [numbers[^6], numbers[^5], numbers[^4], numbers[^3], curX, curY]));
                        break;
                    case "h":
                        RequireGraphicsEnabled(includeGraphics, op);
                        if (hasCurrent)
                        {
                            curX = subStartX; curY = subStartY;
                            currentPath.Add(new RawSeg(PathOpKind.Close, []));
                        }
                        break;
                    case "re":
                        RequireGraphicsEnabled(includeGraphics, op);
                        RequireNumbers(numbers, 4, "re");
                        var rx = numbers[^4]; var ry = numbers[^3]; var rw = numbers[^2]; var rh = numbers[^1];
                        currentPath.Add(new RawSeg(PathOpKind.Move, [rx, ry]));
                        currentPath.Add(new RawSeg(PathOpKind.Line, [rx + rw, ry]));
                        currentPath.Add(new RawSeg(PathOpKind.Line, [rx + rw, ry + rh]));
                        currentPath.Add(new RawSeg(PathOpKind.Line, [rx, ry + rh]));
                        currentPath.Add(new RawSeg(PathOpKind.Close, []));
                        curX = subStartX = rx; curY = subStartY = ry; hasCurrent = true;
                        break;
                    case "n":
                        currentPath.Clear();
                        hasCurrent = false;
                        break;
                    case "S":
                    case "s":
                    case "f":
                    case "F":
                    case "B":
                    case "b":
                        RequireGraphicsEnabled(includeGraphics, op);
                        if (op is "s" or "b" && hasCurrent)
                            currentPath.Add(new RawSeg(PathOpKind.Close, []));
                        var stroke = op is "S" or "s" or "B" or "b";
                        var fill = op is "f" or "F" or "B" or "b";
                        if (currentPath.Count > 0)
                        {
                            if (paths.Count >= MaxPathsPerPage) throw new InvalidDataException("PDF page path count limit exceeded.");
                            paths.Add(BuildPath(currentPath, state, pageWidthPt, pageHeightPt, stroke, fill));
                        }
                        currentPath.Clear();
                        hasCurrent = false;
                        break;
                    case "Do":
                        if (!includeImages)
                            throw new NotSupportedException("PDF XObject Do requires IncludeImages=true.");
                        if (string.IsNullOrEmpty(lastName))
                            throw new InvalidDataException("PDF Do operator lacks XObject resource name.");
                        if (images.Count >= MaxImagesPerPage)
                            throw new InvalidDataException("PDF page image count limit exceeded.");
                        images.Add(LoadImagePlacement(reader, xobjects, lastName, state.Ctm, pageWidthPt, pageHeightPt, imageCache, ref totalImagePixels));
                        break;
                    case "v":
                    case "y":
                    case "f*":
                    case "B*":
                    case "b*":
                    case "BI":
                    case "sh":
                    case "W":
                    case "W*":
                        throw new NotSupportedException("PDF graphics operator is unsupported in PDF->OFD conversion: " + op);
                    default:
                        if (!inText && op is not ("Tf" or "Td" or "TD" or "Tm" or "TL" or "T*" or "Tj" or "TJ" or "'" or "\""))
                        {
                            // Allow basic graphics state hints like j, J, M, d, ri if emitted cleanly? No, keep strict on unknown operators only if non-empty?
                        }
                        break;
                }
                numbers.Clear();
                lastName = null;
                continue;
            }
            at++;
        }

        return new PdfGraphicsPageResult(Array.AsReadOnly(paths.ToArray()), Array.AsReadOnly(images.ToArray()));
    }

    private static void RequireGraphicsEnabled(bool enabled, string op)
    {
        if (!enabled) throw new NotSupportedException("PDF graphics operator requires IncludeGraphics=true: " + op);
    }

    private static void RequireNumbers(List<double> nums, int count, string op)
    {
        if (nums.Count < count) throw new InvalidDataException($"PDF {op} operator expects {count} numeric operand(s).");
    }

    private static RgbColor ToRgb(double r, double g, double b)
    {
        static byte ClampByte(double v) => (byte)Math.Clamp((int)Math.Round(v * 255.0), 0, 255);
        return new RgbColor(ClampByte(r), ClampByte(g), ClampByte(b));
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

    private static ExtractedPdfPath BuildPath(
        List<RawSeg> segs,
        GState state,
        double pageWidthPt,
        double pageHeightPt,
        bool stroke,
        bool fill)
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

        var lineWidthMm = Math.Max(0.01, state.LineWidthPt * Math.Max(Math.Abs(state.Ctm.A), Math.Abs(state.Ctm.D)) * PointsToMm);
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

        return new ExtractedPdfPath(new PathData(cmds), boundary, stroke, fill, state.StrokeColor, state.FillColor, lineWidthMm);
    }

    private static ExtractedPdfImage LoadImagePlacement(
        PdfReader reader,
        PdfDict? xobjects,
        string name,
        AffineMatrix ctm,
        double pageWidthPt,
        double pageHeightPt,
        Dictionary<string, (int W, int H, byte[]? Rgb, byte[]? Jpg)> cache,
        ref long totalPixels)
    {
        if (!cache.TryGetValue(name, out var asset))
        {
            if (xobjects is null || !xobjects.TryGetValue(name, out var refObj))
                throw new InvalidDataException($"PDF content references undeclared XObject /{name}.");
            if (reader.Resolve(refObj) is not PdfStream imgStream)
                throw new InvalidDataException($"PDF XObject /{name} is not a stream.");
            var dict = imgStream.Dict;
            var subtype = dict.TryGetValue("Subtype", out var st) && reader.Resolve(st) is PdfName sn ? sn.Value : null;
            if (subtype != "Image")
                throw new NotSupportedException($"PDF XObject /{name} Subtype '{subtype}' is unsupported (only Image XObjects supported).");
            if (dict.ContainsKey("SMask") || dict.ContainsKey("Mask") ||
                (dict.TryGetValue("ImageMask", out var im) && im is PdfBool { Value: true }) ||
                dict.ContainsKey("Decode"))
                throw new NotSupportedException($"PDF Image XObject /{name} with SMask/Mask/ImageMask/Decode is unsupported.");

            if (!dict.TryGetValue("Width", out var wObj) || reader.Resolve(wObj) is not PdfNumber wNum ||
                !dict.TryGetValue("Height", out var hObj) || reader.Resolve(hObj) is not PdfNumber hNum)
                throw new InvalidDataException($"PDF Image XObject /{name} missing Width/Height.");
            var w = (int)wNum.Value;
            var h = (int)hNum.Value;
            if (w <= 0 || h <= 0 || wNum.Value != w || hNum.Value != h)
                throw new InvalidDataException($"PDF Image XObject /{name} dimensions invalid.");
            if ((long)w * h > MaxDecodedImagePixelsTotal - totalPixels)
                throw new InvalidDataException("PDF image decoded pixel budget exceeded.");

            var bpc = dict.TryGetValue("BitsPerComponent", out var bpcObj) && reader.Resolve(bpcObj) is PdfNumber bn ? (int)bn.Value : 8;
            if (bpc != 8)
                throw new NotSupportedException($"PDF Image XObject /{name} BitsPerComponent={bpc} unsupported (only 8 supported).");

            var csName = dict.TryGetValue("ColorSpace", out var csObj) && reader.Resolve(csObj) is PdfName csn ? csn.Value : null;
            if (csName is not ("DeviceRGB" or "DeviceGray"))
                throw new NotSupportedException($"PDF Image XObject /{name} ColorSpace '{csName}' unsupported (DeviceRGB/DeviceGray only).");

            var filter = PdfReader.FilterName(dict);
            if (filter == "DCTDecode")
            {
                if (imgStream.Data.Length < 2 || imgStream.Data[0] != 0xFF || imgStream.Data[1] != 0xD8)
                    throw new InvalidDataException($"PDF DCTDecode Image XObject /{name} lacks JPEG header.");
                totalPixels += (long)w * h;
                asset = (w, h, null, imgStream.Data);
            }
            else if (filter is null or "Identity" or "FlateDecode")
            {
                var raw = reader.DecodeStream(imgStream);
                var channels = csName == "DeviceRGB" ? 3 : 1;
                var expectedBytes = checked((long)w * h * channels);
                if (raw.LongLength != expectedBytes)
                    throw new InvalidDataException($"PDF Image XObject /{name} stream length {raw.LongLength} != expected {expectedBytes}.");
                byte[] rgb;
                if (channels == 3)
                {
                    rgb = raw;
                }
                else
                {
                    rgb = new byte[w * h * 3];
                    for (var i = 0; i < w * h; i++)
                    {
                        var g = raw[i];
                        rgb[i * 3] = g;
                        rgb[i * 3 + 1] = g;
                        rgb[i * 3 + 2] = g;
                    }
                }
                totalPixels += (long)w * h;
                asset = (w, h, rgb, null);
            }
            else
            {
                throw new NotSupportedException($"PDF Image XObject /{name} filter '{filter}' unsupported.");
            }
            cache[name] = asset;
        }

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
        return new ExtractedPdfImage(name, asset.W, asset.H, asset.Rgb, asset.Jpg, box);
    }
}
