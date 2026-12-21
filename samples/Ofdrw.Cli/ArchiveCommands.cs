using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ofdrw.Tool;

internal static class ArchiveCommands
{
    public static int Run(string[] args)
    {
        if (args[0] == "normalize-archive") return RunNormalize(args);
        if(args.Length is not(2 or 4)||args.Length==4&&args[2]!="--rules")
            throw new ArgumentException($"inspect-archive input.ofd [--rules DOC_TYPE,SINGLE_DOC,...] ({OfdArchivePreflight.SupportedRules.Count}-rule bounded subset only; signed input requires --rules SIGNATURE)");
        var rules=args.Length==4?args[3].Split(','):null;
        var report=OfdArchivePreflight.Check(args[1],rules);
        var text=JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true,MaxDepth=16,Converters={new JsonStringEnumConverter()}});
        if(Encoding.UTF8.GetByteCount(text)>2*1024*1024)throw new InvalidDataException("Archive preflight report exceeds2MiB.");
        Console.WriteLine(text);return report.SelectedRulesPassed?0:2;
    }

    private static int RunNormalize(string[] args)
    {
        if (args.Length < 3)
            throw new ArgumentException("normalize-archive <input.ofd> <output.ofd> [--strict] [--prune-orphans] [--remove-permissions]");
        var strict = false;
        var prune = false;
        var removePermissions = false;
        for (var i = 3; i < args.Length; i++)
        {
            if (args[i] == "--strict") strict = true;
            else if (args[i] == "--prune-orphans") prune = true;
            else if (args[i] == "--remove-permissions") removePermissions = true;
            else throw new ArgumentException($"Unknown normalize-archive flag: {args[i]}");
        }
        var opts = strict
            ? ArchiveNormalizationOptions.OfdAStrict
            : new ArchiveNormalizationOptions(EnsureDocTypeOfdA: true, PruneOrphans: prune, RemovePermissions: removePermissions);
        var res = OfdArchiveNormalizer.NormalizeFile(args[1], args[2], opts);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            output = args[2],
            beforePassed = res.BeforeReport.SelectedRulesPassed,
            afterPassed = res.AfterReport.SelectedRulesPassed,
            appliedActions = res.AppliedActions
        }, new JsonSerializerOptions { WriteIndented = true }));
        return res.AfterReport.SelectedRulesPassed ? 0 : 2;
    }
}
