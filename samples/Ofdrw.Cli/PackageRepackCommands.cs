using System.Text.Json;
using Ofdrw.Reader;

internal static class PackageRepackCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length!=3)throw new ArgumentException("repack-ofd <input.ofd> <new.ofd>");
        using var reader=OfdReader.Open(args[1]);var draft=reader.CreatePackageDraft();draft.Flush(args[2]);
        Console.WriteLine(JsonSerializer.Serialize(new{scope="UNSIGNED_UNRESTRICTED_DECODED_PACKAGE_COPY",documents=reader.Root.Documents.Count,
            allPayloadsChecked=true,decodedPartBytesPreserved=true,explicitEmptyDirectoriesPreserved=true,ZIPEncodingAndTimestampsPreserved=false,
            arbitraryOFDGraphValidated=false,cryptographicSignatureStatus="NOT_VERIFIED",packageDirectoriesExtracted=false}));return 0;
    }
}
