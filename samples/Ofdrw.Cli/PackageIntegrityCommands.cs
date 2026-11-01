using System.Globalization;
using System.Text.Json;
using Ofdrw.Packaging;

internal static class PackageIntegrityCommands
{
    internal static int Run(string[] args)
    {
        if (args.Length is not (2 or 4) || args.Length == 4 && args[2] != "--max-total-bytes")
            throw new ArgumentException("verify-package <input.zip-or-ofd> [--max-total-bytes N]");
        long? bound = args.Length == 4 ? long.Parse(args[3], NumberStyles.None, CultureInfo.InvariantCulture) : null;
        using var package = OfdPackage.Open(args[1]);
        var report = package.VerifyAllParts(bound);
        Console.WriteLine(JsonSerializer.Serialize(new { scope = "ZIP_CENTRAL_DIRECTORY_PAYLOAD_INTEGRITY_ONLY",
            cryptographicSignatureStatus = "NOT_VERIFIED", xmlOrOFDConformanceChecked = false,
            allEntriesActuallyRead = true, report.UncompressedBytes, report.Parts }));
        return 0;
    }
}
