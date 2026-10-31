using Ofdrw.Core;
namespace Ofdrw.Converter;

internal static class PdfViewPreferences
{
    internal static string Catalog(OfdViewPreferences value,int firstPage,Box firstBox,bool hasTitle)
    {
        var mode=value.PageMode switch
        {
            OfdPageMode.None=>"UseNone",OfdPageMode.FullScreen=>"FullScreen",OfdPageMode.UseOutlines=>"UseOutlines",
            OfdPageMode.UseThumbs=>"UseThumbs",OfdPageMode.UseAttatchs=>"UseAttachments",
            _=>throw new NotSupportedException("PDF cannot equivalently represent this OFD PageMode; layers/custom tags/separate bookmarks are not mapped to another panel.")
        };
        var layout=value.PageLayout switch
        {
            OfdPageLayout.OnePage=>"SinglePage",OfdPageLayout.OneColumn=>"OneColumn",OfdPageLayout.TwoPageL=>"TwoPageLeft",
            OfdPageLayout.TwoColumnL=>"TwoColumnLeft",OfdPageLayout.TwoPageR=>"TwoPageRight",OfdPageLayout.TwoColumnR=>"TwoColumnRight",
            _=>throw new NotSupportedException("Unknown PDF initial page layout.")
        };
        static string Bool(bool v)=>v?"true":"false";
        var syntax=$" /PageMode /{mode} /PageLayout /{layout} /ViewerPreferences << /HideToolbar {Bool(value.HideToolbar)} /HideMenubar {Bool(value.HideMenubar)} /HideWindowUI {Bool(value.HideWindowUI)} /DisplayDocTitle {Bool(value.TabDisplay==OfdTabDisplay.DocTitle&&hasTitle)} >>";
        var page=$"{firstPage} 0 R";var top=PdfFile.Number(firstBox.Height*(72d/25.4));
        if(value.Zoom is{}zoom)syntax+=$" /OpenAction [{page} /XYZ 0 {top} {PdfFile.Number(zoom)}]";
        else syntax+=value.ZoomMode switch
        {
            null or OfdZoomMode.Default=>"",OfdZoomMode.FitWidth=>$" /OpenAction [{page} /FitH {top}]",
            OfdZoomMode.FitHeight=>$" /OpenAction [{page} /FitV 0]",
            _=>throw new NotSupportedException("OFD FitRect initial zoom has no verified equivalent rectangle; PDF export refuses it.")
        };
        return syntax;
    }
}
