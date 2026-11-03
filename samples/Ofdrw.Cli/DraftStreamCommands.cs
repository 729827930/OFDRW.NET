using System.Globalization;
using System.Text.Json;
using Ofdrw.Reader;

internal static class DraftStreamCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(6 or 8)||args.Length==8&&args[6]!="--max-bytes")throw new ArgumentException("import-part <input.ofd> <existing-directory> <direct-name> <file|-> <new.ofd> [--max-bytes N]");
        long? max=null;
        if(args.Length==8)
        {if(!long.TryParse(args[7],NumberStyles.None,CultureInfo.InvariantCulture,out var cap)||cap<0)throw new ArgumentException("max-bytes requires a nonnegative integer.");max=cap;}
        if(File.Exists(args[5])||Directory.Exists(args[5]))throw new IOException("Draft import target already exists.");
        using var reader=OfdReader.Open(args[1]);var draft=reader.CreatePackageDraft();var directory=draft.GetMutableDirectory(args[2]);
        // This command owns the explicit file/stdin handle; the package API borrows it.
        using var source=args[4]=="-"?Console.OpenStandardInput():File.OpenRead(args[4]);
        var report=directory.PutPartFromStream(args[3],source,max);draft.Flush(args[5]);
        Console.WriteLine(JsonSerializer.Serialize(new{scope="UNSIGNED_UNRESTRICTED_RAW_DRAFT_IMPORT",part=report,
            sourceIsStandardInput=args[4]=="-",inputRewound=false,packageDirectoriesExtracted=false,
            arbitraryOFDGraphValidated=false,fileContentSafetyChecked=false,cryptographicSignatureStatus="NOT_VERIFIED"}));return 0;
    }
}
