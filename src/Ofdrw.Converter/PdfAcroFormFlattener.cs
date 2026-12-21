using System.Text;
using System.Text.RegularExpressions;
using Ofdrw.Core;

namespace Ofdrw.Converter;

/// <summary>
/// Pure managed AcroForm /Widget annotation flattener for PDF→OFD conversion.
/// Prefers each field's <c>/AP /N</c> appearance stream when available, and synthesizes crisp vector/text
/// fallbacks for <c>/Tx</c>, <c>/Ch</c>, and <c>/Btn</c> fields missing appearance streams.
/// </summary>
internal static class PdfAcroFormFlattener
{
    private const double PointsToMm = 25.4 / 72d;
    private const int MaxAnnotationsPerPage = 512;
    private const int MaxParentDepth = 8;
    private const int FlagHidden = 0x02;
    private const int FlagNoView = 0x20;
    private const int FieldFlagRadio = 0x8000;

    internal static void FlattenPageWidgets(
        PdfReader reader,
        PdfDict page,
        double pageWidthPt,
        double pageHeightPt,
        PdfTextLimits textLimits,
        bool allowClipOperators,
        bool allowSoftMaskAndBlendDegradation,
        List<ExtractedPdfPath> paths,
        List<ExtractedPdfImage> images,
        List<PdfTextExtractor.PdfTextRun> runs,
        List<string> diagnostics)
    {
        if (!page.TryGetValue("Annots", out var annotsObj)) return;
        if (reader.Resolve(annotsObj) is not PdfArray annotsArr) return;

        var count = Math.Min(annotsArr.Items.Count, MaxAnnotationsPerPage);
        var pageFonts = reader.ResourceFonts(page);

        for (var i = 0; i < count; i++)
        {
            if (reader.Resolve(annotsArr.Items[i]) is not PdfDict annot) continue;
            var subtype = annot.TryGetValue("Subtype", out var stObj) && reader.Resolve(stObj) is PdfName sn ? sn.Value : null;
            if (subtype != "Widget") continue;

            var annotFlags = annot.TryGetValue("F", out var fObj) && reader.Resolve(fObj) is PdfNumber fn ? (int)fn.Value : 0;
            if ((annotFlags & (FlagHidden | FlagNoView)) != 0) continue;

            if (!TryReadRect(reader, annot, out var rx, out var ry, out var rw, out var rh)) continue;

            // Path A: prefer /AP /N appearance stream when present
            var apStream = ResolveNormalAppearance(reader, annot);
            if (apStream is not null)
            {
                byte[] apBytes;
                try { apBytes = reader.DecodeStream(apStream); }
                catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
                {
                    diagnostics.Add($"Skipped unreadable AcroForm /AP /N stream: {ex.Message}");
                    continue;
                }

                var bbox = ReadBBox(reader, apStream.Dict, rw, rh);
                var bw = Math.Max(0.001, Math.Abs(bbox[2] - bbox[0]));
                var bh = Math.Max(0.001, Math.Abs(bbox[3] - bbox[1]));
                var sx = rw / bw;
                var sy = rh / bh;
                var ctmTuple = (A: sx, B: 0d, C: 0d, D: sy, E: rx - Math.Min(bbox[0], bbox[2]) * sx, F: ry - Math.Min(bbox[1], bbox[3]) * sy);
                if (apStream.Dict.TryGetValue("Matrix", out var matObj) && reader.Resolve(matObj) is PdfArray matArr && matArr.Items.Count == 6)
                {
                    var m = matArr.Items.Select(x => reader.Resolve(x) is PdfNumber xn ? xn.Value : 0d).ToArray();
                    ctmTuple = Mul((m[0], m[1], m[2], m[3], m[4], m[5]), ctmTuple);
                }
                var ctm = new AffineMatrix(ctmTuple.A, ctmTuple.B, ctmTuple.C, ctmTuple.D, ctmTuple.E, ctmTuple.F);
                var apRes = apStream.Dict.TryGetValue("Resources", out var resObj) ? reader.Resolve(resObj) as PdfDict : null;
                var apFonts = apRes is not null && apRes.TryGetValue("Font", out var fo) ? reader.Resolve(fo) as PdfDict : pageFonts;

                PdfGraphicsExtractor.ExtractSubStream(
                    reader, apBytes, apRes, ctm, pageWidthPt, pageHeightPt, textLimits,
                    allowClipOperators, allowSoftMaskAndBlendDegradation, diagnostics, paths, images, formDepth: 1);
                PdfTextExtractor.LayoutStream(
                    reader, apBytes, apFonts, textLimits, ctmTuple,
                    allowGraphicsOperators: true, allowClipOperators, runs,
                    paths, images, pageWidthPt, pageHeightPt, diagnostics);

                diagnostics.Add("Flattened AcroForm widget via /AP /N appearance stream.");
                continue;
            }

            // Path B: synthesize clean fallback appearance for fields without /AP /N
            var ft = ResolveInherited(reader, annot, "FT") as PdfName;
            if (ft is null) continue;
            var ff = ResolveInherited(reader, annot, "Ff") is PdfNumber ffNum ? (int)ffNum.Value : 0;

            if (ft.Value is "Tx" or "Ch")
            {
                var vObj = ResolveInherited(reader, annot, "V");
                var text = DecodePdfTextString(vObj);
                if (string.IsNullOrEmpty(text)) continue;

                var daObj = ResolveInherited(reader, annot, "DA");
                var daStr = daObj is PdfString ds ? Encoding.ASCII.GetString(ds.Bytes) : "";
                var fontSize = ParseFontSizeFromDa(daStr) ?? Math.Clamp(rh * 0.65, 6.0, 12.0);
                var tx = Math.Clamp(rx + 2.0, 0, Math.Max(0, pageWidthPt - 1));
                var ty = Math.Clamp(ry + (rh - fontSize) / 2.0 + fontSize * 0.15, 0, Math.Max(0, pageHeightPt - 1));
                runs.Add(new PdfTextExtractor.PdfTextRun(text, tx, ty, fontSize));
                diagnostics.Add("Synthesized fallback text for AcroForm field without /AP.");
            }
            else if (ft.Value == "Btn")
            {
                paths.Add(BuildRectPath(rx, ry, rw, rh, pageHeightPt, stroke: true, fill: false, new RgbColor(64, 64, 64), new RgbColor(255, 255, 255), 0.75));
                var selected = IsButtonSelected(reader, annot);
                if (selected)
                {
                    if ((ff & FieldFlagRadio) != 0)
                    {
                        var pad = Math.Min(rw, rh) * 0.25;
                        paths.Add(BuildRectPath(rx + pad, ry + pad, Math.Max(0.5, rw - pad * 2), Math.Max(0.5, rh - pad * 2), pageHeightPt, stroke: false, fill: true, new RgbColor(0, 0, 0), new RgbColor(0, 0, 0), 0.5));
                    }
                    else
                    {
                        paths.Add(BuildCheckmarkPath(rx, ry, rw, rh, pageHeightPt));
                    }
                }
                diagnostics.Add("Synthesized fallback button appearance for AcroForm /Btn field.");
            }
        }
    }

    private static PdfStream? ResolveNormalAppearance(PdfReader reader, PdfDict annot)
    {
        if (!annot.TryGetValue("AP", out var apObj) || reader.Resolve(apObj) is not PdfDict apDict)
            return null;
        if (!apDict.TryGetValue("N", out var nObj)) return null;
        var resolved = reader.Resolve(nObj);
        if (resolved is PdfStream directStream) return directStream;
        if (resolved is PdfDict stateDict)
        {
            var asName = annot.TryGetValue("AS", out var asObj) && reader.Resolve(asObj) is PdfName an ? an.Value : null;
            if (asName is not null && stateDict.TryGetValue(asName, out var sRef) && reader.Resolve(sRef) is PdfStream sStm)
                return sStm;
            var vName = ResolveInherited(reader, annot, "V") is PdfName vn ? vn.Value : null;
            if (vName is not null && stateDict.TryGetValue(vName, out var vRef) && reader.Resolve(vRef) is PdfStream vStm)
                return vStm;
            foreach (var kv in stateDict)
            {
                if (kv.Key != "Off" && reader.Resolve(kv.Value) is PdfStream fallbackStm)
                    return fallbackStm;
            }
        }
        return null;
    }

    private static IPdfObject? ResolveInherited(PdfReader reader, PdfDict dict, string key)
    {
        var cur = dict;
        for (var depth = 0; depth < MaxParentDepth; depth++)
        {
            if (cur.TryGetValue(key, out var val)) return reader.Resolve(val);
            if (!cur.TryGetValue("Parent", out var parentObj) || reader.Resolve(parentObj) is not PdfDict parent)
                break;
            cur = parent;
        }
        return null;
    }

    private static bool IsButtonSelected(PdfReader reader, PdfDict annot)
    {
        var asObj = annot.TryGetValue("AS", out var ao) ? reader.Resolve(ao) : null;
        if (asObj is PdfName asName)
            return !string.Equals(asName.Value, "Off", StringComparison.OrdinalIgnoreCase);
        var vObj = ResolveInherited(reader, annot, "V");
        if (vObj is PdfName vName)
            return !string.Equals(vName.Value, "Off", StringComparison.OrdinalIgnoreCase);
        return false;
    }

    private static bool TryReadRect(PdfReader reader, PdfDict annot, out double x, out double y, out double w, out double h)
    {
        x = y = w = h = 0;
        if (!annot.TryGetValue("Rect", out var rObj) || reader.Resolve(rObj) is not PdfArray arr || arr.Items.Count != 4)
            return false;
        var nums = new double[4];
        for (var i = 0; i < 4; i++)
        {
            if (reader.Resolve(arr.Items[i]) is not PdfNumber n) return false;
            nums[i] = n.Value;
        }
        x = Math.Min(nums[0], nums[2]);
        y = Math.Min(nums[1], nums[3]);
        w = Math.Abs(nums[2] - nums[0]);
        h = Math.Abs(nums[3] - nums[1]);
        return w > 0.01 && h > 0.01;
    }

    private static double[] ReadBBox(PdfReader reader, PdfDict dict, double fallbackW, double fallbackH)
    {
        if (dict.TryGetValue("BBox", out var bbObj) && reader.Resolve(bbObj) is PdfArray arr && arr.Items.Count == 4)
        {
            var res = new double[4];
            var ok = true;
            for (var i = 0; i < 4; i++)
            {
                if (reader.Resolve(arr.Items[i]) is PdfNumber n) res[i] = n.Value;
                else { ok = false; break; }
            }
            if (ok) return res;
        }
        return [0, 0, fallbackW, fallbackH];
    }

    private static string DecodePdfTextString(IPdfObject? obj)
    {
        if (obj is PdfName n) return n.Value;
        if (obj is not PdfString s || s.Bytes.Length == 0) return "";
        if (s.Bytes.Length >= 2 && s.Bytes[0] == 0xFE && s.Bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode.GetString(s.Bytes, 2, s.Bytes.Length - 2);
        return Encoding.Latin1.GetString(s.Bytes);
    }

    private static double? ParseFontSizeFromDa(string da)
    {
        var m = Regex.Match(da, @"/\S+\s+([\d.]+)\s+Tf");
        if (m.Success && double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sz) && sz > 0)
            return sz;
        return null;
    }

    private static ExtractedPdfPath BuildRectPath(double xPt, double yPt, double wPt, double hPt, double pageHeightPt, bool stroke, bool fill, RgbColor strokeColor, RgbColor fillColor, double lineWidthPt)
    {
        var x = Math.Max(0, xPt * PointsToMm);
        var y = Math.Max(0, (pageHeightPt - (yPt + hPt)) * PointsToMm);
        var w = Math.Max(0.1, wPt * PointsToMm);
        var h = Math.Max(0.1, hPt * PointsToMm);
        var box = new Box(x, y, w, h);
        var path = new PathData(
        [
            new PathCommand("M", 0, 0),
            new PathCommand("L", w, 0),
            new PathCommand("L", w, h),
            new PathCommand("L", 0, h),
            new PathCommand("C")
        ]);
        return new ExtractedPdfPath(path, box, stroke, fill, false, strokeColor, fillColor, Math.Max(0.05, lineWidthPt * PointsToMm));
    }

    private static ExtractedPdfPath BuildCheckmarkPath(double xPt, double yPt, double wPt, double hPt, double pageHeightPt)
    {
        var x = Math.Max(0, xPt * PointsToMm);
        var y = Math.Max(0, (pageHeightPt - (yPt + hPt)) * PointsToMm);
        var w = Math.Max(0.5, wPt * PointsToMm);
        var h = Math.Max(0.5, hPt * PointsToMm);
        var box = new Box(x, y, w, h);
        var path = new PathData(
        [
            new PathCommand("M", w * 0.2, h * 0.55),
            new PathCommand("L", w * 0.42, h * 0.78),
            new PathCommand("L", w * 0.82, h * 0.22)
        ]);
        return new ExtractedPdfPath(path, box, true, false, false, new RgbColor(0, 0, 0), new RgbColor(0, 0, 0), Math.Max(0.15, Math.Min(w, h) * 0.12));
    }

    private static (double A, double B, double C, double D, double E, double F) Mul(
        (double A, double B, double C, double D, double E, double F) m,
        (double A, double B, double C, double D, double E, double F) c)
        => (m.A * c.A + m.B * c.C, m.A * c.B + m.B * c.D, m.C * c.A + m.D * c.C, m.C * c.B + m.D * c.D, m.E * c.A + m.F * c.C + m.E, m.E * c.B + m.F * c.D + m.F);
}
