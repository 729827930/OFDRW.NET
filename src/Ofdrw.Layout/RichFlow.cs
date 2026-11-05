using System.Text;
using System.Globalization;
using Ofdrw.Core;

namespace Ofdrw.Layout;

/// <summary>Inline text without general shaping. Null font/size/color inherits paragraph defaults.
/// LetterSpacing is nonnegative millimetres after each scalar, including the final scalar;
/// this follows the selected upstream Span/TxtGlyph advance convention.</summary>
public sealed record FlowSpan(string Text,int? Font=null,double? Size=null,Rgba? Color=null,double LetterSpacing=0)
{
    /// <summary>Explicit declared base+variation-selector clusters, indivisible inside this span.
    /// LetterSpacing applies once per output cluster, including the last. Sequences cannot cross
    /// style/span boundaries. No GSUB/GPOS, complex shaping or fallback. Default remains unshaped.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool UnicodeVariations {get;init;}
    /// <summary>Explicit non-rendering inline placeholder, finite0.001..5000mm. Text must be empty;
    /// LetterSpacing/Underline are refused. Atomic width participates in wrapping and
    /// alignment without adding source Unicode, output glyphs or text objects. The
    /// existing resolved font/size line metrics still apply. Null preserves ordinary text.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? PlaceholderWidth {get;init;}
    /// <summary>Keep each explicit hard-line fragment together. A fragment that cannot fit
    /// is refused, never omitted. Separate spans remain separate wrapping units.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Integrity {get;init;}
    /// <summary>Null disables decoration. Explicit immutable geometry, no inherited flag.</summary>
    public FlowUnderline? Underline {get;init;}
}
/// <summary>Span underline: baseline-relative millimetres. Width0 selects fontSize*0.05.
/// Explicit Width must be0.001..100mm; Offset is bounded-100..100mm.
/// Defaults follow pinned Span/ParagraphRender, not Cell's different underline heuristic.</summary>
public sealed record FlowUnderline(double Offset=1.2,double Width=0);

public sealed partial class FlowDocument
{
    private sealed record SpanStyle(int Font,double Size,Rgba? Color,double Spacing,FlowUnderline? Underline,bool Integrity,double? PlaceholderWidth,bool UnicodeVariations);
    private sealed record RichSpan(string Text,SpanStyle Style);
    private sealed record RichParagraph(RichSpan[] Spans,ParagraphStyle Style):Block;
    private sealed record RichRun(string Text,SpanStyle Style,double Offset,double Width,IReadOnlyList<double> Advances)
    {
        internal VariationLine? Variation {get;init;}
        internal IReadOnlyList<ushort>? GlyphIds {get;init;}
    }
    private int spanCount;

    /// <summary>One paragraph across all spans: wrapping/punctuation and shared baselines cross
    /// style boundaries. Explicit fonts only; no silent fallback, synthesized weight/italic or shaping.</summary>
    public FlowDocument AddRichParagraph(IReadOnlyList<FlowSpan> spans,ParagraphStyle style)
    {
        Style(style);ArgumentNullException.ThrowIfNull(spans);
        if(blocks.Count>=limits.MaxBlocks)throw new InvalidDataException("Flow block/span budget exceeded.");
        var nextText=textUnits;var nextSpans=spanCount;var copied=SnapshotSpans(spans,style,ref nextText,ref nextSpans);
        Add(new RichParagraph(copied,style));textUnits=nextText;spanCount=nextSpans;return this;
    }
    private RichSpan[] SnapshotSpans(IReadOnlyList<FlowSpan> spans,ParagraphStyle style,ref long nextText,ref int nextSpans)
    {
        if(style.TableShapingScript!=null)throw new NotSupportedException("Simple table shaping cannot be applied to rich spans; explicitly select an unshaped style.");
        if(spans.Count>limits.MaxSpans-nextSpans)throw new InvalidDataException("Flow block/span budget exceeded.");
        if(spans.Count==0)throw new ArgumentException("Rich paragraphs require at least one span.",nameof(spans));
        var copied=new RichSpan[spans.Count];var previousCr=false;
        for(var i=0;i<spans.Count;i++)
        {
            var span=spans[i]??throw new ArgumentException("Null flow span.",nameof(spans));ArgumentNullException.ThrowIfNull(span.Text);
            var resolved=style with{Font=span.Font??style.Font,Size=span.Size??style.Size};Style(resolved);
            if(!double.IsFinite(span.LetterSpacing)||span.LetterSpacing is <0 or >100)throw new ArgumentOutOfRangeException(nameof(spans),"Flow letter spacing must be finite0..100mm.");
            if(span.Underline is{}u&&(!double.IsFinite(u.Offset)||!double.IsFinite(u.Width)||u.Offset is <-100 or >100||u.Width<0||u.Width>100||u.Width!=0&&u.Width<.001))throw new ArgumentOutOfRangeException(nameof(spans),"Flow underline offset must be finite-100..100mm; width must be0(auto) or0.001..100mm.");
            if(span.PlaceholderWidth is{}hold&&(!double.IsFinite(hold)||hold<.001||hold>5000||span.Text.Length!=0||span.LetterSpacing!=0||span.Underline!=null||span.UnicodeVariations))throw new ArgumentException("Flow placeholder requires finite width0.001..5000mm, empty Text, zero LetterSpacing and no Underline/UnicodeVariations.",nameof(spans));
            if(span.Text.Length>2L*limits.MaxScalars-nextText)throw new InvalidDataException("Flow source text budget exceeded.");nextText+=span.Text.Length;
            // Normalize CRLF even across two styled spans. The CR's style owns the break.
            var text=new StringBuilder(span.Text.Length);
            foreach(var ch in span.Text)
            {
                if(ch=='\n'&&previousCr){previousCr=false;continue;}
                text.Append(ch=='\r'?'\n':ch);previousCr=ch=='\r';
            }
            copied[i]=new(text.ToString(),new(resolved.Font,resolved.Size,span.Color??style.Color,span.LetterSpacing,span.Underline,span.Integrity,span.PlaceholderWidth,span.UnicodeVariations));
        }
        nextSpans+=copied.Length;return copied;
    }
    private sealed partial class Engine
    {
        private static decimal StoredNumber(double value)=>decimal.Parse(OfdXml.Number(value),NumberStyles.Float,CultureInfo.InvariantCulture);
        private double UnderlineHeight(double y,double thickness,double height)
        {
            // OFD/PDF consume the serialized decimal coordinates, not the intermediate binary sum.
            // Outward enclosure changes only the clip bound; stroke and text coordinates stay intact.
            var half=StoredNumber(thickness)/2;var top=StoredNumber(y)-half;var bottom=StoredNumber(y)+half;
            if(top<0)throw new NotSupportedException("Flow underline top cannot be represented inside its line boundary.");
            for(var step=0;StoredNumber(height)<bottom;step++)
            {if(step==8)throw new NotSupportedException("Flow underline bottom cannot be represented inside its line boundary.");height=Math.BitIncrement(height);}
            return height;
        }
        private static GraphicStyle? ColorStyle(Rgba? color)=>color is{}c?new(FillColor:new OfdColor([c.Red,c.Green,c.Blue],alpha:c.Alpha)):null;
        private void TextObjectBudget(){if(++textObjects>owner.limits.MaxTextObjects)throw new InvalidDataException("Flow emitted text-object budget exceeded.");Charge(1);}
        private static double UnderlineStart(RichRun run,Box boundary,double origin,Box? decorationFrame)
        {
            // Positioned paths retain the separately serialized TextCode X as a local
            // translation. Do not collapse Boundary.X+TextCode.X into another double.
            var startX=decorationFrame is null?boundary.X+origin+run.Offset:origin+run.Offset;
            if(run.Width*run.Width==0||startX+run.Width<=startX)throw new NotSupportedException("Flow underline advance cannot be represented at its output origin.");
            return startX;
        }
        private (double BoundaryX,double BoundaryWidth,double? TranslationX,double? TranslationY,double Y,double Thickness,double ClipHeight,Rgba Color) UnderlineGeometry(RichRun run,Line line,Box boundary,double startX,Box? decorationFrame)
        {
            var u=run.Style.Underline!;
            var thickness=u.Width==0?run.Style.Size*.05:u.Width;var yy=line.Baseline+u.Offset;
            var clipHeight=UnderlineHeight(yy,thickness,boundary.Height);
            if(decorationFrame is{}frame)
            {
                // Compare the actual separately serialized path/Boundary spellings. Twice the
                // fixed integer coordinates keep half-width exact without decimal division.
                var fx=PositionFixed(PositionedNumber(frame.X));var fy=PositionFixed(PositionedNumber(frame.Y));
                var fw=PositionFixed(PositionedNumber(frame.Width));var fh=PositionFixed(PositionedNumber(frame.Height));
                var bx=PositionFixed(PositionedNumber(boundary.X));var by=PositionFixed(PositionedNumber(boundary.Y));
                var bw=PositionFixed(PositionedNumber(boundary.Width));var bh=PositionFixed(PositionedNumber(clipHeight));
                var tx=PositionFixed(PositionedNumber(startX));var advance=PositionFixed(PositionedNumber(run.Width));
                var cy=PositionFixed(PositionedNumber(line.Baseline))+PositionFixed(PositionedNumber(u.Offset));var stroke=PositionFixed(PositionedNumber(thickness));
                for(var step=0;2*cy+stroke>2*bh;step++)
                {
                    if(step==8)throw new NotSupportedException("Positioned underline bottom cannot retain its exact wire enclosure.");
                    Charge(1);clipHeight=Math.BitIncrement(clipHeight);bh=PositionFixed(PositionedNumber(clipHeight));
                }
                if(bx<fx||by<fy||bx+bw>fx+fw||by+bh>fy+fh||tx<0||tx+advance>bw||2*cy-stroke<0||2*cy+stroke>2*bh)
                    throw new NotSupportedException($"Positioned underline exceeds its exact serialized content or stroke boundary: localX={OfdXml.Number(startX)}, advance={OfdXml.Number(run.Width)}, boundary={new Box(boundary.X,boundary.Y,boundary.Width,clipHeight)}, frame={frame}, Y={OfdXml.Number(yy)}, width={OfdXml.Number(thickness)}.");
            }
            else if(clipHeight>height||boundary.Y+clipHeight>bottom)throw new NotSupportedException("Flow underline exceeds the fresh page/body after exact boundary enclosure.");
            return(decorationFrame is null?startX:boundary.X,decorationFrame is null?run.Width:boundary.Width,decorationFrame is null?null:startX,decorationFrame is null?null:u.Offset,decorationFrame is null?yy:line.Baseline,thickness,clipHeight,run.Style.Color??new Rgba(0,0,0));
        }
        private void DrawRuns(IReadOnlyList<RichRun> runs,Line line,Box boundary,double origin,Box? decorationFrame)
        {
            foreach(var run in runs)
            {
                if(run.Style.PlaceholderWidth!=null){Charge(1);continue;}
                Charge(1);TextObjectBudget();current.AddText(run.Text,boundary,fontIds[run.Style.Font-1],run.Style.Size,
                    x:origin+run.Offset,y:line.Baseline,advances:run.Advances,style:ColorStyle(run.Style.Color));
                if(run.Variation is{}variation)current.SetLastTextGlyphTransforms(variation.Maps);
                if(run.Style.Underline is{}u&&run.Width>0)
                {
                    var startX=UnderlineStart(run,boundary,origin,decorationFrame);
                    if(++decorations>owner.limits.MaxDecorations)throw new InvalidDataException("Flow emitted decoration count budget exceeded.");Charge(16);
                    var geometry=UnderlineGeometry(run,line,boundary,startX,decorationFrame);var color=geometry.Color;
                    var path=new PathData([new("M",0,geometry.Y),new("L",run.Width,geometry.Y)]);
                    current.AddPath(path,new Box(geometry.BoundaryX,boundary.Y,geometry.BoundaryWidth,geometry.ClipHeight),stroke:true,fill:false,
                        style:new(Transform:geometry.TranslationX is{}tx?new AffineMatrix(1,0,0,1,tx,geometry.TranslationY!.Value):null,LineWidth:geometry.Thickness,StrokeColor:new OfdColor([color.Red,color.Green,color.Blue],alpha:color.Alpha)){Cap="Butt"});
                }
            }
        }
        private List<Line> WrapRich(RichParagraph paragraph,double? available=null,bool indent=true)
        {
            var availableWidth=available??width;if(availableWidth<=0)throw new NotSupportedException("Flow rich text has no available width.");
            var text=new StringBuilder();var glyphs=new List<(Glyph Glyph,int Span)>();
            for(var i=0;i<paragraph.Spans.Length;i++)
            {
                Charge(1);var span=paragraph.Spans[i];var style=paragraph.Style with{Font=span.Style.Font,Size=span.Style.Size};var offset=text.Length;
                if(span.Style.PlaceholderWidth is{}hold)
                {
                    // One atomic layout token, not a Unicode scalar or a phantom space.
                    // Zero source length retains exact normalized UTF16 source offsets.
                    glyphs.Add((new(-1,offset,0,hold,0,0,0,0),i));continue;
                }
                // A span must contain complete Unicode scalars. Combining scripts remain Unsupported.
                foreach(var g in Parse(span.Text,style,span.Style.UnicodeVariations))glyphs.Add((g with{Start=g.Start+offset,Advance=g.Cp==10?0:g.Advance+span.Style.Spacing},i));
                text.Append(span.Text);
            }
            if(glyphs.Count==0)return Wrap("",paragraph.Style with{Font=paragraph.Spans[0].Style.Font,Size=paragraph.Spans[0].Style.Size},availableWidth,indent);
            var source=text.ToString();var lines=new List<Line>();var at=0;var first=true;
            while(at<glyphs.Count||glyphs[^1].Glyph.Cp==10&&at==glyphs.Count)
            {
                Charge(1);if(++preparedLines>owner.limits.MaxLines)throw new InvalidDataException("Flow aggregate prepared-line limit exceeded.");
                var room=availableWidth-(indent&&first?paragraph.Style.FirstLineIndent:0);if(room<=0)throw new NotSupportedException("Flow first-line indent leaves no room.");
                var end=at;var advance=0d;var min=0d;var max=0d;var preferred=-1;var safe=-1;
                while(end<glyphs.Count&&glyphs[end].Glyph.Cp!=10)
                {
                    Charge(1);var g=glyphs[end].Glyph;var nextMin=Math.Min(min,advance+g.MinX);var nextMax=Math.Max(max,advance+g.MaxX);var nextAdvance=advance+g.Advance;
                    if(Math.Max(nextMax,nextAdvance)-nextMin>room+1e-9)break;
                    min=nextMin;max=nextMax;advance=nextAdvance;end++;
                    // Integrity is tied to the original span, not equal visual styles. A hard
                    // break still ends a fragment; punctuation/NBSP restrictions remain in force.
                    if(end<glyphs.Count&&glyphs[end].Glyph.Cp!=10&&
                        !(glyphs[end-1].Span==glyphs[end].Span&&paragraph.Spans[glyphs[end].Span].Style.Integrity)&&
                        Safe(glyphs[end-1].Glyph,glyphs[end].Glyph))
                    {safe=end;if(Preferred(glyphs[end-1].Glyph,glyphs[end].Glyph))preferred=end;}
                }
                var hard=end<glyphs.Count&&glyphs[end].Glyph.Cp==10;
                if(!hard&&end<glyphs.Count)end=preferred>at?preferred:safe>at?safe:throw new NotSupportedException("Flow glyph, integrity fragment or unbreakable punctuation/NBSP sequence exceeds line width.");
                var startUtf=at<glyphs.Count?glyphs[at].Glyph.Start:source.Length;var stopUtf=end>at?glyphs[end-1].Glyph.Start+glyphs[end-1].Glyph.Length:startUtf;
                if(end-at>16384||stopUtf-startUtf>32768)throw new InvalidDataException("Flow line exceeds downstream text-glyph/UTF16 limit.");
                advance=0;min=0;max=0;var up=0d;var down=0d;var gap=0d;var minimum=0d;
                void Metrics(SpanStyle s,bool decorated=true)
                {
                    var font=owner.fonts[s.Font-1].Metrics;var scale=s.Size/font.UnitsPerEm;
                    up=Math.Max(up,Math.Max(0d,font.Ascender)*scale);down=Math.Max(down,Math.Max(0d,-font.Descender)*scale);
                    gap=Math.Max(gap,Math.Max(0d,font.LineGap)*scale);minimum=Math.Max(minimum,s.Size*paragraph.Style.LineSpacing);
                    if(decorated&&s.Underline is{}u)
                    {var half=(u.Width==0?s.Size*.05:u.Width)/2;up=Math.Max(up,Math.BitIncrement(-u.Offset+half));down=Math.Max(down,Math.BitIncrement(u.Offset+half));}
                }
                if(at==end)Metrics(paragraph.Spans[glyphs[Math.Min(at,glyphs.Count-1)].Span].Style,false);
                var runs=new List<RichRun>();var runAt=at;var emittedGlyphs=0;
                for(var i=at;i<end;)
                {
                    Charge(1);var spanIndex=glyphs[i].Span;var s=paragraph.Spans[spanIndex].Style;var offset=advance;runAt=i;var deltas=new List<double>();
                    while(i<end&&glyphs[i].Span==spanIndex)
                    {
                        Charge(1);var g=glyphs[i].Glyph;min=Math.Min(min,advance+g.MinX);max=Math.Max(max,advance+g.MaxX);advance+=g.Advance;up=Math.Max(up,g.Up);down=Math.Max(down,g.Down);
                        if(g.Cp>=0)emittedGlyphs++;
                        if(i>runAt)deltas.Add(glyphs[i-1].Glyph.Advance);i++;
                    }
                    Metrics(s,advance>offset);var runStart=glyphs[runAt].Glyph.Start;var last=glyphs[i-1].Glyph;
                    var run=new RichRun(source[runStart..(last.Start+last.Length)],s,offset,advance-offset,deltas.AsReadOnly());
                    if(s.UnicodeVariations)
                    {
                        Charge(i-runAt);var gs=glyphs.GetRange(runAt,i-runAt).Select(g=>g.Glyph).ToList();
                        var part=new Line(run.Text,runStart,run.Text.Length,false,0,0,0,0,gs.Count);
                        var variation=PrepareVariationLine(part,gs,0,gs.Count);
                        if(variation!=null)
                        {
                            var font=owner.fonts[s.Font-1].Metrics;Charge(gs.Count);
                            var ids=gs.Select(g=>g.VariationGlyph??font.GetGlyphId(g.Cp)).ToArray();
                            run=run with{Advances=variation.Deltas,Variation=variation,GlyphIds=Array.AsReadOnly(ids)};
                        }
                    }
                    runs.Add(run);
                }
                var h=Math.Max(minimum,up+down+gap);lines.Add(new(source[startUtf..stopUtf],startUtf,stopUtf-startUtf,hard,Math.Max(max,advance)-min,-min,h,up+(h-up-down)/2,emittedGlyphs,runs.AsReadOnly()));
                first=false;if(end==glyphs.Count)break;at=hard?end+1:end;
            }
            return lines;
        }
    }
}
