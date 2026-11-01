using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Tool;

internal static class ArchiveCommands
{
    public static int Run(string[] args)
    {
        if(args.Length is not(2 or 4)||args.Length==4&&args[2]!="--rules")
            throw new ArgumentException($"inspect-archive input.ofd [--rules DOC_TYPE,SINGLE_DOC,...] ({OfdArchivePreflight.SupportedRules.Count}-rule bounded subset only; signed input requires --rules SIGNATURE)");
        var rules=args.Length==4?args[3].Split(','):null;
        var report=OfdArchivePreflight.Check(args[1],rules);
        var text=JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true,MaxDepth=16,Converters={new JsonStringEnumConverter()}});
        if(Encoding.UTF8.GetByteCount(text)>2*1024*1024)throw new InvalidDataException("Archive preflight report exceeds2MiB.");
        Console.WriteLine(text);return report.SelectedRulesPassed?0:2;
    }
}
