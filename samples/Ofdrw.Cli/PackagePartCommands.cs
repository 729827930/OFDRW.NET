using System.Globalization;
using System.Text.Json;
using Ofdrw.Packaging;

internal static class PackagePartCommands
{
    internal static int Run(string[] args)
    {
        if (args.Length is not (4 or 6) || args.Length == 6 && args[4] != "--max-bytes")
            throw new ArgumentException("export-part <input.zip-or-ofd> <part-location> <new-file> [--max-bytes N]");
        long? bound = null;
        if (args.Length == 6)
        {
            if (!long.TryParse(args[5], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                throw new ArgumentException("Part byte budget must be a nonnegative integer.");
            bound = value;
        }
        using var package = OfdPackage.Open(args[1]);
        var part = package.CopyPartTo(args[2], args[3], bound);
        Console.WriteLine(JsonSerializer.Serialize(new { scope = "SELECTED_ZIP_PART_BYTES_ONLY", part.Location,
            part.Bytes, part.Crc32, part.Sha256, cryptographicSignatureStatus = "NOT_VERIFIED",
            xmlOrOFDConformanceChecked = false, otherEntriesVerified = false, sourceArchiveModified = false,
            targetChosenByCallerNotMappedFromZIPName = true }));
        return 0;
    }
}
