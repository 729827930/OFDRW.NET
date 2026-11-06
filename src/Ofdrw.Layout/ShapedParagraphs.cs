using Ofdrw.Core;
using Ofdrw.Font;
using System.Text;

namespace Ofdrw.Layout;

public sealed partial class FlowDocument
{
    private sealed record ShapedParagraph(string Text,ParagraphStyle Style,string Script):Block;
    private sealed record ShapedLine(string Script,int LookupWork,int OutputGlyphs);

    /// <summary>Explicit measured Latin/Han liga+kern paragraph flow. Greedy cluster-safe wrapping
    /// reshapes each final line so positioning does not cross a line break. Existing alignment,
    /// indent, spacing, keep-together and orphan/widow policies apply. No complex scripts, marks,
    /// fallback, rich/table shaping or automatic normalization. Each hard-break segment is at
    /// most16384 UTF16 units; each output line has at most1024 glyph mappings.</summary>
    public FlowDocument AddShapedParagraph(string text,ParagraphStyle style,string script="latn")
    {
        Style(style);ArgumentNullException.ThrowIfNull(text);
        if(script is not("latn"or"hani"))throw new NotSupportedException("Shaped flow supports latn/hani only.");
        if(blocks.Count>=limits.MaxBlocks||text.Length>2L*limits.MaxScalars-textUnits)throw new InvalidDataException("Shaped flow block/text budget exceeded.");
        var normalized=text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n');
        if(normalized.Split('\n').Any(s=>s.Length>16384))throw new InvalidDataException("Shaped flow hard-break segment exceeds16384 UTF16 units.");
        Add(new ShapedParagraph(normalized,style,script));textUnits+=text.Length;return this;
    }

    private sealed partial class Engine
    {
        private readonly HashSet<int> shapedWriterVariationFonts=[];
        private void ChargeShapedSource(string text,int font,bool output=false)
        {
            Charge(text.Length*2L+1);
            foreach(var rune in text.EnumerateRunes())if(VariationSelector(rune.Value))
            {
                // Every cached UVS binary lookup is separately charged. The writer owns
                // another SfntFont and may need its own first cmap14 parse on emission.
                Charge(128);
                if(output&&!shapedWriterVariationFonts.Contains(font))
                {Charge(1024*8L+65536*16L);shapedWriterVariationFonts.Add(font);}
            }
        }
        private (ShapedLine Shape, List<Glyph> Glyphs) ShapeFlow(string text,ParagraphStyle style,string script)
        {
            ChargeShapedSource(text,style.Font);
            var font=owner.fonts[style.Font-1].Metrics;var scale=style.Size/font.UnitsPerEm;
            var run=font.ShapeSimpleHorizontal(text,style.Size,script,(int)Math.Min(1000000,owner.limits.MaxWork-work),out var used);Charge(used);
            var glyphs=new List<Glyph>();
            foreach(var cluster in run.Clusters)
            {
                if(cluster.GlyphCount>1&&(cluster.Utf16Length>256||cluster.Utf16Length==cluster.GlyphCount&&text.Substring(cluster.Utf16Start,cluster.Utf16Length).EnumerateRunes().Count()!=1))throw new NotSupportedException("Expanded flow cluster requires one scalar or unequal source/output counts within256UTF16.");
                double advance=0,min=0,max=0,up=0,down=0;
                for(var i=0;i<cluster.GlyphCount;i++)
                {
                    Charge(1);var g=run.Glyphs[cluster.GlyphStart+i];if(g.Advance<0)throw new NotSupportedException("Shaped flow requires nonnegative glyph advances.");
                    if(cluster.GlyphCount>1&&(g.OffsetX!=0||g.OffsetY!=0||g.Advance!=font.GetGlyphMetrics(g.GlyphId).AdvanceWidth*scale))throw new NotSupportedException("Expanded flow requires nominal advances and zero offsets.");
                    var bounds=FlowOutline(style.Font,g.GlyphId);min=Math.Min(min,advance+bounds.MinX*scale+g.OffsetX);max=Math.Max(max,advance+bounds.MaxX*scale+g.OffsetX);up=Math.Max(up,bounds.Up*scale+g.OffsetY);down=Math.Max(down,bounds.Down*scale-g.OffsetY);advance+=g.Advance;
                }
                if(cluster.GlyphCount>1&&advance<=0)throw new NotSupportedException("Expanded flow requires positive cluster advance.");
                glyphs.Add(new(0,cluster.Utf16Start,cluster.Utf16Length,advance,min,max,up,down));
            }
            return(new(script,used,run.Glyphs.Count),glyphs);
        }
        private List<Line> WrapTableText(string text,ParagraphStyle style,double room)
        {
            if(style.TableShapingScript is not{}script)return Wrap(text,style,room,false);
            if(!double.IsFinite(room)||room<=0)throw new NotSupportedException("Shaped table text has no inner width.");
            // AddStyledTable already snapshots/normalizes/bounds source text. Shape lookup
            // and output budgets are shared with all other blocks, not reset per cell.
            if(text.Split('\n').Any(s=>s.Length>16384))throw new InvalidDataException("Shaped table hard-break segment exceeds16384 UTF16 units.");
            return WrapShaped(new(text,style,script),room);
        }
        private List<Line> WrapShaped(ShapedParagraph paragraph,double? targetWidth=null)
        {
            var text=paragraph.Text;var style=paragraph.Style;
            // Validate source scalars/UVS once, using existing no-fallback flow rules and budgets.
            var source=Parse(text,style,true);var starts=source.ToDictionary(g=>g.Start);var ends=source.ToDictionary(g=>g.Start+g.Length);
            var lines=new List<Line>();var segment=0;var first=true;
            do
            {
                var newline=text.IndexOf('\n',segment);var stop=newline<0?text.Length:newline;var at=segment;
                do
                {
                    Charge(1);if(++preparedLines>owner.limits.MaxLines)throw new InvalidDataException("Flow aggregate prepared-line limit exceeded.");
                    var room=(targetWidth??width)-(first?style.FirstLineIndent:0);if(room<=0)throw new NotSupportedException("Shaped first-line indent leaves no room.");
                    var full=ShapeFlow(text[at..stop],style,paragraph.Script);var gs=full.Glyphs;
                    var count=0;var advance=0d;var min=0d;var max=0d;var preferred=-1;var safe=-1;
                    bool Boundary(int n,bool prefer=false)
                    {
                        var edge=at+gs[n-1].Start+gs[n-1].Length;
                        if(edge==stop)return true;
                        return prefer?Preferred(ends[edge],starts[edge]):Safe(ends[edge],starts[edge]);
                    }
                    while(count<gs.Count&&count<1024)
                    {
                        Charge(1);var g=gs[count];var lo=Math.Min(min,advance+g.MinX);var hi=Math.Max(max,advance+g.MaxX);var next=advance+g.Advance;
                        if(Math.Max(hi,next)-lo>room+1e-9)break;
                        min=lo;max=hi;advance=next;count++;
                        if(Boundary(count)){safe=count;if(Boundary(count,true))preferred=count;}
                    }
                    var take=count==gs.Count?count:preferred>0?preferred:safe>0?safe:throw new NotSupportedException("Shaped cluster or unbreakable sequence exceeds line width.");
                    (ShapedLine Shape,List<Glyph> Glyphs) chosen=full;Line line;
                    while(true)
                    {
                        var end=take==0?at:at+gs[take-1].Start+gs[take-1].Length;
                        if(take!=gs.Count)chosen=ShapeFlow(text[at..end],style,paragraph.Script);
                        var font=owner.fonts[style.Font-1].Metrics;var scale=style.Size/font.UnitsPerEm;
                        advance=0;min=0;max=0;var up=Math.Max(0d,font.Ascender)*scale;var down=Math.Max(0d,-font.Descender)*scale;
                        foreach(var g in chosen.Glyphs){Charge(1);min=Math.Min(min,advance+g.MinX);max=Math.Max(max,advance+g.MaxX);advance+=g.Advance;up=Math.Max(up,g.Up);down=Math.Max(down,g.Down);}
                        var h=Math.Max(style.Size*style.LineSpacing,up+down+Math.Max(0d,font.LineGap)*scale);
                        var measured=Math.Max(max,advance)-min;
                        if(measured<=room+1e-9&&chosen.Shape.OutputGlyphs<=1024)
                        {
                            line=new(text[at..end],at,end-at,end==stop&&newline>=0,measured,-min,h,up+(h-up-down)/2,chosen.Shape.OutputGlyphs){Shaped=chosen.Shape};
                            at=end;break;
                        }
                        // Removing the next glyph can change pair positioning at the right edge.
                        // Recheck actual final-line extents; backtrack rather than clip or retain cross-line kern.
                        do{Charge(1);take--;}while(take>0&&!Boundary(take));
                        if(take==0)throw new NotSupportedException("Reshaped line cannot fit without splitting a cluster or protected boundary.");
                    }
                    lines.Add(line);first=false;
                }while(at<stop);
                if(newline<0)break;segment=stop+1;
            }while(segment<=text.Length);
            return lines;
        }
    }
}
