using System.Text.Json;
using Ofdrw.Reader;

internal static class DraftDirectoryCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=5)throw new ArgumentException("remove-draft-directory <input.ofd> <parent-directory> <direct-child-name> <new.ofd>");
        if(File.Exists(args[4])||Directory.Exists(args[4]))throw new IOException("Draft removal target already exists.");
        using var reader=OfdReader.Open(args[1]);var draft=reader.CreatePackageDraft();
        var removal=draft.GetMutableDirectory(args[2]).RemoveDirectory(args[3]);draft.Flush(args[4]);
        Console.WriteLine(JsonSerializer.Serialize(new{scope="UNSIGNED_UNRESTRICTED_RAW_DRAFT_REMOVAL",removal,
            arbitraryOFDGraphValidated=false,referencesRepaired=false,secureErasure=false,
            packageDirectoriesExtracted=false,cryptographicSignatureStatus="NOT_VERIFIED"}));return 0;
    }
}
