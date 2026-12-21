using System.Text;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

namespace Ofdrw.Converter;

internal sealed record StampOverlayItem(
    OfdId PageRef,
    Box Boundary,
    Box? Clip,
    int Width,
    int Height,
    byte[] Rgba,
    string SourceKey);

/// <summary>Loads bounded visual stamp appearances (Signature.xml StampAnnot + SES v1/v4/v5 SESeal
/// SES_ESPictrueInfo) for opt-in static rendering (PNG/JPEG/BMP/PDF/SVG/HTML) without claiming
/// cryptographic signature verification or altering default strict refusal behavior.</summary>
internal static class SignatureStampOverlay
{
    private const long MaxPictureBytes = 8 * 1024 * 1024;
    private const long MaxDecodedPixelsTotal = 16 * 1024 * 1024;

    internal static IReadOnlyList<StampOverlayItem> Load(
        OfdReader reader,
        int documentIndex,
        Action<long>? charge = null)
    {
        var meta = reader.ReadSignatureMetadata(documentIndex);
        if (meta.Count == 0) return Array.Empty<StampOverlayItem>();

        var result = new List<StampOverlayItem>();
        var decodedCache = new Dictionary<string, (int Width, int Height, byte[] Rgba)>(StringComparer.Ordinal);
        long totalPixels = 0;

        foreach (var item in meta)
        {
            var signedInfo = item.Description.ToXml().Element(OfdXml.Namespace + "SignedInfo");
            var stamps = signedInfo?.Elements(OfdXml.Namespace + "StampAnnot").ToArray()
                ?? Array.Empty<System.Xml.Linq.XElement>();
            if (stamps.Length == 0) continue;

            if (item.Entry.Type == OfdSignatureType.Sign)
                throw new NotSupportedException("Digital signature (GBT35275) StampAnnot requires SESeal visual appearance.");

            if (!decodedCache.TryGetValue(item.SignedValuePart, out var bmp))
            {
                var len = reader.GetPartLength(item.SignedValuePart);
                if (len <= 0 || len > MaxPictureBytes)
                    throw new InvalidDataException("Signature SignedValue exceeds visual appearance budget.");
                var svBytes = reader.ReadPart(item.SignedValuePart, MaxPictureBytes);
                charge?.Invoke(svBytes.LongLength);

                var version = SesStructure.DetectSignatureVersion(svBytes);
                SesPicture pic = version switch
                {
                    SesVersion.V1 => SesStructure.ParseSignature(svBytes).ToSign.Seal.Info.Picture,
                    SesVersion.V4 => SesStructure.ParseSignatureV4(svBytes).ToSign.Seal.Info.Picture,
                    SesVersion.V5 => SesStructure.ParseSignatureV5(svBytes).ToSign.Seal.Info.Picture,
                    _ => throw new NotSupportedException($"Unsupported SES signature version {version}.")
                };
                if (pic.Data.Length == 0 || pic.Data.Length > MaxPictureBytes)
                    throw new InvalidDataException("SESeal picture payload size out of bounds.");

                bmp = DecodePicture(pic.Data, ref totalPixels, charge);
                decodedCache[item.SignedValuePart] = bmp;
            }

            foreach (var s in stamps)
            {
                var pageRef = OfdId.Parse(s.RequireAttribute("PageRef"));
                var boundary = Box.Parse(s.RequireAttribute("Boundary"));
                boundary.Validate();
                var clipText = (string?)s.Attribute("Clip");
                Box? clip = string.IsNullOrWhiteSpace(clipText) ? null : Box.Parse(clipText);
                clip?.Validate();
                result.Add(new StampOverlayItem(pageRef, boundary, clip, bmp.Width, bmp.Height, bmp.Rgba, item.SignedValuePart));
            }
        }

        return Array.AsReadOnly(result.ToArray());
    }

    private static (int Width, int Height, byte[] Rgba) DecodePicture(byte[] data, ref long totalPixels, Action<long>? charge)
    {
        int w, h;
        byte[] rgba;
        if (LooksLikeOfdZip(data))
        {
            (w, h, rgba) = RenderOfdSeal(data);
        }
        else if (LooksLikeSvg(data))
        {
            (w, h, rgba) = SvgSealRasterizer.Rasterize(data);
        }
        else
        {
            var format = EncodedImageFormat.Detect(data);
            switch (format)
            {
                case "PNG":
                    var png = PngImage.Decode(data);
                    (w, h, rgba) = (png.Width, png.Height, png.Rgba);
                    break;
                case "JPEG":
                    var jpg = JpegDecoder.Decode(data);
                    charge?.Invoke(jpg.WorkUnits);
                    (w, h, rgba) = (jpg.Width, jpg.Height, jpg.Rgba);
                    break;
                case "BMP":
                    var bmp = BmpDecoder.Decode(data);
                    charge?.Invoke(bmp.WorkUnits);
                    (w, h, rgba) = (bmp.Width, bmp.Height, bmp.Rgba);
                    break;
                case "GIF":
                    var gif = GifDecoder.Decode(data);
                    charge?.Invoke(gif.WorkUnits);
                    (w, h, rgba) = (gif.Width, gif.Height, gif.Rgba);
                    break;
                default:
                    throw new NotSupportedException($"Unsupported SESeal image format '{format}'; PNG/JPEG/BMP/GIF/SVG/OFD supported.");
            }
        }

        if (w <= 0 || h <= 0 || (long)w * h > MaxDecodedPixelsTotal - totalPixels)
            throw new InvalidDataException("Decoded SESeal picture pixel budget exceeded.");
        totalPixels += (long)w * h;
        return (w, h, rgba);
    }

    private static bool LooksLikeOfdZip(byte[] data)
        => data.Length >= 4 && data[0] == (byte)'P' && data[1] == (byte)'K' && data[2] == 3 && data[3] == 4;

    private static bool LooksLikeSvg(byte[] data)
    {
        var head = Encoding.UTF8.GetString(data, 0, Math.Min(data.Length, 512));
        return head.Contains("<svg", StringComparison.OrdinalIgnoreCase);
    }

    private static (int Width, int Height, byte[] Rgba) RenderOfdSeal(byte[] ofdBytes)
    {
        using var sealReader = OfdReader.Open(new MemoryStream(ofdBytes, writable: false));
        var box = sealReader.GetPageBox(1);
        var ppm = Math.Clamp(512.0 / Math.Max(box.Width, box.Height), 1.0, 8.0);
        var (w, h) = Ofdrw.Graphics.PageRasterizer.SizeAtPixelsPerMillimeter(box, ppm);
        var rgb = Ofdrw.Graphics.PageRasterizer.RenderAtPixelsPerMillimeter(sealReader, 1, ppm);
        var rgba = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            byte r = rgb[i * 3], g = rgb[i * 3 + 1], b = rgb[i * 3 + 2];
            rgba[i * 4] = r;
            rgba[i * 4 + 1] = g;
            rgba[i * 4 + 2] = b;
            // Make pure white seal background transparent so underlying invoice/contract text remains visible.
            rgba[i * 4 + 3] = (r >= 250 && g >= 250 && b >= 250) ? (byte)0 : (byte)255;
        }
        return (w, h, rgba);
    }

    internal static void CompositeOnRgb(
        byte[] rgbPixels,
        int canvasWidth,
        int canvasHeight,
        Box pageBox,
        double pixelsPerMillimeter,
        IReadOnlyList<StampOverlayItem> stamps,
        OfdId pageId)
    {
        foreach (var stamp in stamps)
        {
            if (stamp.PageRef != pageId) continue;

            var bx = (stamp.Boundary.X - pageBox.X) * pixelsPerMillimeter;
            var by = (stamp.Boundary.Y - pageBox.Y) * pixelsPerMillimeter;
            var bw = stamp.Boundary.Width * pixelsPerMillimeter;
            var bh = stamp.Boundary.Height * pixelsPerMillimeter;
            if (bw <= 0 || bh <= 0) continue;

            double clipLeft = 0, clipTop = 0, clipRight = canvasWidth, clipBottom = canvasHeight;
            if (stamp.Clip is { } clip)
            {
                clipLeft = Math.Max(0, (stamp.Boundary.X + clip.X - pageBox.X) * pixelsPerMillimeter);
                clipTop = Math.Max(0, (stamp.Boundary.Y + clip.Y - pageBox.Y) * pixelsPerMillimeter);
                clipRight = Math.Min(canvasWidth, (stamp.Boundary.X + clip.X + clip.Width - pageBox.X) * pixelsPerMillimeter);
                clipBottom = Math.Min(canvasHeight, (stamp.Boundary.Y + clip.Y + clip.Height - pageBox.Y) * pixelsPerMillimeter);
            }

            var xStart = Math.Max((int)Math.Floor(Math.Max(bx, clipLeft)), 0);
            var xEnd = Math.Min((int)Math.Ceiling(Math.Min(bx + bw, clipRight)), canvasWidth);
            var yStart = Math.Max((int)Math.Floor(Math.Max(by, clipTop)), 0);
            var yEnd = Math.Min((int)Math.Ceiling(Math.Min(by + bh, clipBottom)), canvasHeight);

            for (var py = yStart; py < yEnd; py++)
            {
                var sy = Math.Clamp((int)(((py + 0.5 - by) / bh) * stamp.Height), 0, stamp.Height - 1);
                for (var px = xStart; px < xEnd; px++)
                {
                    var sx = Math.Clamp((int)(((px + 0.5 - bx) / bw) * stamp.Width), 0, stamp.Width - 1);
                    var srcIdx = (sy * stamp.Width + sx) * 4;
                    var a = stamp.Rgba[srcIdx + 3];
                    if (a == 0) continue;

                    var dstIdx = (py * canvasWidth + px) * 3;
                    if (a == 255)
                    {
                        rgbPixels[dstIdx] = stamp.Rgba[srcIdx];
                        rgbPixels[dstIdx + 1] = stamp.Rgba[srcIdx + 1];
                        rgbPixels[dstIdx + 2] = stamp.Rgba[srcIdx + 2];
                    }
                    else
                    {
                        var inv = 255 - a;
                        rgbPixels[dstIdx] = (byte)((stamp.Rgba[srcIdx] * a + rgbPixels[dstIdx] * inv + 127) / 255);
                        rgbPixels[dstIdx + 1] = (byte)((stamp.Rgba[srcIdx + 1] * a + rgbPixels[dstIdx + 1] * inv + 127) / 255);
                        rgbPixels[dstIdx + 2] = (byte)((stamp.Rgba[srcIdx + 2] * a + rgbPixels[dstIdx + 2] * inv + 127) / 255);
                    }
                }
            }
        }
    }
}
