using System.Text.Json;
using Ofdrw.Packaging;

internal static class EntryManifestCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=2)throw new ArgumentException("inspect-entries <input.ofd-or-zip>");
        using var package=OfdPackage.Open(args[1]);var report=package.InspectEntryManifest();
        Console.WriteLine(JsonSerializer.Serialize(new{scope="UNAUTHENTICATED_DECLARED_FILE_SET_ONLY",report}));
        return report.DeclaredFileSetMatches?0:2;
    }
}
