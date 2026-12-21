using System.Globalization;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Writer;

namespace Ofdrw.Layout;

/// <summary>Horizontal side for floating blocks inside <see cref="FlowDocument"/>.</summary>
public enum FlowFloatSide { Left, Right }

/// <summary>Trace record describing a placed floating image or box.</summary>
public sealed record FlowFloatTrace(int Page, int Block, FlowFloatSide Side, Box Outer);

/// <summary>Trace record describing a recorded anchor key and its resolved 1-based page number.</summary>
public sealed record FlowAnchorTrace(string Key, int Page, double Y);

public sealed partial class FlowDocument
{
    private sealed record SetColumnsBlock(int Count, double GapMm) : Block;
    private sealed record ColumnBreakBlock : Block;
    private sealed record FloatImageBlock(byte[] Bytes, string Format, int PixelsX, int PixelsY, FlowFloatSide Side, double WidthMm, double GapMm) : Block;
    private sealed record FloatBoxBlock(string Text, ParagraphStyle Style, BoxStyle Box, FlowFloatSide Side, double GapMm) : Block;
    private sealed record ClearFloatsBlock : Block;
    private sealed record AnchorBlock(string Key) : Block;
    private sealed record DeferredParagraphBlock(Func<IReadOnlyDictionary<string, int>, int, string> Formatter, ParagraphStyle Style, int ReservedLines) : Block;
    private sealed record HorizontalRuleBlock(double ThicknessMm, double BeforeMm, double AfterMm, Rgba Color) : Block;

    /// <summary>Switches subsequent paragraphs between single-column and multi-column flow (1..8 columns).</summary>
    public FlowDocument SetColumns(int columnCount, double columnGapMm = 6)
    {
        if (columnCount is < 1 or > 8)
            throw new ArgumentOutOfRangeException(nameof(columnCount), "Column count must be 1..8.");
        if (!double.IsFinite(columnGapMm) || columnGapMm < 0)
            throw new ArgumentOutOfRangeException(nameof(columnGapMm), "Column gap must be nonnegative and finite.");
        var totalGap = columnGapMm * (columnCount - 1);
        var bodyWidth = page.Width - page.Left - page.Right;
        if (totalGap >= bodyWidth)
            throw new ArgumentException("Column gaps leave no positive column width.", nameof(columnGapMm));
        Add(new SetColumnsBlock(columnCount, columnGapMm));
        return this;
    }

    /// <summary>Forces flow to advance to the next column (or the next page when already in the final column).</summary>
    public FlowDocument AddColumnBreak()
    {
        Add(new ColumnBreakBlock());
        return this;
    }

    /// <summary>Adds a left- or right-floating image; subsequent plain paragraphs wrap in the remaining width.</summary>
    public FlowDocument AddFloatingImage(ReadOnlySpan<byte> encoded, FlowFloatSide side, double widthMm, double gapMm = 3)
    {
        if (!Enum.IsDefined(side)) throw new ArgumentException("Invalid float side.", nameof(side));
        if (!double.IsFinite(widthMm) || widthMm <= 0 || !double.IsFinite(gapMm) || gapMm < 0)
            throw new ArgumentException("Invalid float image dimensions.");
        if (imageCount >= limits.MaxImages || blocks.Count >= limits.MaxBlocks)
            throw new InvalidDataException("Flow image/block count limit exceeded.");
        if (encoded.Length > 32 * 1024 * 1024 || encoded.Length > limits.MaxBinaryBytes - binaryBytes)
            throw new InvalidDataException("Flow image byte budget exceeded.");
        int x, y; string format;
        if (encoded.StartsWith(new byte[] { 255, 216 })) { var d = Ofdrw.Imaging.JpegDecoder.Decode(encoded, new(MaxPixels: 4 * 1024 * 1024)); x = d.Width; y = d.Height; format = "JPEG"; }
        else if (encoded.StartsWith("BM"u8)) { var d = Ofdrw.Imaging.BmpDecoder.Decode(encoded); x = d.Width; y = d.Height; format = "BMP"; }
        else if (encoded.StartsWith("GIF87a"u8) || encoded.StartsWith("GIF89a"u8)) { var d = Ofdrw.Imaging.GifDecoder.Decode(encoded); x = d.Width; y = d.Height; format = "GIF"; }
        else if (encoded.StartsWith("II"u8) || encoded.StartsWith("MM"u8)) { var d = Ofdrw.Imaging.TiffDecoder.Decode(encoded); x = d.Width; y = d.Height; format = "TIFF"; }
        else { var d = PngImage.Decode(encoded); x = d.Width; y = d.Height; format = "PNG"; }
        if ((long)x * y > 8 * 1024 * 1024 - imagePixels)
            throw new InvalidDataException("Flow decoded-image pixel budget exceeded.");
        Add(new FloatImageBlock(encoded.ToArray(), format, x, y, side, widthMm, gapMm));
        binaryBytes += encoded.Length;
        imagePixels += (long)x * y;
        imageCount++;
        return this;
    }

    /// <summary>Adds a left- or right-floating boxed text block; subsequent plain paragraphs wrap around it.</summary>
    public FlowDocument AddFloatingBox(string text, ParagraphStyle style, FlowParagraphBox box, FlowFloatSide side, double gapMm = 3)
    {
        if (!Enum.IsDefined(side)) throw new ArgumentException("Invalid float side.", nameof(side));
        if (!double.IsFinite(gapMm) || gapMm < 0) throw new ArgumentException("Invalid float gap.", nameof(gapMm));
        Style(style);
        var frozen = SnapshotBox(box with { MarginLeft = 0, MarginRight = 0 }, style with { KeepTogether = true });
        ArgumentNullException.ThrowIfNull(text);
        if (blocks.Count >= limits.MaxBlocks || text.Length > 2L * limits.MaxScalars - textUnits)
            throw new InvalidDataException("Flow float box block/text budget exceeded.");
        Add(new FloatBoxBlock(text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'), style with { KeepTogether = true }, frozen, side, gapMm));
        textUnits += text.Length;
        return this;
    }

    /// <summary>Advances vertical cursor past all active floats on the current page.</summary>
    public FlowDocument ClearFloats()
    {
        Add(new ClearFloatsBlock());
        return this;
    }

    /// <summary>Records a named anchor bound to the current 1-based page number for two-pass backfill.</summary>
    public FlowDocument AddAnchor(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.Length > 128) throw new ArgumentException("Anchor key exceeds 128 chars.", nameof(key));
        Add(new AnchorBlock(key));
        return this;
    }

    /// <summary>
    /// Reserves space for a paragraph whose text is resolved after full pagination using recorded anchors
    /// and total page count (enabling dynamic TOC page numbers and "Page X of Y" cross-block backfill).
    /// </summary>
    public FlowDocument AddDeferredParagraph(Func<IReadOnlyDictionary<string, int>, int, string> formatter, ParagraphStyle style, int reservedLines = 1)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        Style(style);
        if (reservedLines is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(reservedLines), "Reserved lines must be 1..32.");
        Add(new DeferredParagraphBlock(formatter, style, reservedLines));
        return this;
    }

    /// <summary>Adds a thin horizontal rule across the active column width.</summary>
    public FlowDocument AddHorizontalRule(double thicknessMm = 0.3, double beforeMm = 2, double afterMm = 2, Rgba? color = null)
    {
        if (!double.IsFinite(thicknessMm) || thicknessMm is <= 0 or > 20 ||
            !double.IsFinite(beforeMm) || beforeMm < 0 ||
            !double.IsFinite(afterMm) || afterMm < 0)
            throw new ArgumentException("Invalid horizontal rule geometry.");
        Add(new HorizontalRuleBlock(thicknessMm, beforeMm, afterMm, color ?? new Rgba(180, 185, 192)));
        return this;
    }

    internal static PathData BuildRoundedRectPath(double x, double y, double w, double h, double r)
    {
        if (r <= 1e-6)
            return new PathData([new("M", x, y), new("L", x + w, y), new("L", x + w, y + h), new("L", x, y + h), new("C")]);
        r = Math.Min(r, Math.Min(w, h) / 2);
        const double k = 0.552284749831;
        var c = r * k;
        var rgt = x + w;
        var bot = y + h;
        return new PathData([
            new("M", x + r, y),
            new("L", rgt - r, y),
            new("B", rgt - r + c, y, rgt, y + r - c, rgt, y + r),
            new("L", rgt, bot - r),
            new("B", rgt, bot - r + c, rgt - r + c, bot, rgt - r, bot),
            new("L", x + r, bot),
            new("B", x + r - c, bot, x, bot - r + c, x, bot - r),
            new("L", x, y + r),
            new("B", x, y + r - c, x + r - c, y, x + r, y),
            new("C")
        ]);
    }

    private sealed partial class Engine
    {
        private int columnCount = 1;
        private double columnGap;
        private int columnIndex;
        private double columnTopY;
        private readonly List<(FlowFloatSide Side, double OuterLeft, double OuterRight, double Bottom, double Gap)> activeFloats = [];
        private readonly List<FlowFloatTrace> floatTraces = [];
        private readonly Dictionary<string, int> anchorPages = new(StringComparer.Ordinal);
        private readonly List<FlowAnchorTrace> anchorTraces = [];
        private readonly List<(FixedPageBuilder Template, int Page, int Block, double X, double Top, double Room, double Height, ParagraphStyle Style, Func<IReadOnlyDictionary<string, int>, int, string> Formatter)> deferredHolders = [];

        private double ActiveWidth => columnCount == 1 ? width : (width - columnGap * (columnCount - 1)) / columnCount;
        private double ActiveLeft => columnCount == 1 ? owner.page.Left : owner.page.Left + columnIndex * (ActiveWidth + columnGap);

        private void ResetPageFlowState()
        {
            columnIndex = 0;
            columnTopY = owner.page.Top;
            activeFloats.Clear();
        }

        private void ApplyColumns(SetColumnsBlock cols)
        {
            if (pages == 0)
            {
                columnCount = cols.Count;
                columnGap = cols.GapMm;
                NewPage();
                return;
            }
            if (cols.Count == columnCount && Math.Abs(cols.GapMm - columnGap) < 1e-9) return;
            ClearActiveFloats();
            columnCount = cols.Count;
            columnGap = cols.GapMm;
            columnIndex = 0;
            columnTopY = y;
        }

        private void AdvanceColumnOrPage()
        {
            if (columnCount > 1 && pages > 0 && !pageBreakPending && columnIndex + 1 < columnCount)
            {
                columnIndex++;
                y = columnTopY;
                activeFloats.Clear();
                return;
            }
            NewPage();
        }

        private void ClearActiveFloats()
        {
            if (activeFloats.Count == 0) return;
            var maxBottom = y;
            foreach (var f in activeFloats)
                if (f.Bottom > maxBottom) maxBottom = f.Bottom;
            activeFloats.Clear();
            y = Math.Min(bottom, maxBottom);
        }

        private void PruneExpiredFloats()
        {
            for (var i = activeFloats.Count - 1; i >= 0; i--)
                if (y >= activeFloats[i].Bottom - 1e-9) activeFloats.RemoveAt(i);
        }

        private (double Left, double Right) CurrentFloatBounds(double lineTop, double lineHeight)
        {
            var left = owner.page.Left;
            var right = owner.page.Left + width;
            foreach (var f in activeFloats)
            {
                if (lineTop < f.Bottom - 1e-9 && lineTop + lineHeight > -1e-9)
                {
                    if (f.Side == FlowFloatSide.Left) left = Math.Max(left, f.OuterRight + f.Gap);
                    else right = Math.Min(right, f.OuterLeft - f.Gap);
                }
            }
            return (left, right);
        }

        private void DrawFloatingImage(FloatImageBlock img, int block)
        {
            var w = Math.Min(ActiveWidth * 0.85, img.WidthMm);
            var h = w * img.PixelsY / img.PixelsX;
            if (h > height) { w *= height / h; h = height; }
            Ensure(h);
            var colLeft = ActiveLeft;
            var colW = ActiveWidth;
            var x = img.Side == FlowFloatSide.Left ? colLeft : colLeft + colW - w;
            EmittedImage(img.PixelsX, img.PixelsY);
            var id = writer.AddEncodedImage(img.Bytes, img.Format);
            var box = new Box(x, y, w, h);
            current.AddImage(id, box);
            activeFloats.Add((img.Side, x, x + w, y + h, img.GapMm));
            floatTraces.Add(new(pages, block, img.Side, box));
        }

        private void DrawFloatingBox(FloatBoxBlock fbox, int block)
        {
            var style = fbox.Style;
            var b = fbox.Box;
            var p = b.Padding;
            var lines = Wrap(fbox.Text, style, b.Width, true);
            var contentH = lines.Sum(l => l.Height);
            var outerW = b.Width + p.Left + p.Right + 2 * b.BorderWidth;
            var outerH = contentH + p.Top + p.Bottom + 2 * b.BorderWidth;
            if (outerW > ActiveWidth) throw new NotSupportedException("Floating box width exceeds active column width.");
            Ensure(outerH);
            var colLeft = ActiveLeft;
            var x = fbox.Side == FlowFloatSide.Left ? colLeft : colLeft + ActiveWidth - outerW;
            var outer = new Box(x, y, outerW, outerH);
            var padding = new Box(x + b.BorderWidth, y + b.BorderWidth, outerW - 2 * b.BorderWidth, outerH - 2 * b.BorderWidth);
            var content = new Box(padding.X + p.Left, padding.Y + p.Top, b.Width, contentH);
            if (b.Background is { } bg)
            {
                var fp = BuildRoundedRectPath(0, 0, padding.Width, padding.Height, Math.Max(0, b.BorderRadius - b.BorderWidth / 2));
                current.AddPath(fp, padding, stroke: false, fill: true, style: new(FillColor: new OfdColor([bg.Red, bg.Green, bg.Blue])));
            }
            if (b.BorderWidth > 0)
            {
                var half = b.BorderWidth / 2;
                var bp = BuildRoundedRectPath(half, half, outerW - b.BorderWidth, outerH - b.BorderWidth, b.BorderRadius);
                var bc = b.BorderColor ?? new Rgba(0, 0, 0);
                current.AddPath(bp, outer, stroke: true, fill: false, style: new(LineWidth: b.BorderWidth, StrokeColor: new OfdColor([bc.Red, bc.Green, bc.Blue])));
            }
            var yy = content.Y;
            for (var i = 0; i < lines.Count; i++)
            {
                var indent = i == 0 ? style.FirstLineIndent : 0;
                DrawLine(lines[i], style, content.X + indent, yy, content.Width - indent, block);
                yy += lines[i].Height;
            }
            activeFloats.Add((fbox.Side, x, x + outerW, y + outerH, fbox.GapMm));
            floatTraces.Add(new(pages, block, fbox.Side, outer));
        }

        private void DrawParagraphAroundFloats(Paragraph paragraph, int block)
        {
            var style = paragraph.Style;
            var font = owner.fonts[style.Font - 1].Metrics;
            var lineH = Math.Max(style.Size * style.LineSpacing, (Math.Max(0d, font.Ascender) + Math.Max(0d, -font.Descender) + Math.Max(0d, font.LineGap)) * (style.Size / font.UnitsPerEm));
            Ensure(style.Before + lineH);
            y += style.Before;
            var remaining = paragraph.Text;
            var firstLine = true;
            var guard = 0;
            while (remaining.Length > 0)
            {
                if (++guard > owner.limits.MaxLines) throw new InvalidDataException("Float wrapping exceeded line budget.");
                PruneExpiredFloats();
                if (y + lineH > bottom + 1e-9) { NewPage(); }
                var (left, right) = CurrentFloatBounds(y, lineH);
                var avail = right - left - style.LeftIndent - style.RightIndent;
                if (avail < style.Size)
                {
                    // Jump below the nearest ending float if gap is too narrow.
                    var nextBottom = activeFloats.Min(f => f.Bottom);
                    y = Math.Max(y + 0.1, nextBottom);
                    PruneExpiredFloats();
                    continue;
                }
                var indent = firstLine ? style.FirstLineIndent : 0;
                var lineRoom = avail - indent;
                var wrapped = Wrap(remaining, style with { FirstLineIndent = 0 }, lineRoom, false);
                var line = wrapped[0];
                DrawLine(line, style, left + style.LeftIndent + indent, y, lineRoom, block);
                y += line.Height;
                var consumed = line.Start + line.Length;
                if (line.HardBreak && consumed < remaining.Length && remaining[consumed] == '\n') consumed++;
                remaining = consumed >= remaining.Length ? "" : remaining[consumed..].TrimStart(' ');
                firstLine = false;
            }
            y = Math.Min(bottom, y + style.After);
        }

        private void RecordAnchor(AnchorBlock anchor)
        {
            if (pages == 0 || pageBreakPending) NewPage();
            anchorPages[anchor.Key] = pages;
            anchorTraces.Add(new(anchor.Key, pages, y));
        }

        private void DrawDeferredParagraph(DeferredParagraphBlock deferred, int block)
        {
            if (deferredHolders.Count >= 1000) throw new InvalidDataException("Deferred holder budget exceeded.");
            var style = deferred.Style;
            var font = owner.fonts[style.Font - 1].Metrics;
            var lineH = Math.Max(style.Size * style.LineSpacing, (Math.Max(0d, font.Ascender) + Math.Max(0d, -font.Descender) + Math.Max(0d, font.LineGap)) * (style.Size / font.UnitsPerEm));
            var reservedH = lineH * deferred.ReservedLines;
            Ensure(style.Before + reservedH);
            y += style.Before;
            var p = owner.page;
            var template = writer.AddTemplate($"FlowHolder-{deferredHolders.Count + 1}", new Box(0, 0, p.Width, p.Height), LayerType.Body);
            current.UseTemplate(template.Id, LayerType.Body);
            deferredHolders.Add((template, pages, block, ActiveLeft + style.LeftIndent, y, ActiveWidth - style.LeftIndent - style.RightIndent, reservedH, style, deferred.Formatter));
            y = Math.Min(bottom, y + reservedH + style.After);
        }

        private void FinishDeferredHolders()
        {
            if (deferredHolders.Count == 0) return;
            var body = current;
            var readOnlyAnchors = (IReadOnlyDictionary<string, int>)anchorPages;
            try
            {
                foreach (var slot in deferredHolders)
                {
                    var text = slot.Formatter(readOnlyAnchors, pages) ?? "";
                    var lines = Wrap(text, slot.Style, slot.Room, true);
                    current = slot.Template;
                    var yy = slot.Top;
                    for (var i = 0; i < lines.Count; i++)
                    {
                        var indent = i == 0 ? slot.Style.FirstLineIndent : 0;
                        DrawLine(lines[i], slot.Style, slot.X + indent, yy, slot.Room - indent, slot.Block, recordBody: true, pageNumber: slot.Page);
                        yy += lines[i].Height;
                    }
                }
            }
            finally { current = body; }
        }

        private void DrawHorizontalRule(HorizontalRuleBlock hr)
        {
            Ensure(hr.BeforeMm + hr.ThicknessMm);
            y += hr.BeforeMm;
            Rect(ActiveLeft, y, ActiveWidth, hr.ThicknessMm, new(hr.Color.Red, hr.Color.Green, hr.Color.Blue));
            y = Math.Min(bottom, y + hr.ThicknessMm + hr.AfterMm);
        }
    }
}
