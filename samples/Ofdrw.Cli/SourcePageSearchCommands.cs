using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Reader;

internal static class SourcePageSearchCommands
{
    private sealed record Plan(string Keyword,IReadOnlyList<int>? Pages=null,int Document=0,bool IncludeTemplatesAndComposites=false,SourcePageSearchLimits? Limits=null);
    internal static int Run(string[] args)
    {
        if(args.Length!=3)throw new ArgumentException("search-source-pages input.ofd plan.json");
        using var file=File.OpenRead(args[2]);if(file.Length>65536)throw new InvalidDataException("Page search plan exceeds64KiB.");
        var bytes=new byte[(int)file.Length];file.ReadExactly(bytes);if(file.ReadByte()!=-1)throw new InvalidDataException("Page search plan grew during read.");
        var options=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,AllowDuplicateProperties=false,MaxDepth=8};
        var plan=JsonSerializer.Deserialize<Plan>(bytes,options)??throw new JsonException("Page search plan cannot be null.");
        OfdReader.ValidateSourcePageSearchInput(plan.Keyword,plan.Pages,plan.Document,plan.Limits);
        using var reader=OfdReader.Open(args[1]);var result=reader.FindSourceTextOnPages(plan.Keyword,plan.Pages,plan.Document,plan.IncludeTemplatesAndComposites,plan.Limits);
        var output=JsonSerializer.SerializeToUtf8Bytes(new{Document=plan.Document,Keyword=plan.Keyword,Pages=result.PageNumbers,Matches=result.Matches,
            Scope="Ascending distinct page membership; same-TextCode source baselines including hidden/off-page values, not glyph boxes/OCR/redaction or cross-code/page joining",
            plan.IncludeTemplatesAndComposites,AnnotationsIncluded=false,SignatureState="NOT_VERIFIED",PageSearchUsage=reader.SourcePageSearchUsage,SearchUsage=reader.SourceTextSearchUsage,RegionUsage=reader.TextRegionUsage},new JsonSerializerOptions{WriteIndented=true});
        if(output.Length>2*1024*1024)throw new InvalidDataException("Page source search JSON exceeds2MiB.");
        Console.Write(Encoding.UTF8.GetString(output));return 0;
    }
}
