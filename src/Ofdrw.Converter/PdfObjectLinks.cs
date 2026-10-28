using Ofdrw.Core;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

internal sealed class PdfObjectLinks(PdfFile file,OfdReader reader,PdfNavigation navigation)
{
    private readonly List<(int PdfPage,int Document,Box PageBox,ResolvedObjectLink Link)> links=[];
    internal void Page(int pdfPage,int document,int number,Box pageBox)
    {
        foreach(var link in reader.GetPageLinks(number,document))
        {if(links.Count>=4096)throw new InvalidDataException("PDF link annotation instance count exceeds4096.");links.Add((pdfPage,document,pageBox,link));}
    }
    internal IReadOnlyDictionary<int,string> Finish()
    {
        var annotations=new Dictionary<int,List<int>>();const double k=72d/25.4;
        foreach(var entry in links)
        {
            var b=entry.Link.Boundary;var p=entry.PageBox;
            var rectangle=string.Join(' ',new[]{(b.X-p.X)*k,(p.Y+p.Height-b.Y-b.Height)*k,(b.X+b.Width-p.X)*k,(p.Y+p.Height-b.Y)*k}.Select(PdfFile.Number));
            var id=file.Add($"<< /Type /Annot /Subtype /Link /P {entry.PdfPage} 0 R /Rect [{rectangle}] /Border [0 0 0] /H /I /Dest {navigation.Destination(entry.Document,entry.Link.Destination)} >>");
            if(!annotations.TryGetValue(entry.PdfPage,out var list)){list=[];annotations.Add(entry.PdfPage,list);}list.Add(id);
        }
        return annotations.ToDictionary(v=>v.Key,v=>" /Annots ["+string.Join(' ',v.Value.Select(id=>$"{id} 0 R"))+"]");
    }
}
