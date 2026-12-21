using System.Text;
using Ofdrw.Core;

namespace Ofdrw.Reader;

/// <summary>Called once per host/PageBlock TextCode. Null or Java-trim-empty results are omitted;
/// other returned strings are retained verbatim. Caller callback execution is trusted application code.</summary>
public delegate string? ExtractorFilter(TextObject textObject,TextCode textCode);
public sealed record TextExtractionLimits(int MaxObjects=10000,int MaxCodes=100000,int MaxCodeUtf16=32768,int MaxOutputBytes=4*1024*1024,long MaxWork=4*1024*1024);
public sealed record TextExtractionResult(IReadOnlyList<string> Items,int VisitedObjects,int VisitedCodes,int ReservedOutputBytes);
public sealed record TextExtractionUsage(long Queries,long Objects,long Codes,long Work,long ReservedOutputBytes);

public sealed partial class OfdReader
{
    private bool textExtractionActive;
    private long extractionQueries,extractionObjects,extractionCodes,extractionWork,extractionOutput;
    public TextExtractionUsage TextExtractionUsage{get{EnsureOpen();return new(extractionQueries,extractionObjects,extractionCodes,extractionWork,extractionOutput);}}
    /// <summary>Immutable typed source projection in XML order, excluding templates/composites/annotations.
    /// No filter retains empty codes; a filter omits null or strings consisting only of UTF16 units&lt;=U+0020.
    /// Hidden/clipped values remain source text, not OCR, visible ink, redaction or authentication.</summary>
    public TextExtractionResult ExtractPageContent(int pageNumber,ExtractorFilter? filter=null,int documentIndex=0,TextExtractionLimits? limits=null)
    {
        EnsureOpen();if(textExtractionActive||textTraversalActive&&!textTraversalExtracting)throw new InvalidOperationException("Filtered text extraction cannot be reentered on the same reader.");var l=limits??new();
        if(l.MaxObjects is<0 or>10000||l.MaxCodes is<0 or>100000||l.MaxCodeUtf16 is<1 or>32768||l.MaxOutputBytes is<0 or>4*1024*1024||l.MaxWork is<0 or>4*1024*1024||l.MaxWork==0&&!(textTraversalActive&&textTraversalExtracting))throw new ArgumentException("Invalid source extraction budgets.");
        RequireUnrestrictedPermissions(documentIndex,"Filtered source text extraction");if(extractionQueries>=128)throw new InvalidDataException("Reader source extraction query budget exceeded.");extractionQueries++;
        var result=new List<string>();var objects=0;var codes=0;var output=0;long work=0;var utf8=new UTF8Encoding(false,true);
        void Charge(long n){if(n>l.MaxWork-work||n>16*1024*1024-extractionWork)throw new InvalidDataException("Source extraction work budget exceeded.");work+=n;extractionWork+=n;}
        textExtractionActive=true;
        try
        {
            foreach(var text in GetPage(pageNumber,documentIndex).TextObjects)
            {
                if(objects>=l.MaxObjects||extractionObjects>=100000)throw new InvalidDataException("Source extraction object budget exceeded.");objects++;extractionObjects++;Charge(1);
                foreach(var code in text.Codes)
                {
                    if(codes>=l.MaxCodes||extractionCodes>=200000||code.Text.Length>l.MaxCodeUtf16)throw new InvalidDataException("Source extraction code budget exceeded before callback.");codes++;extractionCodes++;Charge(1+code.Text.Length);
                    var value=filter is null?code.Text:filter(text,code);EnsureOpen();if(value is null)continue;
                    if(value.Length>l.MaxCodeUtf16)throw new InvalidDataException("Filtered text length exceeded before scanning/encoding.");Charge(value.Length);
                    if(filter is not null&&value.All(c=>c<=' '))continue;
                    if(value.Length>l.MaxOutputBytes-output)throw new InvalidDataException("Filtered text output budget exceeded before encoding.");var size=utf8.GetByteCount(value);
                    if((long)size+1>l.MaxOutputBytes-output||(long)size+1>16*1024*1024-extractionOutput)throw new InvalidDataException("Source extraction aggregate output budget exceeded.");
                    output+=size+1;extractionOutput+=size+1;result.Add(value);
                }
            }
            return new(result.AsReadOnly(),objects,codes,output);
        }
        finally{textExtractionActive=false;}
    }
}
