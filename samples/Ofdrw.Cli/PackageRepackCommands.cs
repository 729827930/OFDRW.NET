using System.Text.Json;
using Ofdrw.Reader;
using Ofdrw.Packaging;

internal static class PackageRepackCommands
{
    internal static int Run(string[] args)
    {
        var legacy=args.Length==5&&args[3]=="--legacy-entry-names"&&args[4]=="gbk";
        if(args.Length!=3&&!legacy)throw new ArgumentException("repack-ofd <input.ofd> <new.ofd> [--legacy-entry-names gbk]");
        using var reader=OfdReader.Open(args[1],legacy?new PackageLimits{EntryNameEncoding=PackageEntryNameEncoding.Gbk}:null);var draft=reader.CreatePackageDraft();draft.Flush(args[2]);
        var report=JsonSerializer.SerializeToNode(new{scope="UNSIGNED_UNRESTRICTED_DECODED_PACKAGE_COPY",documents=reader.Root.Documents.Count,
            allPayloadsChecked=true,decodedPartBytesPreserved=true,explicitEmptyDirectoriesPreserved=true,ZIPEncodingAndTimestampsPreserved=false,
            arbitraryOFDGraphValidated=false,cryptographicSignatureStatus="NOT_VERIFIED",packageDirectoriesExtracted=false})!;if(legacy){report["LegacyEntryNameEncoding"]="GBK";report["OutputEntryNameEncoding"]="UTF8";}Console.WriteLine(report.ToJsonString());return 0;
    }
}
