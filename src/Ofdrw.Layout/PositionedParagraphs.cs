using System.Text;
using System.Numerics;
using Ofdrw.Core;

namespace Ofdrw.Layout;

public sealed record FlowPositionedTrace(int Page,int Block,Box Content,int Lines);

public sealed partial class FlowDocument
{
    private sealed record PositionedParagraph(string Text,RichSpan[]? Spans,ParagraphStyle Style,Box Content):Block;
    private static decimal PositionedNumber(double value)
    {
        var number=BoxNumber(value);
        if(number.ToString("0.############################",System.Globalization.CultureInfo.InvariantCulture)!=OfdXml.Number(value))
            throw new NotSupportedException("Positioned wire numbers must be represented exactly in the decimal enclosure domain; tiny/lossy values refuse.");
        return number;
    }
    // All admitted decimal spellings have scale<=28. A fixed-scale integer keeps
    // sums/products exact, including tiny terms next to a page-edge coordinate.
    private static readonly BigInteger PositionScale=BigInteger.Pow(10,28);
    private static BigInteger PositionFixed(decimal value)
    {
        var bits=decimal.GetBits(value);var coefficient=(BigInteger)(uint)bits[0]+((BigInteger)(uint)bits[1]<<32)+((BigInteger)(uint)bits[2]<<64);
        if(bits[3]<0)coefficient=-coefficient;
        return coefficient*BigInteger.Pow(10,28-((bits[3]>>16)&255));
    }
    private static decimal PositionAdd(decimal a,decimal b)
    {
        var result=a+b;
        if(PositionFixed(result)!=PositionFixed(a)+PositionFixed(b))throw new NotSupportedException("Positioned planning sum loses decimal precision.");
        return result;
    }
    private static double PositionOutput(decimal number)
    {
        var result=(double)number;
        if(PositionFixed(PositionedNumber(result))!=PositionFixed(number))throw new NotSupportedException("Positioned planned coordinate cannot retain its exact wire spelling.");
        return result;
    }
    private Box PositionedBox(ParagraphStyle style,Box content)
    {
        Style(style);content.Validate();
        foreach(var value in new[]{content.X,content.Y,content.Width,content.Height,style.FirstLineIndent})
            if((double)PositionedNumber(value)!=value)throw new NotSupportedException("Positioned frame/indent cannot round-trip through the decimal planning domain.");
        if(!style.KeepTogether||style.Before!=0||style.After!=0||style.OrphanLines!=1||style.WidowLines!=1)
            throw new NotSupportedException("Positioned paragraphs require KeepTogether, zero Before/After and default orphan/widow controls; no pagination or margins are silently ignored.");
        if(content.X<0||content.Y<0||content.Width<.001||content.Height<.001||
            PositionFixed(PositionedNumber(content.X))+PositionFixed(PositionedNumber(content.Width))>PositionFixed(PositionedNumber(page.Width))||
            PositionFixed(PositionedNumber(content.Y))+PositionFixed(PositionedNumber(content.Height))>PositionFixed(PositionedNumber(page.Height)))
            throw new NotSupportedException("Positioned content rectangle must be positive and fully inside the physical page; no implicit clipping.");
        return content;
    }
    /// <summary>Measured Latin/Han text in an absolute page-mm content rectangle on
    /// the current page (or a new initial/explicit-break page). Does not advance body
    /// flow. Entire text must fit; no truncation, scaling, wrapping to another page,
    /// border/padding/rotation or implicit overlay of an existing external document.</summary>
    public FlowDocument AddPositionedParagraph(string text,ParagraphStyle style,Box content)
    {
        var frame=PositionedBox(style,content);ArgumentNullException.ThrowIfNull(text);
        if(blocks.Count>=limits.MaxBlocks||text.Length>2L*limits.MaxScalars-textUnits)throw new InvalidDataException("Positioned paragraph block/text bound exceeded.");
        Add(new PositionedParagraph(text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n'),null,style,frame));textUnits+=text.Length;return this;
    }
    /// <summary>Same fixed content box for immutable styled spans, sharing existing
    /// baseline, integrity, placeholder and explicit-font rules. Underline paths and
    /// their complete stroke/clip bounds must fit this exact serialized frame.</summary>
    public FlowDocument AddPositionedRichParagraph(IReadOnlyList<FlowSpan> spans,ParagraphStyle style,Box content)
    {
        var frame=PositionedBox(style,content);ArgumentNullException.ThrowIfNull(spans);
        if(blocks.Count>=limits.MaxBlocks)throw new InvalidDataException("Positioned paragraph block bound exceeded.");
        var nextText=textUnits;var nextSpans=spanCount;var copied=SnapshotSpans(spans,style,ref nextText,ref nextSpans);
        Add(new PositionedParagraph("",copied,style,frame));textUnits=nextText;spanCount=nextSpans;return this;
    }
    private sealed partial class Engine
    {
        private readonly List<FlowPositionedTrace> positioned=[];
        private void ValidatePositionedLine(Line line,ParagraphStyle style,Box boundary,Box frame)
        {
            var room=boundary.Width;
            var offset=style.Alignment switch{FlowAlignment.Center=>(room-line.Width)/2,FlowAlignment.Right=>room-line.Width,_=>0};
            var width=PositionedNumber(room);var baseline=PositionedNumber(line.Baseline);var height=PositionedNumber(line.Height);
            if(baseline<0||baseline>height)throw new NotSupportedException("Positioned serialized baseline exceeds its line box.");
            void Run(string text,int fontIndex,double size,double origin,IReadOnlyList<double>? advances,IReadOnlyList<ushort>? selected=null)
            {
                var font=owner.fonts[fontIndex-1].Metrics;var sizeFixed=PositionFixed(PositionedNumber(size));var units=font.UnitsPerEm;var pen=PositionedNumber(origin);
                Charge(text.Length);var runes=text.EnumerateRunes().ToArray();
                for(var i=0;i<(selected?.Count??runes.Length);i++)
                {
                    Charge(16);var id=selected?[i]??font.GetGlyphId(runes[i].Value);var b=bounds[(fontIndex,id)];
                    // Boundary, TextCode anchor, DeltaX and Size are serialized separately.
                    // Use those spellings plus original unscaled outline control hulls;
                    // do not merely recheck the float FlowLine trace's combined sums.
                    var penFixed=PositionFixed(pen)*units*PositionScale;var baselineFixed=PositionFixed(baseline)*units*PositionScale;
                    if(penFixed+PositionFixed(PositionedNumber(b.MinX))*sizeFixed<0||
                        penFixed+PositionFixed(PositionedNumber(b.MaxX))*sizeFixed>PositionFixed(width)*units*PositionScale||
                        baselineFixed-PositionFixed(PositionedNumber(b.Up))*sizeFixed<0||
                        baselineFixed+PositionFixed(PositionedNumber(b.Down))*sizeFixed>PositionFixed(height)*units*PositionScale)
                        throw new NotSupportedException("Positioned glyph control hull exceeds its serialized line boundary.");
                    // Only output-glyph prefix deltas are used after a variation map.
                    // No final advance/caret is emitted;
                    // testing an invented last delta would reject valid right alignment.
                    if(i+1<(selected?.Count??runes.Length))
                    {
                        var advance=advances!=null?advances[i]:font.GetGlyphMetrics(id).AdvanceWidth/(double)font.UnitsPerEm*size;
                        pen=PositionAdd(pen,PositionedNumber(advance));
                        if(pen>width)throw new NotSupportedException("Positioned serialized text advances exceed the content width.");
                    }
                }
            }
            if(line.Runs is{}runs)
            {
                foreach(var run in runs)if(run.Style.PlaceholderWidth==null)
                    Run(run.Text,run.Style.Font,run.Style.Size,offset+line.Shift+run.Offset,run.Advances,run.GlyphIds);
            }
            else Run(line.Text,style.Font,style.Size,offset+line.Shift,null);
            if(line.Runs is{}decorated)
                foreach(var run in decorated)if(run.Style.Underline!=null&&run.Width>0)
                {Charge(16);_=UnderlineGeometry(run,line,boundary,UnderlineStart(run,boundary,offset+line.Shift,frame),frame);}
        }
        private void DrawPositionedParagraph(PositionedParagraph paragraph,int block)
        {
            var frame=paragraph.Content;var style=paragraph.Style;
            var lines=paragraph.Spans is{}spans?WrapRich(new(spans,style),frame.Width):Wrap(paragraph.Text,style,frame.Width,true);
            decimal height=0;
            for(var n=0;n<lines.Count;n++)
            {
                Charge(16);height=PositionAdd(height,PositionedNumber(lines[n].Height));
                var room=PositionAdd(PositionedNumber(frame.Width),-PositionedNumber(n==0?style.FirstLineIndent:0));
                if(room<=0||PositionedNumber(lines[n].Width)>room)throw new NotSupportedException("Positioned line exceeds its exact serialized content width.");
            }
            if(height>PositionedNumber(frame.Height))throw new NotSupportedException("Whole positioned paragraph exceeds its content height; no text is discarded.");
            var plans=new List<(Line Line,double X,double Top,double Room)>();var top=PositionedNumber(frame.Y);
            for(var n=0;n<lines.Count;n++)
            {
                var indent=n==0?style.FirstLineIndent:0;
                var x=PositionOutput(PositionAdd(PositionedNumber(frame.X),PositionedNumber(indent)));var room=PositionOutput(PositionAdd(PositionedNumber(frame.Width),-PositionedNumber(indent)));var yy=PositionOutput(top);
                if(PositionedNumber(x)<PositionedNumber(frame.X)||PositionFixed(PositionedNumber(x))+PositionFixed(PositionedNumber(room))>PositionFixed(PositionedNumber(frame.X))+PositionFixed(PositionedNumber(frame.Width))||
                    PositionedNumber(yy)<PositionedNumber(frame.Y)||PositionFixed(PositionedNumber(yy))+PositionFixed(PositionedNumber(lines[n].Height))>PositionFixed(PositionedNumber(frame.Y))+PositionFixed(PositionedNumber(frame.Height)))
                    throw new NotSupportedException("Positioned serialized line box exceeds its exact content rectangle.");
                ValidatePositionedLine(lines[n],style,new(x,yy,room,lines[n].Height),frame);plans.Add((lines[n],x,yy,room));
                top=PositionAdd(top,PositionedNumber(lines[n].Height));
            }
            if(pages==0||pageBreakPending)NewPage();
            foreach(var plan in plans)DrawLine(plan.Line,style,plan.X,plan.Top,plan.Room,block,decorationFrame:frame);
            positioned.Add(new(pages,block,frame,lines.Count));
            // Deliberately leave body y unchanged; block order controls paint order.
        }
    }
}
