using System.Globalization;
using System.Text;
using System.Xml;
using Ofdrw.Core;

namespace Ofdrw.Layout;

/// <summary>One measured unshaped line in the existing top/bottom margin, in mm.
/// Text supports {page} (1-based current generated page), {pages} (final generated count), {{ and }}.
/// Total-page bands use bounded per-page background templates after body pagination.
/// No wrapping, arbitrary callback or automatic edit renumbering.</summary>
public sealed record FlowPageText(string Text,int Font,double Size=3,FlowAlignment Alignment=FlowAlignment.Center,Rgba? Color=null,double Padding=1);
public sealed record FlowPageTextLine(int Page,bool Header,string Text,double X,double Y,double Width,double Height,double Baseline);

public sealed partial class FlowDocument
{
    private FlowPageText? pageHeader,pageFooter;
    private bool pageTextUsesTotal;

    /// <summary>Replace/clear both bands atomically after registering fonts. Body margins,
    /// wrapping and pagination are unchanged. Bands paint before body in header/footer order.</summary>
    public FlowDocument SetHeaderFooter(FlowPageText? header=null,FlowPageText? footer=null)
    {
        bool Validate(FlowPageText? value,double margin)
        {
            if(value is null)return false;
            if(string.IsNullOrWhiteSpace(value.Text)||value.Text.Length>256||value.Text.Any(char.IsControl))throw new ArgumentException("Page text requires1..256characters and no controls/newlines.");
            XmlConvert.VerifyXmlChars(value.Text);Style(PageTextStyle(value));
            if(!double.IsFinite(value.Padding)||value.Padding<0||value.Padding*2>=margin)throw new NotSupportedException("Page text padding leaves no margin area.");
            _=FormatPageText(value.Text,1,1,out var total);return total;
        }
        var headerTotal=Validate(header,page.Top);var footerTotal=Validate(footer,page.Bottom);
        pageHeader=header;pageFooter=footer;pageTextUsesTotal=headerTotal||footerTotal;return this;
    }
    private static ParagraphStyle PageTextStyle(FlowPageText value)=>new(value.Font,value.Size,Before:0,After:0,Alignment:value.Alignment,Color:value.Color);
    private static string FormatPageText(string text,int number,int total,out bool usesTotal)
    {
        usesTotal=false;
        var b=new StringBuilder(text.Length+12);
        for(var n=0;n<text.Length;)
        {
            var c=text[n++];
            if(c=='{')
            {
                if(n<text.Length&&text[n]=='{'){b.Append('{');n++;}
                else if(text.AsSpan(n).StartsWith("page}")){b.Append(number.ToString(CultureInfo.InvariantCulture));n+=5;}
                else if(text.AsSpan(n).StartsWith("pages}")){b.Append(total.ToString(CultureInfo.InvariantCulture));n+=6;usesTotal=true;}
                else throw new NotSupportedException("Page text supports only {page}, {pages}, {{ and }}; unknown formats refuse.");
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
        private readonly List<(Ofdrw.Writer.FixedPageBuilder Template,int Page)> deferredPageTexts=[];
        private void AdmitDeferredPageText()
        {
            if(deferredPageTexts.Count>=1000)throw new InvalidDataException("Total-page margin templates exceed1000.");
            var bands=(owner.pageHeader==null?0:1)+(owner.pageFooter==null?0:1);
            if((long)(deferredPageTexts.Count+1)*bands>owner.limits.MaxDecorations)throw new InvalidDataException("Flow emitted decoration count budget exceeded.");
            Charge(3);var p=owner.page;var template=writer.AddTemplate("FlowPageText-"+pages.ToString(CultureInfo.InvariantCulture),new Box(0,0,p.Width,p.Height),LayerType.Background);
            current.UseTemplate(template.Id,LayerType.Background);deferredPageTexts.Add((template,pages));
        }
        private void FinishDeferredPageTexts()
        {
            if(!owner.pageTextUsesTotal)return;
            var body=current;
            try
            {
                foreach(var slot in deferredPageTexts)
                {
                    current=slot.Template;
                    DrawPageText(owner.pageHeader,true,slot.Page,pages);
                    DrawPageText(owner.pageFooter,false,slot.Page,pages);
                }
            }
            finally{current=body;}
        }
        private void DrawPageText(FlowPageText? value,bool header,int? pageNumber=null,int? totalPages=null)
        {
            if(value is null)return;
            var number=pageNumber??pages;var text=FormatPageText(value.Text,number,totalPages??pages,out _);var style=PageTextStyle(value);
            var lines=Wrap(text,style,width,false);
            if(lines.Count!=1||lines[0].HardBreak)throw new NotSupportedException("Page header/footer must fit one measured line; no truncation or body reflow.");
            var line=lines[0];var p=owner.page;var margin=header?p.Top:p.Bottom;var space=margin-2*value.Padding;
            if(line.Height>space+1e-9)throw new NotSupportedException("Measured page text ink/line height exceeds the existing margin.");
            if(++decorations>owner.limits.MaxDecorations)throw new InvalidDataException("Flow emitted decoration count budget exceeded.");Charge(1);
            var top=(header?0:p.Height-p.Bottom)+value.Padding+(space-line.Height)/2;
            var trace=DrawLine(line,style,p.Left,top,width,-1,recordBody:false,pageNumber:number);
            pageTexts.Add(new(number,header,text,trace.X,trace.Y,trace.Width,trace.Height,trace.Baseline));
        }
    }
}
