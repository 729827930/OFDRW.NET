using System.Text.Json;
using Ofdrw.Packaging;

internal static class PackageDirectoryCommands
{
    internal static int Run(string[] args)
    {
        if(args.Length is not(2 or 3))throw new ArgumentException("inspect-directory <input.zip-or-ofd> [package-directory]");
        using var package=OfdPackage.Open(args[1]);var view=package.GetDirectory(args.Length==3?args[2]:"");
        var names=view.Files.Concat(view.Directories).ToArray();var characters=names.Sum(n=>(long)n.Length)+view.Location.Length+view.Name.Length+view.AbsoluteLocation.Length;
        if(names.Length>4096||characters*6+names.Length*16L+4096>2*1024*1024)throw new InvalidDataException("Directory inspection output budget exceeded before serialization.");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new{scope="ZIP_DIRECTORY_METADATA_ONLY",view.Location,view.AbsoluteLocation,view.Name,view.IsExplicit,view.Files,view.Directories,
            archiveInputBuffered=true,payloadsDecompressedOrVerified=false,xmlOrOFDConformanceChecked=false,cryptographicSignatureStatus="NOT_VERIFIED",packageDirectoriesExtracted=false});
        if(bytes.Length>2*1024*1024)throw new InvalidDataException("Directory inspection output byte budget exceeded.");
        Console.WriteLine(System.Text.Encoding.UTF8.GetString(bytes));return 0;
    }
}
