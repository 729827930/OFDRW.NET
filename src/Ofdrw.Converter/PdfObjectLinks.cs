using Ofdrw.Core;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

internal sealed class PdfObjectLinks(PdfFile file,OfdReader reader,PdfNavigation navigation)
{
    private readonly List<(int PdfPage,int Document,Box PageBox,ResolvedObjectLink Link)> links=[];
    private readonly List<(int PdfPage,int Document,Box PageBox,ResolvedExternalObjectLink Link)> external=[];
    internal void Page(int pdfPage,int document,int number,Box pageBox)
    {
        foreach(var link in reader.GetPageLinks(number,document))
        {if(links.Count+external.Count>=4096)throw new InvalidDataException("PDF link annotation instance count exceeds4096.");links.Add((pdfPage,document,pageBox,link));}
        foreach(var link in reader.GetPageExternalLinks(number,document))
        {if(links.Count+external.Count>=4096)throw new InvalidDataException("PDF link annotation instance count exceeds4096.");external.Add((pdfPage,document,pageBox,link));}
    }
    internal IReadOnlyDictionary<int,string> Finish()
    {
        var annotations=new Dictionary<int,List<int>>();const double k=72d/25.4;
        static string Rectangle(Box b,Box p)=>string.Join(' ',new[]{(b.X-p.X)*k,(p.Y+p.Height-b.Y-b.Height)*k,(b.X+b.Width-p.X)*k,(p.Y+p.Height-b.Y)*k}.Select(PdfFile.Number));
        void Add(int pdfPage,int id){if(!annotations.TryGetValue(pdfPage,out var list)){list=[];annotations.Add(pdfPage,list);}list.Add(id);}
        foreach(var entry in links)
        {
            var id=file.Add($"<< /Type /Annot /Subtype /Link /P {entry.PdfPage} 0 R /Rect [{Rectangle(entry.Link.Boundary,entry.PageBox)}] /Border [0 0 0] /H /I /Dest {navigation.Destination(entry.Document,entry.Link.Destination)} >>");
            Add(entry.PdfPage,id);
        }
        foreach(var entry in external)
        {
            // Bounded printable-ASCII URI/Base only; the port never resolves or opens this target.
            var action=$"/A << /S /URI /URI {PdfFile.Literal(entry.Link.Uri)}"+(entry.Link.Base is{}baseUri?$" /Base {PdfFile.Literal(baseUri)}":"")+" >>";
            var id=file.Add($"<< /Type /Annot /Subtype /Link /P {entry.PdfPage} 0 R /Rect [{Rectangle(entry.Link.Boundary,entry.PageBox)}] /Border [0 0 0] /H /I {action} >>");
            Add(entry.PdfPage,id);
        }
        return annotations.ToDictionary(v=>v.Key,v=>" /Annots ["+string.Join(' ',v.Value.Select(id=>$"{id} 0 R"))+"]");
    }
}
