using System.Globalization;
using System.Text;
using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Reader;

internal static class SourceSearchCommands
{
    internal static int Run(string[] args)
    {
        var across = args[0] == "search-source-spans";
        if (args.Length is < 8 or > 10)
            throw new ArgumentException(args[0] + " input.ofd page x y width height keyword [document] [--include-templates]");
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
        if (across) OfdReader.ValidateSourceSpanSearchInput(page, box, args[7], doc);
        using var reader = OfdReader.Open(args[1]);
        if (across)
        {
            var spans = reader.FindSourceTextAcrossCodes(page, box, args[7], doc, expanded);
            var output = JsonSerializer.SerializeToUtf8Bytes(new
            {
                Page = page, Document = doc, Region = box, Keyword = args[7],
                Scope = "Contained matches first, otherwise prefix/last-suffix source TextCode joining within one page; fragments retain local Unicode offsets and baseline identities; no glyph boxes, OCR or redaction",
                IncludeTemplatesAndComposites = expanded, AnnotationsIncluded = false,
                SignatureState = "NOT_VERIFIED",
                Matches = spans, SearchUsage = reader.SourceSpanSearchUsage, RegionUsage = reader.TextRegionUsage
            }, new JsonSerializerOptions { WriteIndented = true });
            if (output.Length > 2 * 1024 * 1024) throw new InvalidDataException("Source span search JSON output exceeds2MiB.");
            Console.Write(Encoding.UTF8.GetString(output)); return 0;
        }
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
