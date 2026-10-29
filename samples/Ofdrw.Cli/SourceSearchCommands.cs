using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;

internal static class SourceSearchCommands
{
    internal static int Run(string[] args)
    {
        if (args.Length is < 8 or > 10)
            throw new ArgumentException("search-source input.ofd page x y width height keyword [document] [--include-templates]");
        var page = int.Parse(args[2], CultureInfo.InvariantCulture);
        var box = new Box(OfdXml.ParseNumber(args[3]), OfdXml.ParseNumber(args[4]), OfdXml.ParseNumber(args[5]), OfdXml.ParseNumber(args[6]));
        var doc = 0; var expanded = false; var documentSeen = false;
        for (var i = 8; i < args.Length; i++)
        {
            if (args[i] == "--include-templates")
            { if (expanded) throw new ArgumentException("Duplicate --include-templates."); expanded = true; }
            else
            {
                if (documentSeen || args[i].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("Unknown or duplicate search-source argument.");
                doc = int.Parse(args[i], CultureInfo.InvariantCulture); documentSeen = true;
            }
        }
        using var reader = OfdReader.Open(args[1]);
        var matches = reader.FindSourceTextInRegion(page, box, args[7], doc, expanded);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Page = page, Document = doc, Region = box, Keyword = args[7],
            Scope = "Ordinal non-overlapping same-TextCode source baselines; no cross-code joining, visible glyph boxes, OCR or redaction",
            IncludeTemplatesAndComposites = expanded, AnnotationsIncluded = false,
            Matches = matches, SearchUsage = reader.SourceTextSearchUsage, RegionUsage = reader.TextRegionUsage
        }, new JsonSerializerOptions { WriteIndented = true });
        if (bytes.Length > 2 * 1024 * 1024) throw new InvalidDataException("Source search JSON output exceeds2MiB.");
        Console.Write(Encoding.UTF8.GetString(bytes)); return 0;
    }
}
