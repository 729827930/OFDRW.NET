using System.Globalization;
using System.Text;
using System.Xml;
using Ofdrw.Core;

namespace Ofdrw.Layout;

/// <summary>One measured unshaped line in the existing top/bottom margin, in mm.
/// Text supports {page} (1-based current generated page), {{ and }} only.
/// No total-page placeholder, wrapping, arbitrary callback or automatic edit renumbering.</summary>
public sealed record FlowPageText(string Text,int Font,double Size=3,FlowAlignment Alignment=FlowAlignment.Center,Rgba? Color=null,double Padding=1);
public sealed record FlowPageTextLine(int Page,bool Header,string Text,double X,double Y,double Width,double Height,double Baseline);

public sealed partial class FlowDocument
{
    private FlowPageText? pageHeader,pageFooter;

    /// <summary>Replace/clear both bands atomically after registering fonts. Body margins,
    /// wrapping and pagination are unchanged. Bands paint before body in header/footer order.</summary>
    public FlowDocument SetHeaderFooter(FlowPageText? header=null,FlowPageText? footer=null)
    {
        void Validate(FlowPageText? value,double margin)
        {
            if(value is null)return;
            if(string.IsNullOrWhiteSpace(value.Text)||value.Text.Length>256||value.Text.Any(char.IsControl))throw new ArgumentException("Page text requires1..256characters and no controls/newlines.");
            XmlConvert.VerifyXmlChars(value.Text);Style(PageTextStyle(value));
            if(!double.IsFinite(value.Padding)||value.Padding<0||value.Padding*2>=margin)throw new NotSupportedException("Page text padding leaves no margin area.");
            _=FormatPageText(value.Text,1);
        }
        Validate(header,page.Top);Validate(footer,page.Bottom);
        pageHeader=header;pageFooter=footer;return this;
    }
    private static ParagraphStyle PageTextStyle(FlowPageText value)=>new(value.Font,value.Size,Before:0,After:0,Alignment:value.Alignment,Color:value.Color);
    private static string FormatPageText(string text,int number)
    {
        var b=new StringBuilder(text.Length+12);
        for(var n=0;n<text.Length;)
        {
            var c=text[n++];
            if(c=='{')
            {
                if(n<text.Length&&text[n]=='{'){b.Append('{');n++;}
                else if(text.AsSpan(n).StartsWith("page}")){b.Append(number.ToString(CultureInfo.InvariantCulture));n+=5;}
                else throw new NotSupportedException("Page text supports only {page}, {{ and }}; unknown/total-page formats refuse.");
            }
            else if(c=='}')
            {if(n>=text.Length||text[n]!='}')throw new FormatException("Unpaired closing brace in page text.");b.Append('}');n++;}
            else b.Append(c);
        }
        if(b.Length>512)throw new InvalidDataException("Expanded page text exceeds512UTF16units.");
        return b.ToString();
    }
    private sealed partial class Engine
    {
        private readonly List<FlowPageTextLine> pageTexts=[];
        private void DrawPageText(FlowPageText? value,bool header)
        {
            if(value is null)return;
            var text=FormatPageText(value.Text,pages);var style=PageTextStyle(value);
            var lines=Wrap(text,style,width,false);
            if(lines.Count!=1||lines[0].HardBreak)throw new NotSupportedException("Page header/footer must fit one measured line; no truncation or body reflow.");
            var line=lines[0];var p=owner.page;var margin=header?p.Top:p.Bottom;var space=margin-2*value.Padding;
            if(line.Height>space+1e-9)throw new NotSupportedException("Measured page text ink/line height exceeds the existing margin.");
            if(++decorations>owner.limits.MaxDecorations)throw new InvalidDataException("Flow emitted decoration count budget exceeded.");Charge(1);
            var top=(header?0:p.Height-p.Bottom)+value.Padding+(space-line.Height)/2;
            var trace=DrawLine(line,style,p.Left,top,width,-1,recordBody:false);
            pageTexts.Add(new(pages,header,text,trace.X,trace.Y,trace.Width,trace.Height,trace.Baseline));
        }
    }
}
