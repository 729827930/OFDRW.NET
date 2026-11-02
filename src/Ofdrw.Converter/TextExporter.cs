using System.Text;
using Ofdrw.Reader;

namespace Ofdrw.Converter;

public sealed record TextExportOptions(int DocumentIndex=0,IReadOnlyList<int>? PageIndexes=null,int MaxOutputBytes=4*1024*1024,int MaxCodes=100000)
{public ExtractorFilter? Filter {get;init;}
 public bool IncludeTemplatesAndComposites {get;init;}}
/// <summary>Literal host/PageBlock TextCode values in source order, one LF after every value.
/// Zero-based page selection retains order/duplicates, empty/null means all. Not OCR, visible ink,
/// annotation extraction, visual reading order or signature authentication. Explicit template/composite
/// mode follows the existing supported drawing-source sequence and may validate other scene resources.</summary>
public static class TextExporter
{
    public static byte[] Build(OfdReader reader,TextExportOptions? options=null)
    {
        ArgumentNullException.ThrowIfNull(reader);var o=options??new();var n=o.PageIndexes?.Count??0;if(o.DocumentIndex<0||o.MaxOutputBytes is<1 or>4*1024*1024||o.MaxCodes is<1 or>100000||n is<0 or>1000)throw new ArgumentException("Invalid text export options/budgets.");
        if(o.IncludeTemplatesAndComposites&&o.Filter is not null)throw new NotSupportedException("Template/composite text export cannot be combined with a host-object callback filter.");
        var indexes=new int[n];for(var i=0;i<n;i++)indexes[i]=o.PageIndexes![i];reader.RequireUnrestrictedPermissions(o.DocumentIndex,"Source text export");var pages=reader.GetPageCount(o.DocumentIndex);if(pages>1000)throw new InvalidDataException("Text export page budget exceeded.");indexes=indexes.Length==0?Enumerable.Range(0,pages).ToArray():indexes;
        if(indexes.Any(p=>p<0||p>=pages))throw new ArgumentOutOfRangeException(nameof(options),"Text export page index is outside the selected document.");
        if(o.Filter is not null&&indexes.Length>128-reader.TextExtractionUsage.Queries)throw new InvalidDataException("Filtered export exceeds remaining128 reader extraction queries before callbacks.");
        using var output=new MemoryStream();var utf8=new UTF8Encoding(false,true);var count=0;
        void Add(string code)
        {var size=utf8.GetByteCount(code);if((long)size+1>o.MaxOutputBytes-output.Length)throw new InvalidDataException("Text export output byte budget exceeded before encoding.");var data=utf8.GetBytes(code);output.Write(data);output.WriteByte(10);}
        foreach(var page in indexes)
        {
            if(o.Filter is null)
            {foreach(var code in o.IncludeTemplatesAndComposites?reader.GetPageTextWithTemplates(page+1,o.DocumentIndex):reader.GetPageText(page+1,o.DocumentIndex)){if(++count>o.MaxCodes)throw new InvalidDataException("Text export code budget exceeded.");Add(code);}}
            else
            {var extracted=reader.ExtractPageContent(page+1,o.Filter,o.DocumentIndex,new(MaxCodes:o.MaxCodes-count,MaxOutputBytes:o.MaxOutputBytes-(int)output.Length));count+=extracted.VisitedCodes;foreach(var code in extracted.Items)Add(code);}
        }
        return output.ToArray();
    }
    public static void Write(OfdReader reader,Stream target,TextExportOptions? options=null){ArgumentNullException.ThrowIfNull(target);var bytes=Build(reader,options);target.Write(bytes);}
    public static void Write(OfdReader reader,string path,TextExportOptions? options=null)
    {
        var destination=Path.GetFullPath(path);if(File.Exists(destination))throw new IOException("Text target already exists.");var data=Build(reader,options);var temp=Path.Combine(Path.GetDirectoryName(destination)!,".ofdrw-text-"+Guid.NewGuid().ToString("N")+".tmp");
        try{using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(data);File.Move(temp,destination,false);}finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
