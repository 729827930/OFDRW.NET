using System.Globalization;
using System.Text.Json.Serialization;
using Ofdrw.Core;

namespace Ofdrw.Layout;

/// <summary>Millimetres, in upstream top/right/bottom/left order.</summary>
public sealed record FlowPadding(double Top=0,double Right=0,double Bottom=0,double Left=0);
/// <summary>Unsplit static paragraph box. Width is content width, excluding padding/border;
/// null fills the body after margins/padding/border. Opaque RGB only; uniform solid border, no float,
/// absolute placement, dashes, group opacity, fixed height or clipping.</summary>
public sealed record FlowParagraphBox(double? Width=null,FlowPadding? Padding=null,double BorderWidth=0,
    Rgba? Background=null,Rgba? BorderColor=null)
{
    /// <summary>Nonnegative horizontal spacing outside the border, in millimetres.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public double MarginLeft{get;init;}
    /// <summary>Reserved spacing outside the right border; explicit widths do not expand into it.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public double MarginRight{get;init;}
    /// <summary>Optional uniform corner radius in millimetres for rounded background fill and border stroke.</summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public double BorderRadius{get;init;}
}
public sealed record FlowBoxTrace(int Page,int Block,Box Outer,Box Padding,Box Content,int Lines);

public sealed partial class FlowDocument
{
    private sealed record BoxStyle(double Width,FlowPadding Padding,double BorderWidth,Rgba? Background,Rgba? BorderColor,double MarginLeft,double MarginRight,double BorderRadius=0);
    private sealed record BoxedParagraph(string Text,RichSpan[]? Spans,ParagraphStyle Style,BoxStyle Box):Block;
    private static decimal BoxNumber(double value)
    {
        try{return decimal.Parse(OfdXml.Number(value),NumberStyles.Float,CultureInfo.InvariantCulture);}
        catch(OverflowException e){throw new NotSupportedException("Paragraph box geometry cannot be represented as bounded decimal millimetres.",e);}
    }
    private static System.Numerics.BigInteger MarginFixed(double value)
    {
        var number=BoxNumber(value);
        if(number.ToString("0.############################",CultureInfo.InvariantCulture)!=OfdXml.Number(value))
            throw new NotSupportedException("Paragraph margin geometry loses a serialized decimal operand.");
        return PositionFixed(number);
    }
    private BoxStyle SnapshotBox(FlowParagraphBox box,ParagraphStyle style)
    {
        ArgumentNullException.ThrowIfNull(box);
        if(!style.KeepTogether)throw new NotSupportedException("Paragraph boxes require explicit KeepTogether=true; split box rendering is not supported.");
        var p=box.Padding??new();
        foreach(var value in new[]{p.Top,p.Right,p.Bottom,p.Left,box.BorderWidth,box.MarginLeft,box.MarginRight,box.BorderRadius})
            if(!double.IsFinite(value)||value<0||value>5000||value!=0&&value<.001)throw new ArgumentException("Box margin/padding/border/radius requires 0 or finite 0.001..5000mm.");
        if(box.BorderWidth>100)throw new ArgumentException("Paragraph border width exceeds100mm.");
        if(box.Width is{}explicitWidth&&(!double.IsFinite(explicitWidth)||explicitWidth<.001||explicitWidth>5000))throw new ArgumentException("Paragraph content width requires finite0.001..5000mm.");
        if(box.Background is{Alpha:not 255}||box.BorderColor is{Alpha:not 255})throw new NotSupportedException("Paragraph box background and border must be opaque; no group-opacity equivalence is claimed.");
        var margins=box.MarginLeft!=0||box.MarginRight!=0;
        // Preserve the established zero-margin geometry. New margins use the exact
        // serialized page operands so binary subtraction cannot consume reserved space.
        var body=margins?BoxNumber(page.Width)-BoxNumber(page.Left)-BoxNumber(page.Right):BoxNumber(page.Width-page.Left-page.Right);
        body-=BoxNumber(box.MarginLeft)+BoxNumber(box.MarginRight);
        var inset=BoxNumber(p.Left)+BoxNumber(p.Right)+2*BoxNumber(box.BorderWidth);
        var width=box.Width is{}w?BoxNumber(w):body-inset;
        if(width<.001m||inset+width>body)throw new NotSupportedException("Paragraph box leaves no positive content width or exceeds the body; no implicit fit or clipping.");
        if(margins)
        {
            // Fixed-scale integers detect terms that decimal arithmetic itself can round
            // away, such as a 1e-28 page edge next to a 20mm coordinate.
            var available=MarginFixed(page.Width)-MarginFixed(page.Left)-MarginFixed(page.Right)-MarginFixed(box.MarginLeft)-MarginFixed(box.MarginRight);
            var insets=MarginFixed(p.Left)+MarginFixed(p.Right)+2*MarginFixed(box.BorderWidth);
            var stored=MarginFixed((double)width);
            if(stored+insets>available||box.Width==null&&stored+insets!=available)
                throw new NotSupportedException("Paragraph content width cannot retain exact serialized margin geometry.");
        }
        return new((double)width,p,box.BorderWidth,box.Background,box.BorderColor,box.MarginLeft,box.MarginRight,box.BorderRadius);
    }
    /// <summary>Automatically measure/wrap a plain paragraph inside an explicit unsplit box.
    /// The existing Before/After are vertical outer margins. No content is shortened or scaled.</summary>
    public FlowDocument AddBoxedParagraph(string text,ParagraphStyle style,FlowParagraphBox box)
    {
        Style(style);var frozen=SnapshotBox(box,style);ArgumentNullException.ThrowIfNull(text);
        if(blocks.Count>=limits.MaxBlocks||text.Length>2L*limits.MaxScalars-textUnits)throw new InvalidDataException("Flow boxed paragraph block/text budget exceeded.");
        Add(new BoxedParagraph(text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n'),null,style,frozen));textUnits+=text.Length;return this;
    }
    /// <summary>Shared-baseline styled spans in the same unsplit box. Existing explicit-font,
    /// unshaped Unicode, integrity, underline and placeholder rules remain in force.</summary>
    public FlowDocument AddBoxedRichParagraph(IReadOnlyList<FlowSpan> spans,ParagraphStyle style,FlowParagraphBox box)
    {
        Style(style);var frozen=SnapshotBox(box,style);ArgumentNullException.ThrowIfNull(spans);
        if(blocks.Count>=limits.MaxBlocks)throw new InvalidDataException("Flow boxed paragraph block budget exceeded.");
        var nextText=textUnits;var nextSpans=spanCount;var frozenSpans=SnapshotSpans(spans,style,ref nextText,ref nextSpans);
        Add(new BoxedParagraph("",frozenSpans,style,frozen));textUnits=nextText;spanCount=nextSpans;return this;
    }
    private sealed partial class Engine
    {
        private readonly List<FlowBoxTrace> boxTraces=[];
        private void DrawBoxedParagraph(BoxedParagraph paragraph,int block)
        {
            var style=paragraph.Style;var b=paragraph.Box;var p=b.Padding;
            var lines=paragraph.Spans is{}spans?WrapRich(new RichParagraph(spans,style),b.Width):Wrap(paragraph.Text,style,b.Width,true);
            decimal contentHeight=0;
            foreach(var line in lines){Charge(1);contentHeight+=BoxNumber(line.Height);}
            var border=BoxNumber(b.BorderWidth);var left=BoxNumber(p.Left);var right=BoxNumber(p.Right);var top=BoxNumber(p.Top);var bottomPad=BoxNumber(p.Bottom);
            var contentWidth=BoxNumber(b.Width);var outerWidth=contentWidth+left+right+2*border;var outerHeight=contentHeight+top+bottomPad+2*border;
            var before=BoxNumber(style.Before);var amount=outerHeight+before;
            // Conservatively reject an unrepresentable/oversized box before creating a page.
            if(amount>BoxNumber(height))throw new NotSupportedException("Whole paragraph box plus Before cannot fit a fresh body; split/truncate/scale are unsupported.");
            // Box viewport admission uses the same decimal domain as its serialized bounds.
            // Do not use the legacy line-fit tolerance, which could retain a box just outside
            // the current page and then fail instead of moving an otherwise legal box.
            if(pages==0||pageBreakPending||BoxNumber(y)+amount>BoxNumber(this.bottom))NewPage();
            var margins=b.MarginLeft!=0||b.MarginRight!=0;
            var originX=BoxNumber(owner.page.Left)+BoxNumber(b.MarginLeft);var originY=BoxNumber(y)+before;
            var outer=new Box((double)originX,(double)originY,(double)outerWidth,(double)outerHeight);
            var padding=new Box((double)(originX+border),(double)(originY+border),(double)(outerWidth-2*border),(double)(outerHeight-2*border));
            var content=new Box((double)(originX+border+left),(double)(originY+border+top),(double)contentWidth,(double)contentHeight);
            outer.Validate();padding.Validate();content.Validate();
            if(margins)
            {
                var ox=MarginFixed(owner.page.Left)+MarginFixed(b.MarginLeft);var bw=MarginFixed(b.BorderWidth);
                var cw=MarginFixed(b.Width);var pw=cw+MarginFixed(p.Left)+MarginFixed(p.Right);var ow=pw+2*bw;
                if(MarginFixed(outer.X)!=ox||MarginFixed(outer.Width)!=ow||MarginFixed(padding.X)!=ox+bw||MarginFixed(padding.Width)!=pw||
                    MarginFixed(content.X)!=ox+bw+MarginFixed(p.Left)||MarginFixed(content.Width)!=cw||
                    ox+ow>MarginFixed(owner.page.Width)-MarginFixed(owner.page.Right)-MarginFixed(b.MarginRight))
                    throw new NotSupportedException("Paragraph frame cannot retain exact serialized horizontal margins.");
            }
            var rightLimit=margins?BoxNumber(owner.page.Width)-BoxNumber(owner.page.Right)-BoxNumber(b.MarginRight):BoxNumber(owner.page.Width-owner.page.Right);
            if(BoxNumber(outer.X)+BoxNumber(outer.Width)>rightLimit||BoxNumber(outer.Y)+BoxNumber(outer.Height)>BoxNumber(this.bottom))
                throw new NotSupportedException("Serialized paragraph box exceeds its body bounds.");
            // Upstream DivRender paints padding-box background, then the uniform border,
            // before paragraph content. No transparent wrapper/group is introduced.
            if(b.Background is{}background)
            {
                Decoration();
                if(b.BorderRadius>0)
                {
                    var r=Math.Max(0,Math.Min(b.BorderRadius-b.BorderWidth/2,Math.Min(padding.Width,padding.Height)/2));
                    var fillPath=BuildRoundedRectPath(0,0,padding.Width,padding.Height,r);
                    current.AddPath(fillPath,padding,stroke:false,fill:true,style:new(FillColor:new OfdColor([background.Red,background.Green,background.Blue])));
                }
                else Rect(padding.X,padding.Y,padding.Width,padding.Height,new(background.Red,background.Green,background.Blue));
            }
            if(b.BorderWidth>0)
            {
                Decoration();var half=border/2;var x2=BoxNumber(outer.Width)-half;var y2=BoxNumber(outer.Height)-half;
                var x1=(double)half;var yy1=(double)half;var xx2=(double)x2;var yy2=(double)y2;
                if(BoxNumber(x1)-border/2<0||BoxNumber(yy1)-border/2<0||BoxNumber(xx2)+border/2>BoxNumber(outer.Width)||BoxNumber(yy2)+border/2>BoxNumber(outer.Height))
                    throw new NotSupportedException("Uniform paragraph border cannot retain exact serialized stroke enclosure.");
                var color=b.BorderColor??new Rgba(0,0,0);
                var path=b.BorderRadius>0
                    ? BuildRoundedRectPath(x1,yy1,xx2-x1,yy2-yy1,Math.Min(b.BorderRadius,Math.Min(xx2-x1,yy2-yy1)/2))
                    : new PathData([new("M",x1,yy1),new("L",xx2,yy1),new("L",xx2,yy2),new("L",x1,yy2),new("C")]);
                current.AddPath(path,outer,stroke:true,fill:false,style:new(LineWidth:b.BorderWidth,StrokeColor:new OfdColor([color.Red,color.Green,color.Blue])){Join="Miter"});
            }
            var lineTop=BoxNumber(content.Y);
            for(var i=0;i<lines.Count;i++)
            {
                var indent=i==0?style.FirstLineIndent:0;
                DrawLine(lines[i],style,content.X+indent,(double)lineTop,content.Width-indent,block);
                lineTop+=BoxNumber(lines[i].Height);
            }
            boxTraces.Add(new(pages,block,outer,padding,content,lines.Count));
            y=Math.Min(this.bottom,(double)(originY+outerHeight+BoxNumber(style.After)));
            void Decoration(){if(++decorations>owner.limits.MaxDecorations)throw new InvalidDataException("Flow paragraph decoration budget exceeded.");Charge(16);}
        }
    }
}
