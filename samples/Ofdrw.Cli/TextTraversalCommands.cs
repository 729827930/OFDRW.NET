using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Reader;

internal static class TextTraversalCommands
{
    private sealed record Plan(int Document=0,TextTraversalLimits? Limits=null,int MaxJsonBytes=8*1024*1024);
    internal static int Run(string[] args)
    {
        if(args.Length!=3)throw new ArgumentException("traverse-text input.ofd plan.json");
        using var file=File.OpenRead(args[2]);if(file.Length>65536)throw new InvalidDataException("Text traversal plan exceeds64KiB.");var bytes=new byte[(int)file.Length];file.ReadExactly(bytes);if(file.ReadByte()!=-1)throw new InvalidDataException("Text traversal plan grew during read.");
        var options=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,AllowDuplicateProperties=false,MaxDepth=8};
        var plan=JsonSerializer.Deserialize<Plan>(bytes,options)??throw new JsonException("Text traversal plan cannot be null.");
        if(plan.Document<0||plan.MaxJsonBytes is<1 or>8*1024*1024)throw new ArgumentException("Invalid text traversal document/JSON output budget.");
        OfdReader.ValidateTextTraversalInput(plan.Document,plan.Limits);
        using var reader=OfdReader.Open(args[1]);using var stdout=Console.OpenStandardOutput();long written=0;
        void Emit<T>(T row)
        {
            var data=JsonSerializer.SerializeToUtf8Bytes(row);
            if(data.Length+1L>plan.MaxJsonBytes-written)throw new InvalidDataException("Progressive text JSON output budget exceeded before next record.");
            stdout.Write(data);stdout.WriteByte(10);stdout.Flush();written+=data.Length+1L;
        }
        var result=reader.TraversePageContent(p=>Emit(new{kind="page",p.PageNumber,p.DocumentIndex,p.Items}),plan.Document,limits:plan.Limits);
        Emit(new{kind="summary",scope="Host/PageBlock source TextCodes only; progressive completed-page records, not OCR/visible text/redaction or atomic whole-document output",Result=result,Usage=reader.TextTraversalUsage,SignatureState="NOT_VERIFIED"});return 0;
    }
}
